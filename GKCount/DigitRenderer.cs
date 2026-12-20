using System.ComponentModel;
using System.Runtime.InteropServices;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace GKCount;

internal static unsafe class DigitRenderer
{
    private const float LayoutExtent = 8192;

    public static string ReadFontFamily(string path)
    {
        using ComPtr<IDWriteFactory5> factory = default;
        CreateFactory(factory.GetAddressOf());
        using ComPtr<IDWriteFontCollection1> collection = default;
        CreateCollection(factory.Get(), path, collection.GetAddressOf());
        using ComPtr<IDWriteFontFamily> family = default;
        Check(((IDWriteFontCollection*)collection.Get())->GetFontFamily(0, family.GetAddressOf()));
        using ComPtr<IDWriteLocalizedStrings> names = default;
        Check(family.Get()->GetFamilyNames(names.GetAddressOf()));
        uint index = 0;
        BOOL exists;
        fixed (char* locale = System.Globalization.CultureInfo.CurrentUICulture.Name)
            Check(names.Get()->FindLocaleName(locale, &index, &exists));
        if (!exists)
            index = 0;
        uint length;
        Check(names.Get()->GetStringLength(index, &length));
        var buffer = new char[length + 1];
        fixed (char* name = buffer)
            Check(names.Get()->GetString(index, name, length + 1));
        return new string(buffer, 0, (int)length);
    }

    public static void Draw(HWND window, string text, WidgetStyle style, float scale, bool drag,
        Func<SIZE, POINT> locate)
    {
        using ComPtr<IDWriteFactory5> write = default;
        CreateFactory(write.GetAddressOf());
        using ComPtr<IDWriteFontCollection1> collection = default;
        string family = style.FontFamily;
        if (style.FontFile is { Length: > 0 } path)
        {
            if (!File.Exists(path))
            {
                family = WidgetStyle.DefaultFont;
            }
            else
            {
                try { CreateCollection(write.Get(), path, collection.GetAddressOf()); }
                catch (Exception exception) when (exception is COMException or IOException or UnauthorizedAccessException)
                {
                    family = WidgetStyle.DefaultFont;
                }
            }
        }

        using ComPtr<IDWriteTextFormat> format = default;
        fixed (char* name = family, locale = "zh-CN")
        {
            Check(write.Get()->CreateTextFormat(name, (IDWriteFontCollection*)collection.Get(),
                (DWRITE_FONT_WEIGHT)style.FontWeight, DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_NORMAL,
                DWRITE_FONT_STRETCH.DWRITE_FONT_STRETCH_NORMAL, (float)style.FontSize, locale, format.GetAddressOf()));
        }
        Check(format.Get()->SetWordWrapping(DWRITE_WORD_WRAPPING.DWRITE_WORD_WRAPPING_NO_WRAP));

        using ComPtr<IDWriteTextLayout> layout = default;
        fixed (char* characters = text)
            Check(write.Get()->CreateTextLayout(characters, (uint)text.Length, format.Get(),
                LayoutExtent, LayoutExtent, layout.GetAddressOf()));

        if (style.Spacing != 0 && text.Length > 1)
        {
            using ComPtr<IDWriteTextLayout1> spacing = default;
            Check(layout.As(&spacing));
            Check(spacing.Get()->SetCharacterSpacing(0, (float)style.Spacing, 1,
                new DWRITE_TEXT_RANGE { startPosition = 0, length = (uint)(text.Length - 1) }));
        }

        DWRITE_TEXT_METRICS metrics;
        DWRITE_OVERHANG_METRICS ink;
        Check(layout.Get()->GetMetrics(&metrics));
        Check(layout.Get()->GetOverhangMetrics(&ink));
        float left = MathF.Min(metrics.left, -ink.left);
        float top = MathF.Min(metrics.top, -ink.top);
        float right = MathF.Max(metrics.left + metrics.width, LayoutExtent + ink.right);
        float bottom = MathF.Max(metrics.top + metrics.height, LayoutExtent + ink.bottom);
        const float padding = 4;
        var size = new SIZE((int)MathF.Ceiling((right - left + padding * 2) * scale),
            (int)MathF.Ceiling((bottom - top + padding * 2) * scale));
        var origin = new D2D_POINT_2F { x = padding - left, y = padding - top };
        DrawLayer(window, locate(size), size, origin, scale, style.Argb, drag, layout.Get());
    }

