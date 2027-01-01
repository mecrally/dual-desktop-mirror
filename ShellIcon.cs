using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DualDesktopMirror;

[ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItemImageFactory
{
    [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm);
}

/// <summary>L'icona di una voce del desktop (file, cartella, Cestino, Questo PC...) con la trasparenza, come la disegna Windows.</summary>
internal static class ShellIcon
{
    private const int SIIGBF_RESIZETOFIT = 0x00, SIIGBF_ICONONLY = 0x04;
    private static readonly Guid IID_IShellItemImageFactory = new("BCC18B79-BA16-442F-80C4-8A59C30C463B");

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid, out IntPtr ppv);

    /// <summary>L'immagine che si vede sul desktop: l'anteprima del contenuto se c'è (foto, video, cartelle), altrimenti l'icona.
    /// Un'anteprima può essere più stretta o più bassa di <paramref name="size"/>. Null se Windows non la dà.</summary>
    public static Bitmap? Get(string parsingName, int size) =>
        Get(parsingName, size, SIIGBF_RESIZETOFIT) ?? Get(parsingName, size, SIIGBF_ICONONLY);

    private static Bitmap? Get(string parsingName, int size, int flags)
    {
        IntPtr unk = IntPtr.Zero, hbm = IntPtr.Zero;
        try
        {
            Guid iid = IID_IShellItemImageFactory;
            if (SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out unk) != 0 || unk == IntPtr.Zero) return null;
            var factory = (IShellItemImageFactory)Marshal.GetObjectForIUnknown(unk);
            if (factory.GetImage(new SIZE { cx = size, cy = size }, flags, out hbm) != 0 || hbm == IntPtr.Zero) return null;
            return FromHBitmapKeepingAlpha(hbm);
        }
        catch (Exception ex)
        {
            Log.Write("ShellIcon: " + ex.Message);
            return null;
        }
        finally
        {
            if (hbm != IntPtr.Zero) Native.DeleteObject(hbm);
            if (unk != IntPtr.Zero) Marshal.Release(unk);
        }
    }

    /// <summary>Bitmap.FromHbitmap butta la trasparenza: i byte grezzi invece la conservano (formato con alfa premoltiplicato).</summary>
    private static Bitmap FromHBitmapKeepingAlpha(IntPtr hbm)
    {
        using Bitmap raw = Bitmap.FromHbitmap(hbm);
        int w = raw.Width, h = raw.Height;
        var rect = new Rectangle(0, 0, w, h);
        BitmapData src = raw.LockBits(rect, ImageLockMode.ReadOnly, raw.PixelFormat);
        var pixels = new byte[w * h * 4];
        bool anyAlpha = false;
        try
        {
            if (Image.GetPixelFormatSize(raw.PixelFormat) != 32) throw new InvalidOperationException("formato non a 32 bit");
            var row = new byte[w * 4];
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(src.Scan0 + y * src.Stride, row, 0, row.Length);
                Buffer.BlockCopy(row, 0, pixels, y * w * 4, row.Length);
            }
        }
        finally
        {
            raw.UnlockBits(src);
        }
        for (int i = 3; i < pixels.Length; i += 4)
            if (pixels[i] != 0) { anyAlpha = true; break; }
        if (!anyAlpha)
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255; // niente trasparenza nell'immagine: opaca

        var pre = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        BitmapData dst = pre.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            for (int y = 0; y < h; y++)
                Marshal.Copy(pixels, y * w * 4, dst.Scan0 + y * dst.Stride, w * 4);
        }
        finally
        {
            pre.UnlockBits(dst);
        }
        // copia in un formato comune, così si può disegnare senza tenere legata la memoria originale
        var result = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(result))
        {
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            g.DrawImageUnscaled(pre, 0, 0);
        }
        pre.Dispose();
        return result;
    }
}
