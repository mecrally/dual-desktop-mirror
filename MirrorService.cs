using System.Diagnostics;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;

namespace DualDesktopMirror;

/// <summary>
/// Servizio di Windows "Dual Desktop Mirror". Un servizio non può disegnare sul tuo desktop (gira nella sessione 0),
/// quindi fa da supervisore: all'avvio di Windows e a ogni accesso lancia lo stesso programma, come agente, nella
/// tua sessione e lo tiene attivo. Se chiudi l'agente (Ctrl+Alt+Q) non lo rilancia fino al prossimo accesso.
/// </summary>
internal sealed class MirrorService : ServiceBase
{
    public const string Name = "DualDesktopMirror";

    private Thread? _worker;
    private volatile bool _stop;
    private volatile bool _userQuit;
    private readonly AutoResetEvent _wake = new(false);

    public MirrorService()
    {
        ServiceName = Name;
        CanStop = true;
        CanHandleSessionChangeEvent = true;
        AutoLog = false;
    }

    protected override void OnStart(string[] args)
    {
        Log.Init();
        Log.Write("Servizio avviato");
        _stop = false;
        _worker = new Thread(Loop) { IsBackground = true, Name = "Supervisore" };
        _worker.Start();
    }

    protected override void OnStop()
    {
        Log.Write("Servizio fermato");
        _stop = true;
        _wake.Set();
        QuitAgents();
    }

    protected override void OnSessionChange(SessionChangeDescription change)
    {
        switch (change.Reason)
        {
            case SessionChangeReason.SessionLogon:
            case SessionChangeReason.ConsoleConnect:
            case SessionChangeReason.RemoteConnect:
            case SessionChangeReason.SessionUnlock:
                Log.Write("Sessione: " + change.Reason);
                _userQuit = false;
                _wake.Set();
                break;
        }
    }

    private void Loop()
    {
        while (!_stop)
        {
            try
            {
                uint sid = Api.WTSGetActiveConsoleSessionId();
                if (sid == 0xFFFFFFFF || sid == 0 || _userQuit) { _wake.WaitOne(3000); continue; }
                if (AgentRunning(sid)) { _wake.WaitOne(3000); continue; }

                int code = LaunchAgentAndWait(sid);
                Log.Write($"Agente terminato con codice {code}");
                if (code == 0) _userQuit = true; // chiuso dall'utente: non si rilancia fino al prossimo accesso
                else _wake.WaitOne(3000);
            }
            catch (Exception ex)
            {
                Log.Write("Supervisore: " + ex.Message);
                _wake.WaitOne(5000);
            }
        }
    }

    private static bool AgentRunning(uint sid)
    {
        foreach (Process p in Process.GetProcessesByName("DualDesktopMirror"))
        {
            try
            {
                if ((uint)p.SessionId == sid && p.Id != Environment.ProcessId) return true;
            }
            catch { /* processo terminato */ }
            finally { p.Dispose(); }
        }
        return false;
    }

    private static void QuitAgents()
    {
        foreach (Process p in Process.GetProcessesByName("DualDesktopMirror"))
        {
            try
            {
                if (p.Id != Environment.ProcessId && p.SessionId != 0) p.Kill();
            }
            catch { /* già chiuso */ }
            finally { p.Dispose(); }
        }
    }

    private int LaunchAgentAndWait(uint sid)
    {
        if (!Api.WTSQueryUserToken(sid, out IntPtr token))
        {
            Log.Write("Nessun utente connesso nella sessione " + sid);
            return -1;
        }

        IntPtr primary = IntPtr.Zero, env = IntPtr.Zero;
        try
        {
            if (!Api.DuplicateTokenEx(token, 0x02000000 /*MAXIMUM_ALLOWED*/, IntPtr.Zero, 2 /*SecurityImpersonation*/, 1 /*TokenPrimary*/, out primary))
            {
                Log.Write("DuplicateTokenEx fallito: " + Marshal.GetLastWin32Error());
                return -2;
            }
            Api.CreateEnvironmentBlock(out env, primary, false);

            string exe = Environment.ProcessPath ?? "";
            var si = new Api.STARTUPINFO { cb = Marshal.SizeOf<Api.STARTUPINFO>(), lpDesktop = @"winsta0\default" };
            var cmd = new StringBuilder($"\"{exe}\" --start");
            bool ok = Api.CreateProcessAsUserW(primary, null, cmd, IntPtr.Zero, IntPtr.Zero, false,
                0x00000400 /*CREATE_UNICODE_ENVIRONMENT*/, env, Path.GetDirectoryName(exe), ref si, out Api.PROCESS_INFORMATION pi);
            if (!ok)
            {
                Log.Write("CreateProcessAsUser fallito: " + Marshal.GetLastWin32Error());
                return -3;
            }

            Log.Write($"Agente avviato (pid {pi.dwProcessId}) nella sessione {sid}");
            Api.WaitForSingleObject(pi.hProcess, 0xFFFFFFFF);
            Api.GetExitCodeProcess(pi.hProcess, out uint exit);
            Api.CloseHandle(pi.hThread);
            Api.CloseHandle(pi.hProcess);
            return (int)exit;
        }
        finally
        {
            if (env != IntPtr.Zero) Api.DestroyEnvironmentBlock(env);
            if (primary != IntPtr.Zero) Api.CloseHandle(primary);
            Api.CloseHandle(token);
        }
    }

    private static class Api
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct STARTUPINFO
        {
            public int cb;
            public string? lpReserved;
            public string? lpDesktop;
            public string? lpTitle;
            public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public short wShowWindow, cbReserved2;
            public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROCESS_INFORMATION
        {
            public IntPtr hProcess, hThread;
            public int dwProcessId, dwThreadId;
        }

        [DllImport("kernel32.dll")]
        public static extern uint WTSGetActiveConsoleSessionId();

        [DllImport("wtsapi32.dll", SetLastError = true)]
        public static extern bool WTSQueryUserToken(uint sessionId, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern bool DuplicateTokenEx(IntPtr hExistingToken, uint dwDesiredAccess, IntPtr lpTokenAttributes,
            int impersonationLevel, int tokenType, out IntPtr phNewToken);

        [DllImport("userenv.dll", SetLastError = true)]
        public static extern bool CreateEnvironmentBlock(out IntPtr lpEnvironment, IntPtr hToken, bool bInherit);

        [DllImport("userenv.dll", SetLastError = true)]
        public static extern bool DestroyEnvironmentBlock(IntPtr lpEnvironment);

        [DllImport("advapi32.dll", EntryPoint = "CreateProcessAsUserW", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool CreateProcessAsUserW(IntPtr hToken, string? lpApplicationName, StringBuilder lpCommandLine,
            IntPtr lpProcessAttributes, IntPtr lpThreadAttributes, bool bInheritHandles, uint dwCreationFlags,
            IntPtr lpEnvironment, string? lpCurrentDirectory, ref STARTUPINFO lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);

        [DllImport("kernel32.dll")]
        public static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

        [DllImport("kernel32.dll")]
        public static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

        [DllImport("kernel32.dll")]
        public static extern bool CloseHandle(IntPtr hObject);
    }
}
