using DocumentExtraction.Pdf.Abstractions;
using System.Drawing;
using System.Text;

namespace DocumentExtraction.Pdf.Core
{
    /// <summary>
    /// Text search over a page's words, so finding text on a page doesn't depend on a PDF library's own search.
    ///
    /// <para><b>What matches.</b> Words are grouped into lines (same rule as region text) and each line is read as its
    /// words joined by single spaces. The text is found wherever it occurs in that line, as plain characters:
    /// nothing in it is a pattern, so brackets, dots and currency signs match themselves. Runs of spaces in the text
    /// count as one, because the gap between two words on the page has no fixed number of spaces. If the text isn't
    /// found that way, it is tried against the line with no spaces at all, for text printed with its words run together
    /// or spaced apart. A match never runs from one line to the next, and rotated words are not searched.</para>
    ///
    /// <para><b>The box.</b> From the first matched character to the last. Inside a word, a character's position is
    /// taken in proportion to its index, since words carry no per-character widths. Y and height cover the matched words.</para>
    /// </summary>
    internal static class WordSearch
    {
        // Words within this many points of each other in Y are one line. Same value as PdfTextReader's region rows.
        private const float RowTolerance = 3f;

        internal static IReadOnlyList<RectangleF> FindAll(IReadOnlyList<PdfWordInfo> words, string text, bool caseSensitive) =>
            new Index(words).FindAll(text, caseSensitive);

        /// <summary>
        /// A page's words laid out for searching. The engine searches a page hundreds of times while it scans for
        /// rows, so the reader builds this once per page.
        /// </summary>
        internal sealed class Index
        {
            private readonly List<Line> _spaced = new();
            private readonly List<Line> _squeezed = new();

            internal Index(IReadOnlyList<PdfWordInfo> words)
            {
                foreach (var line in Lines(words))
                {
                    _spaced.Add(new Line(line, spaced: true));
                    _squeezed.Add(new Line(line, spaced: false));
                }
            }

            internal IReadOnlyList<RectangleF> FindAll(string text, bool caseSensitive)
            {
                string query = CollapseSpaces(text);
                if (query.Length == 0 || _spaced.Count == 0) return Array.Empty<RectangleF>();

                var comparison = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                var result = new List<RectangleF>();
                foreach (var line in _spaced) line.AddMatches(result, query, comparison);
                if (result.Count > 0) return result;

                string squeezed = query.Replace(" ", string.Empty);
                if (squeezed.Length == 0) return result;
                foreach (var line in _squeezed) line.AddMatches(result, squeezed, comparison);
                return result;
            }
        }

        private static string CollapseSpaces(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            var sb = new StringBuilder(text.Length);
            foreach (char c in text.Trim())
            {
                bool space = char.IsWhiteSpace(c);
                if (space && sb.Length > 0 && sb[^1] == ' ') continue;
                sb.Append(space ? ' ' : c);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Lines top to bottom, each with its words left to right. Empty words are left out, and so are rotated
        /// ones: a watermark or stamp printed at an angle has a box that spans the lines under it, and a hit on it
        /// sends the caller to the wrong place (the "Office" copy stamp across the item rows, for example).
        /// </summary>
        private static List<List<PdfWordInfo>> Lines(IReadOnlyList<PdfWordInfo> words)
        {
            var lines = new List<(float Y, List<PdfWordInfo> Words)>();
            foreach (var w in words.Where(w => !string.IsNullOrEmpty(w.Text) && w.Rotation == 0f).OrderByDescending(w => w.Y).ThenBy(w => w.X))
            {
                if (lines.Count > 0 && Math.Abs(lines[^1].Y - w.Y) <= RowTolerance) lines[^1].Words.Add(w);
                else lines.Add((w.Y, new List<PdfWordInfo> { w }));
            }
            return lines.Select(l => l.Words.OrderBy(w => w.X).ToList()).ToList();
        }

        /// <summary>
        /// One line as a single string, and for each of its characters the word it came from and its index there.
        /// A joining space belongs to no word (-1).
        /// </summary>
        private sealed class Line
        {
            private readonly List<PdfWordInfo> _words;
            private readonly string _text;
            private readonly int[] _wordOf;
            private readonly int[] _indexIn;

            internal Line(List<PdfWordInfo> words, bool spaced)
            {
                _words = words;
                var sb = new StringBuilder();
                var wordOf = new List<int>();
                var indexIn = new List<int>();
                for (int i = 0; i < words.Count; i++)
                {
                    if (spaced && i > 0) { sb.Append(' '); wordOf.Add(-1); indexIn.Add(0); }
                    string t = words[i].Text;
                    for (int c = 0; c < t.Length; c++) { sb.Append(t[c]); wordOf.Add(i); indexIn.Add(c); }
                }
                _text = sb.ToString();
                _wordOf = wordOf.ToArray();
                _indexIn = indexIn.ToArray();
            }

            internal void AddMatches(List<RectangleF> result, string query, StringComparison comparison)
            {
                if (query.Length > _text.Length) return;
                for (int at = _text.IndexOf(query, comparison); at >= 0 && at < _text.Length; at = at + 1 < _text.Length ? _text.IndexOf(query, at + 1, comparison) : -1)
                {
                    int first = at, last = at + query.Length - 1;
                    // The text starts and ends on a non-space, so both ends lie in a word.
                    var a = _words[_wordOf[first]];
                    var b = _words[_wordOf[last]];
                    float left = a.X + a.W * _indexIn[first] / a.Text.Length;
                    float right = b.X + b.W * (_indexIn[last] + 1) / b.Text.Length;

                    float bottom = float.MaxValue, top = float.MinValue;
                    for (int i = _wordOf[first]; i <= _wordOf[last]; i++)
                    {
                        bottom = Math.Min(bottom, _words[i].Y);
                        top = Math.Max(top, _words[i].Y + _words[i].H);
                    }
                    result.Add(new RectangleF(left, bottom, Math.Max(0f, right - left), Math.Max(0f, top - bottom)));
                }
            }
        }
    }
}
