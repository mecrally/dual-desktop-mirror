namespace DualDesktopMirror;

/// <summary>Le voci del Desktop vero (cartella dell'utente e cartella pubblica).</summary>
internal static class DesktopItems
{
    public const string RecycleBinParsing = "::{645FF040-5081-101B-9F08-00AA002F954E}";

    private static readonly string[] VirtualClsids =
    {
        "{20D04FE0-3AEA-1069-A2D8-08002B30309D}", // Questo PC
        "{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}", // Rete
        "{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}", // Pannello di controllo
        "{59031A47-3F72-44A7-89C5-5595FE6B30EE}", // cartella dell'utente
    };

    private static Dictionary<string, string> _map = new(StringComparer.OrdinalIgnoreCase);
    private static DateTime _mapTime = DateTime.MinValue;
    private static string? _recycleName;

    public static string UserDesktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    public static string PublicDesktop => Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);

    /// <summary>Nome del Cestino come lo mostra Windows (localizzato).</summary>
    public static string RecycleBinName() => _recycleName ??= ShellNames.DisplayName(RecycleBinParsing, "Cestino");

    /// <summary>Dal nome mostrato sotto l'icona al percorso del file o della cartella (null per Questo PC, Rete ecc.).</summary>
    public static string? ResolvePath(string displayName)
    {
        if ((DateTime.UtcNow - _mapTime).TotalSeconds > 3)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string dir in new[] { UserDesktop, PublicDesktop })
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                try
                {
                    foreach (string p in Directory.EnumerateFileSystemEntries(dir))
                        map.TryAdd(ShellNames.DisplayName(p, Path.GetFileName(p)), p);
                }
                catch (Exception ex) { Log.Write("Elenco Desktop: " + ex.Message); }
            }
            _map = map;
            _mapTime = DateTime.UtcNow;
        }
        return _map.TryGetValue(displayName, out string? path) ? path : null;
    }

    /// <summary>Dal nome mostrato al "nome di analisi" della shell: percorso, Cestino o "::{CLSID}" (Questo PC ecc.). Null se sconosciuto.</summary>
    public static string? ParsingFor(string displayName)
    {
        if (string.Equals(displayName, RecycleBinName(), StringComparison.OrdinalIgnoreCase)) return RecycleBinParsing;
        string? path = ResolvePath(displayName);
        if (path != null) return path;
        string? clsid = VirtualClsidForName(displayName);
        return clsid != null ? "::" + clsid : null;
    }

    /// <summary>Per le icone di sistema (Questo PC, Rete, Pannello di controllo, cartella utente): il suo CLSID.</summary>
    public static string? VirtualClsidForName(string displayName)
    {
        foreach (string clsid in VirtualClsids)
            if (string.Equals(ShellNames.DisplayName("::" + clsid, ""), displayName, StringComparison.OrdinalIgnoreCase))
                return clsid;
        return null;
    }
}
