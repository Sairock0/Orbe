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
    private PcState? _state;
    private bool _installing;
    private readonly DispatcherTimer _renew = new() { Interval = PairingGate.Lifetime - TimeSpan.FromSeconds(30) };

    internal MainWindow(App app, StartupOptions options)
    {
        InitializeComponent();
        (_app, _options) = (app, options);
        _renew.Tick += (_, _) => _app.Send("code");
        Closed += (_, _) => _renew.Stop();
        SourceInitialized += (_, _) => DarkTitleBar();
        // Al actualizar se conserva lo que ya estuviera elegido.
        InstallSignIn.IsChecked = SignInBox.IsChecked = WindowsService.IsFor(options);
    }

    /// <summary>Pinta lo que cuenta el programa en segundo plano.</summary>
    internal void Apply(PcState state)
    {
        _state = state;
        ApplyTexts();
        static Visibility Shown(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
        var install = _options.CanInstall && (_installing || !state.Portable);
        InstallPanel.Visibility = Shown(install);
        InstallOpen.Visibility = Shown(_options.CanInstall && !install);
        FirewallPanel.Visibility = Shown(!install && !state.Listening);
        MainPanel.Visibility = Shown(!install && state.Listening);
        SignInBox.Visibility = Shown(Installer.IsInstalledCopy); // El servicio necesita el programa en Archivos de programa.
        UpdatesBox.IsChecked = state.CheckUpdates;
        NewVersion.Visibility = Shown(state.Latest is not null);
        if (state.Latest is { } latest) NewVersionText.Text = Texts.NewVersion(latest);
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
        LicensesButton.Content = $"Orbe {Upgrade.Mine.ToString(3)} · {Texts.Licenses}"; // Igual que en los ajustes del teléfono.
        InstallTitle.Text = Texts.InstallTitle(Installer.Exists);
        InstallHelp.Text = Texts.InstallHelp;
        InstallButton.Content = Texts.Install(Installer.Exists);
        InstallLater.Content = Texts.InstallLater;
        InstallOpen.Content = Texts.InstallOpen;
        InstallError.Text = Texts.InstallFailed;
        InstallAutostart.Content = Texts.Autostart;
        InstallSignIn.Content = SignInBox.Content = Texts.SignIn;
        InstallSignInHelp.Text = Texts.SignInHelp;
        SignInBox.ToolTip = new ToolTip { Content = new TextBlock { Text = Texts.SignInHelp, MaxWidth = 360, Foreground = Brushes.Black } };
        UpdatesBox.Content = Texts.Updates;
        NewVersionButton.Content = Texts.Download;
    }

    private async void OnInstall(object sender, RoutedEventArgs e)
    {
        InstallButton.IsEnabled = InstallLater.IsEnabled = false;
        InstallError.Visibility = Visibility.Collapsed;
        var done = await Installer.RequestInstallAsync(_options, InstallSignIn.IsChecked == true);
        InstallButton.IsEnabled = InstallLater.IsEnabled = true;
        if (!done)
        {
            InstallError.Visibility = Visibility.Visible;
            return;
        }
        Autostart.SetInstalled(InstallAutostart.IsChecked == true);
        _app.Send("installed");
    }

    private void OnInstallLater(object sender, RoutedEventArgs e)
    {
        _installing = false;
        _app.Send("portable");
    }

    private void OnInstallOpen(object sender, RoutedEventArgs e)
    {
        _installing = true;
        if (_state is not null) Apply(_state with { PairingUri = null });
    }

    private async void OnSignIn(object sender, RoutedEventArgs e)
    {
        var on = SignInBox.IsChecked == true;
        SignInBox.IsEnabled = false;
        if (!await Installer.RequestSignInAsync(_options, on)) SignInBox.IsChecked = !on;
        SignInBox.IsEnabled = true;
        _app.Send("access");
    }

    private void OnUpdates(object sender, RoutedEventArgs e) => _app.Send("updates");

    /// <summary>Abre la página de la versión en el navegador. Descargar y abrir el archivo lo hace la persona.</summary>
    private void OnDownload(object sender, RoutedEventArgs e)
    {
        if (UpdateCheck.ParseVersion(_state?.Latest) is { } version) Open(UpdateCheck.PageOf(version));
    }

    /// <summary>Las licencias de lo que Orbe lleva dentro, en el editor de texto de siempre.</summary>
    private void OnLicenses(object sender, RoutedEventArgs e)
    {
        var path = Path.Combine(_options.DataDirectory, "licencias.txt");
        try
        {
            using var text = typeof(MainWindow).Assembly.GetManifestResourceStream("licencias.txt")!;
            using var file = File.Create(path);
            text.CopyTo(file);
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            Log.Error("licencias", x);
            return;
        }
        Open(path);
    }

    private static void Open(string what)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(what) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception x)
        {
            Log.Error("abrir", x);
        }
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
