using System.Runtime.InteropServices;
using UnityEngine;

namespace WinxControlOverhaul;

internal static class PromptGlyphs
{
    private static readonly Dictionary<PromptBinding, Sprite> Cache = new();
    private static readonly HashSet<int> DesktopSprites = new();
    private static readonly Dictionary<(int, float, Vector2), Sprite> WorldSprites = new();
    private const int Height = 64;

    internal static bool IsDesktopGlyph(Sprite sprite) =>
        sprite != null && DesktopSprites.Contains(sprite.GetInstanceID());

    internal static Sprite Get(PromptBinding binding)
    {
        if (Cache.TryGetValue(binding, out var sprite) && sprite != null && sprite.texture != null)
            return sprite;

        int mouseButton = binding.Device == PromptDevice.Mouse ? binding.ControlName switch
        {
            "leftButton" => 1, "rightButton" => 2, "middleButton" => 3, _ => 0
        } : 0;
        var label = binding.Label.Trim();
        var width = mouseButton != 0 ? 54 : Math.Clamp(28 + label.Length * 19, 54, 248);
        var ink = mouseButton == 0 ? RasterizeLabel(label, width) : null;
        var pixels = new Color32[width * Height];
        var rim = binding.Device == PromptDevice.Gamepad ? new Color32(177, 210, 252, 255)
            : new Color32(255, 255, 255, 255);
        var dark = new Color32(29, 29, 45, 255);
        for (var y = 0; y < Height; y++)
        for (var x = 0; x < width; x++)
        {
            var radius = mouseButton != 0 ? 19 : binding.Device == PromptDevice.Gamepad ? 23 : 11;
            var outside = RoundedRect(x, y, width, Height, 4, radius);
            if (!outside)
                continue;
            var inside = RoundedRect(x, y, width, Height, 8, radius - 4);
            var selected = mouseButton switch
            {
                1 => x < width / 2 - 1 && y >= 32,
                2 => x > width / 2 + 1 && y >= 32,
                3 => Math.Abs(x - width / 2) < 3 && y is >= 33 and <= 46,
                _ => false
            };
            var textAlpha = ink == null ? 0 : ink[((Height - 1 - y) * width + x) * 4];
            pixels[y * width + x] = !inside || selected ? rim :
                textAlpha == 0 ? dark : Color32.Lerp(dark, rim, textAlpha / 255f);
        }
        var texture = new Texture2D(width, Height, TextureFormat.RGBA32, false);
        texture.name = "WCO input glyph texture";
        texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        sprite = Sprite.Create(texture, new Rect(0, 0, width, Height), new Vector2(0.5f, 0.5f));
        sprite.name = $"WCO {binding.Device} {binding.Label}";
        sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
        Cache[binding] = sprite;
        if (binding.Device != PromptDevice.Gamepad)
            DesktopSprites.Add(sprite.GetInstanceID());
        return sprite;
    }

    internal static Sprite FitWorld(Sprite glyph, Sprite native)
    {
        if (glyph == null || native == null || glyph.texture == null)
            return null;
        var rect = native.rect;
        if (rect.width <= 0 || rect.height <= 0 || native.pixelsPerUnit <= 0)
            return null;
        var ppu = glyph.rect.height * native.pixelsPerUnit / rect.height;
        var pivot = new Vector2(native.pivot.x / rect.width, native.pivot.y / rect.height);
        if (!float.IsFinite(ppu) || ppu <= 0 || !float.IsFinite(pivot.x) || !float.IsFinite(pivot.y))
            return null;
        var key = (glyph.GetInstanceID(), ppu, pivot);
        if (WorldSprites.TryGetValue(key, out var fitted) && fitted != null)
            return fitted;
        fitted = Sprite.Create(glyph.texture, glyph.rect, pivot, ppu, 0, SpriteMeshType.FullRect);
        if (fitted == null || fitted.bounds.size.y <= 0)
            return null;
        fitted.name = glyph.name;
        fitted.hideFlags = HideFlags.DontUnloadUnusedAsset;
        WorldSprites[key] = fitted;
        return fitted;
    }

    private static bool RoundedRect(int x, int y, int width, int height, int inset, int radius)
    {
        var edgeX = Math.Min(x, width - x - 1) - inset;
        var edgeY = Math.Min(y, height - y - 1) - inset;
        if (edgeX < 0 || edgeY < 0)
            return false;
        var dx = Math.Max(radius - edgeX, 0);
        var dy = Math.Max(radius - edgeY, 0);
        return dx * dx + dy * dy <= radius * radius;
    }

    private static byte[] RasterizeLabel(string label, int width)
    {
        // Use a system font for the layout-specific names returned by the Windows keyboard.
        var hdc = CreateCompatibleDC(IntPtr.Zero);
        if (hdc == IntPtr.Zero)
            throw new InvalidOperationException("Não foi possível criar o contexto gráfico do glifo.");
        var bitmap = IntPtr.Zero;
        var font = IntPtr.Zero;
        var previousBitmap = IntPtr.Zero;
        var previousFont = IntPtr.Zero;
        try
        {
            var header = new BitmapHeader
            {
                Size = 40, Width = width, Height = -Height, Planes = 1, BitCount = 32
            };
            bitmap = CreateDIBSection(hdc, ref header, 0, out var bits, IntPtr.Zero, 0);
            font = CreateFontW(label.Length > 10 ? -22 : -34, 0, 0, 0, 700,
                0, 0, 0, 1, 0, 0, 4, 0, "Segoe UI");
            if (bitmap == IntPtr.Zero || font == IntPtr.Zero || bits == IntPtr.Zero)
                throw new InvalidOperationException("Não foi possível rasterizar o glifo de entrada.");
            previousBitmap = SelectObject(hdc, bitmap);
            previousFont = SelectObject(hdc, font);
            var result = new byte[width * Height * 4];
            Marshal.Copy(result, 0, bits, result.Length);
            SetTextColor(hdc, 0xFFFFFF);
            SetBkMode(hdc, 1);
            var bounds = new NativeRect { Left = 10, Right = width - 10, Bottom = Height };
            DrawTextW(hdc, label, label.Length, ref bounds, 0x825); // center, vcenter, single line, no prefix
            GdiFlush();
            Marshal.Copy(bits, result, 0, result.Length);
            return result;
        }
        finally
        {
            if (previousFont != IntPtr.Zero) SelectObject(hdc, previousFont);
            if (previousBitmap != IntPtr.Zero) SelectObject(hdc, previousBitmap);
            if (font != IntPtr.Zero) DeleteObject(font);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            DeleteDC(hdc);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, ImageSize;
        public int PelsPerMeterX, PelsPerMeterY;
        public uint ColorsUsed, ColorsImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapHeader header,
        uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr value);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")] private static extern uint SetTextColor(IntPtr hdc, uint color);
    [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight,
        uint italic, uint underline, uint strikeOut, uint charSet, uint outputPrecision, uint clipPrecision,
        uint quality, uint pitch, string face);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int DrawTextW(IntPtr hdc, string text, int length, ref NativeRect bounds, uint format);
}
