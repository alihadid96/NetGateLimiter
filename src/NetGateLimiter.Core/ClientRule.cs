using System.Diagnostics;

namespace NetGateLimiter.Core;

/// <summary>
/// Per-client policy + live throttling state. One instance per client IP.
/// A download and an upload bucket are kept separately so a limit applies in
/// both directions. Rates are stored in bytes/second internally.
/// </summary>
public sealed class ClientRule
{
    private readonly object _gate = new();

    // Policy -----------------------------------------------------------------
    public string Ip { get; }

    /// <summary>Download cap in Mbps. 0 means unlimited.</summary>
    public double DownloadMbps { get; private set; }

    /// <summary>Upload cap in Mbps. 0 means unlimited.</summary>
    public double UploadMbps { get; private set; }

    /// <summary>When true the client is cut off entirely (packets dropped).</summary>
    public bool Blocked { get; private set; }

    // Live counters (for the UI "current speed" readout) ---------------------
    public long DownBytesWindow;
    public long UpBytesWindow;

    private readonly TokenBucket _down = new();
    private readonly TokenBucket _up = new();

    public ClientRule(string ip) => Ip = ip;

    public void SetDownload(double mbps)
    {
        lock (_gate) { DownloadMbps = mbps; _down.SetRate(MbpsToBytes(mbps)); }
    }

    public void SetUpload(double mbps)
    {
        lock (_gate) { UploadMbps = mbps; _up.SetRate(MbpsToBytes(mbps)); }
    }

    public void SetBlocked(bool blocked)
    {
        lock (_gate) { Blocked = blocked; }
    }

    /// <summary>
    /// Returns the number of milliseconds the caller should delay this packet
    /// before reinjecting it. 0 = send now. Negative = drop (client blocked).
    /// </summary>
    public double AcquireDelayMs(bool download, int bytes)
    {
        lock (_gate)
        {
            if (Blocked) return -1;
            var bucket = download ? _down : _up;
            if (download) DownBytesWindow += bytes; else UpBytesWindow += bytes;
            return bucket.AcquireDelayMs(bytes);
        }
    }

    private static double MbpsToBytes(double mbps) => mbps <= 0 ? 0 : mbps * 1_000_000d / 8d;
}

/// <summary>
/// Classic token bucket. Rate is bytes/second; capacity gives a short burst so
/// we do not stall interactive traffic. Rate 0 == unlimited (never delays).
/// </summary>
internal sealed class TokenBucket
{
    private double _rate;          // bytes per second (0 = unlimited)
    private double _capacity;      // max tokens (burst)
    private double _tokens;
    private long _lastTicks = Stopwatch.GetTimestamp();

    public void SetRate(double bytesPerSec)
    {
        _rate = bytesPerSec;
        // 250 ms worth of burst, floored so tiny limits still pass single packets.
        _capacity = Math.Max(bytesPerSec * 0.25, 64 * 1024);
        _tokens = Math.Min(_tokens, _capacity);
    }

    public double AcquireDelayMs(int bytes)
    {
        if (_rate <= 0) return 0; // unlimited

        Refill();
        if (_tokens >= bytes)
        {
            _tokens -= bytes;
            return 0;
        }

        double deficit = bytes - _tokens;
        _tokens = 0;
        return deficit / _rate * 1000d; // ms until enough tokens accrue
    }

    private void Refill()
    {
        long now = Stopwatch.GetTimestamp();
        double elapsed = (now - _lastTicks) / (double)Stopwatch.Frequency;
        _lastTicks = now;
        _tokens = Math.Min(_capacity, _tokens + elapsed * _rate);
    }
}
