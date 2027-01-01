namespace DocumentExtraction.Domain.Entities
{
    /// <summary>One line's own figures as extraction read them. A quantity or price of 0 was not read; the total is null then.</summary>
    /// <param name="HasDiscount">The line prints a discount. The engine also makes one up when a total is lower than quantity x price.</param>
    /// <param name="DiscountKindUnknown">The discount is a percentage or an amount, and nothing on the line tells which.</param>
    /// <param name="AmountOnly">The line prints an amount alone, so nothing on it confirms the amount.</param>
    public sealed record PrintedLine(decimal Quantity, decimal UnitPrice, decimal? LineTotal, bool HasDiscount, bool DiscountKindUnknown = false, bool AmountOnly = false);

    /// <summary>
    /// The invoice's own totals as extraction read them, kept unchanged while the strategies overwrite the invoice's
    /// figures with recalculated ones. A result is checked against these, never against itself. 0 means printed as zero
    /// or not read: extraction does not tell the two apart.
    /// </summary>
    /// <param name="IsTaxInclusive">Whether the printed line figures were read as including tax.</param>
    public sealed record PrintedTotals(decimal SubTotal, decimal TotalTax, decimal TotalAmount, bool IsTaxInclusive)
    {
        public static PrintedTotals From(Invoice invoice) =>
            new(invoice.SubTotal ?? 0, invoice.TotalTax, invoice.TotalAmount, invoice.IsSubtotalTaxInclusive);
    }
}
