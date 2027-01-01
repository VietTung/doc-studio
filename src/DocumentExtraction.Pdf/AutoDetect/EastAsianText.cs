using System.Text;
using System.Text.RegularExpressions;
using DocumentExtraction.Pdf.Abstractions;

namespace DocumentExtraction.Pdf.AutoDetect
{
    /// <summary>
    /// Japanese text in the form the detectors expect. It is written without spaces, so a label and its value can arrive as
    /// one word ("請求番号：JP-0001"); digits and punctuation may be full width; a title may be spaced out (請 求 書).
    /// Words without such characters pass unchanged.
    /// </summary>
    internal static class EastAsianText
    {
        private const string Cjk = @"[\u3005-\u3007\u3041-\u30FF\u3400-\u9FFF]";
        private static readonly Regex Concerned = new(@"[\u25B2\u25B3\u3000-\u30FF\u3400-\u9FFF\uFF01-\uFFE6]", RegexOptions.Compiled);
        private static readonly Regex AfterLabel = new(@"(?<=" + Cjk + @"\)?:)(?=.)|(?<=" + Cjk + @")(?=-?\u00A5)", RegexOptions.Compiled);
        private static readonly Regex InnerSpace = new(@"(?<=" + Cjk + @")\s+(?=" + Cjk + ")", RegexOptions.Compiled);
        // "¥16,400-": the dash ends the amount so that nothing can be added to it.
        private static readonly Regex ClosedAmount = new(@"^(-?\u00A5[\d,]+)[-\u30FC\u2015]$", RegexOptions.Compiled);

        internal static bool IsCjk(char c) => c is >= '\u3005' and <= '\u3007' or >= '\u3041' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF';

        internal static IEnumerable<PdfWordInfo> Normalise(PdfWordInfo word)
        {
            if (!Concerned.IsMatch(word.Text) && word.Text.IndexOf('\u00A5') < 0) { yield return word; yield break; }
            var parts = AfterLabel.Split(ClosedAmount.Replace(Narrow(word.Text), "$1")).Where(p => p.Length > 0).ToArray();
            if (parts.Length == 1) { yield return word with { Text = parts[0] }; yield break; }
            // A Japanese character is as wide as two Latin ones, near enough to tell the columns apart.
            static int Width(string text) => text.Sum(c => IsCjk(c) ? 2 : 1);
            float unit = word.W / Math.Max(1, parts.Sum(Width)), x = word.X;
            foreach (string part in parts)
            {
                float width = Width(part) * unit;
                yield return word with { Text = part, X = x, W = width };
                x += width;
            }
        }

        // Full-width digits and punctuation, the yen sign, and the triangles that stand for a minus. Letters stay as printed.
        private static string Narrow(string text)
        {
            var result = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c is >= '\uFF01' and <= '\uFF5E' && !char.IsLetter(c)) c = (char)(c - 0xFEE0);
                else if (c == '\uFFE5') c = '\u00A5';
                else if (c == '\u3000') c = ' ';
                else if (c is '\u25B2' or '\u25B3' && i + 1 < text.Length && (char.IsDigit(text[i + 1]) || text[i + 1] is '\u00A5' or '\uFFE5')) c = '-';
                result.Append(c);
            }
            return result.ToString().Trim();
        }

        /// <summary>Without the spaces between Japanese characters: "品 名" is 品名.</summary>
        internal static string Squash(string text) => text.Any(IsCjk) ? InnerSpace.Replace(text, string.Empty) : text;

        /// <summary>Joins single characters set apart: 請 / 求 / 書. Wider gaps than the smallest one divide them, as between two columns.</summary>
        internal static List<LineItemTableDetector.Cell> JoinSpacedOut(List<LineItemTableDetector.Cell> cells, float fontSize)
        {
            static bool Single(LineItemTableDetector.Cell c) => c.Text.Length == 1 && IsCjk(c.Text[0]);
            if (cells.Count(Single) < 2) return cells;
            var result = new List<LineItemTableDetector.Cell>();
            for (int i = 0; i < cells.Count;)
            {
                int end = i;
                while (end < cells.Count && Single(cells[end])) end++;
                if (end - i < 2) { result.Add(cells[i++]); continue; }
                float Gap(int k) => cells[k + 1].X - cells[k].Right;
                float limit = Math.Min(4 * fontSize, 2 * Math.Max(Enumerable.Range(i, end - i - 1).Min(Gap), 0.3f * fontSize));
                while (i < end)
                {
                    int last = i;
                    while (last + 1 < end && Gap(last) <= limit) last++;
                    string text = string.Concat(cells.Skip(i).Take(last - i + 1).Select(c => c.Text));
                    result.Add(last == i ? cells[i] : new(text, cells[i].X, cells[last].Right, new[] { new LineItemTableDetector.Cell(text, cells[i].X, cells[last].Right) }));
                    i = last + 1;
                }
            }
            return result;
        }

        private static readonly Regex Yen = new(@"\u00A5|\bJPY\b|\d\u5186", RegexOptions.Compiled);
        private static readonly Regex Cents = new(@"\d\.\d{2}(?!\d)", RegexOptions.Compiled);
        private static readonly Regex Whole = new(@"^(-?)\u00A5?\s?(\d[\d,]*)\u5186?$", RegexOptions.Compiled);

        /// <summary>True on a page in yen that prints no cents: its amounts are whole numbers.</summary>
        internal static bool HasWholeAmounts(IEnumerable<LineItemTableDetector.Row> rows)
        {
            bool yen = false;
            foreach (var cell in rows.SelectMany(r => r.Cells))
            {
                if (Cents.IsMatch(cell.Text)) return false;
                yen |= Yen.IsMatch(cell.Text);
            }
            return yen;
        }

        /// <summary>A whole amount ("¥1,640", "1,640円") as the digits with their sign; null for anything else.</summary>
        internal static string? WholeAmount(string text) => Whole.Match(text.Trim()) is { Success: true } m ? m.Groups[1].Value + m.Groups[2].Value : null;
    }
}