    private static void DrawLayer(HWND window, POINT position, SIZE size, D2D_POINT_2F origin,
        float scale, uint argb, bool drag, IDWriteTextLayout* layout)
    {
        var dc = CreateCompatibleDC(default);
        if (dc == default)
            throw new Win32Exception();
        HBITMAP bitmap = default;
        HGDIOBJ previous = default;
        try
        {
            var info = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)sizeof(BITMAPINFOHEADER),
                    biWidth = size.cx,
                    biHeight = -size.cy,
                    biPlanes = 1,
                    biBitCount = 32
                }
            };
            void* pixels;
            bitmap = CreateDIBSection(dc, &info, 0, &pixels, default, 0);
            if (bitmap == default)
                throw new Win32Exception();
            previous = SelectObject(dc, (HGDIOBJ)bitmap);

            using ComPtr<ID2D1Factory> factory = default;
            var iid = IID.IID_ID2D1Factory;
            Check(D2D1CreateFactory(D2D1_FACTORY_TYPE.D2D1_FACTORY_TYPE_SINGLE_THREADED,
                &iid, null, (void**)factory.GetAddressOf()));
            using ComPtr<ID2D1DCRenderTarget> target = default;
            var properties = new D2D1_RENDER_TARGET_PROPERTIES
            {
                type = D2D1_RENDER_TARGET_TYPE.D2D1_RENDER_TARGET_TYPE_SOFTWARE,
                dpiX = 96 * scale,
                dpiY = 96 * scale,
                pixelFormat = new D2D1_PIXEL_FORMAT
                {
                    format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                    alphaMode = D2D1_ALPHA_MODE.D2D1_ALPHA_MODE_PREMULTIPLIED
                }
            };
            Check(factory.Get()->CreateDCRenderTarget(&properties, target.GetAddressOf()));
            var bounds = new RECT(0, 0, size.cx, size.cy);
            Check(target.Get()->BindDC(dc, &bounds));
            target.Get()->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE.D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);

            using ComPtr<ID2D1SolidColorBrush> brush = default;
            var foreground = Color(argb);
            Check(target.Get()->CreateSolidColorBrush(&foreground, null, brush.GetAddressOf()));
            // A nearly transparent fill lets the whole surface receive input while dragging.
            var background = drag ? Color(0x02000000) : default;
            target.Get()->BeginDraw();
            target.Get()->Clear(&background);
            target.Get()->DrawTextLayout(origin, layout, (ID2D1Brush*)brush.Get(),
                D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_ENABLE_COLOR_FONT);
            Check(target.Get()->EndDraw(null, null));

            POINT source = default;
            var blend = new BLENDFUNCTION { BlendOp = AC_SRC_OVER, SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
            if (!UpdateLayeredWindow(window, default, &position, &size, dc, &source, default, &blend, ULW_ALPHA))
                throw new Win32Exception();
        }
        finally
        {
            if (previous != default)
                SelectObject(dc, previous);
            if (bitmap != default)
                DeleteObject((HGDIOBJ)bitmap);
            DeleteDC(dc);
        }
    }

    private static DXGI_RGBA Color(uint argb) => new()
    {
        a = (argb >> 24) / 255f,
        r = ((argb >> 16) & 255) / 255f,
        g = ((argb >> 8) & 255) / 255f,
        b = (argb & 255) / 255f
    };

    private static void CreateFactory(IDWriteFactory5** factory)
    {
        var iid = IID.IID_IDWriteFactory5;
        Check(DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_ISOLATED, &iid, (IUnknown**)factory));
    }

    private static void CreateCollection(IDWriteFactory5* factory, string path, IDWriteFontCollection1** collection)
    {
        using ComPtr<IDWriteFontFile> file = default;
        fixed (char* fontPath = path)
            Check(factory->CreateFontFileReference(fontPath, null, file.GetAddressOf()));
        using ComPtr<IDWriteFontSetBuilder1> builder = default;
        Check(factory->CreateFontSetBuilder(builder.GetAddressOf()));
        Check(builder.Get()->AddFontFile(file.Get()));
        using ComPtr<IDWriteFontSet> set = default;
        Check(builder.Get()->CreateFontSet(set.GetAddressOf()));
        Check(factory->CreateFontCollectionFromFontSet(set.Get(), collection));
    }

    private static void Check(HRESULT result) => Marshal.ThrowExceptionForHR((int)result);
}
