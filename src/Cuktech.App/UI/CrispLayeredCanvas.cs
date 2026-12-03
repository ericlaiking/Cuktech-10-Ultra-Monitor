using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Cuktech.App.UI;

/// <summary>
/// Renders a 32-bit premultiplied ARGB DIB surface combining anti-aliased GDI+ shapes
/// with native Windows UxTheme DrawThemeTextEx (DTT_COMPOSITED) text rendering so small
/// taskbar typography is as razor-sharp as the native Windows 11 taskbar clock.
/// </summary>
public sealed class CrispLayeredCanvas : IDisposable
{
    public const int DT_LEFT = 0x00000000;
    public const int DT_CENTER = 0x00000001;
    public const int DT_RIGHT = 0x00000002;
    public const int DT_VCENTER = 0x00000004;
    public const int DT_SINGLELINE = 0x00000020;
    public const int DT_NOPREFIX = 0x00000800;

    private const int DTT_TEXTCOLOR = 1 << 0;
    private const int DTT_COMPOSITED = 1 << 13;

    private const int BI_RGB = 0;
    private const uint DIB_RGB_COLORS = 0;
    private const int CLEARTYPE_QUALITY = 5;

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
        public uint bmiColors;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DTTOPTS
    {
        public int dwSize;
        public int dwFlags;
        public int crText;
        public int crBorder;
        public int crShadow;
        public int iTextShadowType;
        public TaskbarHelper.POINT ptShadowOffset;
        public int iBorderSize;
        public int iFontPropId;
        public int iColorPropId;
        public int iStateId;
        public bool fApplyOverlay;
        public int iGlowSize;
        public IntPtr pfnDrawTextCallback;
        public IntPtr lParam;
    }

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateDIBSection(
        IntPtr hdc, ref BITMAPINFO pbmi, uint iUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFont(
        int nHeight, int nWidth, int nEscapement, int nOrientation, int fnWeight,
        uint fdwItalic, uint fdwUnderline, uint fdwStrikeOut, uint fdwCharSet,
        uint fdwOutputPrecision, uint fdwClipPrecision, uint fdwQuality,
        uint fdwPitchAndFamily, string lpszFace);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenThemeData(IntPtr hwnd, string pszClassList);

    [DllImport("uxtheme.dll")]
    private static extern int CloseThemeData(IntPtr hTheme);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int DrawThemeTextEx(
        IntPtr hTheme, IntPtr hdc, int iPartId, int iStateId,
        string pszText, int cchText, int dwTextFlags,
        ref TaskbarHelper.RECT pRect, ref DTTOPTS pOptions);

    private readonly IntPtr _screenDc;
    private readonly IntPtr _memDc;
    private readonly IntPtr _hBitmap;
    private readonly IntPtr _oldBitmap;
    private readonly IntPtr _pBits;
    private readonly IntPtr _hTheme;

    public int Width { get; }
    public int Height { get; }
    public IntPtr MemDc => _memDc;

    public CrispLayeredCanvas(int width, int height, IntPtr themeWindowHwnd)
    {
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);

        _screenDc = TaskbarHelper.GetDC(IntPtr.Zero);
        _memDc = TaskbarHelper.CreateCompatibleDC(_screenDc);

        var bmi = new BITMAPINFO
        {
            bmiHeader = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = Width,
                biHeight = -Height, // Top-down DIB
                biPlanes = 1,
                biBitCount = 32,
                biCompression = BI_RGB
            }
        };

