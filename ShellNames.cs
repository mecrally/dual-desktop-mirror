using System.Runtime.InteropServices;

namespace DualDesktopMirror;

/// <summary>
/// Nome visualizzato di un elemento della Shell, esattamente come lo mostra Esplora risorse:
/// localizzato (es. "Cestino", "Rete") e con le rinomine dell'utente (es. "Questo PC" rinominato).
/// Serve alle icone di sistema (Questo PC, Cestino, Rete, Pannello di controllo), che prima
/// avevano un nome inglese/cinese fisso e quindi non corrispondevano alle icone native.
/// </summary>
internal static class ShellNames
{
    private const uint SIGDN_NORMALDISPLAY = 0x00000000;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);

    [DllImport("shell32.dll")]
    private static extern int SHGetNameFromIDList(IntPtr pidl, uint sigdnName, out IntPtr ppszName);

    [DllImport("ole32.dll")]
    private static extern void CoTaskMemFree(IntPtr pv);

    /// <summary>Nome mostrato dalla Shell per <paramref name="parsingName"/> (es. "::{GUID}");
    /// se non è disponibile restituisce <paramref name="fallback"/>.</summary>
    public static string DisplayName(string parsingName, string fallback)
    {
        IntPtr pidl = IntPtr.Zero, name = IntPtr.Zero;
        try
        {
            if (SHParseDisplayName(parsingName, IntPtr.Zero, out pidl, 0, out _) != 0 || pidl == IntPtr.Zero)
                return fallback;
            if (SHGetNameFromIDList(pidl, SIGDN_NORMALDISPLAY, out name) != 0 || name == IntPtr.Zero)
                return fallback;
            var s = Marshal.PtrToStringUni(name);
            return string.IsNullOrWhiteSpace(s) ? fallback : s;
        }
        catch
        {
            return fallback;
        }
        finally
        {
            if (name != IntPtr.Zero) CoTaskMemFree(name);
            if (pidl != IntPtr.Zero) CoTaskMemFree(pidl);
        }
    }
}
