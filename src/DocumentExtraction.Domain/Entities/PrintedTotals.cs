namespace DocumentExtraction.Domain.Entities
{
    /// <summary>
    /// The invoice's own totals as extraction read them, kept unchanged while the strategies overwrite the invoice's
    /// figures with recalculated ones. A result is checked against these, never against itself. 0 means printed as zero
    /// or not read: extraction does not tell the two apart.
    /// </summary>
    /// <param name="IsTaxInclusive">Whether the printed line figures were read as including tax.</param>
    public sealed record PrintedTotals(double SubTotal, double TotalTax, double TotalAmount, bool IsTaxInclusive)
    {
        public static PrintedTotals From(Invoice invoice) =>
            new(invoice.SubTotal ?? 0, invoice.TotalTax, invoice.TotalAmount, invoice.IsSubtotalTaxInclusive);
    }
}
