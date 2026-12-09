using System.Windows;
using Microsoft.Win32;
using NetBridge.Helpers;
using NetBridge.Services;
using NetBridge.ViewModels;
using Forms = System.Windows.Forms;

namespace NetBridge;

public partial class App : System.Windows.Application
{
    private MainViewModel? _viewModel;
    private MainWindow? _mainWindow;
    private Forms.NotifyIcon? _trayIcon;
    private bool _isExiting;

    protected override async void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, args) =>
        {
            SafeCleanup();
            System.Windows.MessageBox.Show(
                $"خطا در اجرای برنامه:\n\n{args.Exception.Message}\n\nجزئیات:\n{args.Exception.InnerException?.Message}",
                "NetBridge Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            args.Handled = true;
            Shutdown();
        };

        base.OnStartup(e);

        try
        {
            var settingsService = new SettingsAndStartupService();
            var vpnDetector = new VpnDetectorService();
            var tunBridge = new TunBridgeService(settingsService);
            var hotspotAndIcs = new HotspotAndIcsService(settingsService);
            var qrCodeService = new QrCodeService();
            var updaterService = new GitHubUpdaterService();

            _viewModel = new MainViewModel(
                vpnDetector,
                tunBridge,
                hotspotAndIcs,
                qrCodeService,
                updaterService,
                settingsService);

            SetupSystemTray();
            _mainWindow = new MainWindow(_viewModel);

            AppDomain.CurrentDomain.ProcessExit += (_, _) => SafeCleanup();
            SystemEvents.SessionEnding += (_, _) => SafeCleanup();

            bool startMinimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
            if (!startMinimized)
            {
                _mainWindow.Show();
            }

            await _viewModel.InitializeAsync();
        }
        catch (Exception ex)
        {
            SafeCleanup();
            System.Windows.MessageBox.Show(
                $"خطا در راه‌اندازی:\n\n{ex.Message}\n\n{ex.InnerException?.Message}",
                "NetBridge Startup Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
        }
    }

    private void SetupSystemTray()
    {
        _trayIcon = new Forms.NotifyIcon
        {
            Text = "NetBridge by imonz",
            Icon = IconHelper.LoadEmbeddedAppIcon(),
            Visible = true
        };

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open NetBridge / باز کردن برنامه", null, (_, _) => ShowMainWindow());
        menu.Items.Add("Start / Stop Sharing (شروع / توقف)", null, async (_, _) =>
        {
            if (_viewModel is not null)
                await _viewModel.ToggleSharingCommand.ExecuteAsync(null);
        });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit & Restore Network / خروج کامل", null, (_, _) => ExitApplication());

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => ShowMainWindow();

        if (_viewModel is not null)
        {
            _viewModel.SharingStateChanged += active =>
            {
                if (_trayIcon is not null)
                {
                    _trayIcon.Text = active
                        ? "NetBridge by imonz — Sharing Active (فعال)"
                        : "NetBridge by imonz — Ready (آماده)";
                }
            };
        }
    }

    public void ShowMainWindow()
    {
        if (_mainWindow is null) return;
        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    public void HideToTray()
    {
        _mainWindow?.Hide();
        bool en = LocalizationService.Instance.IsEnglish;
        _trayIcon?.ShowBalloonTip(
            2000,
            "NetBridge by imonz",
            en ? "Running in the background in your System Tray." : "برنامه در پس‌زمینه کنار ساعت ویندوز فعال است.",
            Forms.ToolTipIcon.Info);
    }

    public void ExitApplication()
    {
        if (_isExiting) return;
        _isExiting = true;
        SafeCleanup();
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        Shutdown();
    }

    private void SafeCleanup()
    {
        try
        {
            _viewModel?.ShutdownCleanupSync();
        }
        catch
        {
            // Ensure shutdown never hangs
        }
    }
}
