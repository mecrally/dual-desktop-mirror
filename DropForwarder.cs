using System.Runtime.InteropServices;

namespace DualDesktopMirror;

/// <summary>
/// Riceve i file trascinati sullo specchio e li passa al bersaglio vero di Windows (cartella, Cestino, programma, Desktop)
/// nel punto corrispondente del desktop vero. Così spostamento, copia, finestre di avanzamento e descrizioni
/// ("Sposta in Cestino") sono quelli di Windows, compresa l'evidenziazione dell'icona di destinazione.
/// </summary>
[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
public sealed class DropForwarder : IDropTarget
{
    private const int EffectNone = 0, EffectCopy = 1, EffectMove = 2, EffectLink = 4;

    private readonly MirrorForm _owner;
    private readonly IDropTargetHelper? _helper;
    private IDropTarget? _target;
    private string? _targetKey;
    private IntPtr _data = IntPtr.Zero;
    private readonly DropTip _tip = new();
    private string _tipState = ""; // bersaglio + effetto per cui l'etichetta è già a posto
    private int _lastEffect;

    internal DropForwarder(MirrorForm owner)
    {
        _owner = owner;
        try
        {
            _helper = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("4657278A-411B-11D2-839A-00C04FD918D0"), true)!) as IDropTargetHelper;
        }
        catch (Exception ex)
        {
            Log.Write("DropTargetHelper non disponibile: " + ex.Message);
            _helper = null;
        }
    }

    public int DragEnter(IntPtr pDataObj, int grfKeyState, POINT pt, ref int pdwEffect)
    {
        try
        {
            ReleaseData();
            _data = pDataObj;
            Marshal.AddRef(pDataObj);
            _tip.Attach(pDataObj);
            Route(grfKeyState, pt, ref pdwEffect);
            _helper?.DragEnter(_owner.Handle, pDataObj, ref pt, pdwEffect);
        }
        catch (Exception ex)
        {
            Log.Write("DragEnter: " + ex.Message);
            pdwEffect = EffectNone;
        }
        return 0;
    }

    public int DragOver(int grfKeyState, POINT pt, ref int pdwEffect)
    {
        try
        {
            Route(grfKeyState, pt, ref pdwEffect);
            _helper?.DragOver(ref pt, pdwEffect);
        }
        catch (Exception ex)
        {
            Log.Write("DragOver: " + ex.Message);
            pdwEffect = EffectNone;
        }
        return 0;
    }

    public int DragLeave()
    {
        try
        {
            _helper?.DragLeave();
            LeaveTarget();
            _owner.HighlightDropItem(-1);
            _tip.Clear();
        }
        catch (Exception ex) { Log.Write("DragLeave: " + ex.Message); }
        ReleaseData();
        return 0;
    }

    public int Drop(IntPtr pDataObj, int grfKeyState, POINT pt, ref int pdwEffect)
    {
        int allowed = pdwEffect;
        try
        {
            // prima sparisce l'immagine trascinata, poi parte l'operazione (che può aprire una finestra di conferma)
            _owner.HighlightDropItem(-1);
            _helper?.Drop(pDataObj, ref pt, _lastEffect);

            if (!_owner.ResolveDrop(pt, out string key, out string parsing, out _, out _, out bool background))
            {
                pdwEffect = EffectNone;
            }
            else if (background && _owner.InternalDrag)
            {
                // un'icona del desktop rilasciata sul vuoto: si sposta e basta
                _owner.CompleteReposition(pt);
                pdwEffect = RepositionEffect(allowed);
            }
            else
            {
                if (_target == null || key != _targetKey)
                {
                    LeaveTarget();
                    _target = ShellDrop.GetDropTarget(parsing) as IDropTarget;
                    _targetKey = key;
                    if (_target != null)
                    {
                        int e0 = allowed;
                        _target.DragEnter(pDataObj, grfKeyState, pt, ref e0);
                    }
                }
                if (_target != null)
                {
                    int e = allowed;
                    _target.Drop(pDataObj, grfKeyState, pt, ref e);
                    pdwEffect = e;
                }
                else
                {
                    pdwEffect = EffectNone;
                }
                _target = null; // il rilascio chiude la sequenza per quel bersaglio
                _targetKey = null;
            }
        }
        catch (Exception ex)
        {
            Log.Write("Drop: " + ex.Message);
            pdwEffect = EffectNone;
        }
        finally
        {
            ReleaseData();
        }
        return 0;
    }

    /// <summary>Spostare un'icona sul desktop è sempre permesso, anche per quelle di sistema (Questo PC) che ammettono solo il collegamento.</summary>
    private static int RepositionEffect(int allowed) =>
        (allowed & EffectMove) != 0 ? EffectMove : (allowed & EffectLink) != 0 ? EffectLink : allowed & EffectCopy;

    /// <summary>Decide su quale voce del desktop vero cade il trascinamento, ne chiama il bersaglio e aggiorna evidenziazione ed etichetta.</summary>
    private void Route(int keyState, POINT pt, ref int effect)
    {
        int allowed = effect;
        if (!_owner.ResolveDrop(pt, out string key, out string parsing, out string name, out int item, out bool background))
        {
            LeaveTarget();
            effect = EffectNone;
            _owner.HighlightDropItem(-1);
            if (NewTipState("nessuno")) _tip.Clear();
        }
        else if (background && _owner.InternalDrag)
        {
            LeaveTarget();
            effect = RepositionEffect(allowed);
            _owner.HighlightDropItem(-1);
            if (NewTipState("vuoto")) _tip.Hide();
        }
        else
        {
            int e = allowed;
            if (_target == null || key != _targetKey)
            {
                LeaveTarget();
                _tip.Clear(); // via l'etichetta della voce precedente: quella nuova la scrive il bersaglio
                _target = ShellDrop.GetDropTarget(parsing) as IDropTarget;
                _targetKey = key;
                if (_target != null) _target.DragEnter(_data, keyState, pt, ref e);
                else e = EffectNone;
                _tipState = "";
            }
            else
            {
                _target.DragOver(keyState, pt, ref e);
            }
            effect = e;
            _owner.HighlightDropItem(e != EffectNone ? item : -1);
            if (NewTipState(key + "|" + e)) _tip.Complete(e, name, KindOf(parsing));
        }
        _lastEffect = effect;
    }

    private bool NewTipState(string state)
    {
        if (state == _tipState) return false;
        _tipState = state;
        return true;
    }

    private static DropKind KindOf(string parsing)
    {
        if (parsing == DesktopItems.RecycleBinParsing || Directory.Exists(parsing)) return DropKind.Container;
        return Path.GetExtension(parsing).ToLowerInvariant() is ".exe" or ".com" or ".bat" or ".cmd" ? DropKind.Program : DropKind.Other;
    }

    private void LeaveTarget()
    {
        if (_target != null)
        {
            try { _target.DragLeave(); } catch { /* il bersaglio può essere già chiuso */ }
            try { Marshal.ReleaseComObject(_target); } catch { }
        }
        _target = null;
        _targetKey = null;
    }

    private void ReleaseData()
    {
        _tip.Detach();
        _tipState = "";
        _lastEffect = EffectNone;
        if (_data != IntPtr.Zero)
        {
            Marshal.Release(_data);
            _data = IntPtr.Zero;
        }
    }
}
