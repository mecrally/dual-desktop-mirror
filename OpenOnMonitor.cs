using System.Diagnostics;

namespace DualDesktopMirror;

/// <summary>
/// Apre un file, una cartella o un'icona di sistema e, se la finestra compare su un altro monitor, la sposta sul monitor
/// dove hai fatto doppio clic (stessa dimensione e posizione relativa; se era massimizzata resta massimizzata).
/// I programmi che si ricordano l'ultima posizione vengono spostati dopo che si sono aperti.
/// </summary>
internal static class OpenOnMonitor
{
    private const int GWL_STYLE = -16, GWL_EXSTYLE = -20, WS_CAPTION = 0x00C00000, WS_EX_TOOLWINDOW = 0x00000080;
    private const int SW_MAXIMIZE = 3, SW_RESTORE = 9;
    private const uint GW_OWNER = 4;

    public static void Run(string file, string? args, Screen target)
    {
        HashSet<IntPtr> before = VisibleTopLevel();
        try
        {
            Process.Start(new ProcessStartInfo(file) { Arguments = args ?? "", UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Write("Apertura non riuscita: " + ex.Message);
            return;
        }

        WatchNewWindows(before, target);
    }

    /// <summary>Le finestre visibili adesso (da confrontare con quelle di dopo).</summary>
    public static HashSet<IntPtr> Snapshot() => VisibleTopLevel();

    /// <summary>Come Run, ma l'apertura l'ha avviata qualcun altro (per esempio un clic nel menu Start):
    /// le nuove finestre di programma vengono portate sul monitor indicato.</summary>
    public static void WatchNewWindows(HashSet<IntPtr> before, Screen target)
    {
        string targetName = target.DeviceName;
        _ = Task.Run(async () =>
        {
            var done = new HashSet<IntPtr>();
            try
            {
                for (int i = 0; i < 70; i++) // fino a ~7 secondi
                {
                    await Task.Delay(100);
                    foreach (IntPtr h in VisibleTopLevel())
                    {
                        if (before.Contains(h) || done.Contains(h) || !Qualifies(h)) continue;
                        done.Add(h);
                        await Task.Delay(250);
                        MoveTo(h, targetName);
                        await Task.Delay(500); // alcuni programmi riapplicano la posizione salvata: si ricontrolla
                        MoveTo(h, targetName);
                    }
                }
            }
            catch { /* al peggio la finestra resta dove l'ha messa Windows */ }
        });
    }

    private static HashSet<IntPtr> VisibleTopLevel()
    {
        var set = new HashSet<IntPtr>();
        EnumWindowsProc cb = (h, _) => { if (Native.IsWindowVisible(h)) set.Add(h); return true; };
        Native.EnumWindows(cb, IntPtr.Zero);
        GC.KeepAlive(cb);
        return set;
    }

    /// <summary>Una vera finestra di programma: con barra del titolo, senza proprietario, non di servizio.</summary>
    private static bool Qualifies(IntPtr h)
    {
        int style = Native.GetWindowLongW(h, GWL_STYLE), ex = Native.GetWindowLongW(h, GWL_EXSTYLE);
        if ((style & WS_CAPTION) != WS_CAPTION || (ex & WS_EX_TOOLWINDOW) != 0) return false;
        if (Native.GetWindow(h, GW_OWNER) != IntPtr.Zero) return false;
        string cls = Native.ClassOf(h);
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "#32768") return false;
        if (!Native.GetWindowRect(h, out RECT r)) return false;
        if (r.Right - r.Left < 200 || r.Bottom - r.Top < 120) return false;
        Native.GetWindowThreadProcessId(h, out uint pid);
        return pid != (uint)Environment.ProcessId;
    }

    private static void MoveTo(IntPtr h, string targetDevice)
    {
        Screen target = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == targetDevice) ?? Screen.PrimaryScreen!;
        Screen cur = Screen.FromHandle(h);
        if (cur.DeviceName == target.DeviceName) return;

        bool zoomed = Native.IsZoomed(h);
        if (zoomed) Native.ShowWindow(h, SW_RESTORE);
        try
        {
            cur = Screen.FromHandle(h);
            if (cur.DeviceName == target.DeviceName) return;
            if (!Native.GetWindowRect(h, out RECT r)) return;
            int w = r.Right - r.Left, ht = r.Bottom - r.Top;
            int nx = target.WorkingArea.X + (r.Left - cur.WorkingArea.X);
            int ny = target.WorkingArea.Y + (r.Top - cur.WorkingArea.Y);
            nx = Math.Clamp(nx, target.WorkingArea.Left, Math.Max(target.WorkingArea.Left, target.WorkingArea.Right - w));
            ny = Math.Clamp(ny, target.WorkingArea.Top, Math.Max(target.WorkingArea.Top, target.WorkingArea.Bottom - ht));
            Native.SetWindowPos(h, IntPtr.Zero, nx, ny, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            Log.Write($"Finestra spostata su {target.DeviceName}: {Native.ClassOf(h)}");
        }
        finally
        {
            if (zoomed) Native.ShowWindow(h, SW_MAXIMIZE);
        }
    }
}
