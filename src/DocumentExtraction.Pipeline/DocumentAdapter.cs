using System.Globalization;
using System.Text.RegularExpressions;
using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Documents;
using DocumentExtraction.Pdf.AutoDetect;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Processing;
using DocumentExtraction.Processing.Core;
using DocumentExtraction.Processing.Pipeline;

namespace DocumentExtraction.Pipeline
{
    /// <summary>Turns what the engine and the calculators return into the document model.</summary>
    public static class DocumentAdapter
    {
        /// <param name="page">
        /// What was detected on the document's own pages. Header figures count as printed only when found there: the
        /// engine puts its own sums in place of figures it did not read.
        /// </param>
        /// <param name="period">The period the document says it covers.</param>
        /// <param name="text">The text of its pages, for the issuer's tax number.</param>
        public static TransactionDocument ToDocument(ExtractedInvoice invoice, AutoDetectResult page, PageRange pages, AutoExtractSource source, ProcessingRegion region,
            ServicePeriod? period = null, string text = "")
        {
            int first = pages.StartPage;
            DetectedHeaderField? Found(HeaderField field) => page.HeaderFields.FirstOrDefault(f => f.Field == field);
            Extracted<T> At<T>(T value, DetectedHeaderField field) =>
                new(value, field.Value, field.PageIndex + 1, new Box(field.Region.X, field.Region.Y, field.Region.Width, field.Region.Height));
            Extracted<decimal>? Amount(HeaderField field) =>
                Found(field) is { } f && ToDecimal(LineItemTableDetector.ParseNumber(f.Value)) is { } value ? At(value, f) : null;
            Extracted<DateOnly>? Date(HeaderField field, DateOnly value) => Found(field) is { } f ? At(value, f) : null;
            // Zero is what the engine returns for "not read" as well as for a printed zero.
            Extracted<decimal>? NonZero(double value, string? raw = null) => value != 0 && ToDecimal(value) is { } v ? new(v, Trimmed(raw), first) : null;
            Extracted<string>? Words(string? value) => Trimmed(value) is { } v ? new(v, v, first) : null;

            var rules = region.Pack.RatesOn(invoice.InvoiceDate == default ? DateOnly.FromDateTime(DateTime.UtcNow) : invoice.InvoiceDate);
            string CodeOf(decimal rate) => rules.FirstOrDefault(r => r.RatePercent == rate && !r.IsExcise)?.Code ?? "TAX";

            var kind = KindOf(page.Kind);
            var readBy = source == AutoExtractSource.Engine ? ExtractionSource.DeterministicEngine : page.Table?.Layout switch
            {
                TableLayout.Transposed => ExtractionSource.DeterministicTransposed,
                TableLayout.ServiceBlock => ExtractionSource.DeterministicService,
                _ => ExtractionSource.DeterministicDetector,
            };
            string quantityHeader = page.Table?.ColumnFor("Quantity")?.Header ?? string.Empty;

            return new TransactionDocument
            {
                Kind = kind,
                Pages = pages,
                Issuer = Issuer(invoice.SupplierName, invoice.SupplierABN, region, text),
                Currency = region.Pack.Currency,
                RegionCode = region.RegionCode,
                Source = readBy,
                Number = Found(HeaderField.InvoiceNumber) is { } number && number.Value == invoice.InvoiceNumber ? At(number.Value, number) : Words(invoice.InvoiceNumber),
                IssueDate = Date(HeaderField.InvoiceDate, invoice.InvoiceDate),
                DueDate = Date(HeaderField.DueDate, invoice.DueDate),
                ReferenceNumber = Trimmed(invoice.ReferenceNumber),
                PurchaseOrderNumber = Trimmed(invoice.OrderReferenceNumber),
                Period = period,
                PrintedPricesTaxInclusive = invoice.IsTaxInclusive,
                TaxSubtotals = page.TaxSummary,
                Totals = new PrintedTotals(
                    SubTotal: Amount(HeaderField.SubTotal),
                    TotalTax: Amount(HeaderField.TotalTax),
                    TotalDiscount: Amount(HeaderField.Discount) is { } discount ? discount with { Value = Math.Abs(discount.Value) } : NonZero(invoice.TotalDiscount),
                    Freight: Amount(HeaderField.Freight) ?? NonZero(invoice.FreightTaxExclusive),
                    GrandTotal: Amount(HeaderField.TotalAmount)),
                Lines = invoice.LineItems.Select(line => new DocumentLine
                {
                    Kind = KindOf(line, quantityHeader, page.Table?.Layout == TableLayout.ServiceBlock),
                    Period = ServicePeriodReader.Find(line.Description, region.Culture),
                    ItemCode = Words(line.ProductCode),
                    Description = Words(line.Description),
                    Quantity = line.AmountOnly ? null : NonZero(line.Quantity),
                    UnitOfMeasure = Trimmed(line.UnitOfMeasure),
                    UnitPrice = line.AmountOnly ? null : NonZero(line.UnitPriceTaxExclusive != 0 ? line.UnitPriceTaxExclusive : line.UnitPriceTaxInclusive),
                    Discount = NonZero(line.Discount, line.DiscountText),
                    DiscountIsPercentage = line.DiscountIsPercentage,
                    // The engine recalculates its own line total; the cell is what is printed.
                    LineTotal = LineItemTableDetector.ParseNumber(line.LineTotalText) is { } printed ? NonZero(printed, line.LineTotalText) : NonZero(line.LineTotal),
                    HasTax = line.HasTax,
                    Taxes = line.TaxRatePercent is { } rate ? new[] { new AppliedTax(CodeOf((decimal)rate), (decimal)rate, null, false) } : Array.Empty<AppliedTax>(),
                    RawIndicators = new[] { line.TaxText, line.SpecialTaxText }.Select(Trimmed).OfType<string>().ToList(),
                }).ToList(),
            };
        }

