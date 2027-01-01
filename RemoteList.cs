using System.Text;

namespace DualDesktopMirror;

/// <summary>
/// Legge e muove le icone della lista del desktop vero (processo di Esplora risorse): cosa c'è sotto un punto,
/// come si chiama, quali sono selezionate, dove stanno. Serve a far funzionare menu e trascinamenti sul secondo monitor.
/// </summary>
internal sealed class RemoteList : IDisposable
{
    private const uint ProcessAccess = 0x0008 | 0x0010 | 0x0020 | 0x0400; // VM_OPERATION | VM_READ | VM_WRITE | QUERY_INFORMATION
    private const int LVM_GETITEMCOUNT = 0x1004, LVM_GETNEXTITEM = 0x100C, LVM_SETITEMPOSITION = 0x100F,
        LVM_GETITEMPOSITION = 0x1010, LVM_HITTEST = 0x1012, LVM_ARRANGE = 0x1016, LVM_GETITEMTEXTW = 0x1073;
    private const int LVNI_SELECTED = 0x0002, LVA_SNAPTOGRID = 0x0005;
    private const int BlockSize = 2048, TextOffset = 256;

    private readonly IntPtr _lv;
    private IntPtr _proc, _mem;

    public RemoteList(IntPtr listView)
    {
        _lv = listView;
        Native.GetWindowThreadProcessId(listView, out uint pid);
        _proc = Native.OpenProcess(ProcessAccess, false, pid);
        if (_proc != IntPtr.Zero)
            _mem = Native.VirtualAllocEx(_proc, IntPtr.Zero, (UIntPtr)(uint)BlockSize, 0x3000 /*COMMIT|RESERVE*/, 0x04 /*READWRITE*/);
        Log.Write($"Accesso alla lista del desktop vero: {Ok}");
    }

    public bool Ok => _proc != IntPtr.Zero && _mem != IntPtr.Zero;

    private bool Write(byte[] data) =>
        Native.WriteProcessMemory(_proc, _mem, data, (UIntPtr)(uint)data.Length, out _);

    private byte[]? Read(int offset, int count)
    {
        var buf = new byte[count];
        return Native.ReadProcessMemory(_proc, _mem + offset, buf, (UIntPtr)(uint)count, out _) ? buf : null;
    }

    /// <summary>Indice dell'icona nel punto (coordinate client della lista) oppure -1.</summary>
    public int HitTest(int x, int y)
    {
        if (!Ok) return -1;
        var buf = new byte[24]; // LVHITTESTINFO: pt(8) flags(4) iItem(4) iSubItem(4) iGroup(4)
        BitConverter.GetBytes(x).CopyTo(buf, 0);
        BitConverter.GetBytes(y).CopyTo(buf, 4);
        if (!Write(buf)) return -1;
        int item = (int)Native.SendMessageW(_lv, LVM_HITTEST, IntPtr.Zero, _mem).ToInt64();
        var res = Read(0, 24);
        if (res == null) return -1;
        int flags = BitConverter.ToInt32(res, 8);
        return item >= 0 && (flags & 0x0E) != 0 ? item : -1; // sopra icona, nome o casella
    }

    /// <summary>Nome mostrato sotto l'icona.</summary>
    public string? ItemText(int index)
    {
        if (!Ok || index < 0) return null;
        var item = new byte[88]; // LVITEMW a 64 bit
        BitConverter.GetBytes(0).CopyTo(item, 8);                           // iSubItem
        BitConverter.GetBytes((long)(_mem + TextOffset)).CopyTo(item, 24);   // pszText
        BitConverter.GetBytes(260).CopyTo(item, 32);                         // cchTextMax
        if (!Write(item)) return null;
        Native.SendMessageW(_lv, LVM_GETITEMTEXTW, new IntPtr(index), _mem);
        var raw = Read(TextOffset, 520);
        if (raw == null) return null;
        int len = 0;
        while (len + 1 < raw.Length && (raw[len] != 0 || raw[len + 1] != 0)) len += 2;
        return Encoding.Unicode.GetString(raw, 0, len);
    }

