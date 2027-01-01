using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.DataTransfer;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Domain.Shared.Utilities.Library;
using System.Globalization;
using System.Text.Json;

namespace DocumentExtraction.Domain.Mapping
{
    /// <summary>
    /// Anti-corruption layer for a single line item: converts one extraction JSON object into a domain
    /// <see cref="LineItem"/> using keyword sets plus the per-supplier <see cref="SupplierFieldMapper"/> overrides.
    /// All keyword lists, JSON parsing and tax-string interpretation (GetTax / GetSpecialTax) live here so the domain
    /// <see cref="LineItem"/> carries only typed values and processing flags. This is the first vertical slice of the
    /// mapping-layer separation (see docs/mapping-layer-separation.md).
    /// One mapper instance maps one line item; the keyword lists are per-instance so a per-supplier clear/add does not
    /// leak across items.
    /// </summary>
    public class LineItemMapper
    {
        private readonly LineItem _item = new();

        // Per-instance mutable copies sourced from the single-source-of-truth FieldSpecCatalog, so the per-supplier
        // clear/add below mutates only this instance's lists, never the shared catalogue.
        private readonly List<string> QuantityNames = new(FieldSpecCatalog.Line.Quantity.Keywords);
        private readonly List<string> ProductCodeNames = new(FieldSpecCatalog.Line.ProductCode.Keywords);
        private readonly List<string> DescriptionNames = new(FieldSpecCatalog.Line.Description.Keywords);
        private readonly List<string> UnitPriceNames = new(FieldSpecCatalog.Line.UnitPrice.Keywords);
        private readonly List<string> UnitPriceIncludingGstNames = new(FieldSpecCatalog.Line.UnitPriceIncludingGst.Keywords);
        private readonly List<string> UnitPriceExcludingGstNames = new(FieldSpecCatalog.Line.UnitPriceExcludingGst.Keywords);
        private readonly List<string> DiscountNames = new(FieldSpecCatalog.Line.Discount.Keywords);
        private readonly List<string> LineTotalNames = new(FieldSpecCatalog.Line.LineTotal.Keywords);
        private readonly List<string> LineTotalIncludingGstNames = new(FieldSpecCatalog.Line.LineTotalIncludingGst.Keywords);
        private readonly List<string> LineTotalExcludingGstNames = new(FieldSpecCatalog.Line.LineTotalExcludingGst.Keywords);
        private readonly List<string> TaxNames = new(FieldSpecCatalog.Line.Tax.Keywords);
        private readonly List<string> AdditionalFeesNames = new(FieldSpecCatalog.Line.AdditionalFees.Keywords);
        private readonly List<string> FreightNames = new(FieldSpecCatalog.Line.Freight.Keywords);
        private readonly List<string> BrandNames = new(FieldSpecCatalog.Line.Brand.Keywords);
        private readonly List<string> MeasurementNames = new(FieldSpecCatalog.Line.Measurement.Keywords);
        private readonly List<string> CategoryNames = new(FieldSpecCatalog.Line.Category.Keywords);
        private readonly List<string> UnitPackNames = new(FieldSpecCatalog.Line.UnitPack.Keywords);
        private readonly List<string> SpecialTaxNames = new(FieldSpecCatalog.Line.SpecialTax.Keywords);
        private readonly List<string> IndicatorNames = new(FieldSpecCatalog.Line.Indicator.Keywords);
        private readonly List<string> WeightOrVolumeNames = new(FieldSpecCatalog.Line.WeightOrVolume.Keywords);

        /// <summary>Maps a single extraction JSON object to a domain <see cref="LineItem"/>.</summary>
        public static LineItem From(string jsonString, IEnumerable<SupplierFieldMapper> supplierFieldMappers)
            => new LineItemMapper().Map(jsonString, supplierFieldMappers);

