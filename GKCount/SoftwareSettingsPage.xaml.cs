using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel;

namespace GKCount;

public sealed partial class SoftwareSettingsPage : Page
{
    private readonly Action _apply;
    private StartupTask? _startup;

    internal SoftwareSettingsPage(Action apply)
    {
        _apply = apply;
        InitializeComponent();
        var settings = SettingsStore.Load();
        var date = settings.TargetDate.ToDateTime(TimeOnly.MinValue);
        // DatePicker's value is a calendar date, so avoid an implicit time-zone conversion.
        var selected = new DateTimeOffset(date, TimeSpan.Zero);
        if (selected < ExamDate.MinYear)
            ExamDate.MinYear = selected;
        if (selected > ExamDate.MaxYear)
            ExamDate.MaxYear = selected;
        ExamDate.Date = selected;
        DisplayMode.SelectedIndex = settings.SplitMode ? 1 : 0;
        DragMode.IsOn = settings.DragMode;
        StartWithWindows.IsOn = settings.StartWithWindows;
        StartWithWindows.IsEnabled = false;
        Loaded += LoadStartupTask;
    }

    private async void LoadStartupTask(object sender, RoutedEventArgs args)
    {
        Loaded -= LoadStartupTask;
        try
        {
            _startup = await StartupTask.GetAsync("GKCountStartup");
            StartWithWindows.IsOn = IsStartupEnabled(_startup.State);
            StartWithWindows.IsEnabled = _startup.State is not StartupTaskState.EnabledByPolicy and not StartupTaskState.DisabledByPolicy;
        }
        catch (Exception exception)
        {
            ShowStatus(InfoBarSeverity.Warning, "无法读取 Windows 自启动设置。", exception.Message);
        }
    }

    private async void Apply(object sender, RoutedEventArgs args)
    {
        if (ExamDate.SelectedDate is not { } target)
        {
            ShowStatus(InfoBarSeverity.Warning, "请选择目标日期。");
            return;
        }

        ApplyButton.IsEnabled = false;
        var targetDate = DateOnly.FromDateTime(target.Date);
        bool split = DisplayMode.SelectedIndex == 1;
        bool drag = DragMode.IsOn;
        bool startupRequested = StartWithWindows.IsOn;
        string? startupWarning = null;
        try
        {
            if (_startup is { } task && StartWithWindows.IsEnabled)
            {
                if (startupRequested && !IsStartupEnabled(task.State))
                {
                    if (!IsStartupEnabled(await task.RequestEnableAsync()))
                        startupWarning = "请在 Windows 设置的“应用 → 启动”中允许高考倒计时自启动。";
                }
                else if (!startupRequested && IsStartupEnabled(task.State))
                {
                    task.Disable();
                }
                StartWithWindows.IsOn = IsStartupEnabled(task.State);
            }

            SettingsStore.Update(settings =>
            {
                settings.TargetDate = targetDate;
                settings.SplitMode = split;
                settings.DragMode = drag;
                if (_startup is not null)
                    settings.StartWithWindows = IsStartupEnabled(_startup.State);
            });
            _apply();
            ShowStatus(startupWarning is null ? InfoBarSeverity.Success : InfoBarSeverity.Warning,
                "软件设置已保存", startupWarning);
        }
        catch (Exception exception)
        {
            ShowStatus(InfoBarSeverity.Error, "无法应用设置。", exception.Message);
        }
        finally
        {
            ApplyButton.IsEnabled = true;
        }
    }

    private static bool IsStartupEnabled(StartupTaskState state) =>
        state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;

    private void ShowStatus(InfoBarSeverity severity, string title, string? message = null)
    {
        Status.Severity = severity;
        Status.Title = title;
        Status.Message = message ?? "";
        Status.IsOpen = true;
    }
}
