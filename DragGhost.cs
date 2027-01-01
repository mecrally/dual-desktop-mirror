using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace DualDesktopMirror;

/// <summary>
/// L'immagine che segue il puntatore durante un trascinamento: icona e nome, come sul desktop vero.
/// Di norma la mostra Windows (vedi ShellDrag) e qui la si disegna soltanto; come riserva c'è una finestra nostra.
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
    /// Disegna le icone trascinate come sono sul desktop (anteprima, freccetta dei collegamenti, nome), a colori pieni:
    /// la trasparenza la aggiunge chi le mostra. <paramref name="grip"/> è il punto afferrato, in coordinate della lista;
    /// <paramref name="imageGrip"/> è lo stesso punto dentro l'immagine.
    /// </summary>
    public static Bitmap? Render(RemoteList remote, IReadOnlyList<int> items, Func<int, string?> parsingOf,
        POINT grip, double scale, out Point imageGrip)
    {
        imageGrip = Point.Empty;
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
                    // il riquadro della lista è più grande dell'icona di 2 bordi per lato
                    int side = ic.IsEmpty ? 48 : Math.Max(16, Math.Min(ic.Width, ic.Height) - 4 * SystemInformation.BorderSize.Height);
                    int cx = ic.IsEmpty ? part.Bounds.X + part.Bounds.Width / 2 : ic.X + ic.Width / 2;
                    int top = ic.IsEmpty ? part.Bounds.Y + 4 : ic.Y + (ic.Height - side) / 2;
                    var iconRect = new Rectangle(cx - side / 2 - union.X, top - union.Y, side, side);
                    if (parsing != null)
                    {
                        using Bitmap? icon = ShellIcon.Get(parsing, side);
                        if (icon != null) g.DrawImage(icon, FitBottom(icon.Size, iconRect));
                        IconOverlay.Draw(g, parsing, iconRect);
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

            imageGrip = new Point((int)Math.Round((grip.X - union.X) * scale), (int)Math.Round((grip.Y - union.Y) * scale));
            // ridimensionata solo se i due monitor hanno una scala diversa
            int w = Math.Max(1, (int)Math.Round(union.Width * scale)), h = Math.Max(1, (int)Math.Round(union.Height * scale));
            if (w == union.Width && h == union.Height) return canvas.Clone(new Rectangle(0, 0, w, h), PixelFormat.Format32bppArgb);
            var image = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g2 = Graphics.FromImage(image))
            {
                g2.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g2.DrawImage(canvas, new Rectangle(0, 0, w, h), 0, 0, union.Width, union.Height, GraphicsUnit.Pixel);
            }
            return image;
        }
        catch (Exception ex)
        {
            Log.Write("Immagine del trascinamento: " + ex.Message);
            return null;
        }
    }

    /// <summary>Le anteprime non quadrate stanno centrate e appoggiate in basso nel riquadro dell'icona, come sul desktop.</summary>
    private static Rectangle FitBottom(Size image, Rectangle box)
    {
        double k = Math.Min(1.0, Math.Min((double)box.Width / image.Width, (double)box.Height / image.Height));
        int w = Math.Max(1, (int)Math.Round(image.Width * k)), h = Math.Max(1, (int)Math.Round(image.Height * k));
        return new Rectangle(box.X + (box.Width - w) / 2, box.Bottom - h, w, h);
    }

    /// <summary>Mostra <paramref name="picture"/> semitrasparente sotto il puntatore (riserva, se il trascinamento della Shell non parte).</summary>
    public static DragGhost? Create(Bitmap picture, Point imageGrip, Point cursorScreen)
    {
        try
        {
            using var faded = new Bitmap(picture.Width, picture.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(faded))
            using (var attrs = new ImageAttributes())
            {
                attrs.SetColorMatrix(new ColorMatrix { Matrix33 = GhostAlpha }, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                g.DrawImage(picture, new Rectangle(0, 0, picture.Width, picture.Height), 0, 0, picture.Width, picture.Height, GraphicsUnit.Pixel, attrs);
            }
            var ghost = new DragGhost { _grip = imageGrip };
            ghost.Size = faded.Size;
            ghost.Location = new Point(cursorScreen.X - imageGrip.X, cursorScreen.Y - imageGrip.Y);
            ghost.Show();
            ghost.SetBitmap(faded);
            ghost.MoveTo(cursorScreen);
            return ghost;
        }
        catch (Exception ex)
        {
            Log.Write("Immagine del trascinamento: " + ex.Message);
            return null;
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
