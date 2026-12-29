using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace DualDesktopMirror;

/// <summary>
/// L'immagine che segue il puntatore durante un trascinamento: icona e nome semitrasparenti, come sul desktop vero.
/// È una finestra "layered" trasparente al mouse: non disturba il punto in cui rilasci.
/// </summary>
internal sealed class DragGhost : Form
{
    private const int WS_EX_TRANSPARENT = 0x00000020, WS_EX_LAYERED = 0x00080000;
    private const int MaxItems = 40;
    private const float GhostAlpha = 0.72f;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    private Point _grip;      // punto dell'immagine che sta sotto il puntatore
    private Point _lastPlace = new(int.MinValue, int.MinValue);

    private DragGhost()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        Bounds = new Rectangle(-10000, -10000, 1, 1);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
            return cp;
        }
    }

    /// <summary>
    /// Costruisce l'immagine delle icone trascinate (nel disegno originale del monitor di origine) e la mostra sotto il puntatore.
    /// <paramref name="grip"/> è il punto afferrato, in coordinate della lista delle icone.
    /// </summary>
    public static DragGhost? Create(RemoteList remote, IReadOnlyList<int> items, Func<int, string?> parsingOf,
        POINT grip, double scale, Point cursorScreen)
    {
        Bitmap? image = null;
        try
        {
            var parts = new List<(int Index, Rectangle Bounds, Rectangle Icon, Rectangle Label)>();
            Rectangle union = Rectangle.Empty;
            foreach (int i in items.Take(MaxItems))
            {
                Rectangle? b = remote.ItemRect(i, 3);
                if (b == null || b.Value.Width <= 0 || b.Value.Height <= 0) continue;
                Rectangle ic = remote.ItemRect(i, 1) ?? Rectangle.Empty;
                Rectangle lb = remote.ItemRect(i, 2) ?? Rectangle.Empty;
                if (ic.Width <= 0 || ic.Height <= 0) ic = Rectangle.Empty; // la lista non ha risposto: si ripiega sul rettangolo intero
                if (lb.Width <= 0 || lb.Height <= 0) lb = Rectangle.Empty;
                parts.Add((i, b.Value, ic, lb));
                union = union.IsEmpty ? b.Value : Rectangle.Union(union, b.Value);
            }
            if (parts.Count == 0) return null;

            // un gruppo molto sparso non deve diventare un'immagine grande quanto lo schermo
            union.Intersect(new Rectangle(grip.X - 700, grip.Y - 500, 1400, 1000));
            if (union.Width <= 0 || union.Height <= 0) return null;

            using var canvas = new Bitmap(union.Width, union.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(canvas))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                using var font = (Font)SystemFonts.IconTitleFont!.Clone();
                using var fmt = new StringFormat(StringFormat.GenericDefault)
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Near,
                    Trimming = StringTrimming.None,
                };
                using var shadow = new SolidBrush(Color.FromArgb(200, 0, 0, 0));

                foreach (var part in parts)
                {
                    string? parsing = parsingOf(part.Index);
                    Rectangle ic = part.Icon;
                    int side = ic.IsEmpty ? 48 : Math.Max(16, Math.Min(ic.Width, ic.Height));
                    int cx = ic.IsEmpty ? part.Bounds.X + part.Bounds.Width / 2 : ic.X + ic.Width / 2;
                    int top = ic.IsEmpty ? part.Bounds.Y + 4 : ic.Y + (ic.Height - side) / 2;
                    var iconRect = new Rectangle(cx - side / 2 - union.X, top - union.Y, side, side);
                    if (parsing != null)
                    {
                        using Bitmap? icon = ShellIcon.Get(parsing, side);
                        if (icon != null) g.DrawImage(icon, iconRect);
                    }

                    string? name = remote.ItemText(part.Index);
                    if (!string.IsNullOrEmpty(name))
                    {
                        Rectangle lb = part.Label;
                        if (lb.IsEmpty) lb = new Rectangle(part.Bounds.X, iconRect.Bottom + union.Y, part.Bounds.Width, 40);
                        var textRect = new RectangleF(lb.X - union.X - 2, lb.Y - union.Y, lb.Width + 4, Math.Max(lb.Height, 48));
                        var shadowRect = textRect;
                        shadowRect.Offset(1, 1);
                        g.DrawString(name, font, shadow, shadowRect, fmt);
                        g.DrawString(name, font, Brushes.White, textRect, fmt);
                    }
                }
            }

            // semitrasparente, ed eventualmente ridimensionata se i due monitor hanno una scala diversa
            int w = Math.Max(1, (int)Math.Round(union.Width * scale)), h = Math.Max(1, (int)Math.Round(union.Height * scale));
            image = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g2 = Graphics.FromImage(image))
            using (var attrs = new ImageAttributes())
            {
                g2.InterpolationMode = InterpolationMode.HighQualityBicubic;
                attrs.SetColorMatrix(new ColorMatrix { Matrix33 = GhostAlpha }, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                g2.DrawImage(canvas, new Rectangle(0, 0, w, h), 0, 0, union.Width, union.Height, GraphicsUnit.Pixel, attrs);
            }

            var gripInImage = new Point((int)Math.Round((grip.X - union.X) * scale), (int)Math.Round((grip.Y - union.Y) * scale));
            var ghost = new DragGhost { _grip = gripInImage };
            ghost.Size = image.Size;
            ghost.Location = new Point(cursorScreen.X - gripInImage.X, cursorScreen.Y - gripInImage.Y);
            ghost.Show();
            ghost.SetBitmap(image);
            ghost.MoveTo(cursorScreen);
            return ghost;
        }
        catch (Exception ex)
        {
            Log.Write("Immagine del trascinamento: " + ex.Message);
            return null;
        }
        finally
        {
            image?.Dispose();
        }
    }

    /// <summary>Sposta l'immagine in modo che il punto afferrato resti sotto il puntatore.</summary>
    public void MoveTo(Point cursorScreen)
    {
        if (!IsHandleCreated) return;
        var p = new Point(cursorScreen.X - _grip.X, cursorScreen.Y - _grip.Y);
        if (p == _lastPlace) return;
        _lastPlace = p;
        Native.SetWindowPos(Handle, HWND_TOPMOST, p.X, p.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    /// <summary>Imposta il contenuto della finestra con trasparenza per pixel.</summary>
    private void SetBitmap(Bitmap bmp)
    {
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBmp = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            hBmp = bmp.GetHbitmap(Color.FromArgb(0));
            old = SelectObject(memDc, hBmp);
            var size = new SIZE { cx = bmp.Width, cy = bmp.Height };
            var src = new POINT { X = 0, Y = 0 };
            var top = new POINT { X = Left, Y = Top };
            var blend = new BLENDFUNCTION { BlendOp = 0 /*AC_SRC_OVER*/, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 /*AC_SRC_ALPHA*/ };
            UpdateLayeredWindow(Handle, screenDc, ref top, ref size, memDc, ref src, 0, ref blend, 2 /*ULW_ALPHA*/);
        }
        finally
        {
            if (hBmp != IntPtr.Zero)
            {
                SelectObject(memDc, old);
                Native.DeleteObject(hBmp);
            }
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }
}
