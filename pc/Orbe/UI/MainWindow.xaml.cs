using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Orbe.Net;
using Orbe.Platform;
using Orbe.Security;
using QRCoder;

namespace Orbe.UI;

public partial class MainWindow : Window
{
    private readonly App _app;
    private readonly StartupOptions _options;
    private readonly DispatcherTimer _renew = new() { Interval = PairingGate.Lifetime - TimeSpan.FromSeconds(30) };
    private OrbeServer? _server;
    private string _knownPhones = "";

    internal MainWindow(App app, OrbeServer? server, StartupOptions options)
    {
        InitializeComponent();
        (_app, _server, _options) = (app, server, options);
        ApplyTexts();
        AutostartBox.IsChecked = Autostart.Enabled;
        _renew.Tick += (_, _) => ShowCode();
        Closed += (_, _) =>
        {
            _renew.Stop();
            _server?.Pairing.Close();
        };
        SourceInitialized += (_, _) => DarkTitleBar();
        ShowPanel();
    }

    internal void ApplyTexts()
    {
        ScanTitle.Text = Texts.Scan;
        ScanHelp.Text = Texts.ScanHelp;
        PhonesTitle.Text = Texts.Phones;
        AutostartBox.Content = Texts.Autostart;
        FirewallTitle.Text = Texts.FirewallTitle;
        FirewallHelp.Text = Texts.FirewallHelp;
        FirewallAllow.Content = Texts.FirewallAllow;
        FirewallSkip.Content = Texts.FirewallSkip;
        LanguageButton.Content = Texts.OtherLanguage;
        if (IsLoaded) Refresh();
    }

    private void OnLanguage(object sender, RoutedEventArgs e) => _app.SwitchLanguage();

    private void ShowPanel()
    {
        FirewallPanel.Visibility = _server is null ? Visibility.Visible : Visibility.Collapsed;
        MainPanel.Visibility = _server is null ? Visibility.Collapsed : Visibility.Visible;
        if (_server is null) return;
        _renew.Start();
        Refresh(newCode: true);
    }

    private async void OnAllowFirewall(object sender, RoutedEventArgs e)
    {
        FirewallAllow.IsEnabled = false;
        var allowed = await Firewall.RequestAsync(_options.Port);
        FirewallAllow.IsEnabled = true;
        Log.Write($"Permiso del firewall: {(allowed ? "concedido" : "rechazado")}");
        if (allowed) OnSkipFirewall(sender, e);
    }

    private void OnSkipFirewall(object sender, RoutedEventArgs e)
    {
        _server = _app.StartServer();
        if (_server is not null) ShowPanel();
    }

    private void OnAutostart(object sender, RoutedEventArgs e) => Autostart.Enabled = AutostartBox.IsChecked == true;

    private void ShowCode()
    {
        var uri = _server!.PairingUri();
        if (_options.PairFile is { } file) File.WriteAllText(file, uri);
        using var data = QRCodeGenerator.GenerateQrCode(uri, QRCodeGenerator.ECCLevel.L);
        var png = new PngByteQRCode(data).GetGraphic(8, [0x15, 0x18, 0x21], [0xE9, 0xEE, 0xF6], drawQuietZones: false);
        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = new MemoryStream(png);
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        Qr.Source = image;
    }

    /// <summary>Actualiza la lista de teléfonos. El código es de un solo uso: si alguien se empareja, sale uno nuevo.</summary>
    internal void Refresh(bool newCode = false)
    {
        if (_server is null) return;
        var devices = _server.Config.Devices;
        var phones = string.Join('|', devices.Select(d => d.SecretHash));
        if (newCode || phones != _knownPhones) ShowCode();
        _knownPhones = phones;

        Phones.Children.Clear();
        if (devices.Count == 0)
        {
            Phones.Children.Add(new TextBlock { Text = Texts.NoPhones, Foreground = Brush("Soft") });
            return;
        }
        foreach (var d in devices.OrderByDescending(d => _server.IsConnected(d.Id)).ThenByDescending(d => d.LastSeen)) Phones.Children.Add(Row(d));
    }

    private Border Row(PairedDevice device)
    {
        var connected = _server!.IsConnected(device.Id);
        var remove = new Button { Content = Texts.Remove, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(remove, $"{Texts.Remove} {device.Name}");
        remove.Click += (_, _) => _server.Forget(device.Id);
        DockPanel.SetDock(remove, Dock.Right);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = device.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap
        });
        text.Children.Add(new TextBlock
        {
            Text = connected ? Texts.Connected : Texts.LastSeen(device.LastSeen.ToLocalTime()),
            Foreground = Brush(connected ? "Good" : "Soft"), FontSize = 13, Margin = new Thickness(0, 2, 0, 0)
        });
        var panel = new DockPanel();
        panel.Children.Add(remove);
        panel.Children.Add(text);
        return new Border
        {
            Background = Brush("Card"), CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12, 12, 12),
            Margin = new Thickness(0, 0, 0, 10), Child = panel
        };
    }

    private Brush Brush(string key) => (Brush)FindResource(key);

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    private void DarkTitleBar()
    {
        var on = 1;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref on, sizeof(int));
    }
}
