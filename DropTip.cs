using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace DualDesktopMirror;

[StructLayout(LayoutKind.Sequential)]
internal struct FORMATETC
{
    public ushort cfFormat;
    public IntPtr ptd;
    public uint dwAspect;
    public int lindex;
    public uint tymed;
}

[StructLayout(LayoutKind.Sequential)]
internal struct STGMEDIUM
{
    public uint tymed;
    public IntPtr handle;
    public IntPtr pUnkForRelease;
}

/// <summary>IDataObject con i codici di ritorno (senza eccezioni): qui servono solo i primi metodi, fino a SetData.</summary>
[ComImport, Guid("0000010E-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IRawDataObject
{
    [PreserveSig] int GetData(ref FORMATETC format, out STGMEDIUM medium);
    [PreserveSig] int GetDataHere(ref FORMATETC format, ref STGMEDIUM medium);
    [PreserveSig] int QueryGetData(ref FORMATETC format);
    [PreserveSig] int GetCanonicalFormatEtc(ref FORMATETC formatIn, out FORMATETC formatOut);
    [PreserveSig] int SetData(ref FORMATETC format, ref STGMEDIUM medium, [MarshalAs(UnmanagedType.Bool)] bool release);
}

/// <summary>Che cosa riceve il trascinamento: una cartella o il Cestino, un programma, oppure altro (es. un collegamento).</summary>
internal enum DropKind { Container, Program, Other }

/// <summary>
/// L'etichetta accanto al puntatore durante un trascinamento ("→ Sposta in Cestino").
/// Di norma il testo lo scrive il bersaglio di Windows; se non lo fa, lo scriviamo noi con le stesse parole.
/// </summary>
internal sealed class DropTip
{
    private const int ImageInvalid = -1, ImageCopy = 1, ImageMove = 2, ImageLink = 4, ImageNone = 8;
    private const int EffectCopy = 1, EffectMove = 2, EffectLink = 4;
    private const int MaxPath = 260, StructSize = 4 + MaxPath * 2 * 2; // DROPDESCRIPTION: type, szMessage, szInsert
    private const uint DVASPECT_CONTENT = 1, TYMED_HGLOBAL = 1, GMEM_MOVEABLE_ZEROINIT = 0x0042;

    private static readonly bool Italian = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "it";
    private static readonly ushort Format = (ushort)RegisterClipboardFormatW("DropDescription");

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormatW(string lpszFormat);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(IntPtr hMem);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalFree(IntPtr hMem);

    [DllImport("kernel32.dll")]
    private static extern UIntPtr GlobalSize(IntPtr hMem);

    [DllImport("ole32.dll")]
    private static extern void ReleaseStgMedium(ref STGMEDIUM pmedium);

    private IRawDataObject? _data;
    private (int Type, string Message, string Insert)? _ours; // l'ultima etichetta scritta da noi

    public void Attach(IntPtr dataObject)
    {
        Detach();
        try
        {
            _data = Marshal.GetUniqueObjectForIUnknown(dataObject) as IRawDataObject;
        }
        catch (Exception ex)
        {
            Log.Write("Etichetta del trascinamento: " + ex.Message);
        }
    }

    public void Detach()
    {
        if (_data != null)
        {
            try { Marshal.ReleaseComObject(_data); } catch { /* l'origine può essere già chiusa */ }
        }
        _data = null;
        _ours = null;
    }

    /// <summary>Toglie il testo: Windows torna al puntatore predefinito (es. il divieto).</summary>
    public void Clear() => Write(ImageInvalid, "", "");

    /// <summary>Solo l'icona trascinata, senza etichetta: come quando sposti un'icona su un punto vuoto del desktop.</summary>
    public void Hide() => Write(ImageNone, "", "");

    /// <summary>Dopo che il bersaglio ha deciso l'effetto: se non ha scritto lui l'etichetta, la scriviamo noi.</summary>
    public void Complete(int effect, string name, DropKind kind)
    {
        if (_data == null) return;
        var current = Read();
        if (current != null && current.Value.Type != ImageInvalid && current != _ours) return; // l'ha scritta Windows

        if (effect == 0 || kind == DropKind.Other) Clear(); // Windows mostra la sua etichetta generica
        else if (kind == DropKind.Program) Write(ImageCopy, Italian ? "Apri con %1" : "Open with %1", name);
        else if ((effect & EffectMove) != 0) Write(ImageMove, Italian ? "Sposta in %1" : "Move to %1", name);
        else if ((effect & EffectCopy) != 0) Write(ImageCopy, Italian ? "Copia in %1" : "Copy to %1", name);
        else if ((effect & EffectLink) != 0) Write(ImageLink, Italian ? "Crea collegamento in %1" : "Create link in %1", name);
    }

    private static FORMATETC Fmt() => new() { cfFormat = Format, dwAspect = DVASPECT_CONTENT, lindex = -1, tymed = TYMED_HGLOBAL };

    private (int Type, string Message, string Insert)? Read()
    {
        if (_data == null) return null;
        FORMATETC f = Fmt();
        if (_data.QueryGetData(ref f) != 0 || _data.GetData(ref f, out STGMEDIUM m) != 0) return null;
        try
        {
            if (m.tymed != TYMED_HGLOBAL || m.handle == IntPtr.Zero || GlobalSize(m.handle).ToUInt64() < StructSize) return null;
            IntPtr p = GlobalLock(m.handle);
            if (p == IntPtr.Zero) return null;
            try
            {
                var raw = new byte[StructSize];
                Marshal.Copy(p, raw, 0, raw.Length);
                return (BitConverter.ToInt32(raw, 0), Text(raw, 4), Text(raw, 4 + MaxPath * 2));
            }
            finally
            {
                GlobalUnlock(m.handle);
            }
        }
        finally
        {
            ReleaseStgMedium(ref m);
        }
    }

    private static string Text(byte[] raw, int offset)
    {
        string s = Encoding.Unicode.GetString(raw, offset, MaxPath * 2);
        int end = s.IndexOf('\0');
        return end >= 0 ? s[..end] : s;
    }

    private void Write(int type, string message, string insert)
    {
        if (_data == null) return;
        if (insert.Length >= MaxPath) insert = insert[..(MaxPath - 1)];
        var raw = new byte[StructSize];
        BitConverter.GetBytes(type).CopyTo(raw, 0);
        Encoding.Unicode.GetBytes(message).CopyTo(raw, 4);
        Encoding.Unicode.GetBytes(insert).CopyTo(raw, 4 + MaxPath * 2);

        IntPtr h = GlobalAlloc(GMEM_MOVEABLE_ZEROINIT, (UIntPtr)(uint)StructSize);
        if (h == IntPtr.Zero) return;
        IntPtr p = GlobalLock(h);
        if (p == IntPtr.Zero)
        {
            GlobalFree(h);
            return;
        }
        Marshal.Copy(raw, 0, p, raw.Length);
        GlobalUnlock(h);
        FORMATETC f = Fmt();
        var m = new STGMEDIUM { tymed = TYMED_HGLOBAL, handle = h };
        if (_data.SetData(ref f, ref m, true) != 0) GlobalFree(h); // rifiutata: la memoria resta nostra
        else _ours = (type, message, insert);
    }
}
