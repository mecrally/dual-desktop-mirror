using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DualDesktopMirror;

[ComImport, Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IImageList
{
    // l'ordine è quello di commoncontrols.h; servono solo GetIcon e GetOverlayImage
    void Add(); void ReplaceIcon(); void SetOverlayImage(); void Replace(); void AddMasked(); void Draw(); void Remove();
    [PreserveSig] int GetIcon(int i, int flags, out IntPtr picon);
    void GetImageInfo(); void Copy(); void Merge(); void Clone(); void GetImageRect(); void GetIconSize(); void SetIconSize();
    void GetImageCount(); void SetImageCount(); void SetBkColor(); void GetBkColor(); void BeginDrag(); void EndDrag();
    void DragEnter(); void DragLeave(); void DragMove(); void SetDragCursorImage(); void DragShowNolock(); void GetDragImage();
    void GetItemFlags();
    [PreserveSig] int GetOverlayImage(int iOverlay, out int piIndex);
}

/// <summary>Il simbolo che Windows sovrappone in basso a sinistra (la freccetta dei collegamenti, la sincronizzazione cloud...).</summary>
internal static class IconOverlay
{
    private const uint SHGFI_ICON = 0x100, SHGFI_SYSICONINDEX = 0x4000, SHGFI_OVERLAYINDEX = 0x40, SHGFI_PIDL = 0x8;
    private const int SHIL_EXTRALARGE = 2, SHIL_JUMBO = 4, ILD_TRANSPARENT = 1;

    // misure prese dal desktop di Windows 11 con icone da 96 px: simbolo di 18 px, a 3 px da sinistra e 6 dal basso
    private const double SizeRatio = 18 / 96.0, LeftRatio = 3 / 96.0, BottomRatio = 6 / 96.0;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFOW
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfoW(IntPtr pidl, uint attributes, ref SHFILEINFOW info, uint size, uint flags);

    [DllImport("shell32.dll")]
    private static extern int SHGetImageList(int iImageList, ref Guid riid, out IntPtr ppv);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    /// <summary>Disegna il simbolo di <paramref name="parsingName"/> (se ne ha uno) dentro il riquadro dell'icona.</summary>
    public static void Draw(Graphics g, string parsingName, Rectangle box)
    {
        try
        {
            int overlay = OverlayIndex(parsingName);
            if (overlay <= 0) return;
            bool small = box.Width <= 48;
            using Bitmap? image = OverlayImage(overlay, small ? SHIL_EXTRALARGE : SHIL_JUMBO);
            if (image == null) return;
            if (small) g.DrawImage(image, box); // a queste misure il simbolo occupa già il posto giusto nel riquadro
            else PasteBottomLeft(g, image, box);
        }
        catch (Exception ex)
        {
            Log.Write("Simbolo sull'icona: " + ex.Message);
        }
    }

    internal static void PasteBottomLeft(Graphics g, Bitmap image, Rectangle box)
    {
        Rectangle used = OpaqueBounds(image);
        if (used.Width <= 0 || used.Height <= 0) return;
        double k = Math.Round(box.Width * SizeRatio) / Math.Max(used.Width, used.Height);
        int w = Math.Max(1, (int)Math.Round(used.Width * k)), h = Math.Max(1, (int)Math.Round(used.Height * k));
        var dst = new Rectangle(box.X + (int)Math.Round(box.Width * LeftRatio),
            box.Bottom - (int)Math.Round(box.Height * BottomRatio) - h, w, h);
        g.DrawImage(image, dst, used, GraphicsUnit.Pixel);
    }

    private static int OverlayIndex(string parsingName)
    {
        if (Native.SHParseDisplayName(parsingName, IntPtr.Zero, out IntPtr pidl, 0, out _) != 0 || pidl == IntPtr.Zero) return 0;
        try
        {
            var info = new SHFILEINFOW { szDisplayName = "", szTypeName = "" };
            if (SHGetFileInfoW(pidl, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFOW>(),
                    SHGFI_PIDL | SHGFI_ICON | SHGFI_SYSICONINDEX | SHGFI_OVERLAYINDEX) == IntPtr.Zero) return 0;
            if (info.hIcon != IntPtr.Zero) DestroyIcon(info.hIcon);
            return (info.iIcon >> 24) & 0xFF;
        }
        finally
        {
            Native.ILFree(pidl);
        }
    }

    private static Bitmap? OverlayImage(int overlay, int listSize)
    {
        Guid iid = typeof(IImageList).GUID;
        if (SHGetImageList(listSize, ref iid, out IntPtr ptr) != 0 || ptr == IntPtr.Zero) return null;
        IntPtr hIcon = IntPtr.Zero;
        try
        {
            var list = (IImageList)Marshal.GetObjectForIUnknown(ptr);
            if (list.GetOverlayImage(overlay, out int index) != 0 || index < 0) return null;
            if (list.GetIcon(index, ILD_TRANSPARENT, out hIcon) != 0 || hIcon == IntPtr.Zero) return null;
            using Icon icon = Icon.FromHandle(hIcon);
            return icon.ToBitmap();
        }
        finally
        {
            if (hIcon != IntPtr.Zero) DestroyIcon(hIcon);
            Marshal.Release(ptr);
        }
    }

    /// <summary>La parte dell'immagine che contiene davvero qualcosa.</summary>
    internal static Rectangle OpaqueBounds(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height, left = w, top = h, right = -1, bottom = -1;
        BitmapData d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var row = new byte[w * 4];
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(d.Scan0 + y * d.Stride, row, 0, row.Length);
                for (int x = 0; x < w; x++)
                {
                    if (row[x * 4 + 3] < 24) continue;
                    if (x < left) left = x;
                    if (x > right) right = x;
                    if (y < top) top = y;
                    bottom = y;
                }
            }
        }
        finally
        {
            bmp.UnlockBits(d);
        }
        return right < left ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
    }
}
