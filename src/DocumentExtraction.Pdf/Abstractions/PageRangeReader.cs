using System.Drawing;

namespace DocumentExtraction.Pdf.Abstractions
{
    /// <summary>Consecutive pages of a file.</summary>
    /// <param name="First">0-based.</param>
    public readonly record struct PdfPages(int First, int Count);

    /// <summary>
    /// A file that seems to hold only some of its pages, numbered from 0. The engine reads every page of what it is given;
    /// this gives it one document of a file that holds several.
    /// </summary>
    internal sealed class PageRangeReader : IPdfTextReader
    {
        private readonly IPdfTextReader _file;
        private readonly int _first;
        private readonly int _count;

        public PageRangeReader(IPdfTextReader file, PdfPages pages)
        {
            _file = file;
            _first = Math.Max(0, pages.First);
            _count = Math.Clamp(pages.Count, 0, Math.Max(0, file.GetPageCount() - _first));
        }

        private int InFile(int pageIndex) =>
            pageIndex >= 0 && pageIndex < _count ? pageIndex + _first : throw new ArgumentOutOfRangeException(nameof(pageIndex));

        public int GetPageCount() => _count;
        public float GetPageWidth(int pageIndex) => _file.GetPageWidth(InFile(pageIndex));
        public float GetPageHeight(int pageIndex) => _file.GetPageHeight(InFile(pageIndex));
        public string GetTextFromPage(int pageIndex) => _file.GetTextFromPage(InFile(pageIndex));
        public string GetTextFromPage(int pageIndex, RectangleF rect) => _file.GetTextFromPage(InFile(pageIndex), rect);
        public string GetTextFromPage(int pageIndex, RectangleF rect, bool useOcr, float ocrResolution = 300f) =>
            _file.GetTextFromPage(InFile(pageIndex), rect, useOcr, ocrResolution);
        public IReadOnlyList<RectangleF> FindAll(int pageIndex, string text, bool caseSensitive) => _file.FindAll(InFile(pageIndex), text, caseSensitive);
        public IReadOnlyList<PdfWordInfo> ExtractWordInfos(int pageIndex) => _file.ExtractWordInfos(InFile(pageIndex));
        public IReadOnlyList<IReadOnlyList<IReadOnlyList<string>>> ExtractTableTexts(int pageIndex) => _file.ExtractTableTexts(InFile(pageIndex));
        public void Dispose() => _file.Dispose();
    }
}
