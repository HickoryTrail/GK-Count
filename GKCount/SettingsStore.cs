using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GKCount;

internal enum WidgetSlot { Combined, Hundreds, Tens, Ones }

internal sealed record ScreenPosition(int X, int Y);

internal sealed record WidgetStyle
{
    public const string DefaultFont = "Segoe UI";
    public bool LeadingZero { get; init; }
    public string FontFamily { get; init; } = DefaultFont;
    public string? FontFile { get; init; }
    public double FontSize { get; init; } = 144;
    public int FontWeight { get; init; } = 700;
    public string Color { get; init; } = "#FFFFFFFF";
    public double Spacing { get; init; }

    [JsonIgnore]
    public uint Argb => uint.TryParse(Color.AsSpan().TrimStart('#'), NumberStyles.HexNumber,
        CultureInfo.InvariantCulture, out uint value) && Color?.Length == 9 ? value : uint.MaxValue;

    public WidgetStyle Normalize() => this with
    {
        FontFamily = string.IsNullOrWhiteSpace(FontFamily) ? DefaultFont : FontFamily.Trim(),
        FontSize = double.IsFinite(FontSize) ? Math.Clamp(FontSize, 8, 512) : 144,
        FontWeight = Math.Clamp(FontWeight, 100, 999),
        Spacing = double.IsFinite(Spacing) ? Math.Clamp(Spacing, -64, 256) : 0
    };
}

internal sealed record WidgetProfile
{
    public WidgetStyle Style { get; init; } = new();
    public ScreenPosition? Position { get; init; }
}

internal sealed class CountdownSettings
{
    public DateOnly TargetDate { get; set; } = NextExamDate();
    public bool DragMode { get; set; }
    public bool SplitMode { get; set; }
    public bool StartWithWindows { get; set; }
    public WidgetProfile Combined { get; set; } = new();
    public WidgetProfile Hundreds { get; set; } = new();
    public WidgetProfile Tens { get; set; } = new();
    public WidgetProfile Ones { get; set; } = new();

    public WidgetProfile Get(WidgetSlot slot) => slot switch
    {
        WidgetSlot.Combined => Combined,
        WidgetSlot.Hundreds => Hundreds,
        WidgetSlot.Tens => Tens,
        _ => Ones
    };

    public void Set(WidgetSlot slot, WidgetProfile profile)
    {
        switch (slot)
        {
            case WidgetSlot.Combined: Combined = profile; break;
            case WidgetSlot.Hundreds: Hundreds = profile; break;
            case WidgetSlot.Tens: Tens = profile; break;
            case WidgetSlot.Ones: Ones = profile; break;
        }
    }

    public string DisplayText(WidgetSlot slot, int days)
    {
        bool leadingZero = Get(slot).Style.LeadingZero;
        return slot switch
        {
            WidgetSlot.Combined => days.ToString(leadingZero ? "D3" : "D", CultureInfo.InvariantCulture),
            WidgetSlot.Hundreds when days >= 100 || leadingZero => (days / 100).ToString(CultureInfo.InvariantCulture),
            WidgetSlot.Tens when days >= 10 || leadingZero => (days / 10 % 10).ToString(CultureInfo.InvariantCulture),
            WidgetSlot.Ones => (days % 10).ToString(CultureInfo.InvariantCulture),
            _ => ""
        };
    }

    private static DateOnly NextExamDate()
    {
        DateOnly today = DateOnly.FromDateTime(DateTime.Today);
        var exam = new DateOnly(today.Year, 6, 7);
        return today <= exam ? exam : exam.AddYears(1);
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(CountdownSettings))]
internal partial class CountdownJson : JsonSerializerContext;

internal static class SettingsStore
{
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GKCount", AppIdentity.PackageFamily);
    private static readonly string FilePath = Path.Combine(DirectoryPath, "settings.json");

    public static CountdownSettings Load()
    {
        CountdownSettings settings;
        try
        {
            using var file = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            settings = JsonSerializer.Deserialize(file, CountdownJson.Default.CountdownSettings) ?? new();
        }
        catch (FileNotFoundException) { settings = new(); }
        catch (DirectoryNotFoundException) { settings = new(); }
        catch (JsonException) { settings = new(); }

        foreach (var slot in Enum.GetValues<WidgetSlot>())
        {
            var profile = settings.Get(slot) ?? new();
            settings.Set(slot, profile with { Style = (profile.Style ?? new()).Normalize() });
        }
        return settings;
    }

    public static CountdownSettings Update(Action<CountdownSettings> edit)
    {
        var settings = Load();
        edit(settings);
        Directory.CreateDirectory(DirectoryPath);
        string temporary = FilePath + ".tmp";
        using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, settings, CountdownJson.Default.CountdownSettings);
            file.Flush(flushToDisk: true);
        }
        File.Move(temporary, FilePath, overwrite: true);
        return settings;
    }
}