    public List<int> SelectedItems()
    {
        var list = new List<int>();
        int i = -1;
        while (list.Count < 5000)
        {
            i = (int)Native.SendMessageW(_lv, LVM_GETNEXTITEM, new IntPtr(i), new IntPtr(LVNI_SELECTED)).ToInt64();
            if (i < 0) break;
            list.Add(i);
        }
        return list;
    }

    public Point? GetPosition(int index)
    {
        if (!Ok) return null;
        if (!Write(new byte[8])) return null;
        Native.SendMessageW(_lv, LVM_GETITEMPOSITION, new IntPtr(index), _mem);
        var res = Read(0, 8);
        return res == null ? null : new Point(BitConverter.ToInt32(res, 0), BitConverter.ToInt32(res, 4));
    }

    public void SetPosition(int index, int x, int y) =>
        Native.SendMessageW(_lv, LVM_SETITEMPOSITION, new IntPtr(index), new IntPtr(((y & 0xFFFF) << 16) | (x & 0xFFFF)));

    public int ItemCount => (int)Native.SendMessageW(_lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt64();

    /// <summary>Rettangolo dell'icona con il nome (coordinate client della lista).</summary>
    public Rectangle? ItemRect(int index) => ItemRect(index, 3);

    /// <summary>Una parte dell'icona: code 1 = solo l'immagine, 2 = solo il nome, 3 = immagine e nome (LVIR_*).</summary>
    public Rectangle? ItemRect(int index, int code)
    {
        if (!Ok) return null;
        var buf = new byte[16];
        BitConverter.GetBytes(code).CopyTo(buf, 0);
        if (!Write(buf)) return null;
        Native.SendMessageW(_lv, 0x100E /*LVM_GETITEMRECT*/, new IntPtr(index), _mem);
        var res = Read(0, 16);
        return res == null
            ? null
            : Rectangle.FromLTRB(BitConverter.ToInt32(res, 0), BitConverter.ToInt32(res, 4), BitConverter.ToInt32(res, 8), BitConverter.ToInt32(res, 12));
    }

    public List<(int Index, Rectangle Rect)> AllItemRects()
    {
        var list = new List<(int, Rectangle)>();
        int n = Math.Min(ItemCount, 5000);
        for (int i = 0; i < n; i++)
        {
            Rectangle? r = ItemRect(i);
            if (r != null) list.Add((i, r.Value));
        }
        return list;
    }

    /// <summary>Seleziona o deseleziona un'icona (index = -1: tutte).</summary>
    public void SetSelected(int index, bool on) => SetState(index, 0x0002 /*LVIS_SELECTED*/, on);

    /// <summary>Evidenzia un'icona come destinazione di un trascinamento (la disegna Windows, quindi si vede su entrambi i monitor).</summary>
    public void SetDropTarget(int index, bool on) => SetState(index, 0x0008 /*LVIS_DROPHILITED*/, on);

    private void SetState(int index, int state, bool on)
    {
        if (!Ok) return;
        var item = new byte[88];
        BitConverter.GetBytes(0x0008).CopyTo(item, 0);        // mask = LVIF_STATE
        BitConverter.GetBytes(on ? state : 0).CopyTo(item, 12); // state
        BitConverter.GetBytes(state).CopyTo(item, 16);        // stateMask
        if (!Write(item)) return;
        Native.SendMessageW(_lv, 0x102B /*LVM_SETITEMSTATE*/, new IntPtr(index), _mem);
    }

    public void ClearSelection() => SetSelected(-1, false);

    /// <summary>Distanza tra una cella e l'altra della griglia delle icone.</summary>
    public Size Spacing()
    {
        long v = Native.SendMessageW(_lv, 0x1033 /*LVM_GETITEMSPACING*/, IntPtr.Zero, IntPtr.Zero).ToInt64();
        return new Size((int)(v & 0xFFFF), (int)((v >> 16) & 0xFFFF));
    }

    public void Dispose()
    {
        if (_proc != IntPtr.Zero)
        {
            if (_mem != IntPtr.Zero) Native.VirtualFreeEx(_proc, _mem, UIntPtr.Zero, 0x8000 /*RELEASE*/);
            Native.CloseHandle(_proc);
            _proc = IntPtr.Zero;
            _mem = IntPtr.Zero;
        }
    }
}
