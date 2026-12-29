namespace DualDesktopMirror;

/// <summary>
/// Il menu del tasto destro sul secondo monitor è quello vero di Windows (con Aggiorna, Nuovo, Annulla...), ma Windows lo apre
/// dove si trova il puntatore del desktop vero, cioè sul monitor principale. Qui si intercetta la comparsa del menu e
/// lo si sposta sul monitor dove hai cliccato; il puntatore resta (o torna) dove l'hai lasciato.
/// </summary>
internal sealed class MenuRedirector : IDisposable
{
    private const uint EVENT_SYSTEM_MENUSTART = 0x0004, EVENT_SYSTEM_MENUEND = 0x0005,
        EVENT_SYSTEM_MENUPOPUPSTART = 0x0006, EVENT_SYSTEM_MENUPOPUPEND = 0x0007, WINEVENT_OUTOFCONTEXT = 0x0000;

    private readonly WinEventDelegate _cb; // tenuto in vita finché esiste il hook
    private IntPtr _hook;
    private Screen? _from, _to;
    private Point _cursorBack;
    private bool _active, _cursorRestored;
    private DateTime _deadline;
    private System.Windows.Forms.Timer? _fallback;

    public MenuRedirector()
    {
        _cb = OnEvent;
        _hook = Native.SetWinEventHook(EVENT_SYSTEM_MENUSTART, EVENT_SYSTEM_MENUPOPUPEND, IntPtr.Zero, _cb, 0, 0, WINEVENT_OUTOFCONTEXT);
        Log.Write("Hook dei menu installato: " + (_hook != IntPtr.Zero));
    }

    /// <summary>Da chiamare subito prima di far aprire il menu al desktop vero.</summary>
    public void Begin(Screen from, Screen to, Point cursorBack)
    {
        _from = from;
        _to = to;
        _cursorBack = cursorBack;
        _active = true;
        _cursorRestored = false;
        _deadline = DateTime.UtcNow.AddSeconds(15);
        _fallback?.Stop();
        _fallback?.Dispose();
        _fallback = new System.Windows.Forms.Timer { Interval = 900 }; // se il menu non compare, il puntatore torna comunque
        _fallback.Tick += (_, _) => { _fallback?.Stop(); RestoreCursor(); };
        _fallback.Start();
    }

    private void OnEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (!_active || _from == null || _to == null) return;
        if (DateTime.UtcNow > _deadline) { _active = false; return; }
        if (evt == EVENT_SYSTEM_MENUEND) { _active = false; return; }
        if (evt == EVENT_SYSTEM_MENUPOPUPSTART)
        {
            ShiftMenus();
            RestoreCursor();
        }
    }

    private void ShiftMenus()
    {
        Screen from = _from!, to = _to!;
        int dx = to.Bounds.X - from.Bounds.X, dy = to.Bounds.Y - from.Bounds.Y;
        EnumWindowsProc cb = (h, _) =>
        {
            if (!Native.IsWindowVisible(h) || Native.ClassOf(h) != "#32768") return true; // classe dei menu di Windows
            Native.GetWindowRect(h, out RECT r);
            var c = new Point((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
            if (Screen.FromPoint(c).DeviceName != from.DeviceName) return true; // già sul monitor giusto
            bool ok = Native.SetWindowPos(h, IntPtr.Zero, r.Left + dx, r.Top + dy, 0, 0,
                Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            Log.Write($"Menu spostato su {to.DeviceName}: {ok} (era {r})");
            return true;
        };
        Native.EnumWindows(cb, IntPtr.Zero);
        GC.KeepAlive(cb);
    }

    private void RestoreCursor()
    {
        if (_cursorRestored) return;
        _cursorRestored = true;
        Native.SetCursorPos(_cursorBack.X, _cursorBack.Y);
    }

    public void Dispose()
    {
        _fallback?.Stop();
        _fallback?.Dispose();
        if (_hook != IntPtr.Zero)
        {
            Native.UnhookWinEvent(_hook);
            _hook = IntPtr.Zero;
        }
    }
}
