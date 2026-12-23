using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Orbe.Platform;
using Orbe.Security;
using QRCoder;

namespace Orbe.UI;

public partial class MainWindow : Window
{
    private readonly App _app;
    private readonly StartupOptions _options;
    private readonly DispatcherTimer _renew = new() { Interval = PairingGate.Lifetime - TimeSpan.FromSeconds(30) };

    internal MainWindow(App app, StartupOptions options)
    {
        InitializeComponent();
        (_app, _options) = (app, options);
        _renew.Tick += (_, _) => _app.Send("code");
        Closed += (_, _) => _renew.Stop();
        SourceInitialized += (_, _) => DarkTitleBar();
    }

    /// <summary>Pinta lo que cuenta el programa en segundo plano.</summary>
    internal void Apply(PcState state)
    {
        ApplyTexts();
        FirewallPanel.Visibility = state.Listening ? Visibility.Collapsed : Visibility.Visible;
        MainPanel.Visibility = state.Listening ? Visibility.Visible : Visibility.Collapsed;
        AutostartBox.IsChecked = Autostart.Enabled; // Al conceder el permiso puede haber pasado a esta versión.
        if (!state.Listening) return;
        if (state.PairingUri is { } uri) ShowCode(uri);

        Phones.Children.Clear();
        if (state.Phones.Count == 0) Phones.Children.Add(new TextBlock { Text = Texts.NoPhones, Foreground = Brush("Soft") });
        foreach (var phone in state.Phones.OrderByDescending(p => p.Connected).ThenByDescending(p => p.LastSeen)) Phones.Children.Add(Row(phone));
    }

    private void ApplyTexts()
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
    }

    private void OnLanguage(object sender, RoutedEventArgs e) => _app.Send("language");

    private async void OnAllowFirewall(object sender, RoutedEventArgs e)
    {
        FirewallAllow.IsEnabled = false;
        var allowed = await Firewall.RequestAsync(_options.Port);
        FirewallAllow.IsEnabled = true;
        Log.Write($"Permiso del firewall: {(allowed ? "concedido" : "rechazado")}");
        if (allowed) OnSkipFirewall(sender, e);
    }

    private void OnSkipFirewall(object sender, RoutedEventArgs e) => _app.Send("listen");

    private void OnAutostart(object sender, RoutedEventArgs e) => Autostart.Enabled = AutostartBox.IsChecked == true;

    private void ShowCode(string uri)
    {
        _renew.Stop(); // La cuenta empieza de cero con cada código.
        _renew.Start();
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

    private Border Row(PhoneRow phone)
    {
        var remove = new Button { Content = Texts.Remove, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(remove, $"{Texts.Remove} {phone.Name}");
        remove.Click += (_, _) => _app.Send("remove", phone.Id);
        DockPanel.SetDock(remove, Dock.Right);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = phone.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap
        });
        text.Children.Add(new TextBlock
        {
            Text = phone.Connected ? Texts.Connected : Texts.LastSeen(phone.LastSeen.ToLocalTime()),
            Foreground = Brush(phone.Connected ? "Good" : "Soft"), FontSize = 13, Margin = new Thickness(0, 2, 0, 0)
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
