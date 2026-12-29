using System.Runtime.InteropServices;

namespace DualDesktopMirror;

/// <summary>
/// Riceve i file trascinati sullo specchio e li passa al bersaglio vero di Windows (cartella, Cestino, programma, Desktop)
/// nel punto corrispondente del desktop vero. Così spostamento, copia, finestre di avanzamento e descrizioni
/// ("Sposta in Cestino") sono quelli di Windows, e disegnamo l'immagine del trascinamento.
/// </summary>
[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
public sealed class DropForwarder : IDropTarget
{
    private const int EffectNone = 0, EffectMove = 2;

    private readonly MirrorForm _owner;
    private readonly IDropTargetHelper? _helper;
    private IDropTarget? _target;
    private string? _targetKey;
    private IntPtr _data = IntPtr.Zero;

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
            if (!_owner.ResolveDrop(pt, out string key, out string parsing, out bool background))
            {
                pdwEffect = EffectNone;
            }
            else if (background && _owner.InternalDrag)
            {
                // un'icona del desktop rilasciata sul vuoto: si sposta e basta
                _owner.CompleteReposition(pt);
                pdwEffect = (allowed & EffectMove) != 0 ? EffectMove : EffectNone;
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
            _helper?.Drop(pDataObj, ref pt, pdwEffect);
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

    /// <summary>Decide su quale voce del desktop vero cade il trascinamento e ne chiama il bersaglio.</summary>
    private void Route(int keyState, POINT pt, ref int effect)
    {
        int allowed = effect;
        if (!_owner.ResolveDrop(pt, out string key, out string parsing, out bool background))
        {
            LeaveTarget();
            effect = EffectNone;
            return;
        }
        if (background && _owner.InternalDrag)
        {
            LeaveTarget();
            effect = (allowed & EffectMove) != 0 ? EffectMove : EffectNone;
            return;
        }
        if (_target == null || key != _targetKey)
        {
            LeaveTarget();
            _target = ShellDrop.GetDropTarget(parsing) as IDropTarget;
            _targetKey = key;
            if (_target != null)
            {
                int e = allowed;
                _target.DragEnter(_data, keyState, pt, ref e);
                effect = e;
            }
            else
            {
                effect = EffectNone;
            }
        }
        else
        {
            int e = allowed;
            _target.DragOver(keyState, pt, ref e);
            effect = e;
        }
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
        if (_data != IntPtr.Zero)
        {
            Marshal.Release(_data);
            _data = IntPtr.Zero;
        }
    }
}
