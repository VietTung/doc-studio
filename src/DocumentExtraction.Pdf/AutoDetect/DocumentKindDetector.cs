using System.Text.RegularExpressions;
using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Domain.Regions;
using DocumentExtraction.Regions;

namespace DocumentExtraction.Pdf.AutoDetect
{
    /// <summary>
    /// What kind of document a page says it is, from its printed title alone. A title stands by itself ("CREDIT NOTE",
    /// or with its number: "CREDIT NOTE CN-1001") above the line items; the words inside a sentence or a field label
    /// don't count, so an invoice that mentions a credit note or a statement stays an invoice.
    /// </summary>
    public static class DocumentKindDetector
    {
        private static readonly Dictionary<PdfDocumentType, string[]> Titles = new()
        {
            [PdfDocumentType.INVOICE] = new[] { "invoice", "tax invoice" },
            [PdfDocumentType.CREDIT_NOTE] = new[]
            {
                "credit note", "tax credit note", "credit memo", "credit adjustment", "credit adjustment note", "adjustment note", "tax adjustment note",
            },
            [PdfDocumentType.STATEMENT] = new[]
            {
                "statement", "statement of account", "account statement", "customer statement", "monthly statement",
            },
        };

        // The titles of the region packs, in their own language.
        private static readonly Dictionary<string, PdfDocumentType> RegionalTitles = RegionPackRegistry.Countries.Select(p => p.Words).OfType<RegionWords>()
            .SelectMany(w => w.InvoiceTitles.Select(t => (t, PdfDocumentType.INVOICE)).Concat(w.CreditNoteTitles.Select(t => (t, PdfDocumentType.CREDIT_NOTE)))
                .Concat(w.StatementTitles.Select(t => (t, PdfDocumentType.STATEMENT)))).ToDictionary(x => x.t, x => x.Item2);

        // A document number printed as part of the title: one token holding a digit.
        private static readonly Regex TrailingNumber = new(@"(?:\s+(?:no\.?|number|#))?[\s:#]+\S*\d\S*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>The kind printed on the page; <see cref="PdfDocumentType.UNKNOWN"/> when it prints no title.</summary>
        public static PdfDocumentType Detect(IPdfTextReader reader, int pageIndex, DetectedTable? table)
        {
            var words = reader.ExtractWordInfos(pageIndex);
            var rows = LineItemTableDetector.BuildRows(words);
            if (rows.Count == 0) return PdfDocumentType.UNKNOWN;
            // Without a table: the top half of the page. A remittance slip at the foot has titles of its own.
            float floor = table != null ? table.HeaderRegion.Y + table.HeaderRegion.Height : (rows.Max(r => r.Y) + rows.Min(r => r.Y)) / 2;

            var found = new List<(PdfDocumentType Kind, float Size)>();
            foreach (var row in rows.Where(r => r.Y >= floor))
                foreach (var cell in row.Cells)
                {
                    if (KindOf(cell.Text) is not { } kind) continue;
                    float size = words.Where(w => w.Y >= row.Y - 0.1f && w.Y <= row.Top && w.X >= cell.X - 0.1f && w.X <= cell.Right)
                        .Select(w => w.FontSize).DefaultIfEmpty(row.FontSize).Max();
                    found.Add((kind, size));
                }
            if (found.Count == 0) return PdfDocumentType.UNKNOWN;

            // The largest title names the document ("CREDIT NOTE" over a small "Invoice" reference); equal ones: an invoice.
            float largest = found.Max(f => f.Size);
            return found.Where(f => f.Size >= largest - 0.5f).Min(f => f.Kind);
        }

        internal static PdfDocumentType? KindOf(string text)
        {
            string title = Regex.Replace(EastAsianText.Squash(text.Trim()), @"\s+", " ");
            foreach (string candidate in new[] { title, TrailingNumber.Replace(title, string.Empty) })
            {
                string plain = candidate.Trim(' ', ':', '-', '*', '.').ToLowerInvariant();
                foreach (var (kind, titles) in Titles)
                    if (titles.Contains(plain)) return kind;
                if (RegionalTitles.TryGetValue(plain, out var regional)) return regional;
            }
            return null;
        }
    }
}