        public LineItem Map(string jsonString, IEnumerable<SupplierFieldMapper> supplierFieldMappers)
        {
            if (supplierFieldMappers.Any())
            {
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.ProductCode)))
                {
                    ProductCodeNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.Quantity)))
                {
                    QuantityNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.UnitPrice)))
                {
                    UnitPriceNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.Description)))
                {
                    DescriptionNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.LineItemAdditionalFees)))
                {
                    AdditionalFeesNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.LineItemFreight)))
                {
                    FreightNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.Brand)))
                {
                    BrandNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.Measurement)))
                {
                    MeasurementNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.Category)))
                {
                    CategoryNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.LineTotal)))
                {
                    LineTotalNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.LineItemDiscount)))
                {
                    DiscountNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.LineItemTax)))
                {
                    TaxNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.WeightOrVolume)))
                {
                    WeightOrVolumeNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.LineItemSpecialTax)))
                {
                    SpecialTaxNames.Clear();
                }
                foreach (var mapper in supplierFieldMappers)
                {
                    if (!string.IsNullOrWhiteSpace(mapper.ProductCode))
                    {
                        ValueParser.AddNamesToList(mapper.ProductCode, ProductCodeNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.Quantity))
                    {
                        ValueParser.AddNamesToList(mapper.Quantity, QuantityNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.UnitPrice))
                    {
                        ValueParser.AddNamesToList(mapper.UnitPrice, UnitPriceNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.Description))
                    {
                        ValueParser.AddNamesToList(mapper.Description, DescriptionNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.LineItemAdditionalFees))
                    {
                        ValueParser.AddNamesToList(mapper.LineItemAdditionalFees, AdditionalFeesNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.LineItemFreight))
                    {
                        ValueParser.AddNamesToList(mapper.LineItemFreight, FreightNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.Brand))
                    {
                        ValueParser.AddNamesToList(mapper.Brand, BrandNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.Measurement))
                    {
                        ValueParser.AddNamesToList(mapper.Measurement, MeasurementNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.Category))
                    {
                        ValueParser.AddNamesToList(mapper.Category, CategoryNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.LineTotal))
                    {
                        ValueParser.AddNamesToList(mapper.LineTotal, LineTotalNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.LineItemDiscount))
                    {
                        ValueParser.AddNamesToList(mapper.LineItemDiscount, DiscountNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.LineItemTax))
                    {
                        ValueParser.AddNamesToList(mapper.LineItemTax, TaxNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.WeightOrVolume))
                    {
                        ValueParser.AddNamesToList(mapper.WeightOrVolume, WeightOrVolumeNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.LineItemSpecialTax))
                    {
                        ValueParser.AddNamesToList(mapper.LineItemSpecialTax, SpecialTaxNames);
                    }
                }
            }
            _item.Indicators = new List<string>();
            MapLineItem(jsonString);
            return _item;
        }

        private void MapLineItem(string jsonString)
        {
            using JsonDocument document = JsonDocument.Parse(jsonString);
            JsonElement root = document.RootElement;

            FetchProperty(root, QuantityNames, v => _item.SectionQuantity = FetchSectionDetailProperty<decimal>(root, QuantityNames));
            FetchProperty(root, ProductCodeNames, v => _item.ProductCode = v.GetString());
            FetchProperty(root, DescriptionNames, v => _item.Description = v.GetString());
            FetchProperty(root, AdditionalFeesNames, v => _item.SectionAdditionalFee = UpdateAdditionalFee(FetchSectionDetailProperty<decimal>(root, AdditionalFeesNames)));
            _item.UnitPrice = FetchDecimalProperty(root, UnitPriceNames);
            _item.UnitPriceTaxInclusive = FetchDecimalProperty(root, UnitPriceIncludingGstNames);
            _item.UnitPriceTaxExclusive = FetchDecimalProperty(root, UnitPriceExcludingGstNames);
            FetchProperty(root, DiscountNames, v => _item.SectionDiscount = FetchSectionDetailProperty<decimal>(root, DiscountNames));
            _item.LineTotal = FetchDecimalProperty(root, LineTotalNames);
            _item.LineTotalTaxInclusive = FetchDecimalProperty(root, LineTotalIncludingGstNames);
            _item.LineTotalTaxExclusive = FetchDecimalProperty(root, LineTotalExcludingGstNames);
            FetchProperty(root, TaxNames, v => _item.Tax = GetTax(v.ToString()));
            FetchProperty(root, SpecialTaxNames, v => _item.SpecialTax = GetSpecialTax(v.ToString()));
            _item.Freight = FetchDecimalProperty(root, FreightNames);
            FetchProperty(root, BrandNames, v => _item.BrandName = v.GetString());
            FetchProperty(root, MeasurementNames, v => _item.UnitOfMeasure = v.GetString());
            FetchProperty(root, CategoryNames, v => _item.Category = v.GetString());
            FetchProperty(root, UnitPackNames, v => _item.UnitPack = v.ToString());
            FetchProperty(root, IndicatorNames, v => _item.Indicators = GetEnumerable(v).ToList());
            FetchProperty(root, WeightOrVolumeNames, v => _item.WeightOrVolume = GetWeightOrVolume(v.ToString()));
        }

        private SectionDetail<decimal> UpdateAdditionalFee(SectionDetail<decimal> additionalFee)
        {
            SectionDetail<decimal> _currentAdditionalFee = _item.SectionAdditionalFee;

            // WET is a special-tax multiplier for AU invoices within the scope of this solution - NOT an additional
            // fee. If the matched column is WET, flag the line as special-taxed and do not accumulate its amount as
            // an additional-fee bucket; otherwise it would be double-counted (once as a fee, once as the goods WET
            // multiplier applied in HandleSpecialTax).
            bool isWet = ApplicationConstant.WET_TAX_KEYWORD.Any(additionalFee.KeywordFound.ToLower().Contains)
                && (additionalFee.Value > 0 || ApplicationConstant.TAX_KEYWORD.Any(additionalFee.OriginalString.ToLower().Contains));
            if (isWet)
            {
                _item.HasSpecialTax = true;
                if (additionalFee.Value > 0) _item.SpecialTaxAmount = additionalFee.Value;
                return _currentAdditionalFee;
            }

            //Combine with _additionalFee if it's not empty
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

            // Check if the string matches any enum value name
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

        private static void FetchProperty(JsonElement root, List<string> propertyNames, Action<JsonElement> setProperty)
        {
            foreach (var name in propertyNames)
            {
                var property = root.EnumerateObject().FirstOrDefault(p => string.Compare(JsonElementHelper.NewLineAndSpaceToUnderscore(p.Name), name, StringComparison.OrdinalIgnoreCase) == 0);
                if (property.Value.ValueKind != JsonValueKind.Undefined)
                {
                    JsonElement propElement = property.Value;
                    setProperty(propElement);
                }
            }
        }

        private static IEnumerable<string> GetEnumerable(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                return element.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToList();
            }
            else if (element.ValueKind == JsonValueKind.String)
            {
                return element.GetString()?.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList() ?? new List<string>();
            }
            return new List<string>();
        }

        private static SectionDetail<T> FetchSectionDetailProperty<T>(JsonElement root, List<string> propertyNames)
        {
            var sectionDetail = new SectionDetail<T>();
            object? result = default(T);
            foreach (var name in propertyNames)
            {
                var property = root.EnumerateObject().FirstOrDefault(p => string.Compare(JsonElementHelper.NewLineAndSpaceToUnderscore(p.Name), name, StringComparison.OrdinalIgnoreCase) == 0);
                if (property.Value.ValueKind != JsonValueKind.Undefined)
                {
                    JsonElement propElement = property.Value;
                    string propValue = propElement.ToString() ?? string.Empty;
                    if (!string.IsNullOrEmpty(propValue))
                    {
                        switch (typeof(T))
                        {
                            case Type t when t == typeof(int):
                                result = propElement.GetInt32();
                                break;
                            case Type t when t == typeof(decimal):
                                result = GetDecimal(propElement.ToString());
                                break;
                            case Type t when t == typeof(DateTime):
                                result = GetDateTime(propElement.ToString());
                                break;
                            case Type t when t == typeof(string):
                                result = propElement.GetString();
                                break;
                            default:
                                result = JsonSerializer.Deserialize<T>(propElement.GetRawText());
                                break;
                        }
                        //if this section detail is for additionalFee, combine result instead of overwriting existing one
                        sectionDetail.Value = (T)result!;
                        //The above value got extracted and parsed as T data without exception, fetch relevant original string and keyword then break loop
                        sectionDetail.OriginalString = propValue;
                        sectionDetail.KeywordFound = name;
                        break;
                    }
                }
            }
            return sectionDetail;
        }

        private static decimal FetchDecimalProperty(JsonElement root, List<string> propertyNames)
        {
            foreach (var name in propertyNames)
            {
                var property = root.EnumerateObject().FirstOrDefault(p => string.Compare(JsonElementHelper.NewLineAndSpaceToUnderscore(p.Name), name, StringComparison.OrdinalIgnoreCase) == 0);
                if (property.Value.ValueKind != JsonValueKind.Undefined)
                {
                    JsonElement propElement = property.Value;
                    var value = GetDecimal(property.Value.ToString());
                    if (value != 0.0m)
                    {
                        return value;
                    }
                    else
                    {
                        continue;
                    }
                }
            }
            return 0.0m;
        }

        private static decimal GetDecimal(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return 0.0m;
            }
            else
            {
                return ValueParser.ConvertToDecimal(value) ?? 0.0m;
            }
        }

        private static DateTime GetDateTime(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return DateTime.MinValue;
            }

            return ValueParser.ConvertToDatetime(value) ?? DateTime.MinValue;
        }
    }
}
