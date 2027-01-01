using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DualDesktopMirror;

[StructLayout(LayoutKind.Sequential)]
internal struct SHDRAGIMAGE
{
    public SIZE sizeDragImage;
    public POINT ptOffset;
    public IntPtr hbmpDragImage;
    public uint crColorKey;
}

[ComImport, Guid("83E07D0D-0C5F-4163-BF1A-60B274051E40"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDragSourceHelper2
{
    [PreserveSig] int InitializeFromBitmap(ref SHDRAGIMAGE pshdi, IntPtr pDataObject);
    [PreserveSig] int InitializeFromWindow(IntPtr hwnd, IntPtr ppt, IntPtr pDataObject);
    [PreserveSig] int SetFlags(int dwFlags);
}

[ComImport, Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItemArray
{
    [PreserveSig] int BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
    [PreserveSig] int GetPropertyStore(int flags, ref Guid riid, out IntPtr ppv);
    [PreserveSig] int GetPropertyDescriptionList(IntPtr keyType, ref Guid riid, out IntPtr ppv);
    [PreserveSig] int GetAttributes(int attribFlags, uint sfgaoMask, out uint psfgaoAttribs);
    [PreserveSig] int GetCount(out uint pdwNumItems);
    [PreserveSig] int GetItemAt(uint dwIndex, out IntPtr ppsi);
    [PreserveSig] int EnumItems(out IntPtr ppenumShellItems);
}

/// <summary>
/// Trascina le voci del desktop con lo stesso meccanismo di Esplora risorse (dati, immagine e puntatore della Shell):
/// è Windows a disegnare l'icona semitrasparente e l'etichetta "Sposta in Cestino".
/// </summary>
internal static class ShellDrag
{
    private const int EffectCopy = 1, EffectMove = 2, EffectLink = 4;
    private const int DSH_ALLOWDROPDESCRIPTIONTEXT = 1, SIATTRIBFLAGS_AND = 1;
    private const uint CLR_NONE = 0xFFFFFFFF;

    private static readonly Guid CLSID_DragDropHelper = new("4657278A-411B-11D2-839A-00C04FD918D0");
    private static readonly Guid BHID_DataObject = new("B8C0BD9F-ED24-455C-83E6-D5390C4FE8C4");
    private static readonly Guid IID_IDataObject = new("0000010E-0000-0000-C000-000000000046");

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [DllImport("shell32.dll")]
    private static extern int SHCreateShellItemArrayFromIDLists(uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] rgpidl, out IntPtr ppsiItemArray);

    [DllImport("shell32.dll")]
    private static extern int SHDoDragDrop(IntPtr hwnd, IntPtr pdata, IntPtr pdsrc, int dwEffect, out int pdwEffect);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

    /// <summary>
    /// Esegue il trascinamento; ritorna quando rilasci (o premi Esc).
    /// Restituisce false se la Shell non dà i dati delle voci: in quel caso non è partito nulla.
    /// </summary>
    public static bool Run(IReadOnlyList<string> parsingNames, Bitmap? image, Point grip)
    {
        var pidls = new List<IntPtr>();
        IntPtr arrayPtr = IntPtr.Zero, data = IntPtr.Zero;
        IShellItemArray? array = null;
        object? helper = null;
        try
        {
            foreach (string name in parsingNames)
                if (Native.SHParseDisplayName(name, IntPtr.Zero, out IntPtr pidl, 0, out _) == 0 && pidl != IntPtr.Zero)
                    pidls.Add(pidl);
            if (pidls.Count == 0 || pidls.Count != parsingNames.Count) return false;

            int hr = SHCreateShellItemArrayFromIDLists((uint)pidls.Count, pidls.ToArray(), out arrayPtr);
            if (hr != 0 || arrayPtr == IntPtr.Zero)
            {
                Log.Write($"Trascinamento: elenco delle voci hr=0x{hr:X8}");
                return false;
            }
            array = (IShellItemArray)Marshal.GetObjectForIUnknown(arrayPtr);
            Guid bhid = BHID_DataObject, iid = IID_IDataObject;
            hr = array.BindToHandler(IntPtr.Zero, ref bhid, ref iid, out data);
            if (hr != 0 || data == IntPtr.Zero)
            {
                Log.Write($"Trascinamento: dati delle voci hr=0x{hr:X8}");
                return false;
            }

            // quello che Windows permette per queste voci (SFGAO_CANCOPY/CANMOVE/CANLINK coincidono con gli effetti)
            const int all = EffectCopy | EffectMove | EffectLink;
            int effects = array.GetAttributes(SIATTRIBFLAGS_AND, all, out uint attrs) >= 0 ? (int)attrs & all : 0;
            if (effects == 0) effects = EffectCopy | EffectMove;

            if (image != null) helper = AttachImage(data, image, grip);

            hr = SHDoDragDrop(IntPtr.Zero, data, IntPtr.Zero, effects, out int done);
            Log.Write($"Trascinamento di {pidls.Count} voci: hr=0x{hr:X8} permessi={effects} effetto={done}");
            return true;
        }
        finally
        {
            if (helper != null) Marshal.ReleaseComObject(helper);
            if (data != IntPtr.Zero) Marshal.Release(data);
            if (array != null) Marshal.ReleaseComObject(array);
            if (arrayPtr != IntPtr.Zero) Marshal.Release(arrayPtr);
            foreach (IntPtr p in pidls) Native.ILFree(p);
        }
    }

    /// <summary>Consegna a Windows l'immagine del trascinamento e abilita l'etichetta di descrizione.</summary>
    private static object? AttachImage(IntPtr data, Bitmap image, Point grip)
    {
        IntPtr hbmp = IntPtr.Zero;
        try
        {
            object obj = Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_DragDropHelper, true)!)!;
            var helper = (IDragSourceHelper2)obj;
            int hrFlags = helper.SetFlags(DSH_ALLOWDROPDESCRIPTIONTEXT);
            hbmp = ToDib(image);
            if (hbmp == IntPtr.Zero) return obj;
            var di = new SHDRAGIMAGE
            {
                sizeDragImage = new SIZE { cx = image.Width, cy = image.Height },
                ptOffset = new POINT { X = grip.X, Y = grip.Y },
                hbmpDragImage = hbmp,
                crColorKey = CLR_NONE,
            };
            int hr = helper.InitializeFromBitmap(ref di, data);
            if (hr >= 0) hbmp = IntPtr.Zero; // da qui la bitmap è di Windows
            if (hr != 0 || hrFlags != 0) Log.Write($"Immagine del trascinamento: SetFlags=0x{hrFlags:X8} InitializeFromBitmap=0x{hr:X8}");
            return obj;
        }
        catch (Exception ex)
        {
            Log.Write("Immagine del trascinamento: " + ex.Message);
            return null;
        }
        finally
        {
            if (hbmp != IntPtr.Zero) Native.DeleteObject(hbmp);
        }
    }

    /// <summary>
    /// Bitmap GDI a 32 bit con trasparenza NON premoltiplicata: la moltiplicazione la fa InitializeFromBitmap
    /// (GetHbitmap la farebbe una seconda volta e scurirebbe i bordi).
    /// </summary>
    private static IntPtr ToDib(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        var bih = new BITMAPINFOHEADER { biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = w, biHeight = h, biPlanes = 1, biBitCount = 32 };
        IntPtr hbmp = CreateDIBSection(IntPtr.Zero, ref bih, 0, out IntPtr bits, IntPtr.Zero, 0);
        if (hbmp == IntPtr.Zero || bits == IntPtr.Zero) return IntPtr.Zero;
        BitmapData src = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var row = new byte[w * 4];
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(src.Scan0 + y * src.Stride, row, 0, row.Length);
                Marshal.Copy(row, 0, bits + (h - 1 - y) * w * 4, row.Length); // prima riga in basso
            }
        }
        finally
        {
            bmp.UnlockBits(src);
        }
        return hbmp;
    }
}