        _hBitmap = CreateDIBSection(_screenDc, ref bmi, DIB_RGB_COLORS, out _pBits, IntPtr.Zero, 0);
        _oldBitmap = TaskbarHelper.SelectObject(_memDc, _hBitmap);
        _hTheme = OpenThemeData(themeWindowHwnd, "CompositedWindow::Window");
        if (_hTheme == IntPtr.Zero)
            _hTheme = OpenThemeData(IntPtr.Zero, "Window");
    }

    /// <summary>
    /// Draws GDI+ shapes (rounded pill, dividers, status dots) directly into the 32-bit DIB with proper premultiplied alpha.
    /// </summary>
    public void DrawShapes(Action<Graphics> drawAction)
    {
        using var bmp = new Bitmap(Width, Height, Width * 4, PixelFormat.Format32bppPArgb, _pBits);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);
        drawAction(g);
    }

    public static IntPtr CreateCrispFont(string faceName, int pixelHeight, int weight = 600)
    {
        return CreateFont(
            nHeight: -Math.Max(8, pixelHeight),
            nWidth: 0,
            nEscapement: 0,
            nOrientation: 0,
            fnWeight: weight,
            fdwItalic: 0,
            fdwUnderline: 0,
            fdwStrikeOut: 0,
            fdwCharSet: 1, // DEFAULT_CHARSET
            fdwOutputPrecision: 0,
            fdwClipPrecision: 0,
            fdwQuality: CLEARTYPE_QUALITY,
            fdwPitchAndFamily: 0,
            lpszFace: faceName);
    }

    public void DrawText(string text, IntPtr hFont, Rectangle rect, Color color, int dtFlags = DT_LEFT | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX)
    {
        if (string.IsNullOrEmpty(text)) return;

        if (_hTheme != IntPtr.Zero)
        {
            IntPtr oldFont = TaskbarHelper.SelectObject(_memDc, hFont);
            try
            {
                var r = new TaskbarHelper.RECT
                {
                    Left = rect.Left,
                    Top = rect.Top,
                    Right = rect.Right,
                    Bottom = rect.Bottom
                };
                var opts = new DTTOPTS
                {
                    dwSize = Marshal.SizeOf<DTTOPTS>(),
                    dwFlags = DTT_COMPOSITED | DTT_TEXTCOLOR,
                    crText = color.R | (color.G << 8) | (color.B << 16)
                };
                DrawThemeTextEx(_hTheme, _memDc, 0, 0, text, -1, dtFlags, ref r, ref opts);
                return;
            }
            finally
            {
                TaskbarHelper.SelectObject(_memDc, oldFont);
            }
        }

        // Fallback if UxTheme is unavailable
        using var bmp = new Bitmap(Width, Height, Width * 4, PixelFormat.Format32bppPArgb, _pBits);
        using var g = Graphics.FromImage(bmp);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var font = Font.FromHfont(hFont);
        using var brush = new SolidBrush(color);
        using var sf = new StringFormat
        {
            Alignment = (dtFlags & DT_RIGHT) != 0 ? StringAlignment.Far : ((dtFlags & DT_CENTER) != 0 ? StringAlignment.Center : StringAlignment.Near),
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap
        };
        g.DrawString(text, font, brush, rect, sf);
    }

    public void CommitToLayeredWindow(IntPtr hwnd, int x, int y)
    {
        var size = new TaskbarHelper.SIZE(Width, Height);
        var pointSource = new TaskbarHelper.POINT(0, 0);
        var topPos = new TaskbarHelper.POINT(x, y);
        var blend = new TaskbarHelper.BLENDFUNCTION
        {
            BlendOp = TaskbarHelper.AC_SRC_OVER,
            BlendFlags = 0,
            SourceConstantAlpha = 255,
            AlphaFormat = TaskbarHelper.AC_SRC_ALPHA
        };

        TaskbarHelper.UpdateLayeredWindow(
            hwnd,
            _screenDc,
            ref topPos,
            ref size,
            _memDc,
            ref pointSource,
            0,
            ref blend,
            TaskbarHelper.ULW_ALPHA);
    }

    /// <summary>
    /// Composites this premultiplied ARGB DIB onto a solid backdrop bitmap (for visual diagnostics/testing).
    /// </summary>
    public Bitmap CompositePreviewOn(Color backdrop)
    {
        var dst = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
        using var src = new Bitmap(Width, Height, Width * 4, PixelFormat.Format32bppPArgb, _pBits);
        using var g = Graphics.FromImage(dst);
        g.Clear(backdrop);
        g.DrawImageUnscaled(src, 0, 0);
        return dst;
    }

    public void Dispose()
    {
        if (_hTheme != IntPtr.Zero)
            CloseThemeData(_hTheme);
        if (_oldBitmap != IntPtr.Zero)
            TaskbarHelper.SelectObject(_memDc, _oldBitmap);
        if (_hBitmap != IntPtr.Zero)
            TaskbarHelper.DeleteObject(_hBitmap);
        if (_memDc != IntPtr.Zero)
            TaskbarHelper.DeleteDC(_memDc);
        if (_screenDc != IntPtr.Zero)
            TaskbarHelper.ReleaseDC(IntPtr.Zero, _screenDc);
    }
}
