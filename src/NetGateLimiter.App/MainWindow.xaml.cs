using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using NetGateLimiter.Core;

namespace NetGateLimiter.App;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<ClientViewModel> _clients = new();
    private readonly Dictionary<string, ClientViewModel> _byIp = new();
    private readonly DispatcherTimer _timer;
    private ShaperEngine? _engine;
    private long _lastSampleTicks;

    public MainWindow()
    {
        InitializeComponent();
        Grid.ItemsSource = _clients;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += OnTick;
    }

    private void OnStart(object sender, RoutedEventArgs e)
    {
        string cidr = LanBox.Text.Trim();
        try
        {
            _engine = new ShaperEngine(cidr);
            _engine.ClientDiscovered += OnClientDiscovered;
            _engine.Start();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not start", MessageBoxButton.OK, MessageBoxImage.Error);
            _engine = null;
            return;
        }

        // Prime the list from the ARP cache so existing devices show immediately.
        foreach (var dev in DeviceDiscovery.Scan(cidr))
        {
            var rule = _engine.GetOrAdd(dev.Ip);
            AddOrUpdate(rule, dev.Mac);
        }

        _lastSampleTicks = Stopwatch.GetTimestamp();
        _timer.Start();

        StartBtn.IsEnabled = false;
        StopBtn.IsEnabled = true;
        LanBox.IsEnabled = false;
        StatusText.Text = $"Running · shaping forwarded traffic on {cidr}";
    }

    private void OnStop(object sender, RoutedEventArgs e)
    {
        _timer.Stop();
        _engine?.Dispose();
        _engine = null;

        StartBtn.IsEnabled = true;
        StopBtn.IsEnabled = false;
        LanBox.IsEnabled = true;
        StatusText.Text = "Stopped";
    }

    private void OnRescan(object sender, RoutedEventArgs e)
    {
        if (_engine is null) return;
        foreach (var dev in DeviceDiscovery.Scan(LanBox.Text.Trim()))
        {
            var rule = _engine.GetOrAdd(dev.Ip);
            AddOrUpdate(rule, dev.Mac);
        }
    }

    private void OnClientDiscovered(object? sender, ClientEventArgs e)
    {
        // Raised from the engine's receive thread: hop to the UI thread.
        Dispatcher.BeginInvoke(() => AddOrUpdate(e.Rule, ""));
    }

    private void AddOrUpdate(ClientRule rule, string mac)
    {
        if (_byIp.TryGetValue(rule.Ip, out var existing))
        {
            if (!string.IsNullOrEmpty(mac)) existing.Mac = mac;
            return;
        }
        var vm = new ClientViewModel(rule, mac);
        _byIp[rule.Ip] = vm;
        _clients.Add(vm);
    }

    private void OnTick(object? sender, EventArgs e)
    {
        long now = Stopwatch.GetTimestamp();
        double seconds = (now - _lastSampleTicks) / (double)Stopwatch.Frequency;
        _lastSampleTicks = now;
        if (seconds <= 0) seconds = 1;

        foreach (var vm in _clients)
            vm.SampleSpeed(seconds);
    }

    protected override void OnClosed(EventArgs e)
    {
        _engine?.Dispose();
        base.OnClosed(e);
    }
}
