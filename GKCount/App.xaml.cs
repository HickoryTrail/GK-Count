using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using TerraFX.Interop.Windows;

namespace GKCount;

public partial class App : Application
{
    private DesktopHost? _host;
    private SettingsWindow? _settingsWindow;
    private TrayMenuWindow? _trayMenu;
    private Mutex? _instance;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        if (_host is not null)
        {
            OpenSettings();
            return;
        }

        _instance = new Mutex(true, AppIdentity.MutexPrefix + ".Host", out bool firstInstance);
        if (!firstInstance)
        {
            DesktopHost.NotifyExisting();
            _instance.Dispose();
            Exit();
            return;
        }

        try
        {
            _host = new DesktopHost(OpenSettings, OpenTrayMenu);
            _host.Start();
        }
        catch (Exception exception)
        {
            DesktopHost.ReportError(exception.Message);
            Quit();
        }
    }

    private void OpenTrayMenu(POINT point)
    {
        if (_trayMenu is not null)
        {
            _trayMenu.Dismiss();
            return;
        }

        _trayMenu = new TrayMenuWindow(OpenSettings, Restart, Quit);
        _trayMenu.Closed += TrayMenuClosed;
        _trayMenu.ShowAt(point);
    }

    private void TrayMenuClosed(object sender, WindowEventArgs args)
    {
        var menu = (TrayMenuWindow)sender;
        menu.Closed -= TrayMenuClosed;
        _trayMenu = null;
    }

    private static void Restart()
    {
        var failure = AppInstance.Restart("");
        DesktopHost.ReportError($"无法重启高考倒计时（{failure}）。");
    }

    private void OpenSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(() => _host?.Reload());
            _settingsWindow.Closed += SettingsClosed;
        }

        _settingsWindow.BringToFront();
    }

    private void SettingsClosed(object sender, WindowEventArgs args)
    {
        var window = (SettingsWindow)sender;
        window.Closed -= SettingsClosed;
        _settingsWindow = null;
    }

    private void Quit()
    {
        _trayMenu?.Dismiss();
        _settingsWindow?.Close();
        _host?.Dispose();
        _host = null;
        _instance?.ReleaseMutex();
        _instance?.Dispose();
        _instance = null;
        Exit();
    }
}
