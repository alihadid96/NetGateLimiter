using System.ComponentModel;
using System.Runtime.CompilerServices;
using NetGateLimiter.Core;

namespace NetGateLimiter.App;

/// <summary>
/// UI wrapper around a <see cref="ClientRule"/>. The sliders/toggle in the grid
/// bind here; setters push the change into the live engine rule immediately.
/// </summary>
public sealed class ClientViewModel : INotifyPropertyChanged
{
    private readonly ClientRule _rule;

    public ClientViewModel(ClientRule rule, string mac = "")
    {
        _rule = rule;
        Mac = mac;
    }

    public string Ip => _rule.Ip;

    private string _mac = "";
    public string Mac
    {
        get => _mac;
        set { _mac = value; OnChanged(); }
    }

    public double DownloadMbps
    {
        get => _rule.DownloadMbps;
        set { _rule.SetDownload(value); OnChanged(); }
    }

    public double UploadMbps
    {
        get => _rule.UploadMbps;
        set { _rule.SetUpload(value); OnChanged(); }
    }

    public bool Blocked
    {
        get => _rule.Blocked;
        set { _rule.SetBlocked(value); OnChanged(); OnChanged(nameof(Status)); }
    }

    public string Status => Blocked ? "Disconnected"
        : (DownloadMbps <= 0 && UploadMbps <= 0) ? "Unlimited" : "Limited";

    // Live speed readout, refreshed by the UI timer. ------------------------
    private double _downMbps;
    public double LiveDownMbps { get => _downMbps; set { _downMbps = value; OnChanged(); } }

    private double _upMbps;
    public double LiveUpMbps { get => _upMbps; set { _upMbps = value; OnChanged(); } }

    /// <summary>Called by the UI timer: converts byte counters into Mbps.</summary>
    public void SampleSpeed(double seconds)
    {
        long down = System.Threading.Interlocked.Exchange(ref _rule.DownBytesWindow, 0);
        long up = System.Threading.Interlocked.Exchange(ref _rule.UpBytesWindow, 0);
        LiveDownMbps = Math.Round(down * 8d / 1_000_000d / seconds, 2);
        LiveUpMbps = Math.Round(up * 8d / 1_000_000d / seconds, 2);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
