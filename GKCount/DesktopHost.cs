using System.ComponentModel;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace GKCount;

internal sealed unsafe class DesktopHost(Action openSettings, Action<POINT> openTrayMenu) : IDisposable
{
    private const uint TrayMessage = WM.WM_APP + 1;
    private const uint OpenSettingsMessage = WM.WM_APP + 2;
    private const uint RefreshMessage = WM.WM_APP + 3;
    private const uint StackMessage = WM.WM_APP + 4;
    private const nuint RefreshTimer = 1;
    private const nuint RestackTimer = 2;
    private static readonly string WidgetClass = AppIdentity.WindowClass + ".Widget";
    private static DesktopHost? _current;
    private readonly HINSTANCE _instance = (HINSTANCE)GetModuleHandleW(null);
    private readonly WidgetWindow?[] _widgets = new WidgetWindow?[4];
    private CountdownSettings _settings = new();
    private HWND _tray;
    private HWINEVENTHOOK _foregroundHook;
    private HICON _icon;
    private uint _taskbarCreated;
    private int _days = -1;

    public void Start()
    {
        _current = this;
        Register(AppIdentity.WindowClass);
        Register(WidgetClass);
        fixed (char* taskbar = "TaskbarCreated")
            _taskbarCreated = RegisterWindowMessageW(taskbar);

        _tray = CreateWindow(AppIdentity.WindowClass, "GK Count 托盘", 0);
        _foregroundHook = SetWinEventHook(EVENT.EVENT_SYSTEM_FOREGROUND, EVENT.EVENT_SYSTEM_FOREGROUND,
            default, &ForegroundChanged, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        _icon = LoadIconW(_instance, (char*)32512);
        if (_icon == default)
            _icon = LoadIconW(default, (char*)32512);
        RegisterTray();
        Reload();
    }

    public void Reload()
    {
        _settings = SettingsStore.Load();
        Refresh(force: true);
    }

    private void Refresh(bool force)
    {
        var now = DateTime.Now;
        int days = Math.Clamp(_settings.TargetDate.DayNumber - DateOnly.FromDateTime(now).DayNumber, 0, 999);
        if (force || days != _days)
        {
            _days = days;
            foreach (var slot in Enum.GetValues<WidgetSlot>())
            {
                ref var widget = ref _widgets[(int)slot];
                string text = _settings.SplitMode == (slot != WidgetSlot.Combined)
                    ? _settings.DisplayText(slot, days) : "";

                if (text.Length == 0)
                {
                    widget?.Dispose();
                    widget = null;
                    continue;
                }

                widget ??= new WidgetWindow(slot, CreateWindow(WidgetClass, "GK Count " + slot,
                    WS.WS_EX_LAYERED | WS.WS_EX_TOOLWINDOW | WS.WS_EX_NOACTIVATE | WS.WS_EX_TRANSPARENT));
                widget.Render(text, _settings.Get(slot), _settings.DragMode);
            }
        }

        uint delay = (uint)Math.Clamp((now.Date.AddDays(1) - now).TotalMilliseconds + 50, 100, 3_600_000);
        SetTimer(_tray, RefreshTimer, delay, null);
    }

    private void Register(string name)
    {
        fixed (char* className = name)
        {
            WNDCLASSEXW wc = new()
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                hInstance = _instance,
                lpfnWndProc = &WindowProc,
                lpszClassName = className,
                hCursor = LoadCursorW(default, (char*)32646)
            };
            if (RegisterClassExW(&wc) == 0)
                throw new Win32Exception();
        }
    }

    private HWND CreateWindow(string name, string title, uint extendedStyle)
    {
        fixed (char* className = name, caption = title)
        {
            var hwnd = CreateWindowExW(extendedStyle, className, caption, WS.WS_POPUP,
                0, 0, 1, 1, default, default, _instance, null);
            return hwnd != default ? hwnd : throw new Win32Exception();
        }
    }

    private NOTIFYICONDATAW TrayData() => new()
    {
        cbSize = (uint)sizeof(NOTIFYICONDATAW),
        hWnd = _tray,
        uID = 1
    };

    private void RegisterTray()
    {
        var data = TrayData();
        data.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP;
        data.uCallbackMessage = TrayMessage;
        data.hIcon = _icon;
        "高考倒计时".AsSpan().CopyTo(data.szTip);
        if (Shell_NotifyIconW(NIM_ADD, &data))
        {
            data.Anonymous.uVersion = NOTIFYICON_VERSION_4;
            Shell_NotifyIconW(NIM_SETVERSION, &data);
        }
    }

