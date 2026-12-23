using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using ComTypes = System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;

namespace SyncFrame.Services
{
    [ComImport]
    [Guid("3D8B0590-F691-11D2-8EA9-006097DF5BD4")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISyncFrameAsyncOp
    {
        [PreserveSig] int SetAsyncMode([In] int fDoOpAsync);
        [PreserveSig] int GetAsyncMode([Out] out int pfIsOpAsync);
        [PreserveSig] int StartOperation([In] IntPtr pbcReserved);
        [PreserveSig] int InOperation([Out] out int pfInAsyncOp);
        [PreserveSig] int EndOperation([In] int hResult, [In] IntPtr pbcReserved, [In] uint dwEffects);
    }

    [ComImport]
    [Guid("00000121-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISyncFrameDropSource
    {
        [PreserveSig] int QueryContinueDrag([In] int fEscapePressed, [In] uint grfKeyState);
        [PreserveSig] int GiveFeedback([In] uint dwEffect);
    }

    /// <summary>
    /// Native Windows OLE Virtual File Drag-Out (Phone -> Windows Desktop / Explorer / Any App).
    /// Streams directly over Direct ADB TCP 5037 with 0ms UI hold and Windows native copy progress!
    /// </summary>
    public sealed class VirtualDragOutService : ComTypes.IDataObject, ISyncFrameAsyncOp
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegisterClipboardFormat(string lpszFormat);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GlobalLock(IntPtr hMem);
        [DllImport("kernel32.dll")]
        private static extern bool GlobalUnlock(IntPtr hMem);
        [DllImport("ole32.dll")]
        private static extern int DoDragDrop(ComTypes.IDataObject pDataObj, ISyncFrameDropSource pDropSource, uint dwOKEffects, out uint pdwEffect);
        [DllImport("ole32.dll")]
        private static extern int CoMarshalInterThreadInterfaceInStream([In] ref Guid riid, IntPtr pUnk, out IntPtr ppStm);
        [DllImport("ole32.dll")]
        private static extern int CoGetInterfaceAndReleaseStream(IntPtr pStm, [In] ref Guid riid, out IntPtr ppv);

        private static readonly short CF_FILEDESCRIPTORW = (short)RegisterClipboardFormat("FileGroupDescriptorW");
        private static readonly short CF_FILECONTENTS = (short)RegisterClipboardFormat("FileContents");
        private static readonly Guid IID_ISTREAM = new Guid("0000000C-0000-0000-C000-000000000046");

        private static readonly object _progLock = new object();
        private static volatile bool _cancelRequested = false;
        private static int _activeStreams = 0;
        private static string _curFileName = "";
        private static long _curDone = 0;
        private static long _curTotal = 0;
        private static long _curStartTicks = 0;

        public static void CancelAll() { _cancelRequested = true; }
        public static bool IsTransferActive { get { return _activeStreams > 0; } }

        public static bool TryGetProgress(out int pct, out double mbps, out string fileName)
        {
            pct = 0; mbps = 0.0; fileName = "";
            if (_activeStreams <= 0) return false;
            lock (_progLock)
            {
                if (_activeStreams <= 0) return false;
                double sec = Math.Max(0.2, (DateTime.UtcNow.Ticks - _curStartTicks) / 10000000.0);
                mbps = (_curDone / 1048576.0) / sec;
                pct = (_curTotal > 0) ? Math.Max(1, Math.Min(99, (int)Math.Round((_curDone * 100.0) / _curTotal))) : 0;
                fileName = _curFileName;
                return true;
            }
        }

        private sealed class SimpleDropSource : ISyncFrameDropSource
        {
            public int QueryContinueDrag(int fEscapePressed, uint grfKeyState)
            {
                if (fEscapePressed != 0) return 0x00040101;
                if ((grfKeyState & 1) == 0) return 0x00040100;
                return 0;
            }
            public int GiveFeedback(uint dwEffect) { return 0x00040102; }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct FILEDESCRIPTORW
        {
            public uint dwFlags;
            public Guid clsid;
            public int sizelCx;
            public int sizelCy;
            public int pointlX;
            public int pointlY;
            public uint dwFileAttributes;
            public long ftCreationTime;
            public long ftLastAccessTime;
            public long ftLastWriteTime;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string cFileName;
        }

        private sealed class AdbPullIStream : ComTypes.IStream
        {
            private readonly string _adbPath;
            private readonly string _target;
            private readonly string _remotePath;
            private readonly string _fileName;
            private readonly long _size;

            private const int RING_SIZE = 4 * 1024 * 1024;
            private readonly byte[] _ring = new byte[RING_SIZE];
            private readonly object _lock = new object();
            private int _rPos = 0;
            private int _wPos = 0;
            private int _count = 0;
            private bool _eof = false;
            private bool _started = false;
            private bool _disposed = false;
            private long _pos = 0;
            private long _bytesSent = 0;
            private Thread _bgThread;
            private TcpClient _tcp;
            private Process _proc;

            public AdbPullIStream(string adbPath, string target, string remotePath, string fileName, long size)
            {
                _adbPath = adbPath;
                _target = target;
                _remotePath = remotePath;
                _fileName = fileName;
                _size = size;
            }

            ~AdbPullIStream() { Cleanup(); }

            private void EnsureStarted()
            {
                lock (_lock)
                {
                    if (_started) return;
                    _started = true;
                }
                Interlocked.Increment(ref _activeStreams);
                lock (_progLock)
                {
                    _curFileName = _fileName;
                    _curDone = 0;
                    _curTotal = _size;
                    _curStartTicks = DateTime.UtcNow.Ticks;
                }
                _bgThread = new Thread(ProducerLoop);
                _bgThread.IsBackground = true;
                _bgThread.Start();
            }

            private static bool ReadExact(Stream s, byte[] buf, int offset, int count)
            {
                int done = 0;
                while (done < count)
                {
                    int n = s.Read(buf, offset + done, count - done);
                    if (n <= 0) return false;
                    done += n;
                }
                return true;
            }

            private static void WriteAdbReq(Stream s, string req)
            {
                byte[] payload = Encoding.UTF8.GetBytes(req);
                byte[] hdr = Encoding.ASCII.GetBytes(payload.Length.ToString("X4"));
                s.Write(hdr, 0, hdr.Length);
                s.Write(payload, 0, payload.Length);
                s.Flush();
            }

            private bool PushToRing(byte[] src, int offset, int len)
            {
                int copied = 0;
                while (copied < len)
                {
                    lock (_lock)
                    {
                        while (_count == RING_SIZE && !_disposed && !_cancelRequested)
                        {
                            Monitor.Wait(_lock, 100);
                        }
                        if (_disposed || _cancelRequested) return false;
                        int free = RING_SIZE - _count;
                        int toCopy = Math.Min(free, len - copied);
                        int tail = RING_SIZE - _wPos;
                        if (toCopy <= tail)
                        {
                            Buffer.BlockCopy(src, offset + copied, _ring, _wPos, toCopy);
                            _wPos = (_wPos + toCopy) % RING_SIZE;
                        }
                        else
                        {
                            Buffer.BlockCopy(src, offset + copied, _ring, _wPos, tail);
                            int rem = toCopy - tail;
                            Buffer.BlockCopy(src, offset + copied + tail, _ring, 0, rem);
                            _wPos = rem;
                        }
                        _count += toCopy;
                        copied += toCopy;
                        Monitor.PulseAll(_lock);
                    }
                }
                return true;
            }

            private bool TryDirectSyncRecv()
            {
                TcpClient tcp = new TcpClient();
                _tcp = tcp;
                try
                {
                    tcp.NoDelay = true;
                    tcp.ReceiveBufferSize = 2 * 1024 * 1024;
                    tcp.Connect("127.0.0.1", 5037);
                    NetworkStream ns = tcp.GetStream();
                    byte[] resp = new byte[4];

                    WriteAdbReq(ns, string.IsNullOrEmpty(_target) ? "host:transport-any" : ("host:transport:" + _target));
                    if (!ReadExact(ns, resp, 0, 4) || resp[0] != (byte)'O' || resp[1] != (byte)'K') return false;

                    WriteAdbReq(ns, "sync:");
                    if (!ReadExact(ns, resp, 0, 4) || resp[0] != (byte)'O' || resp[1] != (byte)'K') return false;

                    byte[] pathBytes = Encoding.UTF8.GetBytes(_remotePath);
                    byte[] recvCmd = new byte[8 + pathBytes.Length];
                    recvCmd[0] = (byte)'R'; recvCmd[1] = (byte)'E'; recvCmd[2] = (byte)'C'; recvCmd[3] = (byte)'V';
                    Buffer.BlockCopy(BitConverter.GetBytes((uint)pathBytes.Length), 0, recvCmd, 4, 4);
                    Buffer.BlockCopy(pathBytes, 0, recvCmd, 8, pathBytes.Length);
                    ns.Write(recvCmd, 0, recvCmd.Length);
                    ns.Flush();

                    byte[] pktHdr = new byte[8];
                    byte[] chunk = new byte[131072];
                    while (!_disposed && !_cancelRequested)
                    {
                        if (!ReadExact(ns, pktHdr, 0, 8)) break;
                        byte c0 = pktHdr[0], c1 = pktHdr[1], c2 = pktHdr[2], c3 = pktHdr[3];
                        int dLen = BitConverter.ToInt32(pktHdr, 4);
                        if (c0 == (byte)'D' && c1 == (byte)'A' && c2 == (byte)'T' && c3 == (byte)'A')
                        {
                            if (dLen < 0 || dLen > 16 * 1024 * 1024) break;
                            if (dLen > chunk.Length) chunk = new byte[dLen];
                            if (!ReadExact(ns, chunk, 0, dLen)) break;
                            if (!PushToRing(chunk, 0, dLen)) break;
                        }
                        else if (c0 == (byte)'D' && c1 == (byte)'O' && c2 == (byte)'N' && c3 == (byte)'E')
                        {
                            try
                            {
                                byte[] q = new byte[] { (byte)'Q', (byte)'U', (byte)'I', (byte)'T', 0, 0, 0, 0 };
                                ns.Write(q, 0, 8); ns.Flush();
                            }
                            catch { }
                            return true;
                        }
                        else return false;
                    }
                    return true;
                }
                catch { return false; }
                finally
                {
                    _tcp = null;
                    try { tcp.Close(); } catch { }
                }
            }

            private void FallbackExecOut()
            {
                if (string.IsNullOrEmpty(_adbPath) || !File.Exists(_adbPath)) return;
                Process p = null;
                try
                {
                    string esc = _remotePath.Replace("'", "'\\''");
                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = _adbPath,
                        Arguments = "-s " + _target + " exec-out \"cat '" + esc + "'\"",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden,
                        RedirectStandardOutput = true
                    };
                    p = Process.Start(psi);
                    _proc = p;
                    if (p == null) return;
                    Stream stm = p.StandardOutput.BaseStream;
                    byte[] buf = new byte[131072];
                    while (!_disposed && !_cancelRequested)
                    {
                        int n = stm.Read(buf, 0, buf.Length);
                        if (n <= 0) break;
                        if (!PushToRing(buf, 0, n)) break;
                    }
                }
                catch { }
                finally
                {
                    _proc = null;
                    if (p != null)
                    {
                        try { if (!p.HasExited) p.Kill(); } catch { }
                        try { p.Dispose(); } catch { }
                    }
                }
            }

            private void ProducerLoop()
            {
                try
                {
                    if (!TryDirectSyncRecv() && !_disposed && !_cancelRequested)
                    {
                        bool noDataYet;
                        lock (_lock) { noDataYet = (_bytesSent == 0 && _count == 0); }
                        if (noDataYet) FallbackExecOut();
                    }
                }
                finally
                {
                    lock (_lock)
                    {
                        _eof = true;
                        Monitor.PulseAll(_lock);
                    }
                }
            }

            private void Cleanup()
            {
                bool dec = false;
                lock (_lock)
                {
                    if (_disposed) return;
                    _disposed = true;
                    _eof = true;
                    if (_started) dec = true;
                    Monitor.PulseAll(_lock);
                }
                if (_tcp != null) { try { _tcp.Close(); } catch { } _tcp = null; }
                if (_proc != null) { try { if (!_proc.HasExited) _proc.Kill(); } catch { } _proc = null; }
                if (dec)
                {
                    int left = Interlocked.Decrement(ref _activeStreams);
                    if (left < 0) Interlocked.Exchange(ref _activeStreams, 0);
                }
            }

            public void Read(byte[] pv, int cb, IntPtr pcbRead)
            {
                EnsureStarted();
                int totalRead = 0;
                while (totalRead < cb)
                {
                    lock (_lock)
                    {
                        while (_count == 0 && !_eof && !_disposed && !_cancelRequested)
                        {
                            Monitor.Wait(_lock, 100);
                        }
                        if (_count == 0 || _disposed || _cancelRequested) break;
                        int take = Math.Min(_count, cb - totalRead);
                        int tail = RING_SIZE - _rPos;
                        if (take <= tail)
                        {
                            Buffer.BlockCopy(_ring, _rPos, pv, totalRead, take);
                            _rPos = (_rPos + take) % RING_SIZE;
                        }
                        else
                        {
                            Buffer.BlockCopy(_ring, _rPos, pv, totalRead, tail);
                            int rem = take - tail;
                            Buffer.BlockCopy(_ring, 0, pv, totalRead + tail, rem);
                            _rPos = rem;
                        }
                        _count -= take;
                        totalRead += take;
                        _pos += take;
                        _bytesSent += take;
                        Monitor.PulseAll(_lock);
                    }
                }
                if (totalRead > 0)
                {
                    lock (_progLock) { _curDone = _bytesSent; }
                }
                if (totalRead == 0 || _cancelRequested) Cleanup();
                if (pcbRead != IntPtr.Zero) Marshal.WriteInt32(pcbRead, totalRead);
            }

            public void Stat(out ComTypes.STATSTG pstatstg, int grfStatFlag)
            {
                pstatstg = new ComTypes.STATSTG { pwcsName = _fileName, type = 2, cbSize = _size > 0 ? _size : 0 };
            }

            public void Seek(long dlibMove, int dwOrigin, IntPtr plibNewPosition)
            {
                if (plibNewPosition != IntPtr.Zero) Marshal.WriteInt64(plibNewPosition, _pos);
            }
            public void Write(byte[] pv, int cb, IntPtr pcbWritten) { throw new NotSupportedException(); }
            public void SetSize(long libNewSize) { throw new NotSupportedException(); }
            public void CopyTo(ComTypes.IStream pstm, long cb, IntPtr pcbRead, IntPtr pcbWritten) { throw new NotSupportedException(); }
            public void Commit(int grfCommitFlags) { }
            public void Revert() { }
            public void LockRegion(long libOffset, long cb, int dwLockType) { }
            public void UnlockRegion(long libOffset, long cb, int dwLockType) { }
            public void Clone(out ComTypes.IStream ppstm) { ppstm = null; throw new NotSupportedException(); }
        }

        private sealed class SimpleEnumFormatEtc : ComTypes.IEnumFORMATETC
        {
            private readonly ComTypes.FORMATETC[] _formats;
            private int _index;
            public SimpleEnumFormatEtc(ComTypes.FORMATETC[] formats) { _formats = formats; _index = 0; }
            public int Next(int celt, ComTypes.FORMATETC[] rgelt, int[] pceltFetched)
            {
                int fetched = 0;
                while (fetched < celt && _index < _formats.Length) rgelt[fetched++] = _formats[_index++];
                if (pceltFetched != null && pceltFetched.Length > 0) pceltFetched[0] = fetched;
                return (fetched == celt) ? 0 : 1;
            }
            public int Skip(int celt) { _index += celt; return (_index <= _formats.Length) ? 0 : 1; }
            public int Reset() { _index = 0; return 0; }
            public void Clone(out ComTypes.IEnumFORMATETC newEnum)
            {
                SimpleEnumFormatEtc c = new SimpleEnumFormatEtc(_formats);
                c._index = _index;
                newEnum = c;
            }
        }

        private readonly string _adbPath;
        private readonly string _target;
        private readonly string[] _names;
        private readonly string[] _remotePaths;
        private readonly long[] _sizes;
        private int _isAsync = 1;
        private int _inOperation = 0;

        public VirtualDragOutService(string adbPath, string target, string[] names, string[] remotePaths, long[] sizes)
        {
            _adbPath = adbPath;
            _target = target;
            _names = names;
            _remotePaths = remotePaths;
            _sizes = sizes;
        }

        public static int StartAsyncDrag(string adbPath, string target, string[] names, string[] remotePaths, long[] sizes)
        {
            _cancelRequested = false;
            VirtualDragOutService obj = new VirtualDragOutService(adbPath, target, names, remotePaths, sizes);
            SimpleDropSource src = new SimpleDropSource();
            uint effect;
            return DoDragDrop(obj, src, 1u, out effect);
        }

        public int SetAsyncMode(int fDoOpAsync) { _isAsync = (fDoOpAsync != 0) ? 1 : 0; return 0; }
        public int GetAsyncMode(out int pfIsOpAsync) { pfIsOpAsync = _isAsync; return 0; }
        public int StartOperation(IntPtr pbcReserved) { _inOperation = 1; return 0; }
        public int InOperation(out int pfInAsyncOp) { pfInAsyncOp = _inOperation; return 0; }
        public int EndOperation(int hResult, IntPtr pbcReserved, uint dwEffects) { _inOperation = 0; return 0; }

        private static IntPtr CreateMtaStreamPointer(AdbPullIStream stm)
        {
            IntPtr marshalStm = IntPtr.Zero;
            Guid iid = IID_ISTREAM;
            Thread mta = new Thread(new ThreadStart(delegate
            {
                IntPtr raw = IntPtr.Zero;
                try
                {
                    raw = Marshal.GetComInterfaceForObject(stm, typeof(ComTypes.IStream));
                    int hr = CoMarshalInterThreadInterfaceInStream(ref iid, raw, out marshalStm);
                    if (hr != 0) marshalStm = IntPtr.Zero;
                }
                catch { marshalStm = IntPtr.Zero; }
                finally { if (raw != IntPtr.Zero) Marshal.Release(raw); }
            }));
            mta.SetApartmentState(ApartmentState.MTA);
            mta.IsBackground = true;
            mta.Start();
            mta.Join();

            if (marshalStm != IntPtr.Zero)
            {
                IntPtr proxyPtr;
                int hr2 = CoGetInterfaceAndReleaseStream(marshalStm, ref iid, out proxyPtr);
                if (hr2 == 0 && proxyPtr != IntPtr.Zero) return proxyPtr;
            }
            return Marshal.GetComInterfaceForObject(stm, typeof(ComTypes.IStream));
        }

        public int QueryGetData(ref ComTypes.FORMATETC format)
        {
            if (format.cfFormat == CF_FILEDESCRIPTORW && (format.tymed & ComTypes.TYMED.TYMED_HGLOBAL) != 0) return 0;
            if (format.cfFormat == CF_FILECONTENTS && (format.tymed & ComTypes.TYMED.TYMED_ISTREAM) != 0) return 0;
            return unchecked((int)0x80040064);
        }

        public void GetData(ref ComTypes.FORMATETC format, out ComTypes.STGMEDIUM medium)
        {
            medium = new ComTypes.STGMEDIUM();
            if (format.cfFormat == CF_FILEDESCRIPTORW)
            {
                int descSize = Marshal.SizeOf(typeof(FILEDESCRIPTORW));
                int totalSize = 4 + (descSize * _names.Length);
                IntPtr hMem = GlobalAlloc(0x0042, (UIntPtr)totalSize);
                IntPtr ptr = GlobalLock(hMem);
                try
                {
                    Marshal.WriteInt32(ptr, _names.Length);
                    IntPtr cur = new IntPtr(ptr.ToInt64() + 4);
                    for (int i = 0; i < _names.Length; i++)
                    {
                        long sz = (i < _sizes.Length && _sizes[i] > 0) ? _sizes[i] : 0;
                        FILEDESCRIPTORW fd = new FILEDESCRIPTORW
                        {
                            dwFlags = sz > 0 ? 0x00004044u : 0x00004004u,
                            dwFileAttributes = 0x80u,
                            nFileSizeHigh = (uint)((sz >> 32) & 0xFFFFFFFF),
                            nFileSizeLow = (uint)(sz & 0xFFFFFFFF),
                            cFileName = _names[i]
                        };
                        Marshal.StructureToPtr(fd, cur, false);
                        cur = new IntPtr(cur.ToInt64() + descSize);
                    }
                }
                finally { GlobalUnlock(hMem); }
                medium.tymed = ComTypes.TYMED.TYMED_HGLOBAL;
                medium.unionmember = hMem;
                medium.pUnkForRelease = null;
                return;
            }
            if (format.cfFormat == CF_FILECONTENTS)
            {
                int idx = (format.lindex >= 0 && format.lindex < _names.Length) ? format.lindex : 0;
                long sz = (idx < _sizes.Length) ? _sizes[idx] : 0;
                AdbPullIStream stm = new AdbPullIStream(_adbPath, _target, _remotePaths[idx], _names[idx], sz);
                medium.tymed = ComTypes.TYMED.TYMED_ISTREAM;
                medium.unionmember = CreateMtaStreamPointer(stm);
                medium.pUnkForRelease = null;
                return;
            }
            Marshal.ThrowExceptionForHR(unchecked((int)0x80040064));
        }

        public ComTypes.IEnumFORMATETC EnumFormatEtc(ComTypes.DATADIR direction)
        {
            if (direction == ComTypes.DATADIR.DATADIR_GET)
            {
                ComTypes.FORMATETC[] list = new ComTypes.FORMATETC[]
                {
                    new ComTypes.FORMATETC { cfFormat = CF_FILEDESCRIPTORW, dwAspect = ComTypes.DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = ComTypes.TYMED.TYMED_HGLOBAL },
                    new ComTypes.FORMATETC { cfFormat = CF_FILECONTENTS,    dwAspect = ComTypes.DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = ComTypes.TYMED.TYMED_ISTREAM }
                };
                return new SimpleEnumFormatEtc(list);
            }
            throw new NotImplementedException();
        }

        public void GetDataHere(ref ComTypes.FORMATETC format, ref ComTypes.STGMEDIUM medium) { throw new NotImplementedException(); }
        public int GetCanonicalFormatEtc(ref ComTypes.FORMATETC formatIn, out ComTypes.FORMATETC formatOut) { formatOut = formatIn; return 0x00040130; }
        public void SetData(ref ComTypes.FORMATETC formatIn, ref ComTypes.STGMEDIUM medium, bool release) { throw new NotSupportedException(); }
        public int DAdvise(ref ComTypes.FORMATETC pFormatetc, ComTypes.ADVF advf, ComTypes.IAdviseSink adviseSink, out int connection) { connection = 0; return unchecked((int)0x80040003); }
        public void DUnadvise(int connection) { }
        public int EnumDAdvise(out ComTypes.IEnumSTATDATA enumAdvise) { enumAdvise = null; return unchecked((int)0x80040003); }
    }
}
