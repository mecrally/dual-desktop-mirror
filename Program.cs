namespace DualDesktopMirror;

internal static class Program
{
    internal const string QuitEventName = @"Local\DualDesktopMirror.Quit";

    [STAThread]
    private static int Main(string[] args)
    {
        var opt = Options.Parse(args);

        if (opt.Service)
        {
            try { System.ServiceProcess.ServiceBase.Run(new MirrorService()); }
            catch (Exception ex) { Log.Init(); Log.Write("Servizio: " + ex.Message); return 4; }
            return 0;
        }

        if (opt.Quit)
        {
            try
            {
                using var ev = EventWaitHandle.OpenExisting(QuitEventName);
                ev.Set();
            }
            catch { /* non è in esecuzione */ }
            return 0;
        }

        Log.Init();
        Log.Write("Argomenti: " + string.Join(' ', args));

        using var mutex = new Mutex(true, @"Local\DualDesktopMirror.UnicaIstanza", out bool first);
        if (!first)
        {
            Log.Write("Già in esecuzione: esco.");
            return 1;
        }

        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Screen[] screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
                Log.Write($"Monitor {i}: {screens[i].DeviceName} {screens[i].Bounds} principale={screens[i].Primary}");

            Screen? source = opt.Source is int a && a >= 0 && a < screens.Length ? screens[a] : screens.FirstOrDefault(s => s.Primary);
            Screen? target = opt.Monitor is int b && b >= 0 && b < screens.Length ? screens[b] : screens.FirstOrDefault(s => !s.Primary);
            if (source == null || target == null || source.DeviceName == target.DeviceName)
            {
                Log.Write("Non trovo un secondo monitor in modalità Estendi: esco.");
                return 2;
            }

            Application.Run(new MirrorForm(source, target, opt));
            return 0;
        }
        catch (Exception ex)
        {
            Log.Write("ERRORE fatale: " + ex);
            return 3;
        }
    }
}