    private void ShowTrayMenu(WPARAM point)
    {
        var anchor = new POINT((short)(nuint)point, (short)((nuint)point >> 16));
        if (anchor.x == -1 && anchor.y == -1)
        {
            NOTIFYICONIDENTIFIER icon = new() { cbSize = (uint)sizeof(NOTIFYICONIDENTIFIER), hWnd = _tray, uID = 1 };
            RECT bounds;
            if ((int)Shell_NotifyIconGetRect(&icon, &bounds) >= 0)
                anchor = new POINT(bounds.left + (bounds.right - bounds.left) / 2, bounds.top);
            else
                GetCursorPos(&anchor);
        }
        openTrayMenu(anchor);
    }

    [UnmanagedCallersOnly]
    private static void ForegroundChanged(HWINEVENTHOOK hook, uint type, HWND hwnd, int objectId,
        int childId, uint threadId, uint time)
    {
        if (_current is { } host && host._tray != default && !host._settings.DragMode)
            PostMessageW(host._tray, StackMessage, default, default);
    }

    public static void NotifyExisting()
    {
        fixed (char* name = AppIdentity.WindowClass)
        {
            var hwnd = FindWindowW(name, null);
            if (hwnd != default)
                PostMessageW(hwnd, OpenSettingsMessage, default, default);
        }
    }

    public static void ReportError(string message)
    {
        fixed (char* text = message, title = "高考倒计时")
            MessageBoxW(default, text, title, MB.MB_OK | MB.MB_ICONERROR);
    }

    [UnmanagedCallersOnly]
    private static LRESULT WindowProc(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        if (_current is { } host)
        {
            try
            {
                if (hwnd == host._tray)
                    return host.TrayProc(hwnd, message, wParam, lParam);

                foreach (var widget in host._widgets)
                {
                    if (widget?.Handle == hwnd)
                        return widget.HandleMessage(message, wParam, lParam, host.SavePosition);
                }
            }
            catch (Exception exception)
            {
                ReportError(exception.Message);
                return default;
            }
        }
        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    private LRESULT TrayProc(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        if (message == _taskbarCreated)
        {
            RegisterTray();
            PostMessageW(hwnd, RefreshMessage, default, default);
            return default;
        }

        switch (message)
        {
            case TrayMessage:
                int action = (ushort)(nint)lParam;
                if (action is WM.WM_CONTEXTMENU or NIN_SELECT or NIN_KEYSELECT)
                    ShowTrayMenu(wParam);
                return default;
            case OpenSettingsMessage:
                openSettings();
                return default;
            case WM.WM_TIMER when (nuint)wParam == RefreshTimer:
                Refresh(force: false);
                return default;
            case WM.WM_TIMER when (nuint)wParam == RestackTimer:
                KillTimer(hwnd, RestackTimer);
                PlaceWidgetsAboveDesktop();
                return default;
            case WM.WM_DISPLAYCHANGE:
            case WM.WM_SETTINGCHANGE:
                PostMessageW(hwnd, RefreshMessage, default, default);
                break;
            case WM.WM_TIMECHANGE:
            case WM.WM_POWERBROADCAST when (nuint)wParam == PBT.PBT_APMRESUMEAUTOMATIC:
                Refresh(force: false);
                break;
            case RefreshMessage:
                Refresh(force: true);
                return default;
            case StackMessage:
                PlaceWidgetsAboveDesktop();
                // Show Desktop can finish rearranging windows after the foreground notification.
                SetTimer(hwnd, RestackTimer, 400, null);
                return default;
        }
        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    private void PlaceWidgetsAboveDesktop()
    {
        foreach (var widget in _widgets)
            widget?.PlaceAboveDesktop();
    }

    private void SavePosition(WidgetSlot slot, ScreenPosition position)
    {
        _settings = SettingsStore.Update(settings => settings.Set(slot, settings.Get(slot) with { Position = position }));
        PostMessageW(_tray, RefreshMessage, default, default);
    }

    public void Dispose()
    {
        if (_foregroundHook != default)
        {
            UnhookWinEvent(_foregroundHook);
            _foregroundHook = default;
        }
        if (_tray != default)
        {
            KillTimer(_tray, RefreshTimer);
            KillTimer(_tray, RestackTimer);
            var data = TrayData();
            Shell_NotifyIconW(NIM_DELETE, &data);
            DestroyWindow(_tray);
            _tray = default;
        }
        foreach (var widget in _widgets)
            widget?.Dispose();
        _current = null;
    }
}
