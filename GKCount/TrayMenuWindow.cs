using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;
using Windows.Graphics;
using Windows.System;

namespace GKCount;

internal sealed partial class TrayMenuWindow : Window
{
    private readonly StackPanel _items = new() { Padding = new Thickness(4), Spacing = 2, Language = "zh-CN" };

    public TrayMenuWindow(Action openSettings, Action restart, Action quit)
    {
        Title = "高考倒计时托盘菜单";
        var presenter = OverlappedPresenter.Create();
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsAlwaysOnTop = true;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsResizable = false;
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = false;

        var resources = Application.Current.Resources;
        _items.Children.Add(Item("打开设置", "TrayOpenSettings", Symbol.Setting, openSettings));
        _items.Children.Add(Item("重启软件", "TrayRestart", Symbol.Refresh, restart));
        _items.Children.Add(new Border
        {
            Height = 1,
            Margin = new Thickness(6, 2, 6, 2),
            Background = (Brush)resources["DividerStrokeColorDefaultBrush"]
        });
        _items.Children.Add(Item("退出软件", "TrayExit", Symbol.Cancel, quit));
        _items.KeyDown += MenuKeyDown;
        Content = _items;
        SystemBackdrop = new DesktopAcrylicBackdrop();
        Activated += MenuActivated;
    }

    public unsafe void ShowAt(POINT point)
    {
        var hwnd = (HWND)WinRT.Interop.WindowNative.GetWindowHandle(this);
        var monitor = MonitorFromPoint(point, (uint)MONITOR.MONITOR_DEFAULTTONEAREST);
        MONITORINFO info = new() { cbSize = (uint)sizeof(MONITORINFO) };
        GetMonitorInfoW(monitor, &info);
        uint dpiX, dpiY;
        double scale = (int)GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, &dpiX, &dpiY) >= 0
            ? dpiX / 96d : 1;
        _items.Measure(new global::Windows.Foundation.Size(180, double.PositiveInfinity));
        int width = (int)Math.Ceiling(180 * scale);
        int height = (int)Math.Ceiling(_items.DesiredSize.Height * scale);
        var work = info.rcWork;
        int x = Math.Clamp(point.x - width / 2, work.left, Math.Max(work.left, work.right - width));
        int gap = (int)Math.Ceiling(6 * scale);
        int y = point.y - height - gap;
        if (y < work.top)
            y = point.y + gap;
        y = Math.Clamp(y, work.top, Math.Max(work.top, work.bottom - height));
        HideSystemBorder(hwnd);
        var corners = DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUNDSMALL;
        DwmSetWindowAttribute(hwnd, (uint)DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corners, sizeof(int));
        AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
        Activate();
        SetForegroundWindow(hwnd);
        ((Button)_items.Children[0]).Focus(FocusState.Programmatic);
    }

    public void Dismiss()
    {
        Activated -= MenuActivated;
        Close();
    }

    private void MenuActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated)
            Dismiss();
    }

    private static unsafe void HideSystemBorder(HWND hwnd)
    {
        SetWindowSubclass(hwnd, &MenuFrameProc, 0, 0);
        uint borderColor = DWMWA_COLOR_NONE;
        DwmSetWindowAttribute(hwnd, (uint)DWMWINDOWATTRIBUTE.DWMWA_BORDER_COLOR, &borderColor, sizeof(uint));
        SetWindowPos(hwnd, default, 0, 0, 0, 0,
            SWP.SWP_FRAMECHANGED | SWP.SWP_NOMOVE | SWP.SWP_NOSIZE | SWP.SWP_NOZORDER | SWP.SWP_NOACTIVATE);
    }

    [UnmanagedCallersOnly]
    private static unsafe LRESULT MenuFrameProc(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam,
        nuint subclassId, nuint referenceData)
    {
        // Use the entire window as the client area even when WinUI retains a dialog frame.
        if (message == WM.WM_NCCALCSIZE)
            return default;

        if (message == WM.WM_NCDESTROY)
            RemoveWindowSubclass(hwnd, &MenuFrameProc, subclassId);

        return DefSubclassProc(hwnd, message, wParam, lParam);
    }

    private void MenuKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key == VirtualKey.Escape)
        {
            args.Handled = true;
            Dismiss();
        }
        else if (args.Key is VirtualKey.Up or VirtualKey.Down)
        {
            args.Handled = FocusManager.TryMoveFocus(
                args.Key == VirtualKey.Up ? FocusNavigationDirection.Up : FocusNavigationDirection.Down,
                new FindNextElementOptions { SearchRoot = _items });
        }
    }

    private Button Item(string text, string id, Symbol icon, Action command)
    {
        var item = new Button
        {
            Style = (Style)Application.Current.Resources["SubtleButtonStyle"],
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(10, 5, 10, 5),
            MinHeight = 34
        };
        var label = new TextBlock { Text = text, FontFamily = new FontFamily("HarmonyOS Sans SC"),
            VerticalAlignment = VerticalAlignment.Center };
        item.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children = { new SymbolIcon(icon), label }
        };
        AutomationProperties.SetName(item, text);
        AutomationProperties.SetAutomationId(item, id);
        item.Click += (_, _) =>
        {
            Dismiss();
            command();
        };
        return item;
    }
}
