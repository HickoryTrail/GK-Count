using System.ComponentModel;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace GKCount;

internal sealed unsafe class WidgetWindow(WidgetSlot slot, HWND handle) : IDisposable
{
    private bool _canDrag;
    private bool _moving;
    private bool _moved;
    private POINT _grabCursor;
    private POINT _grabPosition;

    public HWND Handle { get; } = handle;

    public void Render(string text, WidgetProfile profile, bool dragMode)
    {
        if (_moving)
            return;

        _canDrag = dragMode;
        uint flags = WS.WS_EX_LAYERED | WS.WS_EX_TOOLWINDOW;
        if (!dragMode)
            flags |= WS.WS_EX_NOACTIVATE | WS.WS_EX_TRANSPARENT;
        SetWindowLongW(Handle, GWL.GWL_EXSTYLE, (int)flags);

        var saved = profile.Position;
        var monitor = MonitorFromPoint(saved is null ? default : new POINT(saved.X, saved.Y),
            (uint)(saved is null ? MONITOR.MONITOR_DEFAULTTOPRIMARY : MONITOR.MONITOR_DEFAULTTONEAREST));
        MONITORINFO info = new() { cbSize = (uint)sizeof(MONITORINFO) };
        if (!GetMonitorInfoW(monitor, &info))
            throw new Win32Exception();

        uint dpi;
        uint dpiY;
        if ((int)GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, &dpi, &dpiY) < 0 || dpi == 0)
            dpi = 96;
        float scale = dpi / 96f;
        var work = info.rcWork;

        DigitRenderer.Draw(Handle, text, profile.Style, scale, dragMode, size =>
        {
            int defaultInset = slot == WidgetSlot.Combined ? size.cx + (int)(48 * scale)
                : (int)((380 - 110 * ((int)slot - 1)) * scale);
            return new POINT(
                Math.Clamp(saved?.X ?? work.right - defaultInset, work.left, Math.Max(work.left, work.right - size.cx)),
                Math.Clamp(saved?.Y ?? work.top + (int)(48 * scale), work.top, Math.Max(work.top, work.bottom - size.cy)));
        });

        const uint flagsWithoutMove = SWP.SWP_NOACTIVATE | SWP.SWP_NOSIZE | SWP.SWP_NOMOVE;
        SetWindowPos(Handle, dragMode ? HWND.HWND_TOPMOST : HWND.HWND_NOTOPMOST, 0, 0, 0, 0,
            flagsWithoutMove | SWP.SWP_SHOWWINDOW | SWP.SWP_FRAMECHANGED);
        PlaceAboveDesktop();
    }

    public void PlaceAboveDesktop()
    {
        if (_canDrag)
            return;

        // Explorer's desktop is also a top-level window and can move in the z-order.
        HWND desktop = DesktopSurface();
        HWND after = desktop != default ? GetWindow(desktop, GW_HWNDPREV) : HWND.HWND_BOTTOM;
        if (after == Handle)
            return;
        if (after == default || (GetWindowLongW(after, GWL.GWL_EXSTYLE) & WS.WS_EX_TOPMOST) != 0)
            after = HWND.HWND_TOP;

        SetWindowPos(Handle, after, 0, 0, 0, 0, SWP.SWP_NOACTIVATE | SWP.SWP_NOSIZE | SWP.SWP_NOMOVE);
    }

    private static HWND DesktopSurface()
    {
        HWND shell = GetShellWindow();
        fixed (char* view = "SHELLDLL_DefView", workerClass = "WorkerW")
        {
            if (shell != default && FindWindowExW(shell, default, view, null) != default)
                return shell;
            HWND worker = default;
            while ((worker = FindWindowExW(default, worker, workerClass, null)) != default)
            {
                if (IsWindowVisible(worker) && FindWindowExW(worker, default, view, null) != default)
                    return worker;
            }
        }
        return shell;
    }

    public LRESULT HandleMessage(uint message, WPARAM wParam, LPARAM lParam, Action<WidgetSlot, ScreenPosition> save)
    {
        switch (message)
        {
            case WM.WM_CLOSE:
                return default;
            case WM.WM_MOUSEACTIVATE:
                return (LRESULT)(_canDrag ? MA.MA_ACTIVATE : MA.MA_NOACTIVATEANDEAT);
            case WM.WM_NCHITTEST when !_canDrag:
                return (LRESULT)HTTRANSPARENT;
            case WM.WM_LBUTTONDOWN when _canDrag:
                POINT cursor;
                RECT bounds;
                GetCursorPos(&cursor);
                GetWindowRect(Handle, &bounds);
                _grabCursor = cursor;
                _grabPosition = new POINT(bounds.left, bounds.top);
                _moved = false;
                _moving = true;
                SetCapture(Handle);
                return default;
            case WM.WM_MOUSEMOVE when _moving:
                POINT current;
                GetCursorPos(&current);
                int dx = current.x - _grabCursor.x;
                int dy = current.y - _grabCursor.y;
                if (dx != 0 || dy != 0 || _moved)
                {
                    _moved = true;
                    SetWindowPos(Handle, default, _grabPosition.x + dx, _grabPosition.y + dy, 0, 0,
                        SWP.SWP_NOACTIVATE | SWP.SWP_NOSIZE | SWP.SWP_NOZORDER);
                }
                return default;
            case WM.WM_LBUTTONUP when _moving:
                ReleaseCapture();
                return default;
            case WM.WM_CAPTURECHANGED when _moving:
                _moving = false;
                if (_moved)
                {
                    RECT final;
                    GetWindowRect(Handle, &final);
                    save(slot, new ScreenPosition(final.left, final.top));
                }
                return default;
            case WM.WM_DPICHANGED:
                // A cross-monitor drag keeps its size until the position is saved and redrawn.
                return default;
        }
        return DefWindowProcW(Handle, message, wParam, lParam);
    }

    public void Dispose()
    {
        _moving = false;
        DestroyWindow(Handle);
    }
}
