using System.Text.Json.Serialization;

namespace DocumentExtraction.Domain.Documents
{
    [JsonConverter(typeof(JsonStringEnumConverter<LineKind>))]
    public enum LineKind { Goods, Service, Usage, Fee, Freight, Discount }

    public sealed record AppliedTax(string Code, decimal? RatePercent, decimal? Amount, bool IsInclusive, bool IsExcise = false);

    /// <summary>One tax rate of a document: what it applies to and what it comes to.</summary>
    /// <param name="TaxableBase">Null when only the tax was printed.</param>
    /// <param name="TaxAmount">Null when only the base was printed.</param>
    /// <param name="BaseIncludesTax">Null when the page does not say.</param>
    public sealed record TaxSubtotal(string Code, decimal RatePercent, decimal? TaxableBase, decimal? TaxAmount, bool? BaseIncludesTax = null);

    /// <summary>The totals as printed. Null means not read, which is not the same as a printed zero.</summary>
    public sealed record PrintedTotals(
        Extracted<decimal>? SubTotal = null,
        Extracted<decimal>? TotalTax = null,
        Extracted<decimal>? TotalDiscount = null,
        Extracted<decimal>? Freight = null,
        Extracted<decimal>? AdditionalFees = null,
        Extracted<decimal>? GrandTotal = null);

    public sealed record DocumentLine
    {
        public LineKind Kind { get; init; } = LineKind.Goods;
        public Extracted<string>? ItemCode { get; init; }
        public Extracted<string>? Description { get; init; }
        public Extracted<decimal>? Quantity { get; init; }
        public string? UnitOfMeasure { get; init; }
        public Extracted<decimal>? UnitPrice { get; init; }
        public Extracted<decimal>? Discount { get; init; }
        public bool DiscountIsPercentage { get; init; }
        public Extracted<decimal>? LineTotal { get; init; }
        public ServicePeriod? Period { get; init; }
        /// <summary>True taxed, false tax-free, null when the page does not tell.</summary>
        public bool? HasTax { get; init; }
        public IReadOnlyList<AppliedTax> Taxes { get; init; } = Array.Empty<AppliedTax>();
        /// <summary>The tax cells as printed ("GST", "10%", "*").</summary>
        public IReadOnlyList<string> RawIndicators { get; init; } = Array.Empty<string>();
    }

    /// <summary>An invoice or a credit note.</summary>
    public sealed record TransactionDocument : ExtractedDocument
    {
        public Extracted<string>? Number { get; init; }
        public Extracted<DateOnly>? IssueDate { get; init; }
        public Extracted<DateOnly>? DueDate { get; init; }
        public string? ReferenceNumber { get; init; }
        public string? PurchaseOrderNumber { get; init; }
        public ServicePeriod? Period { get; init; }
        public bool? PrintedPricesTaxInclusive { get; init; }
        public IReadOnlyList<DocumentLine> Lines { get; init; } = Array.Empty<DocumentLine>();
        public IReadOnlyList<TaxSubtotal> TaxSubtotals { get; init; } = Array.Empty<TaxSubtotal>();
        public PrintedTotals Totals { get; init; } = new();
    }
}
