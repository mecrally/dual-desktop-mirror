using System.Text;

namespace DualDesktopMirror;

/// <summary>Log su file: %LOCALAPPDATA%\DualDesktopMirror\log.txt (serve per capire cosa succede sul tuo PC).</summary>
internal static class Log
{
    private static readonly object Gate = new();

    public static string Dir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DualDesktopMirror");

    public static string FilePath { get; } = Path.Combine(Dir, "log.txt");

    public static void Init()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 1_000_000) File.Delete(FilePath);
        }
        catch { /* il log è facoltativo */ }
        Write("=== Avvio DualDesktopMirror ===");
        Write($"Windows: {Environment.OSVersion.Version}  .NET: {Environment.Version}");
    }

    public static void Write(string message)
    {
        lock (Gate)
        {
            try
            {
                File.AppendAllText(FilePath,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}", Encoding.UTF8);
            }
            catch { /* ignora */ }
        }
    }
}
