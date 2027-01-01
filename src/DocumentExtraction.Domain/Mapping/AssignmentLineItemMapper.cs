using System.Globalization;
using System.Text.Json;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.DataTransfer;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Domain.Shared.Utilities.Library;

namespace DocumentExtraction.Domain.Mapping
{
    /// <summary>
    /// Assignment-based counterpart to <see cref="LineItemMapper"/> (Phase 3 of the mapper wiring, see
    /// docs/mapping-layer-separation.md). Instead of the field-first greedy fetch, it flattens the line JSON to a
    /// column dictionary (<see cref="JsonColumnFlattener"/>), resolves a deterministic one-to-one column→field
    /// assignment (<see cref="ColumnAssigner"/> over the supplier-aware <see cref="FieldSpecSetBuilder"/> set), and
    /// dispatches each winning pairing to the same domain coercions the greedy mapper used.
    ///
    /// NOT yet wired into the pipeline (that is Phase 4, behind a flag). Runs in parallel to <see cref="LineItemMapper"/>
    /// so the two can be compared on historical invoices.
    ///
    /// Known, intended parity divergences vs the greedy mapper (all surfaced/measured by the replay harness):
    ///  - match looseness: the greedy fetch matched a column only when its normalised name EXACTLY equalled a keyword
    ///    (string.Compare == 0); the assigner uses ColumnMatcher (exact > contains > opt-in fuzzy), so it maps headers
    ///    the greedy fetch left unmapped;
    ///  - one-to-one assignment: a header feeds only its best-scoring field, so two fields can no longer both claim one
    ///    column, and multiple additional-fee columns no longer stack (the greedy fetch accumulated them);
    ///  - value-validation gating: a column whose value fails its field's expected pattern is left unmapped, where the
    ///    greedy fetch would have mapped it (numeric fields to 0, the SectionDetail with a 0 value).
    ///
    /// The value-coercion helpers below are lifted verbatim from <see cref="LineItemMapper"/>; they are duplicated only
    /// for the parallel-run window and are removed together with the greedy mapper in the retire step (Phase 6).
    /// </summary>
    public sealed class AssignmentLineItemMapper
    {
        private readonly LineItem _item = new();

        public static LineItem From(string jsonString, IEnumerable<SupplierFieldMapper> supplierFieldMappers, bool enableFuzzy = false, LogHelper? log = null)
            => new AssignmentLineItemMapper().Map(jsonString, supplierFieldMappers, enableFuzzy, log);

        /// <param name="log">Optional match-report sink; when supplied, the line's column→field grades are logged at
        /// info level (contested collisions as warnings) at the logger's current indent. Null = no logging.</param>
        public LineItem Map(string jsonString, IEnumerable<SupplierFieldMapper> supplierFieldMappers, bool enableFuzzy = false, LogHelper? log = null)
        {
            _item.Indicators = new List<string>();

            FlattenedJson flat = JsonColumnFlattener.Flatten(jsonString, JsonColumnFlattener.NoDetailKeywords);
            IReadOnlyList<FieldSpec> fields = FieldSpecSetBuilder.BuildLineFields(supplierFieldMappers);
            AssignmentResult assignment = ColumnAssigner.Assign(flat.Columns, fields, enableFuzzy);

            foreach (ColumnFieldAssignment a in assignment.Assignments)
            {
                ApplyField(a.Field.Name, a.Column, flat.Columns[a.Column]);
            }

            if (log != null)
            {
                MappingMatchLog.Write(log, assignment);
            }

            // Indicators can arrive as a JSON array (the greedy mapper's GetEnumerable handled that shape); arrays are
            // set aside by the flattener, so apply an array-shaped indicators column here.
            ApplyIndicatorArrays(flat.ArrayColumns, fields);

            return _item;
        }

