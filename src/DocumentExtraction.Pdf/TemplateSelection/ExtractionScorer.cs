using DocumentExtraction.Pdf.AutoDetect;
using DocumentExtraction.Domain.Shared.DataTransfer;

namespace DocumentExtraction.Pdf.TemplateSelection
{
    /// <summary>
    /// What auto-detect reads on the PDF's first page, independently of any template: the yardstick a template's
    /// result is held against. A template reading the wrong region produces numbers that agree with each other (the
    /// engine recalculates line totals itself), but not with the page.
    /// </summary>
    /// <param name="DetectorLines">Priced line items the detector sees on the first page; 0 when it found no table.</param>
    public sealed record PageEvidence(int DetectorLines, double? Total, string? InvoiceNumber, double? Tax = null)
    {
        public static PageEvidence None { get; } = new(0, null, null);

        public static PageEvidence From(AutoDetectResult detection)
        {
            string? Header(HeaderField f) => detection.HeaderFields.FirstOrDefault(x => x.Field == f)?.Value;
            double? total = LineItemTableDetector.ParseNumber(Header(HeaderField.TotalAmount));
            double? tax = LineItemTableDetector.ParseNumber(Header(HeaderField.TotalTax));
            return new PageEvidence(AutoExtraction.DetectorLineCount(detection), total is > 0 ? total : null, Header(HeaderField.InvoiceNumber), tax is > 0 ? tax : null);
        }
    }

    /// <summary>
    /// How much each check contributes to an <see cref="ExtractionScore"/>. Each check gives 0–1 (0.5 when the page
    /// gives nothing to check against) and the score is their weighted average.
    /// <para>The defaults come from the calibration replay of 2026-10-16:
    /// 732 corpus files with an AI extraction, 3,660 template runs, weights fitted
    /// on half the suppliers and checked on the other half. The invoice number and the two reported checks got weight 0:
    /// they don't tell a right reading from a wrong one. Change these only with new replay numbers.</para>
    /// </summary>
    public sealed record ExtractionScoreWeights(double LineCount, double PageTotal, double InvoiceNumber, double Sums, double Abn,
        double RowArithmetic = 0, double HeaderFields = 0)
    {
        public static ExtractionScoreWeights Default { get; } = new(LineCount: 0.2, PageTotal: 0.3, InvoiceNumber: 0, Sums: 0.1, Abn: 0.1);
    }

    /// <summary>A template run's score and the checks behind it.</summary>
    /// <param name="Score">0–1; 0 when <see cref="Usable"/> is false.</param>
    /// <param name="Usable">The engine succeeded and read at least one line item.</param>
    /// <param name="LineCount">Engine lines against the detector's: min/max of the two (both directions count).</param>
    /// <param name="PageTotal">The total read equals the total auto-detect reads on the page.</param>
    /// <param name="InvoiceNumber">The invoice number read equals the one auto-detect reads.</param>
    /// <param name="Sums">Share of the invoice's own sums that agree (lines vs subtotal, subtotal + tax vs total, lines vs total).</param>
    /// <param name="RowArithmetic">Share of checkable lines where quantity × unit price = line total (reported; the engine recalculates lines, so it rarely fails).</param>
    /// <param name="HeaderFields">Share of invoice number, date and total that were read (reported).</param>
    public sealed record ExtractionScore(double Score, bool Usable, int Lines, int DetectorLines,
        double LineCount, double PageTotal, double InvoiceNumber, double Sums, bool AbnMatches, double RowArithmetic, double HeaderFields,
        IReadOnlyList<string> Notes)
    {
        public static ExtractionScore Unusable(string why) => new(0, false, 0, 0, 0, 0, 0, 0, false, 0, 0, new[] { why });

        /// <summary>Every check with its value, weight and share of the score, for the UI (2026-10-18). Empty when unusable.</summary>
        public IReadOnlyList<ScoreCheck> Checks { get; init; } = Array.Empty<ScoreCheck>();
    }

