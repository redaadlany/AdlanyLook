using System;
using System.Drawing;
using System.IO;
using System.Threading;

namespace AdlanysLook
{
    // PDF and Illustrator (.ai is a PDF inside) pages, drawn by Windows' own PDF engine
    static class Pdf
    {
#if PDF
        public static bool Available { get { return true; } }

        static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op)
        {
            var done = new ManualResetEvent(false);
            op.Completed = delegate { done.Set(); };
            done.WaitOne(60000);
            return op.GetResults();
        }
        static void WaitAction(Windows.Foundation.IAsyncAction op)
        {
            var done = new ManualResetEvent(false);
            op.Completed = delegate { done.Set(); };
            done.WaitOne(60000);
            op.GetResults();
        }

        public static Bitmap Render(string path, int page, int maxSide, out int pageCount)
        {
            pageCount = 0;
            string use = path;
            if (!path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                // Windows only opens files it believes are PDFs: work on a temporary copy named .pdf
                use = Path.Combine(Path.GetTempPath(), "adlanys-look-" + Math.Abs(path.GetHashCode()) + ".pdf");
                File.Copy(path, use, true);
            }
            var file = Wait(Windows.Storage.StorageFile.GetFileFromPathAsync(use));
            var doc = Wait(Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(file));
            pageCount = (int)doc.PageCount;
            if (page < 0) page = 0;
            if (page >= pageCount) page = pageCount - 1;
            var p = doc.GetPage((uint)page);
            var opt = new Windows.Data.Pdf.PdfPageRenderOptions();
            opt.DestinationWidth = (uint)Math.Max(64, maxSide);
            var ms = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            WaitAction(p.RenderToStreamAsync(ms, opt));
            ulong size = ms.Size;
            var reader = new Windows.Storage.Streams.DataReader(ms.GetInputStreamAt(0));
            Wait(reader.LoadAsync((uint)size));
            var bytes = new byte[size];
            reader.ReadBytes(bytes);
            using (var mem = new MemoryStream(bytes)) using (var im = Image.FromStream(mem)) return new Bitmap(im);
        }
#else
        public static bool Available { get { return false; } }
        public static Bitmap Render(string path, int page, int maxSide, out int pageCount) { pageCount = 0; return null; }
#endif
    }
}