        private void ApplyField(string fieldName, string column, string? rawValue)
        {
            switch (fieldName)
            {
                case "Quantity": _item.SectionQuantity = MakeSection(column, rawValue); break;
                case "ProductCode": _item.ProductCode = rawValue; break;
                case "Description": _item.Description = rawValue; break;
                case "LineItemAdditionalFees": _item.SectionAdditionalFee = UpdateAdditionalFee(MakeSection(column, rawValue)); break;
                case "UnitPrice": _item.UnitPrice = GetDecimal(rawValue); break;
                case "UnitPriceIncludingGst": _item.UnitPriceTaxInclusive = GetDecimal(rawValue); break;
                case "UnitPriceExcludingGst": _item.UnitPriceTaxExclusive = GetDecimal(rawValue); break;
                case "Discount": _item.SectionDiscount = MakeSection(column, rawValue); break;
                case "LineTotal": _item.LineTotal = GetDecimal(rawValue); break;
                case "LineTotalIncludingGst": _item.LineTotalTaxInclusive = GetDecimal(rawValue); break;
                case "LineTotalExcludingGst": _item.LineTotalTaxExclusive = GetDecimal(rawValue); break;
                case "LineItemTax": _item.Tax = GetTax(rawValue); break;
                case "LineItemSpecialTax": _item.SpecialTax = GetSpecialTax(rawValue); break;
                case "LineItemFreight": _item.Freight = GetDecimal(rawValue); break;
                case "Brand": _item.BrandName = rawValue; break;
                case "Measurement": _item.UnitOfMeasure = rawValue; break;
                case "Category": _item.Category = rawValue; break;
                case "UnitPack": _item.UnitPack = rawValue; break;
                case "Indicators": _item.Indicators = SplitIndicators(rawValue); break;
                case "WeightOrVolume": _item.WeightOrVolume = GetWeightOrVolume(rawValue); break;
            }
        }

        private void ApplyIndicatorArrays(IReadOnlyList<KeyValuePair<string, JsonElement>> arrayColumns, IReadOnlyList<FieldSpec> fields)
        {
            var indicatorKeywords = fields.First(f => string.Equals(f.Name, "Indicators", StringComparison.OrdinalIgnoreCase)).Keywords;
            foreach (var entry in arrayColumns)
            {
                if (entry.Value.ValueKind == JsonValueKind.Array
                    && indicatorKeywords.Any(k => string.Equals(k, entry.Key, StringComparison.OrdinalIgnoreCase)))
                {
                    _item.Indicators = entry.Value.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToList();
                }
            }
        }

        private static SectionDetail<decimal> MakeSection(string column, string? rawValue)
            => new SectionDetail<decimal>(rawValue ?? string.Empty, column, GetDecimal(rawValue));

        private static List<string> SplitIndicators(string? value)
            => string.IsNullOrEmpty(value)
                ? new List<string>()
                : value.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

        // ---- coercions lifted from LineItemMapper (removed with the greedy mapper in Phase 6) ----

        private SectionDetail<decimal> UpdateAdditionalFee(SectionDetail<decimal> additionalFee)
        {
            SectionDetail<decimal> _currentAdditionalFee = _item.SectionAdditionalFee;

            bool isWet = ApplicationConstant.WET_TAX_KEYWORD.Any(additionalFee.KeywordFound.ToLower().Contains)
                && (additionalFee.Value > 0 || ApplicationConstant.TAX_KEYWORD.Any(additionalFee.OriginalString.ToLower().Contains));
            if (isWet)
            {
                _item.HasSpecialTax = true;
                if (additionalFee.Value > 0) _item.SpecialTaxAmount = additionalFee.Value;
                return _currentAdditionalFee;
            }

            _currentAdditionalFee.OriginalString += (!string.IsNullOrEmpty(_currentAdditionalFee.OriginalString) ? ";" : string.Empty) + additionalFee.OriginalString;
            _currentAdditionalFee.KeywordFound += (!string.IsNullOrEmpty(_currentAdditionalFee.KeywordFound) ? ";" : string.Empty) + $@"{additionalFee.KeywordFound}{{{additionalFee.Value}}}";
            _currentAdditionalFee.Value += additionalFee.Value;
            return _currentAdditionalFee;
        }

        private static string? GetWeightOrVolume(string? weightOrVolumeString)
        {
            if (string.IsNullOrWhiteSpace(weightOrVolumeString))
            {
                return null;
            }

            string trimmedValue = weightOrVolumeString.Trim().ToLower();
            if (Enum.TryParse<LineItem.WeightOrVolumeType>(trimmedValue, true, out var enumValue))
            {
                return ((int)enumValue).ToString();
            }
            return weightOrVolumeString;
        }

        // The rules live in LineItemTaxIndicator, shared with internal extraction (2026-10-17).
        private decimal GetTax(string? taxString, string countryCode = ApplicationConstant.COUNTRY_CODES.AUSTRALIA) =>
            LineItemTaxIndicator.ReadTax(taxString, _item, countryCode);

        private decimal GetSpecialTax(string? taxString, string countryCode = ApplicationConstant.COUNTRY_CODES.AUSTRALIA) =>
            LineItemTaxIndicator.ReadSpecialTax(taxString, _item, countryCode);

        private static decimal GetDecimal(string? value)
            => string.IsNullOrWhiteSpace(value) ? 0.0m : ValueParser.ConvertToDecimal(value) ?? 0.0m;
    }
}