    /// <summary>One check of an <see cref="ExtractionScore"/>.</summary>
    /// <param name="Check">What was checked.</param>
    /// <param name="Value">0–1 (0.5 when the page gave nothing to check against).</param>
    /// <param name="Weight">Its weight (<see cref="ExtractionScoreWeights"/>); 0 = reported only.</param>
    /// <param name="Contribution">Weight × value ÷ the total weight: the contributions add up to the score.</param>
    /// <param name="Detail">The figures compared, in words.</param>
    public sealed record ScoreCheck(string Check, double Value, double Weight, double Contribution, string Detail);

    /// <summary>
    /// Scores what a template read from a PDF against what auto-detect reads on the same page, plus the invoice's own
    /// sums and ABN. No template knowledge and no PDF library: core logic, the same for any library.
    /// </summary>
    public static class ExtractionScorer
    {
        /// <summary>Relative tolerance for an amount check, with a floor of 2 cents.</summary>
        private const double Tolerance = 0.01;

        public static ExtractionScore Score(IReadOnlyList<InvoiceCTB> invoices, string? expectedAbn, PageEvidence page,
            ExtractionScoreWeights? weights = null)
        {
            weights ??= ExtractionScoreWeights.Default;
            var notes = new List<string>();
            int lines = invoices.Sum(i => i.InvoiceDetails?.Count ?? 0);
            if (invoices.Count == 0 || lines == 0)
                return ExtractionScore.Unusable(invoices.Count == 0 ? "The template read no invoice." : "The template read no line items.");

            // Line count against the page, both ways: missing lines and extra lines both mean the wrong rows.
            double lineCount = page.DetectorLines <= 0 ? 0.5 : (double)Math.Min(lines, page.DetectorLines) / Math.Max(lines, page.DetectorLines);
            if (page.DetectorLines > 0 && lines != page.DetectorLines) notes.Add($"The template read {lines} line(s); the page shows {page.DetectorLines}.");

            // The total against the page's total. A multi-invoice PDF passes when any of its invoices matches.
            double pageTotal = page.Total == null ? 0.5 : invoices.Any(i => Close(i.TotalAmount, page.Total.Value)) ? 1 : 0;
            if (pageTotal == 0) notes.Add($"The total read ({string.Join(", ", invoices.Select(i => i.TotalAmount))}) is not the page's ({page.Total}).");

            string? pageNumber = Clean(page.InvoiceNumber);
            double invoiceNumber = pageNumber == null ? 0.5 : invoices.Any(i => Clean(i.InvoiceNumber) == pageNumber) ? 1 : 0;
            if (invoiceNumber == 0) notes.Add("The invoice number read is not the page's.");

            // The invoice's own sums, per invoice.
            var sumChecks = new List<double>();
            foreach (var invoice in invoices)
            {
                int passed = 0, available = 0;
                double exLines = invoice.InvoiceDetails.Sum(d => d.TaxExclusiveTotal != 0 ? d.TaxExclusiveTotal : d.SubTotal);
                double incLines = invoice.InvoiceDetails.Sum(d => d.TaxInclusiveTotal);
                if (invoice.TotalLines != 0) { available++; if (Close(exLines, invoice.TotalLines) || Close(incLines, invoice.TotalLines)) passed++; }
                if (invoice.TotalAmount != 0 && invoice.TotalLines != 0)
                {
                    available++;
                    double extras = invoice.TaxExclusiveFreight + invoice.TotalTax - invoice.TotalDiscount;
                    if (Close(invoice.TotalLines + invoice.TotalTax, invoice.TotalAmount) || Close(invoice.TotalLines + extras, invoice.TotalAmount)
                        || Close(invoice.TotalLines, invoice.TotalAmount)) passed++;
                }
                if (invoice.TotalAmount != 0) { available++; if (Close(incLines, invoice.TotalAmount) || Close(exLines + invoice.TotalTax, invoice.TotalAmount)) passed++; }
                sumChecks.Add(available == 0 ? 0 : (double)passed / available);
            }
            double sums = sumChecks.Average();
            if (sums < 1) notes.Add($"The invoice's own sums agree on {sums:P0} of the checks.");

            string? expected = Digits(expectedAbn);
            bool abnMatches = expected != null && invoices.Any(i => Digits(i.SupplierABN) == expected);
            if (expected != null && !abnMatches) notes.Add("The ABN the template read is not the candidate's.");

            // Reported only (weight 0 by default): the engine recalculates line totals and nearly always reads a header.
            int checkable = 0, multiplied = 0;
            foreach (var d in invoices.SelectMany(i => i.InvoiceDetails))
            {
                bool exCheckable = d.Quantity != 0 && d.TaxExclusiveUnitPrice != 0 && (d.TaxExclusiveTotal != 0 || d.SubTotal != 0);
                bool incCheckable = d.Quantity != 0 && d.TaxInclusiveUnitPrice != 0 && d.TaxInclusiveTotal != 0;
                if (!exCheckable && !incCheckable) continue;
                checkable++;
                if ((exCheckable && (Close(d.Quantity * d.TaxExclusiveUnitPrice, d.TaxExclusiveTotal) || Close(d.Quantity * d.TaxExclusiveUnitPrice, d.SubTotal)))
                    || (incCheckable && Close(d.Quantity * d.TaxInclusiveUnitPrice, d.TaxInclusiveTotal))) multiplied++;
            }
            double rows = checkable == 0 ? 0.5 : (double)multiplied / checkable;
            double header = invoices.Average(i =>
                ((string.IsNullOrWhiteSpace(i.InvoiceNumber) ? 0 : 1) + (i.InvoiceDate == default ? 0 : 1) + (i.TotalAmount == 0 ? 0 : 1)) / 3.0);

            double abn = expected == null ? 0.5 : abnMatches ? 1 : 0;
            double weighted = weights.LineCount * lineCount + weights.PageTotal * pageTotal + weights.InvoiceNumber * invoiceNumber
                              + weights.Sums * sums + weights.Abn * abn
                              + weights.RowArithmetic * rows + weights.HeaderFields * header;
            double totalWeight = weights.LineCount + weights.PageTotal + weights.InvoiceNumber + weights.Sums + weights.Abn + weights.RowArithmetic + weights.HeaderFields;
            ScoreCheck Check(string name, double value, double weight, string detail) => new(name, value, weight, weight * value / totalWeight, detail);
            var checks = new List<ScoreCheck>
            {
                Check("Line count vs page", lineCount, weights.LineCount, page.DetectorLines <= 0
                    ? $"Read {lines} line(s); auto-detect found no table to compare with."
                    : $"Read {lines} line(s); the page shows {page.DetectorLines} (smaller ÷ larger)."),
                Check("Total vs page", pageTotal, weights.PageTotal, page.Total == null
                    ? "Auto-detect read no total on the page."
                    : $"Read {string.Join(", ", invoices.Select(i => i.TotalAmount))}; the page shows {page.Total}."),
                Check("Invoice number vs page", invoiceNumber, weights.InvoiceNumber, pageNumber == null
                    ? "Auto-detect read no invoice number on the page."
                    : $"Read {string.Join(", ", invoices.Select(i => i.InvoiceNumber))}; the page shows {page.InvoiceNumber}."),
                Check("Own sums", sums, weights.Sums, "Lines vs subtotal, subtotal + tax (and freight, discount) vs total, lines vs total: the share that agree."),
                Check("ABN", abn, weights.Abn, expected == null
                    ? "No ABN to compare with."
                    : abnMatches ? $"Read the candidate's ABN {expected}." : $"Did not read the candidate's ABN {expected}."),
                Check("Row arithmetic", rows, weights.RowArithmetic, checkable == 0
                    ? "No line with quantity, unit price and total to check."
                    : $"{multiplied} of {checkable} line(s): quantity × unit price = line total."),
                Check("Header fields read", header, weights.HeaderFields, "Invoice number, date and total: the share read."),
            };
            return new ExtractionScore(Math.Round(weighted / totalWeight, 4), true, lines, page.DetectorLines,
                lineCount, pageTotal, invoiceNumber, sums, abnMatches, rows, header, notes) { Checks = checks };
        }

        private static bool Close(double a, double b) => Math.Abs(a - b) <= Math.Max(0.02, Tolerance * Math.Max(Math.Abs(a), Math.Abs(b)));

        private static string? Clean(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string s = new string(text.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
            return s.Length == 0 ? null : s;
        }

        private static string? Digits(string? abn)
        {
            if (string.IsNullOrWhiteSpace(abn)) return null;
            string digits = new string(abn.Where(char.IsDigit).ToArray());
            return digits.Length == 0 ? null : digits;
        }
    }
}
