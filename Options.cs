namespace DualDesktopMirror;

/// <summary>Opzioni da riga di comando.</summary>
internal sealed class Options
{
    /// <summary>Indice (in Screen.AllScreens) del monitor che mostra lo specchio. Predefinito: il primo non principale.</summary>
    public int? Monitor { get; private set; }

    /// <summary>Indice del monitor di cui fare lo specchio. Predefinito: il principale.</summary>
    public int? Source { get; private set; }

    /// <summary>progman = anteprima della finestra Progman; root = della finestra di primo livello che contiene le icone.</summary>
    public string Src { get; private set; } = "progman";

    /// <summary>Non disegna lo sfondo sotto l'anteprima.</summary>
    public bool NoWallpaper { get; private set; }

    /// <summary>Non fa più nulla (la copia di Start è stata tolta): resta accettata perché script e servizio la passano ancora.</summary>
    public bool Start { get; private set; }

    /// <summary>Esegue come servizio di Windows: avvia l'agente nella sessione dell'utente e lo tiene attivo.</summary>
    public bool Service { get; private set; }

    /// <summary>Chiude l'istanza già in esecuzione ed esce.</summary>
    public bool Quit { get; private set; }

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--monitor" when i + 1 < args.Length && int.TryParse(args[i + 1], out int m):
                    o.Monitor = m;
                    i++;
                    break;
                case "--source" when i + 1 < args.Length && int.TryParse(args[i + 1], out int s):
                    o.Source = s;
                    i++;
                    break;
                case "--src" when i + 1 < args.Length:
                    o.Src = args[++i].ToLowerInvariant();
                    break;
                case "--nowall":
                    o.NoWallpaper = true;
                    break;
                case "--start":
                    o.Start = true;
                    break;
                case "--quit":
                    o.Quit = true;
                    break;
                case "--service":
                    o.Service = true;
                    break;
            }
        }
        return o;
    }
}