        public static StatementDocument ToStatement(StatementReading reading, AutoDetectResult page, PageRange pages, ProcessingRegion region, string text = "") => new()
        {
            Kind = DocumentKind.Statement,
            Pages = pages,
            Issuer = Issuer(null, page.HeaderFields.FirstOrDefault(f => f.Field == HeaderField.SupplierAbn)?.Value, region, text),
            Currency = region.Pack.Currency,
            RegionCode = region.RegionCode,
            Source = ExtractionSource.DeterministicStatement,
            AccountNumber = reading.AccountNumber,
            StatementDate = reading.StatementDate,
            Period = reading.Period,
            OpeningBalance = reading.OpeningBalance,
            ClosingBalance = reading.ClosingBalance,
            Aging = reading.Aging,
            Entries = reading.Entries,
        };

        // The detector reads an ABN; any other country's number is found by its own form.
        private static Party Issuer(string? name, string? abn, ProcessingRegion region, string text)
        {
            if (Trimmed(abn) is { } number) return new(Trimmed(name), "ABN", number);
            var found = region.Pack.TaxId?.FindIn(text).ToList();
            var id = found?.FirstOrDefault(m => m.IsVerified) ?? found?.FirstOrDefault();
            return new(Trimmed(name), id == null ? null : region.Pack.TaxId!.Name, id?.Value);
        }

        private const RegexOptions Ignore = RegexOptions.IgnoreCase | RegexOptions.Compiled;
        private static readonly Regex FreightWords = new(@"^(?:freight|delivery|shipping|courier|cartage|postage)\b", Ignore);
        private static readonly Regex FeeWords = new(@"\b(?:fee|surcharge|levy)\b", Ignore);
        private static readonly Regex UsageWords = new(@"\b(?:usage|consumption|kwh|supply charge|meter)\b", Ignore);
        private static readonly Regex UsageUnits = new(@"^(?:kwh|mwh|mj|gj|kl|gb|usage|consumption)\b", Ignore);
        private static readonly Regex TimeUnits = new(@"^(?:hrs?|hours?|days?|weeks?|months?|visits?|sessions?)\b", Ignore);

        // What a line is for, from its unit, the quantity column's header and its words. Goods unless the page says otherwise.
        private static LineKind KindOf(ExtractedLineItem line, string quantityHeader, bool serviceBlock)
        {
            string text = line.Description?.Trim() ?? string.Empty, unit = line.UnitOfMeasure?.Trim() ?? string.Empty;
            if (FreightWords.IsMatch(text)) return LineKind.Freight;
            if (UsageUnits.IsMatch(unit) || UsageUnits.IsMatch(quantityHeader.Trim())) return LineKind.Usage;
            if (TimeUnits.IsMatch(unit) || TimeUnits.IsMatch(quantityHeader.Trim())) return LineKind.Service;
            if (!serviceBlock) return LineKind.Goods;
            return UsageWords.IsMatch(text) ? LineKind.Usage : FeeWords.IsMatch(text) ? LineKind.Fee : LineKind.Service;
        }

        /// <summary>Null when the run returned no invoice.</summary>
        public static ReconciliationResult? ToResult(ProcessingOutcome outcome)
        {
            if (outcome.Invoice is not { } invoice) return null;
            return new ReconciliationResult(
                outcome.Attempts.FirstOrDefault(a => a.Selected)?.ClassName,
                invoice.LineItems.Select(l => new ReconciledLine(l.ProductCode, l.Description, l.Quantity, l.UnitPriceTaxExclusive, l.UnitPriceTaxInclusive,
                    l.Discount, l.Tax, l.LineTotalTaxExclusive, l.LineTotalTaxInclusive, l.IsAccurate)).ToList(),
                new ReconciledTotals(invoice.SubTotal ?? 0, invoice.TotalTax, invoice.TotalDiscount, invoice.Freight, invoice.AdditionalFees, invoice.TotalAmount),
                invoice.RoundingAmount,
                InvoiceConfidence.Explain(invoice))
            {
                TaxSubtotals = invoice.TaxSubtotals,
                TaxRounding = invoice.TaxRounding is { } method ? TaxByRate.Describe(method) : null,
            };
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
