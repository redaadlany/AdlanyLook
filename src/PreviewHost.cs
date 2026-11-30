using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AdlanysLook
{
    // Shows a file with the same "preview handler" Explorer's preview pane uses
    // (Word, Excel, PowerPoint when Office is installed, PDF with Edge, and others).
    class PreviewHost : Panel
    {
        const string PreviewIid = "{8895b1c6-b41f-4c1c-a562-0d564250836f}";
        object handler; Stream stream;

        [ComImport, Guid("8895b1c6-b41f-4c1c-a562-0d564250836f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPreviewHandler
        {
            void SetWindow(IntPtr hwnd, ref Native.RECT rect);
            void SetRect(ref Native.RECT rect);
            void DoPreview();
            void Unload();
            void SetFocus();
            void QueryFocus(out IntPtr phwnd);
            [PreserveSig] uint TranslateAccelerator(IntPtr pmsg);
        }
        [ComImport, Guid("b7d14566-0509-4cce-a71f-0a554233bd9b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IInitializeWithFile { void Initialize([MarshalAs(UnmanagedType.LPWStr)] string pszFilePath, uint grfMode); }
        [ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IInitializeWithStream { void Initialize(IStream pstream, uint grfMode); }

        public PreviewHost() { BackColor = Theme.Bg; }

        public static Guid? HandlerFor(string path)
        {
            string ext = Path.GetExtension(path); if (string.IsNullOrEmpty(ext)) return null;
            string[] keys = { ext + "\\shellex\\" + PreviewIid, "SystemFileAssociations\\" + ext + "\\shellex\\" + PreviewIid };
            foreach (string k in keys) { Guid g; if (TryKey(k, out g)) return g; }
            try
            {
                using (var e = Registry.ClassesRoot.OpenSubKey(ext))
                {
                    string prog = e == null ? null : e.GetValue("") as string;
                    if (!string.IsNullOrEmpty(prog)) { Guid g; if (TryKey(prog + "\\shellex\\" + PreviewIid, out g)) return g; }
                    string pt = e == null ? null : e.GetValue("PerceivedType") as string;
                    if (!string.IsNullOrEmpty(pt)) { Guid g; if (TryKey("SystemFileAssociations\\" + pt + "\\shellex\\" + PreviewIid, out g)) return g; }
                }
            }
            catch { }
            return null;
        }
        static bool TryKey(string key, out Guid g)
        {
            g = Guid.Empty;
            try { using (var k = Registry.ClassesRoot.OpenSubKey(key)) { string v = k == null ? null : k.GetValue("") as string; if (!string.IsNullOrEmpty(v)) { g = new Guid(v); return true; } } }
            catch { }
            return false;
        }

        public bool Open(string path)
        {
            Close();
            Guid? clsid = HandlerFor(path); if (clsid == null) return false;
            try
            {
                Type t = Type.GetTypeFromCLSID(clsid.Value);
                handler = Activator.CreateInstance(t);
                var wf = handler as IInitializeWithFile;
                var ws = handler as IInitializeWithStream;
                if (wf != null) wf.Initialize(path, 0);
                else if (ws != null) { stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); ws.Initialize(new StreamWrapper(stream), 0); }
                else { Close(); return false; }
                var ph = (IPreviewHandler)handler;
                var r = Rect(); ph.SetWindow(Handle, ref r); ph.SetRect(ref r); ph.DoPreview();
                return true;
            }
            catch { Close(); return false; }
        }
        Native.RECT Rect() { var r = new Native.RECT(); r.Right = ClientSize.Width; r.Bottom = ClientSize.Height; return r; }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            var ph = handler as IPreviewHandler; if (ph != null) { try { var r = Rect(); ph.SetRect(ref r); } catch { } }
        }
        public void Close()
        {
            var ph = handler as IPreviewHandler;
            if (ph != null) { try { ph.Unload(); } catch { } }
            if (handler != null) { try { Marshal.FinalReleaseComObject(handler); } catch { } handler = null; }
            if (stream != null) { stream.Dispose(); stream = null; }
        }
        protected override void Dispose(bool disposing) { Close(); base.Dispose(disposing); }
    }

    // a .NET stream seen as a COM IStream
    class StreamWrapper : IStream
    {
        readonly Stream s;
        public StreamWrapper(Stream s) { this.s = s; }
        public void Read(byte[] pv, int cb, IntPtr pcbRead) { int n = s.Read(pv, 0, cb); if (pcbRead != IntPtr.Zero) Marshal.WriteInt32(pcbRead, n); }
        public void Write(byte[] pv, int cb, IntPtr pcbWritten) { throw new NotSupportedException(); }
        public void Seek(long dlibMove, int dwOrigin, IntPtr plibNewPosition) { long p = s.Seek(dlibMove, (SeekOrigin)dwOrigin); if (plibNewPosition != IntPtr.Zero) Marshal.WriteInt64(plibNewPosition, p); }
        public void SetSize(long libNewSize) { throw new NotSupportedException(); }
        public void CopyTo(IStream pstm, long cb, IntPtr pcbRead, IntPtr pcbWritten) { throw new NotSupportedException(); }
        public void Commit(int grfCommitFlags) { }
        public void Revert() { }
        public void LockRegion(long libOffset, long cb, int dwLockType) { }
        public void UnlockRegion(long libOffset, long cb, int dwLockType) { }
        public void Stat(out System.Runtime.InteropServices.ComTypes.STATSTG pstatstg, int grfStatFlag) { pstatstg = new System.Runtime.InteropServices.ComTypes.STATSTG(); pstatstg.cbSize = s.Length; pstatstg.type = 2; }
        public void Clone(out IStream ppstm) { ppstm = null; throw new NotSupportedException(); }
    }
}
