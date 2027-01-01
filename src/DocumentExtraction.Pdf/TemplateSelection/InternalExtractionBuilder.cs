using DocumentExtraction.Pdf.AutoDetect;
using DocumentExtraction.Pdf.Template;
using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Documents;
using DocumentExtraction.Domain.Regions;
using DocumentExtraction.Domain.Shared.DataTransfer;

namespace DocumentExtraction.Pdf.TemplateSelection
{
    /// <summary>
    /// The engine's result (<see cref="InvoiceCTB"/>, its native output) as the internal extraction shape,
    /// <see cref="ExtractedInvoice"/>: the same figures, plus each line's tax flags read from its tax and WET cells
    /// (<see cref="LineTaxCells"/>) with the rules the AI path uses.
    /// </summary>
    public static class InternalExtractionBuilder
    {
        /// <param name="cells">The lines' cells by line UID; a line without an entry had no tax column (flags unknown).</param>
        /// <param name="taxRate">The rate the document was read with, as a fraction: what a line's printed tax is compared with.</param>
        /// <param name="pack">The document's country; null is the Australian reading, without rates on the lines.</param>
        /// <param name="taxSummary">The tax per rate printed under the lines.</param>
        public static List<ExtractedInvoice> From(IEnumerable<InvoiceCTB> invoices, IReadOnlyDictionary<Guid, LineTaxCells>? cells, double taxRate = 0.10,
            IRegionPack? pack = null, IReadOnlyList<TaxSubtotal>? taxSummary = null)
        {
            var list = new List<ExtractedInvoice>();
            foreach (var ctb in invoices)
            {
                var invoice = new ExtractedInvoice
                {
                    DocType = string.IsNullOrWhiteSpace(ctb.DocumentType) ? "INVOICE" : ctb.DocumentType!,
                    SupplierABN = ctb.SupplierABN ?? string.Empty,
                    SupplierName = ctb.SupplierName,
                    InvoiceNumber = ctb.InvoiceNumber ?? string.Empty,
                    ReferenceNumber = ctb.ReferenceNumber,
                    OrderReferenceNumber = ctb.OrderReferenceNumber,
                    InvoiceDate = ctb.InvoiceDate,
                    DueDate = ctb.PromisedDate,
                    SubTotal = ctb.TotalLines,
                    TotalTax = ctb.TotalTax,
                    TotalAmount = ctb.TotalAmount,
                    TotalDiscount = ctb.TotalDiscount,
                    FreightTaxExclusive = ctb.TaxExclusiveFreight,
                    FreightTaxInclusive = ctb.TaxInclusiveFreight,
                    IsTaxInclusive = ctb.IsTaxInclusive,
                    DecimalPoint = ctb.DecimalPoint,
                    DecimalPointQuantity = ctb.DecimalPointQuantity,
                    DecimalPointUnitPrice = ctb.DecimalPointUnitPrice,
                    DecimalPointDiscount = ctb.DecimalPointDiscount,
                    DecimalPointSubtotal = ctb.DecimalPointSubtotal,
                    DecimalPointTax = ctb.DecimalPointTax,
                    PageIndex = int.TryParse(ctb.ImageFilePath, out int page) ? page : 0,
                };
                var date = ctb.InvoiceDate == default ? DateOnly.FromDateTime(DateTime.UtcNow) : ctb.InvoiceDate;
                var rates = pack is { TaxesByRate: true } ? pack.RatesOn(date) : null;
                if (taxSummary is { Count: > 0 }) invoice.TaxSubtotals = taxSummary.ToList();
                foreach (var detail in ctb.InvoiceDetails ?? new List<InvoiceDetail>())
                {
                    var line = new ExtractedLineItem
                    {
                        ProductCode = detail.ItemNumber,
                        Description = detail.Description,
                        BrandName = detail.BrandName,
                        UnitOfMeasure = detail.Unit,
                        Quantity = detail.Quantity,
                        UnitPriceTaxExclusive = detail.TaxExclusiveUnitPrice,
                        UnitPriceTaxInclusive = detail.TaxInclusiveUnitPrice,
                        Discount = detail.DiscountPercentage,
                        LineTotal = detail.SubTotal,
                        LineTotalTaxExclusive = detail.TaxExclusiveTotal,
                        LineTotalTaxInclusive = detail.TaxInclusiveTotal,
                        Tax = detail.TaxBasisAmount,
                    };
                    var c = cells?.GetValueOrDefault(detail.UID);
                    if (c != null)
                    {
                        line.ReadTaxCells(c.Tax, c.SpecialTax, c.SpecialTaxKeyword);
                        line.LineTotalInclusiveText = c.LineTotalInclusive;
                        line.DiscountText = c.Discount;
                        line.DiscountKeyword = c.DiscountKeyword;
                        line.LineTotalText = c.LineTotal;
                        line.AmountOnly = c.AmountOnly;
                        line.PrintedLineTotal = LineItemTableDetector.ParseNumber(c.LineTotal);
                    }
                    // The one flag the native output has, when something set it and the line has no cells to read instead.
                    if (detail.IsGSTFree && (c is null or { Tax: null, SpecialTax: null, Discount: null })) line.HasTax = false;
                    if (rates != null && LineTaxRate.Read(c?.Tax, line.Description, c?.LineTotal, rates) is { } own)
                    {
                        line.TaxRatePercent = own;
                        line.HasTax = own > 0;
                    }
                    line.ReadDiscountKind(taxRate);
                    // With no quantity the engine makes the total 0 as well, and the line would be left out of the review.
                    if (line.DiscountKindUnknown && line.LineTotal == 0) line.LineTotal = line.PrintedLineTotal ?? 0;
                    invoice.LineItems.Add(line);
                }
                invoice.ClassifyLines(taxRate, pack == null ? 0.29 : (double)pack.ExciseRateOn(date) / 100);
                list.Add(invoice);
            }
            return list;
        }
    }
}
