namespace DocumentExtraction.Domain.Documents
{
    /// <summary>One part of an invoice's confidence: what it measured, its 0-1 value, its weight and the points it gave.</summary>
    /// <param name="Part">"Line items", "Tax" or "Rounding".</param>
    /// <param name="Value">0-1: how well this part checked out.</param>
    /// <param name="Weight">Its share of the confidence (0.4, 0.4, 0.2).</param>
    /// <param name="Points">Value x weight: what it added to the confidence.</param>
    /// <param name="Detail">The figures behind the value, in words.</param>
    public sealed record ConfidencePart(string Part, double Value, double Weight, double Points, string Detail);

    /// <summary>An invoice's confidence and how it was reached.</summary>
    public sealed record ConfidenceBreakdown(double Confidence, IReadOnlyList<ConfidencePart> Parts, string Formula);

    /// <summary>A line as recalculated. Its totals are before the line's own discount.</summary>
    /// <param name="AgreesWithPage">False when it contradicts the quantity, price or total printed on the line.</param>
    public sealed record ReconciledLine(string? ItemCode, string? Description, decimal Quantity, decimal UnitPriceTaxExclusive, decimal UnitPriceTaxInclusive,
        decimal DiscountPercent, decimal Tax, decimal TotalTaxExclusive, decimal TotalTaxInclusive, bool AgreesWithPage);

    public sealed record ReconciledTotals(decimal SubTotal, decimal Tax, decimal Discount, decimal Freight, decimal AdditionalFees, decimal GrandTotal);

    /// <summary>What a strategy calculated from a document. The document itself, with its printed figures, stays as it was.</summary>
    /// <param name="SelectedStrategy">Null when none was selected.</param>
    public sealed record ReconciliationResult(string? SelectedStrategy, IReadOnlyList<ReconciledLine> Lines, ReconciledTotals Totals,
        decimal RoundingVariance, ConfidenceBreakdown Confidence);
}
