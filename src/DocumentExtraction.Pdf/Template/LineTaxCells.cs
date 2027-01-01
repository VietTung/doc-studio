namespace DocumentExtraction.Pdf.Template
{
    /// <summary>
    /// A line item's tax and special-tax cells as the engine read them (null = the template has no such column).
    /// <paramref name="SpecialTaxKeyword"/> is the header of the extra-amount column: the engine's one such section holds
    /// either WET or an additional fee, and the header tells which. <paramref name="LineTotalInclusive"/> is a printed
    /// tax-inclusive line total (auto-extract's detector reads one; the engine has no such section): with the other
    /// printed figures it tells how WET and GST sit on the line (<c>ExtractedLineItem.ClassifyByFigures</c>).
    /// <paramref name="Discount"/> / <paramref name="DiscountKeyword"/>: the discount cell and its column header, which tell
    /// a percentage ("5.00%", "Disc %") from an amount ("$5.00"); the bare number alone lost that (2026-10-18).
    /// <paramref name="LineTotal"/>: the printed line total (the engine recomputes its own), which tells whether the discount
    /// is taken off the price or already in it ("Landed Unit Cost" after discount).
    /// <paramref name="AmountOnly"/>: the line prints an amount and no quantity or price.
    /// </summary>
    public sealed record LineTaxCells(string? Tax, string? SpecialTax, string? SpecialTaxKeyword, string? LineTotalInclusive = null,
        string? Discount = null, string? DiscountKeyword = null, string? LineTotal = null, bool AmountOnly = false);
}
