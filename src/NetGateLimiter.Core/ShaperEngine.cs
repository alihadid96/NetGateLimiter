using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace NetGateLimiter.Core;

public sealed class ClientEventArgs(ClientRule rule) : EventArgs
{
    public ClientRule Rule { get; } = rule;
}

/// <summary>
/// The gateway traffic shaper. Opens WinDivert on the NETWORK_FORWARD layer and
/// applies each client's token-bucket limit (or a hard block) to the packets
/// this PC is routing. Packets are reinjected with their original WinDivert
/// address so normal routing continues.
/// </summary>
public sealed class ShaperEngine : IDisposable
{
    private const int MaxPacket = 0xFFFF;

    private readonly uint _lanNetwork;   // network address (host order)
    private readonly uint _lanMask;      // subnet mask      (host order)

    private readonly ConcurrentDictionary<string, ClientRule> _clients = new();
    private readonly BlockingCollection<QueuedPacket> _sendQueue = new(new ConcurrentQueue<QueuedPacket>());

    private IntPtr _handle = WinDivert.INVALID_HANDLE_VALUE;
    private Thread? _recvThread;
    private Thread? _sendThread;
    private volatile bool _running;

    public event EventHandler<ClientEventArgs>? ClientDiscovered;

    /// <param name="lanCidr">
    /// The LAN subnet the clients live on, e.g. "192.168.137.0/24" for ICS or
    /// your own DHCP scope. Used to decide which side of a forwarded packet is
    /// the client, and therefore whether a packet is that client's download or
    /// upload.
    /// </param>
    public ShaperEngine(string lanCidr)
    {
        (_lanNetwork, _lanMask) = ParseCidr(lanCidr);
    }

    public IReadOnlyCollection<ClientRule> Clients => (IReadOnlyCollection<ClientRule>)_clients.Values;

    public ClientRule GetOrAdd(string ip)
    {
        return _clients.GetOrAdd(ip, key =>
        {
            var rule = new ClientRule(key);
            ClientDiscovered?.Invoke(this, new ClientEventArgs(rule));
            return rule;
        });
    }

    public void Start()
    {
        if (_running) return;

        // Only IPv4 forwarded packets. The FORWARD layer guarantees these are
        // packets we are routing as a gateway.
        const string filter = "ip";
        _handle = WinDivert.WinDivertOpen(filter, WinDivert.WINDIVERT_LAYER_NETWORK_FORWARD, 0, (ulong)WinDivert.Flag.None);
        if (_handle == WinDivert.INVALID_HANDLE_VALUE)
            throw new InvalidOperationException(
                $"WinDivertOpen failed (error {System.Runtime.InteropServices.Marshal.GetLastWin32Error()}). " +
                "Run as Administrator and make sure windivert.dll / WinDivert64.sys are present.");

        _running = true;
        _recvThread = new Thread(RecvLoop) { IsBackground = true, Name = "shaper-recv" };
        _sendThread = new Thread(SendLoop) { IsBackground = true, Name = "shaper-send" };
        _recvThread.Start();
        _sendThread.Start();
    }

    public void Stop()
    {
        _running = false;
        if (_handle != WinDivert.INVALID_HANDLE_VALUE)
        {
            WinDivert.WinDivertClose(_handle);
            _handle = WinDivert.INVALID_HANDLE_VALUE;
        }
        _sendQueue.CompleteAdding();
    }

    private void RecvLoop()
    {
        var addr = new WinDivert.Address();
        while (_running)
        {
            var buf = new byte[MaxPacket];
            if (!WinDivert.WinDivertRecv(_handle, buf, (uint)buf.Length, out uint recvLen, ref addr))
            {
                if (!_running) break;
                Thread.Sleep(1);
                continue;
            }

            if (addr.IPv6)
            {
                // No v6 shaping in this build: pass straight through.
                Reinject(buf, (int)recvLen, addr);
                continue;
            }

            if (!IpPacket.TryParseV4(buf, (int)recvLen, out IPAddress src, out IPAddress dst, out int totalLen))
            {
                Reinject(buf, (int)recvLen, addr);
                continue;
            }

            // Identify the client side and the direction.
            bool srcIsLan = InLan(src);
            bool dstIsLan = InLan(dst);

            string? clientIp = dstIsLan ? dst.ToString() : (srcIsLan ? src.ToString() : null);
            if (clientIp is null)
            {
                // Neither end is a managed client; leave it alone.
                Reinject(buf, (int)recvLen, addr);
                continue;
            }

            bool download = dstIsLan; // packet heading TO the client == its download
            ClientRule rule = GetOrAdd(clientIp);

            double delayMs = rule.AcquireDelayMs(download, totalLen);
            if (delayMs < 0)
                continue; // blocked -> drop (do not reinject)

            if (delayMs == 0)
            {
                Reinject(buf, (int)recvLen, addr);
            }
            else
            {
                long dueTicks = Stopwatch.GetTimestamp() + (long)(delayMs / 1000d * Stopwatch.Frequency);
                _sendQueue.Add(new QueuedPacket(buf, (int)recvLen, addr, dueTicks));
            }
        }
    }

    private void SendLoop()
    {
        foreach (var pkt in _sendQueue.GetConsumingEnumerable())
        {
            long now = Stopwatch.GetTimestamp();
            long waitTicks = pkt.DueTicks - now;
            if (waitTicks > 0)
            {
                double ms = waitTicks / (double)Stopwatch.Frequency * 1000d;
                if (ms > 1) Thread.Sleep((int)Math.Min(ms, 200));
            }
            Reinject(pkt.Buffer, pkt.Length, pkt.Addr);
        }
    }

    private void Reinject(byte[] buf, int len, WinDivert.Address addr)
    {
        if (_handle == WinDivert.INVALID_HANDLE_VALUE) return;
        WinDivert.WinDivertSend(_handle, buf, (uint)len, out _, ref addr);
    }

    private bool InLan(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        uint v = ToHostUint(ip);
        return (v & _lanMask) == _lanNetwork;
    }

    private static uint ToHostUint(IPAddress ip)
    {
        byte[] b = ip.GetAddressBytes();
        return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
    }

    private static (uint network, uint mask) ParseCidr(string cidr)
    {
        string[] parts = cidr.Split('/');
        uint ip = ToHostUint(IPAddress.Parse(parts[0]));
        int bits = parts.Length > 1 ? int.Parse(parts[1]) : 24;
        uint mask = bits == 0 ? 0 : 0xFFFFFFFF << (32 - bits);
        return (ip & mask, mask);
    }

    public void Dispose() => Stop();

    private readonly struct QueuedPacket(byte[] buffer, int length, WinDivert.Address addr, long dueTicks)
    {
        public readonly byte[] Buffer = buffer;
        public readonly int Length = length;
        public readonly WinDivert.Address Addr = addr;
        public readonly long DueTicks = dueTicks;
    }
}
