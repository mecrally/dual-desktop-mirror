using System.Runtime.InteropServices;

namespace DualDesktopMirror;

/// <summary>Il "bersaglio di rilascio" di Windows: ricevere un file su una cartella, sul Cestino o su un programma.</summary>
[ComImport, Guid("00000122-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IDropTarget
{
    [PreserveSig] int DragEnter(IntPtr pDataObj, int grfKeyState, POINT pt, ref int pdwEffect);
    [PreserveSig] int DragOver(int grfKeyState, POINT pt, ref int pdwEffect);
    [PreserveSig] int DragLeave();
    [PreserveSig] int Drop(IntPtr pDataObj, int grfKeyState, POINT pt, ref int pdwEffect);
}

/// <summary>Disegna l'immagine del trascinamento e la descrizione ("Sposta in Cestino") sopra la nostra finestra.</summary>
[ComImport, Guid("4657278B-411B-11D2-839A-00C04FD918D0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDropTargetHelper
{
    [PreserveSig] int DragEnter(IntPtr hwndTarget, IntPtr pDataObject, ref POINT ppt, int dwEffect);
    [PreserveSig] int DragLeave();
    [PreserveSig] int DragOver(ref POINT ppt, int dwEffect);
    [PreserveSig] int Drop(IntPtr pDataObject, ref POINT ppt, int dwEffect);
    [PreserveSig] int Show(bool fShow);
}

[ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellFolder
{
    [PreserveSig] int ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string pszDisplayName, out uint pchEaten, out IntPtr ppidl, ref uint pdwAttributes);
    [PreserveSig] int EnumObjects(IntPtr hwnd, int grfFlags, out IntPtr ppenumIDList);
    [PreserveSig] int BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
    [PreserveSig] int BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
    [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
    [PreserveSig] int CreateViewObject(IntPtr hwndOwner, ref Guid riid, out IntPtr ppv);
    [PreserveSig] int GetAttributesOf(uint cidl, IntPtr apidl, ref uint rgfInOut);
    [PreserveSig] int GetUIObjectOf(IntPtr hwndOwner, uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref Guid riid, IntPtr rgfReserved, out IntPtr ppv);
    [PreserveSig] int GetDisplayNameOf(IntPtr pidl, uint uFlags, IntPtr pName);
    [PreserveSig] int SetNameOf(IntPtr hwnd, IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszName, uint uFlags, out IntPtr ppidlOut);
}

internal static class ShellDrop
{
    private static readonly Guid IID_IShellFolder = new("000214E6-0000-0000-C000-000000000046");
    private static readonly Guid IID_IDropTarget = new("00000122-0000-0000-C000-000000000046");

    /// <summary>Il bersaglio di rilascio che Windows userebbe per quella voce (file, cartella, "::{CLSID}" come il Cestino).
    /// Restituisce null se la voce non accetta file.</summary>
    public static object? GetDropTarget(string parsingName)
    {
        IntPtr pidl = IntPtr.Zero, parentPtr = IntPtr.Zero, targetPtr = IntPtr.Zero;
        try
        {
            if (Native.SHParseDisplayName(parsingName, IntPtr.Zero, out pidl, 0, out _) != 0 || pidl == IntPtr.Zero) return null;
            Guid iidFolder = IID_IShellFolder;
            if (Native.SHBindToParent(pidl, ref iidFolder, out parentPtr, out IntPtr child) != 0 || parentPtr == IntPtr.Zero) return null;
            var parent = (IShellFolder)Marshal.GetObjectForIUnknown(parentPtr);
            Guid iidDrop = IID_IDropTarget;
            int hr = parent.GetUIObjectOf(IntPtr.Zero, 1, new[] { child }, ref iidDrop, IntPtr.Zero, out targetPtr);
            if (hr != 0 || targetPtr == IntPtr.Zero) return null;
            return Marshal.GetObjectForIUnknown(targetPtr);
        }
        catch (Exception ex)
        {
            Log.Write("GetDropTarget: " + ex.Message);
            return null;
        }
        finally
        {
            if (targetPtr != IntPtr.Zero) Marshal.Release(targetPtr);
            if (parentPtr != IntPtr.Zero) Marshal.Release(parentPtr);
            if (pidl != IntPtr.Zero) Native.ILFree(pidl);
        }
    }
}
