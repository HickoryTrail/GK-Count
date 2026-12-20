using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;
using Color = Windows.UI.Color;

namespace GKCount;

public sealed partial class WidgetSettingsPage : Page
{
    private readonly WindowId _window;
    private readonly Action _apply;
    private readonly Dictionary<WidgetSlot, WidgetStyle> _drafts = [];
    private WidgetSlot? _currentSlot;
    private string? _fontFile;

    internal WidgetSettingsPage(WindowId window, Action apply)
    {
        _window = window;
        _apply = apply;
        InitializeComponent();
        var settings = SettingsStore.Load();
        foreach (var slot in Enum.GetValues<WidgetSlot>())
            _drafts[slot] = settings.Get(slot).Style;
        Slot.SelectedIndex = (int)(settings.SplitMode ? WidgetSlot.Ones : WidgetSlot.Combined);
    }

    private void ChangeSlot(object sender, SelectionChangedEventArgs args)
    {
        if (Slot.SelectedIndex < 0)
            return;

        CaptureDraft();
        var slot = (WidgetSlot)Slot.SelectedIndex;
        _currentSlot = slot;
        var style = _drafts[slot];
        Family.Text = style.FontFamily;
        Size.Value = style.FontSize;
        Weight.Value = style.FontWeight;
        Spacing.Value = style.Spacing;
        Spacing.Visibility = slot == WidgetSlot.Combined ? Visibility.Visible : Visibility.Collapsed;
        LeadingZero.IsEnabled = slot != WidgetSlot.Ones;
        LeadingZero.IsChecked = style.LeadingZero;
        Rgba.Color = Color.FromArgb((byte)(style.Argb >> 24), (byte)(style.Argb >> 16),
            (byte)(style.Argb >> 8), (byte)style.Argb);
        SetSwatch(Rgba.Color);
        SetFontFile(style.FontFile);
        Status.IsOpen = false;
    }

    private async void ChooseFont(object sender, RoutedEventArgs args)
    {
        var button = (Button)sender;
        button.IsEnabled = false;
        try
        {
            var picker = new FileOpenPicker(_window) { Title = "选择字体文件" };
            foreach (string extension in new[] { ".ttf", ".otf", ".ttc", ".otc" })
                picker.FileTypeFilter.Add(extension);
            if (await picker.PickSingleFileAsync() is { } result)
            {
                Family.Text = DigitRenderer.ReadFontFamily(result.Path);
                SetFontFile(result.Path);
                Status.IsOpen = false;
            }
        }
        catch (Exception exception)
        {
            ShowStatus(InfoBarSeverity.Error, "无法读取字体文件。", exception.Message);
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private void ClearFontFile(object sender, RoutedEventArgs args)
    {
        SetFontFile(null);
        Family.Text = WidgetStyle.DefaultFont;
    }

    private void SetFontFile(string? path)
    {
        _fontFile = path;
        ClearFile.Visibility = path is null ? Visibility.Collapsed : Visibility.Visible;
        FontFileLabel.Text = path ?? "";
        FontFileLabel.Visibility = ClearFile.Visibility;
    }

    private void UpdateSwatch(ColorPicker sender, ColorChangedEventArgs args) => SetSwatch(args.NewColor);

    private void SetSwatch(Color color)
    {
        if (Swatch is null || ColorLabel is null)
            return;
        Swatch.Background = new SolidColorBrush(color);
        ColorLabel.Text = $"颜色  #{color.R:X2}{color.G:X2}{color.B:X2} · {color.A / 255d:P0}";
    }

    private void CaptureDraft()
    {
        if (_currentSlot is not { } slot)
            return;
        var color = Rgba.Color;
        _drafts[slot] = new WidgetStyle
        {
            LeadingZero = LeadingZero.IsChecked == true,
            FontFamily = Family.Text,
            FontFile = _fontFile,
            FontSize = double.IsNaN(Size.Value) ? 144 : Size.Value,
            FontWeight = double.IsNaN(Weight.Value) ? 700 : (int)Math.Round(Weight.Value),
            Color = $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}",
            Spacing = double.IsNaN(Spacing.Value) ? 0 : Spacing.Value
        }.Normalize();
    }

    private void Apply(object sender, RoutedEventArgs args)
    {
        CaptureDraft();
        try
        {
            SettingsStore.Update(settings =>
            {
                foreach (var (slot, style) in _drafts)
                    settings.Set(slot, settings.Get(slot) with { Style = style });
            });
            _apply();
            ShowStatus(InfoBarSeverity.Success, "控件设置已保存");
        }
        catch (Exception exception)
        {
            ShowStatus(InfoBarSeverity.Error, "无法应用设置。", exception.Message);
        }
    }

    private void ShowStatus(InfoBarSeverity severity, string title, string? message = null)
    {
        Status.Severity = severity;
        Status.Title = title;
        Status.Message = message ?? "";
        Status.IsOpen = true;
    }
}
