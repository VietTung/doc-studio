using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Helpers;

namespace DocumentExtraction.Domain.Mapping
{
    /// <summary>
    /// Builds the per-invoice <see cref="FieldSpec"/> set the column→field assignment (see
    /// docs/mapping-layer-separation.md) consumes, folding in the per-supplier <see cref="SupplierFieldMapper"/>
    /// column overrides.
    ///
    /// This centralises the clear-global-then-add override logic that <see cref="InvoiceMapper"/> and
    /// <see cref="LineItemMapper"/> currently duplicate inline against bare keyword lists. Because
    /// <see cref="FieldSpec.Keywords"/> is immutable and <see cref="FieldSpecCatalog"/> is shared/static, the override
    /// is applied to per-instance copies via <see cref="FieldSpec.WithKeywords"/> - the catalog is never mutated.
    ///
    /// Behaviour parity with the mappers: for a field every supplier defines, the global keywords are dropped and only
    /// the supplier keywords are used; otherwise the globals are kept and any supplier keywords are added on top. When
    /// no supplier mappers are supplied the shared catalog specs are returned unchanged.
    /// </summary>
    public static class FieldSpecSetBuilder
    {
        // (catalog field name -> the supplier-mapper column that overrides it). Only fields the mappers expose an
        // override for appear here; every other catalog field passes through with its global keywords.
        private static readonly (string FieldName, Func<SupplierFieldMapper, string?> Selector)[] LineOverrides =
        {
            (FieldSpecCatalog.Line.ProductCode.Name, m => m.ProductCode),
            (FieldSpecCatalog.Line.Quantity.Name, m => m.Quantity),
            (FieldSpecCatalog.Line.UnitPrice.Name, m => m.UnitPrice),
            (FieldSpecCatalog.Line.Description.Name, m => m.Description),
            (FieldSpecCatalog.Line.AdditionalFees.Name, m => m.LineItemAdditionalFees),
            (FieldSpecCatalog.Line.Freight.Name, m => m.LineItemFreight),
            (FieldSpecCatalog.Line.Brand.Name, m => m.Brand),
            (FieldSpecCatalog.Line.Measurement.Name, m => m.Measurement),
            (FieldSpecCatalog.Line.Category.Name, m => m.Category),
            (FieldSpecCatalog.Line.LineTotal.Name, m => m.LineTotal),
            (FieldSpecCatalog.Line.Discount.Name, m => m.LineItemDiscount),
            (FieldSpecCatalog.Line.Tax.Name, m => m.LineItemTax),
            (FieldSpecCatalog.Line.WeightOrVolume.Name, m => m.WeightOrVolume),
            (FieldSpecCatalog.Line.SpecialTax.Name, m => m.LineItemSpecialTax),
        };

        private static readonly (string FieldName, Func<SupplierFieldMapper, string?> Selector)[] SummaryOverrides =
        {
            (FieldSpecCatalog.Summary.InvoiceNumber.Name, m => m.InvoiceNumber),
            (FieldSpecCatalog.Summary.SupplierName.Name, m => m.SupplierName),
            (FieldSpecCatalog.Summary.SupplierAddress.Name, m => m.SupplierAddress),
            (FieldSpecCatalog.Summary.SubTotal.Name, m => m.SubTotal),
            (FieldSpecCatalog.Summary.Total.Name, m => m.Total),
            (FieldSpecCatalog.Summary.Freight.Name, m => m.InvoiceFreight),
            (FieldSpecCatalog.Summary.AdditionalFees.Name, m => m.InvoiceAdditionalFees),
            (FieldSpecCatalog.Summary.TotalDiscount.Name, m => m.InvoiceDiscount),
            (FieldSpecCatalog.Summary.Bsb.Name, m => m.BSB),
            (FieldSpecCatalog.Summary.AccountNumber.Name, m => m.AccountNumber),
            (FieldSpecCatalog.Summary.Tax.Name, m => m.InvoiceTax),
            (FieldSpecCatalog.Summary.SpecialTax.Name, m => m.InvoiceSpecialTax),
        };

        /// <summary>Invoice-summary-scope specs with supplier overrides folded in.</summary>
        public static IReadOnlyList<FieldSpec> BuildSummaryFields(IEnumerable<SupplierFieldMapper> supplierFieldMappers)
            => Build(FieldSpecCatalog.InvoiceFields, SummaryOverrides, supplierFieldMappers);

        /// <summary>Line-item-scope specs with supplier overrides folded in.</summary>
        public static IReadOnlyList<FieldSpec> BuildLineFields(IEnumerable<SupplierFieldMapper> supplierFieldMappers)
            => Build(FieldSpecCatalog.LineItemFields, LineOverrides, supplierFieldMappers);

        private static IReadOnlyList<FieldSpec> Build(
            IReadOnlyList<FieldSpec> catalog,
            (string FieldName, Func<SupplierFieldMapper, string?> Selector)[] overrides,
            IEnumerable<SupplierFieldMapper> supplierFieldMappers)
        {
            var mappers = supplierFieldMappers as IReadOnlyList<SupplierFieldMapper> ?? supplierFieldMappers?.ToList();
            if (mappers is null || mappers.Count == 0)
            {
                return catalog; // no overrides -> the shared catalog specs, unchanged
            }

            var overrideByName = overrides.ToDictionary(o => o.FieldName, o => o.Selector, StringComparer.OrdinalIgnoreCase);
            var result = new List<FieldSpec>(catalog.Count);
            foreach (var spec in catalog)
            {
                result.Add(overrideByName.TryGetValue(spec.Name, out var selector)
                    ? ApplyOverride(spec, selector, mappers)
                    : spec);
            }
            return result;
        }

        private static FieldSpec ApplyOverride(
            FieldSpec spec,
            Func<SupplierFieldMapper, string?> selector,
            IReadOnlyList<SupplierFieldMapper> mappers)
        {
            // If every supplier defines this column, drop the global keyword set and use only the supplier's;
            // otherwise keep the globals and add the supplier keywords from the mappers that define it.
            bool allDefine = mappers.All(m => !string.IsNullOrWhiteSpace(selector(m)));
            var keywords = allDefine ? new List<string>() : new List<string>(spec.Keywords);
            foreach (var mapper in mappers)
            {
                var value = selector(mapper);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    ValueParser.AddNamesToList(value!, keywords);
                }
            }
            return spec.WithKeywords(keywords);
        }
    }
}
