using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DualDesktopMirror;

/// <summary>
/// ESPERIMENTO. Windows apre Start sempre sul monitor principale. Qui si riconosce un "tocco" del tasto Windows
/// (premuto e rilasciato senza altri tasti) e, se il mouse sta su un altro monitor, si sposta la finestra di Start
/// su quel monitor. Non è garantito che Windows 11 accetti lo spostamento: tutto finisce nel log.
/// </summary>
internal sealed class StartMenuMover : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
    private const int VK_LWIN = 0x5B, VK_RWIN = 0x5C;

    private static readonly HashSet<string> StartProcesses = new(StringComparer.OrdinalIgnoreCase)
        { "StartMenuExperienceHost", "ShellHost", "SearchHost", "ShellExperienceHost" };

    private readonly Control _ui;
    private readonly LowLevelKeyboardProc _proc; // tenuto in vita finché il hook esiste
    private readonly Dictionary<uint, string> _pidNames = new();
    private IntPtr _hook;
    private bool _winDown, _other;

    public StartMenuMover(Control ui)
    {
        _ui = ui;
        _proc = HookProc;
        _hook = Native.SetWindowsHookExW(WH_KEYBOARD_LL, _proc, Native.GetModuleHandleW(null), 0);
        Log.Write("Hook tasto Windows installato: " + (_hook != IntPtr.Zero));
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int vk = Marshal.ReadInt32(lParam); // KBDLLHOOKSTRUCT.vkCode è il primo campo
            int msg = wParam.ToInt32();
            bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
            bool up = msg == WM_KEYUP || msg == WM_SYSKEYUP;
            if (vk == VK_LWIN || vk == VK_RWIN)
            {
                if (down)
                {
                    if (!_winDown) { _winDown = true; _other = false; }
                }
                else if (up)
                {
                    bool tap = _winDown && !_other;
                    _winDown = false;
                    if (tap) OnTap();
                }
            }
            else if (down && _winDown)
            {
                _other = true; // Win+qualcosa: non è un tocco
            }
        }
        return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private void OnTap()
    {
        Screen scr = Screen.FromPoint(Cursor.Position);
        if (scr.Primary) return; // sul principale Windows fa già la cosa giusta
        _ui.BeginInvoke(new Action(() => _ = MoveStartAsync(scr)));
    }

    private async Task MoveStartAsync(Screen target)
    {
        Screen primary = Screen.PrimaryScreen ?? Screen.AllScreens[0];
        Log.Write($"Tasto Windows con il mouse su {target.DeviceName}: cerco la finestra di Start");
        bool loggedCandidates = false;
        HashSet<IntPtr> before = VisibleTop();
        for (int i = 0; i < 14; i++)
        {
            await Task.Delay(60);
            if (i == 6)
            {
                foreach (IntPtr w in VisibleTop())
                    if (!before.Contains(w))
                        Log.Write("  nuova finestra dopo il tasto Windows: " + Native.Describe(w) + " processo=" + ProcessNameOf(w));
            }
            foreach (IntPtr h in FindStartWindows())
            {
                Native.GetWindowRect(h, out RECT r);
                if (!loggedCandidates) Log.Write("  candidata: " + Native.Describe(h) + " processo=" + ProcessNameOf(h));
                var center = new Point((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
                if (Screen.FromPoint(center).DeviceName == target.DeviceName) continue; // già sul monitor giusto

                int dx = target.WorkingArea.X - primary.WorkingArea.X;
                int dy = target.WorkingArea.Y - primary.WorkingArea.Y;
                bool ok = Native.SetWindowPos(h, IntPtr.Zero, r.Left + dx, r.Top + dy, 0, 0,
                    Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                Log.Write($"  Start spostato da {r} di ({dx},{dy}): {ok}");
            }
            loggedCandidates = true;
        }
    }

    private static HashSet<IntPtr> VisibleTop()
    {
        var set = new HashSet<IntPtr>();
        EnumWindowsProc cb = (h, _) => { if (Native.IsWindowVisible(h)) set.Add(h); return true; };
        Native.EnumWindows(cb, IntPtr.Zero);
        GC.KeepAlive(cb);
        return set;
    }

    private string ProcessNameOf(IntPtr h)
    {
        Native.GetWindowThreadProcessId(h, out uint pid);
        if (_pidNames.TryGetValue(pid, out string? name)) return name;
        try { name = Process.GetProcessById((int)pid).ProcessName; }
        catch { name = "?"; }
        _pidNames[pid] = name;
        return name;
    }

    private List<IntPtr> FindStartWindows()
    {
        var found = new List<IntPtr>();
        EnumWindowsProc cb = (h, _) =>
        {
            if (!Native.IsWindowVisible(h)) return true;
            if (!StartProcesses.Contains(ProcessNameOf(h))) return true;
            Native.GetWindowRect(h, out RECT r);
            if (r.Right - r.Left > 150 && r.Bottom - r.Top > 150) found.Add(h);
            return true;
        };
        Native.EnumWindows(cb, IntPtr.Zero);
        GC.KeepAlive(cb);
        return found;
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            Native.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }
}
