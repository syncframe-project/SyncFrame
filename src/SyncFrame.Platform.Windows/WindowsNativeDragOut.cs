using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using SyncFrame.Core;
using SyncFrame.Platform.Abstractions;

namespace SyncFrame.Platform.Windows;

public sealed class WindowsVirtualDragOutBridge : IPlatformVirtualDragOut
{
    private const uint DropEffectCopy = 1;
    private const uint DropEffectMove = 2;
    private const uint DropEffectLink = 4;
    private const uint DropCancel = 0x00040101;
    private const uint DropDrop = 0x00040100;
    private const uint DropUseDefaultCursors = 0x00040102;
    private const int S_OK = 0;
    private const int S_FALSE = 1;
    private const int DV_E_FORMATETC = unchecked((int)0x80040064);
    private const int E_NOTIMPL = unchecked((int)0x80004001);
    private const short CF_HDROP = 15;
    private const uint GMEM_MOVEABLE = 0x0002;
    private const uint GMEM_ZEROINIT = 0x0040;
    private const uint MK_LBUTTON = 0x0001;

    public bool IsSupported => OperatingSystem.IsWindows();

    public bool DoNativeFileDragOut(IReadOnlyList<string> localFilePaths)
    {
        if (!IsSupported || localFilePaths is null || localFilePaths.Count == 0) return false;
        var valid = localFilePaths.Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p))).ToList();
        if (valid.Count == 0) return false;

        try
        {
            OleInitialize(IntPtr.Zero);
            var dataObj = new HdropComDataObject(valid);
            var dropSrc = new NativeComDropSource();
            int hr = DoDragDrop(dataObj, dropSrc, DropEffectCopy | DropEffectMove | DropEffectLink, out uint effect);
            AppLogger.Info("DragOut", $"Completed Win32 COM DoDragDrop ({valid.Count} file(s), hr=0x{hr:X8}, effect={effect})");
            return hr == (int)DropDrop || effect != 0;
        }
        catch (Exception ex)
        {
            AppLogger.Exception("DragOut", ex);
            return false;
        }
    }

    [ComImport, Guid("00000121-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDropSource
    {
        [PreserveSig] int QueryContinueDrag([MarshalAs(UnmanagedType.Bool)] bool fEscapePressed, uint grfKeyState);
        [PreserveSig] int GiveFeedback(uint dwEffect);
    }

    private sealed class NativeComDropSource : IDropSource
    {
        public int QueryContinueDrag(bool fEscapePressed, uint grfKeyState)
        {
            if (fEscapePressed) return unchecked((int)DropCancel);
            if ((grfKeyState & MK_LBUTTON) == 0) return unchecked((int)DropDrop);
            return S_OK;
        }
        public int GiveFeedback(uint dwEffect) => unchecked((int)DropUseDefaultCursors);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DropFilesHeader
    {
        public uint PFiles;
        public int PtX;
        public int PtY;
        [MarshalAs(UnmanagedType.Bool)] public bool FNC;
        [MarshalAs(UnmanagedType.Bool)] public bool FWide;
    }

    private sealed class HdropComDataObject : IDataObject
    {
        private readonly IReadOnlyList<string> _paths;
        public HdropComDataObject(IReadOnlyList<string> paths) => _paths = paths;

        private static bool IsHdropFormat(ref FORMATETC fmt) =>
            fmt.cfFormat == CF_HDROP &&
            (fmt.tymed & TYMED.TYMED_HGLOBAL) != 0 &&
            fmt.dwAspect == DVASPECT.DVASPECT_CONTENT;

        public int QueryGetData(ref FORMATETC format) => IsHdropFormat(ref format) ? S_OK : DV_E_FORMATETC;

        public void GetData(ref FORMATETC format, out STGMEDIUM medium)
        {
            medium = default;
            if (!IsHdropFormat(ref format)) Marshal.ThrowExceptionForHR(DV_E_FORMATETC);

            var sb = new StringBuilder();
            foreach (string p in _paths) { sb.Append(p); sb.Append('\0'); }
            sb.Append('\0');
            byte[] strBytes = Encoding.Unicode.GetBytes(sb.ToString());

            int hdrSize = Marshal.SizeOf<DropFilesHeader>();
            int totalSize = hdrSize + strBytes.Length;
            IntPtr hGlobal = GlobalAlloc(GMEM_MOVEABLE | GMEM_ZEROINIT, (UIntPtr)totalSize);
            if (hGlobal == IntPtr.Zero) Marshal.ThrowExceptionForHR(unchecked((int)0x8007000E));

            IntPtr ptr = GlobalLock(hGlobal);
            try
            {
                var hdr = new DropFilesHeader { PFiles = (uint)hdrSize, FWide = true };
                Marshal.StructureToPtr(hdr, ptr, false);
                Marshal.Copy(strBytes, 0, ptr + hdrSize, strBytes.Length);
            }
            finally { GlobalUnlock(hGlobal); }

            medium.tymed = TYMED.TYMED_HGLOBAL;
            medium.unionmember = hGlobal;
            medium.pUnkForRelease = null;
        }

        public void GetDataHere(ref FORMATETC format, ref STGMEDIUM medium) => Marshal.ThrowExceptionForHR(E_NOTIMPL);
        public int GetCanonicalFormatEtc(ref FORMATETC formatIn, out FORMATETC formatOut) { formatOut = formatIn; formatOut.ptd = IntPtr.Zero; return E_NOTIMPL; }
        public void SetData(ref FORMATETC formatIn, ref STGMEDIUM medium, bool release) => Marshal.ThrowExceptionForHR(E_NOTIMPL);
        public IEnumFORMATETC EnumFormatEtc(DATADIR direction) => new SingleFormatEnumerator();
        public int DAdvise(ref FORMATETC pFormatetc, ADVF advf, IAdviseSink adviseSink, out int connection) { connection = 0; return E_NOTIMPL; }
        public void DUnadvise(int connection) => Marshal.ThrowExceptionForHR(E_NOTIMPL);
        public int EnumDAdvise(out IEnumSTATDATA? enumAdvise) { enumAdvise = null; return E_NOTIMPL; }
    }

    private sealed class SingleFormatEnumerator : IEnumFORMATETC
    {
        private int _pos;
        public int Next(int celt, FORMATETC[] rgelt, int[]? pceltFetched)
        {
            if (_pos == 0 && celt > 0)
            {
                rgelt[0] = new FORMATETC { cfFormat = CF_HDROP, ptd = IntPtr.Zero, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_HGLOBAL };
                _pos = 1;
                if (pceltFetched is { Length: > 0 }) pceltFetched[0] = 1;
                return S_OK;
            }
            if (pceltFetched is { Length: > 0 }) pceltFetched[0] = 0;
            return S_FALSE;
        }
        public int Skip(int celt) { _pos += celt; return _pos <= 1 ? S_OK : S_FALSE; }
        public int Reset() { _pos = 0; return S_OK; }
        public void Clone(out IEnumFORMATETC newEnum) => newEnum = new SingleFormatEnumerator { _pos = _pos };
    }

    [DllImport("ole32.dll")] private static extern int OleInitialize(IntPtr pvReserved);
    [DllImport("ole32.dll")] private static extern int DoDragDrop(IDataObject pDataObject, IDropSource pDropSource, uint dwOKEffects, out uint pdwEffect);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalLock(IntPtr hMem);
    [DllImport("kernel32.dll", SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalUnlock(IntPtr hMem);
}
