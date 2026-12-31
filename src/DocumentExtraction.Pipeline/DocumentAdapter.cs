using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Documents;
using DocumentExtraction.Pdf.AutoDetect;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Processing;
using DocumentExtraction.Processing.Pipeline;

namespace DocumentExtraction.Pipeline
{
    /// <summary>Turns what the engine and the calculators return into the document model.</summary>
    public static class DocumentAdapter
    {
        /// <param name="page">
        /// What was detected on the document's own first page. Header figures count as printed only when found there: the
        /// engine puts its own sums in place of figures it did not read.
        /// </param>
        public static ExtractedDocument ToDocument(ExtractedInvoice invoice, AutoDetectResult page, PageRange pages, AutoExtractSource source, string regionCode)
        {
            int first = pages.StartPage;
            DetectedHeaderField? Found(HeaderField field) => page.HeaderFields.FirstOrDefault(f => f.Field == field);
            Extracted<T> At<T>(T value, DetectedHeaderField field) =>
                new(value, field.Value, first, new Box(field.Region.X, field.Region.Y, field.Region.Width, field.Region.Height));
            Extracted<decimal>? Amount(HeaderField field) =>
                Found(field) is { } f && ToDecimal(LineItemTableDetector.ParseNumber(f.Value)) is { } value ? At(value, f) : null;
            Extracted<DateOnly>? Date(HeaderField field, DateOnly value) => Found(field) is { } f ? At(value, f) : null;
            // Zero is what the engine returns for "not read" as well as for a printed zero.
            Extracted<decimal>? NonZero(double value, string? raw = null) => value != 0 && ToDecimal(value) is { } v ? new(v, Trimmed(raw), first) : null;
            Extracted<string>? Words(string? value) => Trimmed(value) is { } v ? new(v, v, first) : null;

            var kind = KindOf(page.Kind);
            var readBy = source == AutoExtractSource.Engine ? ExtractionSource.DeterministicEngine : ExtractionSource.DeterministicDetector;
            string? taxId = Trimmed(invoice.SupplierABN);
            var issuer = new Party(Trimmed(invoice.SupplierName), taxId == null ? null : "ABN", taxId);

            if (kind == DocumentKind.Statement)
                return new StatementDocument
                {
                    Kind = kind,
                    Pages = pages,
                    Issuer = issuer,
                    RegionCode = regionCode,
                    Source = readBy,
                    StatementDate = Date(HeaderField.InvoiceDate, invoice.InvoiceDate),
                    ClosingBalance = Amount(HeaderField.TotalAmount),
                };

            return new TransactionDocument
            {
                Kind = kind,
                Pages = pages,
                Issuer = issuer,
                RegionCode = regionCode,
                Source = readBy,
                Number = Found(HeaderField.InvoiceNumber) is { } number && number.Value == invoice.InvoiceNumber ? At(number.Value, number) : Words(invoice.InvoiceNumber),
                IssueDate = Date(HeaderField.InvoiceDate, invoice.InvoiceDate),
                DueDate = Date(HeaderField.DueDate, invoice.DueDate),
                ReferenceNumber = Trimmed(invoice.ReferenceNumber),
                PurchaseOrderNumber = Trimmed(invoice.OrderReferenceNumber),
                PrintedPricesTaxInclusive = invoice.IsTaxInclusive,
                Totals = new PrintedTotals(
                    SubTotal: Amount(HeaderField.SubTotal),
                    TotalTax: Amount(HeaderField.TotalTax),
                    TotalDiscount: NonZero(invoice.TotalDiscount),
                    Freight: NonZero(invoice.FreightTaxExclusive),
                    GrandTotal: Amount(HeaderField.TotalAmount)),
                Lines = invoice.LineItems.Select(line => new DocumentLine
                {
                    ItemCode = Words(line.ProductCode),
                    Description = Words(line.Description),
                    Quantity = NonZero(line.Quantity),
                    UnitOfMeasure = Trimmed(line.UnitOfMeasure),
                    UnitPrice = NonZero(line.UnitPriceTaxExclusive != 0 ? line.UnitPriceTaxExclusive : line.UnitPriceTaxInclusive),
                    Discount = NonZero(line.Discount, line.DiscountText),
                    DiscountIsPercentage = line.DiscountIsPercentage,
                    // The engine recalculates its own line total; the cell is what is printed.
                    LineTotal = LineItemTableDetector.ParseNumber(line.LineTotalText) is { } printed ? NonZero(printed, line.LineTotalText) : NonZero(line.LineTotal),
                    HasTax = line.HasTax,
                    RawIndicators = new[] { line.TaxText, line.SpecialTaxText }.Select(Trimmed).OfType<string>().ToList(),
                }).ToList(),
            };
        }

        /// <summary>Null when the run returned no invoice.</summary>
        public static ReconciliationResult? ToResult(ProcessingOutcome outcome)
        {
            if (outcome.Invoice is not { } invoice) return null;
            static decimal D(double value) => ToDecimal(value) ?? 0;
            return new ReconciliationResult(
                outcome.Attempts.FirstOrDefault(a => a.Selected)?.ClassName,
                invoice.LineItems.Select(l => new ReconciledLine(l.ProductCode, l.Description, D(l.Quantity), D(l.UnitPriceTaxExclusive), D(l.UnitPriceTaxInclusive),
                    D(l.Discount), D(l.Tax), D(l.LineTotalTaxExclusive), D(l.LineTotalTaxInclusive), l.IsAccurate)).ToList(),
                new ReconciledTotals(D(invoice.SubTotal ?? 0), D(invoice.TotalTax), D(invoice.TotalDiscount), D(invoice.Freight), D(invoice.AdditionalFees), D(invoice.TotalAmount)),
                // A rounding that is no number must not pass for a balanced invoice.
                ToDecimal(invoice.RoundingAmount) ?? decimal.MaxValue,
                InvoiceConfidence.Explain(invoice));
        }

        public static DocumentKind KindOf(PdfDocumentType kind) => kind switch
        {
            PdfDocumentType.INVOICE => DocumentKind.Invoice,
            PdfDocumentType.CREDIT_NOTE => DocumentKind.CreditNote,
            PdfDocumentType.STATEMENT => DocumentKind.Statement,
            _ => DocumentKind.Unknown,
        };

        private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

        private static decimal? ToDecimal(double? value) =>
            value is { } v && double.IsFinite(v) && Math.Abs(v) < 1e27 ? (decimal)v : null;
    }
}
