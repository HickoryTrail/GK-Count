using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;
using Windows.Graphics;

namespace GKCount;

public sealed partial class SettingsWindow : Window
{
    private readonly Action _apply;
    private WidgetSettingsPage? _widgetSettings;
    private SoftwareSettingsPage? _softwareSettings;

    internal SettingsWindow(Action apply)
    {
        _apply = apply;
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        SizeToDisplay();
        Navigation.SelectedItem = WidgetNav;
        Closed += ReleasePages;
    }

    private void Navigate(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        PageHost.Content = ReferenceEquals(args.SelectedItem, WidgetNav)
            ? _widgetSettings ??= new WidgetSettingsPage(AppWindow.Id, _apply)
            : _softwareSettings ??= new SoftwareSettingsPage(_apply);
    }

    public void BringToFront()
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter)
            presenter.Restore();
        Activate();
        SetForegroundWindow((HWND)WinRT.Interop.WindowNative.GetWindowHandle(this));
    }

    private void SizeToDisplay()
    {
        var hwnd = (HWND)WinRT.Interop.WindowNative.GetWindowHandle(this);
        var display = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var work = display.WorkArea;
        double scale = Math.Max(96, GetDpiForWindow(hwnd)) / 96d;
        int width = Math.Min((int)(700 * scale), work.Width);
        int height = Math.Min((int)(680 * scale), work.Height);
        AppWindow.MoveAndResize(new RectInt32(work.X + (work.Width - width) / 2,
            work.Y + (work.Height - height) / 2, width, height));
    }

    private void ReleasePages(object sender, WindowEventArgs args)
    {
        Closed -= ReleasePages;
        Navigation.SelectionChanged -= Navigate;
        PageHost.Content = null;
        _widgetSettings = null;
        _softwareSettings = null;
        Content = null;
        SystemBackdrop = null;
    }
}
