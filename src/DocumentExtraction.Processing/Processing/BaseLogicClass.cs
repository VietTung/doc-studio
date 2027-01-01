using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Domain.Shared.Utilities.Library;
using NLog;

namespace DocumentExtraction.Processing
{
    public abstract class BaseLogicClass
    {
        private readonly Logger _logger;
        public BaseLogicClass()
        {
            _logger = LogManager.GetCurrentClassLogger();
        }
        /// <summary>
        /// Tax Rate (in decimal)
        /// </summary>
        protected virtual decimal TaxRate { get; set; } = ApplicationConstant.DEFAULT_TAX_RATE.AUS;

        protected virtual decimal SpecialTaxRate { get; set; } = ApplicationConstant.DEFAULT_TAX_RATE.WET;

        protected virtual int Rounding { get; set; } = ApplicationConstant.DEFAULT_ROUNDING;
        /// <summary>
        /// Additional-parameter keys handled by HandleAdditionalParam() and therefore accepted by the base logic.
        /// </summary>
        private static readonly string[] BaseAcceptedParameterKeys =
        {
                ApplicationConstant.ADDITIONAL_PARAMETER.IS_DISCOUNT_PERCENTAGE,
                ApplicationConstant.ADDITIONAL_PARAMETER.INVOICE_DECIMAL_POINT,
                ApplicationConstant.ADDITIONAL_PARAMETER.QUANTITY_DECIMAL_POINT,
                ApplicationConstant.ADDITIONAL_PARAMETER.IS_DISCOUNT_IN_UNIT_PRICE,
                ApplicationConstant.ADDITIONAL_PARAMETER.IS_DISCOUNT_INCLUDE_ADDITIONAL_FEE,
                ApplicationConstant.ADDITIONAL_PARAMETER.DEFAULT_QUANTITY,
                ApplicationConstant.ADDITIONAL_PARAMETER.FREIGHT_TAX_TYPE,
                ApplicationConstant.ADDITIONAL_PARAMETER.PRICE_DECIMAL_POINT,
                ApplicationConstant.ADDITIONAL_PARAMETER.ADDITIONAL_FEE_AS_LINE_ITEM,
                ApplicationConstant.ADDITIONAL_PARAMETER.FREIGHT_AS_LINE_ITEM,
                ApplicationConstant.ADDITIONAL_PARAMETER.ADDITIONAL_FEE_TAX_TYPE,
                ApplicationConstant.ADDITIONAL_PARAMETER.IS_LINE_TOTAL_TAX_EXCLUSIVE,
                ApplicationConstant.ADDITIONAL_PARAMETER.UNIT_PRICE_DECIMAL,
                ApplicationConstant.ADDITIONAL_PARAMETER.APPLY_TAX_TO_ADDITIONAL_FEES,
                ApplicationConstant.ADDITIONAL_PARAMETER.APPLY_TAX_TO_FREIGHT,
                ApplicationConstant.ADDITIONAL_PARAMETER.APPLY_TAX_TO_ALL_ITEMS,
                ApplicationConstant.ADDITIONAL_PARAMETER.APPLY_SPECIAL_TAX_TO_ALL_ITEMS,
                ApplicationConstant.ADDITIONAL_PARAMETER.ADD_DISCOUNT_TO_UNITPRICE,
                ApplicationConstant.ADDITIONAL_PARAMETER.ADD_LINE_ITEM_ADDITIONAL_FEE_TO_UNIT_PRICE,
                ApplicationConstant.ADDITIONAL_PARAMETER.LINE_ITEM_DISCOUNT_AS_FINAL_UNIT_PRICE,
                ApplicationConstant.ADDITIONAL_PARAMETER.FREIGHT_IN_LAST_LINE_ITEM,
                ApplicationConstant.ADDITIONAL_PARAMETER.TAX_INDICATOR,
                ApplicationConstant.ADDITIONAL_PARAMETER.SPECIAL_TAX_INDICATOR,
                ApplicationConstant.ADDITIONAL_PARAMETER.APPLY_DISCOUNT_TO_ALL_ITEMS,
                ApplicationConstant.ADDITIONAL_PARAMETER.DISCOUNT_INDICATOR,
                ApplicationConstant.ADDITIONAL_PARAMETER.EXCLUDE_FROM_CALCULATION_IF_LINE_TOTAL_IS_ZERO,
                ApplicationConstant.ADDITIONAL_PARAMETER.FETCH_DISCOUNT_PER_LINE_ITEM_USING_INVOICE_TOTAL_AND_DISCOUNT,
                ApplicationConstant.ADDITIONAL_PARAMETER.EXCLUDE_SPECIAL_TAX_IN_LINE_ITEMS,
                ApplicationConstant.ADDITIONAL_PARAMETER.CALCULATE_UNIT_PRICE_FROM_LINE_TOTAL_AND_QUANTITY,
                ApplicationConstant.ADDITIONAL_PARAMETER.CALCULATE_QUANTITY_FROM_LINE_TOTAL_AND_UNIT_PRICE,
                ApplicationConstant.ADDITIONAL_PARAMETER.LINE_ITEM_WITH_JUST_LINE_TOTAL,
                ApplicationConstant.ADDITIONAL_PARAMETER.LINE_ITEM_WITH_JUST_LINE_TOTAL_AND_TAX_INCLUDED,
                ApplicationConstant.ADDITIONAL_PARAMETER.IS_LINE_ITEM_UNIT_PRICE_TAX_INCLUSIVE,
                ApplicationConstant.ADDITIONAL_PARAMETER.IS_LINE_ITEM_UNIT_PRICE_SPECIAL_TAX_INCLUSIVE,
        };

        protected virtual Dictionary<string, string>? AdditionalParams { get; } = BaseAcceptedParameterKeys.ToDictionary(
            key => key,
            key => ApplicationConstant.GetAdditionalParameterType(key) ?? ApplicationConstant.DATATYPE.STRING);


        /// <summary>
        /// Convenience overload for logic classes that only need the generic invoice-flag setup
        /// and do not process any of their own (unhandled) additional parameters.
        /// </summary>
        protected void InitializeDefaults(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam, Logger logger)
            => InitializeDefaults(data, logBuilder, additionalParam, logger, out _);

        /// <summary>
        /// Sets up country defaults and applies the generic (invoice-flag) additional parameters once,
        /// before recalculation. Any parameter the base handler does not recognise is returned in
        /// <paramref name="unprocessedParams"/> so a derived logic class can process its own params.
        /// </summary>
        protected void InitializeDefaults(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam, Logger logger, out Dictionary<string, string> unprocessedParams)
        {
            unprocessedParams = new Dictionary<string, string>();
            SetTaxRates(data);
            if (additionalParam != null)
            {
                try
                {
                    HandleAdditionalParam(additionalParam, data, out unprocessedParams);
                    // Reported and taken out: to a derived class the marked name would be an unknown parameter.
                    foreach (var failed in unprocessedParams.Where(p => p.Key.StartsWith(FailedParameter, StringComparison.Ordinal)).ToList())
                    {
                        logBuilder.AppendWarning($"Parameter {failed.Key[FailedParameter.Length..]} was not applied: {failed.Value}");
                        unprocessedParams.Remove(failed.Key);
                    }
                    // Not consumed by the base handler => not necessarily an error: a derived logic
                    // class may still process these via the out parameter.
                    if (unprocessedParams.Count > 0)
                    {
                        foreach (var kpv in unprocessedParams)
                        {
                            logBuilder.AppendInfo($"Additional parameter not handled by base: {kpv.Key}-{kpv.Value}");
                            logger.Info($"Additional parameter not handled by base: {kpv.Key}-{kpv.Value}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    logger.Error(ex, $"Error handling additional parameter");
                    logBuilder.AppendError($"Error handling additional parameter: {ex.Message}");
                }
            }
            // Lines whose special tax (WET) is unknown, after the supplier's own parameters had their say.
            if (InferUnknownSpecialTax) InferSpecialTaxFromFigures(data, logBuilder);

            // Summary-scope additional fee (data.AdditionalFees) is resolved in Finalize via
            // RecalculateAdditionalFee, parallel to summary-scope freight - it is no longer injected as a
            // synthetic line item here.

            // Compute the per-line freight / additional-fee tax breakdown (exc/incl/tax) up front, under each
            // line's own tax type (per-line override, else the invoice-level type). This is part of the per-line
            // recalculation (Execute), independent of the goods math, so the breakdown is available when the line
            // total is assembled. Stored only - how these fold into the invoice summary is decided separately.
            foreach (var lineItem in data.LineItems)
            {
                PopulateFeeAndFreightTax(data, lineItem);
            }
        }

        /// <summary>
        /// DRAFT for review (2026-10-18, off by default): infer WET for lines whose <see cref="LineItem.HasSpecialTax"/> is
        /// unknown (null) from their own printed figures, the processor-side twin of the extraction's classification. It
        /// covers the AI path too, where a line without a WET column always arrives unknown.
        /// </summary>
        public static bool InferUnknownSpecialTax { get; set; } = false;

        /// <summary>
        /// Marks a line as carrying WET when, and only when, its printed line total is its price with WET added on top
        /// (quantity × unit price × the WET multiplier, with or without GST) and not its price as it is (with or without
        /// GST). Never touches a line whose flag is known (true or false), a discounted line, a line missing a figure, an
        /// invoice outside Australia, or a supplier whose prices already include WET
        /// (<c>IS_LINE_ITEM_UNIT_PRICE_SPECIAL_TAX_INCLUSIVE</c>). The tolerance is tight (2 cents or 0.2%) so a 29% gap
        /// from something else rarely passes for WET.
        /// </summary>
        protected void InferSpecialTaxFromFigures(Invoice data, LogHelper logBuilder)
        {
            if (data.CountryCode != ApplicationConstant.COUNTRY_CODES.AUSTRALIA || data.EffectiveLineItemUnitPriceSpecialTaxInclusive) return;
            decimal wet = GetSpecialTaxMultiply(), gst = GetTaxMultiply();
            static bool Near(decimal actual, decimal expected) => Math.Abs(actual - expected) <= Math.Max(0.02m, 0.002m * Math.Abs(expected));
            foreach (var item in data.LineItems)
            {
                if (item.HasSpecialTax != null || item.Discount != 0) continue;
                if (!(item.Quantity > 0 && item.UnitPrice > 0 && item.LineTotal > 0)) continue;
                decimal price = item.Quantity * item.UnitPrice, total = item.LineTotal;
                bool asPriced = Near(total, price) || Near(total, price * gst) || Near(total, price / gst);
                bool wetAdded = Near(total, price * wet) || (item.HasTax != false && Near(total, price * wet * gst));
                if (!wetAdded || asPriced) continue;
                item.HasSpecialTax = true;
                logBuilder.AppendInfo($"Line {item.ProductCode} {item.Description}: WET inferred from its figures ({item.Quantity} x {item.UnitPrice} = {price:0.##}, line total {total:0.##}).".Replace("  ", " "));
            }
        }

        /// <summary>
        /// The rates to calculate with: the invoice's own rate when it has one, else its country's standard rate; the
        /// special rate is always the country's.
        /// </summary>
        protected void SetTaxRates(Invoice data)
        {
            decimal? additionalTaxRate = null;
            if (data.TaxRate == null || InvoiceHelper.IsKnownCountry(data.CountryCode))
            {
                TaxRate = InvoiceHelper.GetCountryTaxRate(data.CountryCode, out additionalTaxRate);
            }
            TaxRate = data.TaxRate ?? TaxRate;
            if (additionalTaxRate != null)
            {
                SpecialTaxRate = Math.Max(additionalTaxRate.Value, 1.0m);
            }
        }

        protected void SetFreightInLineItems(Invoice data, string[] keyWords)
        {
            if (data.LineItems != null && data.LineItems.Any())
            {
                foreach (var lineItem in data.LineItems)
                {
                    var indicator = $"{lineItem.ProductCode} {lineItem.Description}";
                    if (!string.IsNullOrEmpty(indicator) && keyWords.Any(k => indicator.Contains(k, StringComparison.CurrentCultureIgnoreCase)))
                    {
                        lineItem.ExcludeFromCalculations = true;
                        data.Freight = data.Freight + lineItem.LineTotal - lineItem.Tax;
                        if (lineItem.Tax >= 0.01m || lineItem.HasTax == true)
                        {
                            data.ApplyTaxToFreight = true;
                        }
                        break;
                    }
                }
            }
        }
        /// <summary>
        /// Folds a line item's WeightOrVolume (e.g. pack size / measured weight) into its Quantity.
        /// This is NOT the "derive quantity from line total / unit price" logic - see
        /// CalculateQuantityFromLineTotalAndUntiPrice / the TaxExclusiveCalculateQuantity logic class.
        /// </summary>
        protected void ApplyWeightOrVolumeQuantity(Invoice data, Dictionary<string, string>? additionalParam = null)
        {
            var tolerance = 0.01m;
            bool hasDefaultQuantity = Money.TryParse(additionalParam?.GetValueOrDefault(ApplicationConstant.ADDITIONAL_PARAMETER.DEFAULT_QUANTITY), out decimal defaultQuantity) && defaultQuantity != 0;
            foreach (var lineItem in data.LineItems)
            {
                if (!string.IsNullOrEmpty(lineItem.WeightOrVolume))
                {
                    var quantity = lineItem.Quantity;
                    decimal weightOrVolumeValue = 0.0m;
                    if (Money.TryParse(lineItem.WeightOrVolume, out weightOrVolumeValue))
                    {
                        weightOrVolumeValue = Math.Abs(weightOrVolumeValue);

                        if (quantity < tolerance && weightOrVolumeValue >= 0)
                        {
                            lineItem.Quantity = GetRounding(weightOrVolumeValue, data.DecimalPoint);
                        }
                        else if (weightOrVolumeValue < tolerance && quantity >= tolerance)
                        {
                            lineItem.Quantity = GetRounding(quantity, data.DecimalPoint);
                        }
                        else
                        {
                            lineItem.Quantity = GetRounding(quantity * weightOrVolumeValue, data.DecimalPoint);
                        }
                    }
                }
                if (lineItem.Quantity < tolerance && lineItem.LineTotal >= tolerance && !data.IsAllowZeroQuantity)
                {
                    // Left for the supplier's DefaultQuantity, applied after this, when there is one.
                    if (hasDefaultQuantity && HasNoQuantity(lineItem)) continue;
                    lineItem.Quantity = 1;
                }
            }
        }

        private byte HandleAdditionalParamTaxType(string? taxType)
        {
            if (string.IsNullOrWhiteSpace(taxType)) return (byte)ApplicationConstant.FEE_TAX_TYPE.UNDEFINED;
            //If it is byte value
            if (byte.TryParse(taxType, out byte taxTypeByte))
            {
                if (Enum.IsDefined(typeof(ApplicationConstant.FEE_TAX_TYPE), taxTypeByte))
                {
                    return taxTypeByte;
                }
                else
                {
                    _logger.Warn($"Invalid tax type byte: {taxTypeByte}");
                    return (byte)ApplicationConstant.FEE_TAX_TYPE.UNDEFINED;
                }
            }
            if (string.Equals(taxType, ApplicationConstant.FEE_TAX_TYPE.NOTAX.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                return (byte)ApplicationConstant.FEE_TAX_TYPE.NOTAX;
            }
            if (string.Equals(taxType, ApplicationConstant.FEE_TAX_TYPE.EXCLUSIVE.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                return (byte)ApplicationConstant.FEE_TAX_TYPE.EXCLUSIVE;
            }
            if (string.Equals(taxType, ApplicationConstant.FEE_TAX_TYPE.INCLUSIVE.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                return (byte)ApplicationConstant.FEE_TAX_TYPE.INCLUSIVE;
            }
            return (byte)ApplicationConstant.FEE_TAX_TYPE.UNDEFINED;
        }

        /// <summary>
        /// Applies the special tax (e.g. WET) to a line item's unit price. Special tax is multiplicative
        /// on the base and independent of the GST ordering, so it scales whichever unit-price figure is the
        /// established source at this point in the flow (inclusive for tax-inclusive logic, exclusive otherwise);
        /// the matching line total is then re-derived from it.
        /// </summary>
        /// <param name="isTaxInclusive">true when the unit price in play is the tax-inclusive figure.</param>
        /// <param name="isDiscountAppliedBeforeTax">
        /// true when the discount is applied before tax (equivalently: tax is computed after the discount).
        /// In that case the monetary discount sits on the special-taxable base and scales with it.
        /// </param>
        /// <param name="isUnitPriceSpecialTaxInclusive">true when the unit price already carries the special tax.</param>
        public virtual void HandleSpecialTax(LineItem item, bool isTaxInclusive, bool isDiscountAppliedBeforeTax, bool isUnitPriceSpecialTaxInclusive = false)
        {
            if (item.HasSpecialTax != true) return; // special tax only when the line is known to carry it
            // If the extracted unit price already includes the special tax (e.g. WET), do not apply it again.
            decimal specialTaxMultiply = isUnitPriceSpecialTaxInclusive ? 1.0m : GetSpecialTaxMultiply();
            if (isTaxInclusive)
            {
                // Scale the established inclusive unit price (the exclusive figure is not set yet in inclusive flows).
                item.UnitPriceTaxInclusive *= specialTaxMultiply;
                item.LineTotalTaxInclusive = item.UnitPriceTaxInclusive * item.Quantity;
            }
            else
            {
                item.UnitPriceTaxExclusive *= specialTaxMultiply;
                item.LineTotalTaxExclusive = item.UnitPriceTaxExclusive * item.Quantity;
            }
            item.DiscountAmount *= (isDiscountAppliedBeforeTax ? specialTaxMultiply : 1.0m);
        }

        public virtual Dictionary<string, string>? AcceptedParameter()
        {
            return AdditionalParams;
        }

        // Flags that do something to the invoice when they are true; the other flags only set a field to their value.
        private static readonly HashSet<string> ActionFlags = new()
        {
            ApplicationConstant.ADDITIONAL_PARAMETER.APPLY_TAX_TO_ALL_ITEMS,
            ApplicationConstant.ADDITIONAL_PARAMETER.APPLY_SPECIAL_TAX_TO_ALL_ITEMS,
            ApplicationConstant.ADDITIONAL_PARAMETER.ADD_DISCOUNT_TO_UNITPRICE,
            ApplicationConstant.ADDITIONAL_PARAMETER.ADD_LINE_ITEM_ADDITIONAL_FEE_TO_UNIT_PRICE,
            ApplicationConstant.ADDITIONAL_PARAMETER.LINE_ITEM_DISCOUNT_AS_FINAL_UNIT_PRICE,
            ApplicationConstant.ADDITIONAL_PARAMETER.FREIGHT_IN_LAST_LINE_ITEM,
            ApplicationConstant.ADDITIONAL_PARAMETER.EXCLUDE_FROM_CALCULATION_IF_LINE_TOTAL_IS_ZERO,
            ApplicationConstant.ADDITIONAL_PARAMETER.FETCH_DISCOUNT_PER_LINE_ITEM_USING_INVOICE_TOTAL_AND_DISCOUNT,
            ApplicationConstant.ADDITIONAL_PARAMETER.EXCLUDE_SPECIAL_TAX_IN_LINE_ITEMS,
            ApplicationConstant.ADDITIONAL_PARAMETER.CALCULATE_UNIT_PRICE_FROM_LINE_TOTAL_AND_QUANTITY,
            ApplicationConstant.ADDITIONAL_PARAMETER.CALCULATE_QUANTITY_FROM_LINE_TOTAL_AND_UNIT_PRICE,
            ApplicationConstant.ADDITIONAL_PARAMETER.LINE_ITEM_WITH_JUST_LINE_TOTAL,
            ApplicationConstant.ADDITIONAL_PARAMETER.LINE_ITEM_WITH_JUST_LINE_TOTAL_AND_TAX_INCLUDED,
        };

        // Marks a parameter that could not be read or applied, among those HandleAdditionalParam hands back.
        private const string FailedParameter = "[ERR]";

        // Nothing was read. A quantity printed as 0 (a back-ordered line) stays 0.
        private static bool HasNoQuantity(LineItem item) => item.Quantity == 0 && !item.SectionQuantity.OriginalString.Any(char.IsDigit);

        public virtual void HandleAdditionalParam(Dictionary<string, string> additionalParam, Invoice data, out Dictionary<string, string> unprocessedData)
        {
            unprocessedData = new Dictionary<string, string>();

            // Iterate over a snapshot: the loop body removes processed keys from additionalParam
            // (see end of loop), and mutating the dictionary being enumerated would otherwise throw
            // InvalidOperationException after the first key - silently dropping every other parameter.
            // IsDiscountPercentage goes first: the other discount parameters depend on it.
            foreach (var kvp in additionalParam.OrderBy(p => p.Key == ApplicationConstant.ADDITIONAL_PARAMETER.IS_DISCOUNT_PERCENTAGE ? 0 : 1).ToList())
            {
                if (!string.IsNullOrEmpty(kvp.Value))
                {
                    object? convertedValue;
                    try
                    {
                        convertedValue = ApplicationConstant.ConvertStringToType(kvp.Value, kvp.Key);
                        if (convertedValue == null)
                        {
                            _logger.Warn($"Failed to convert value for key: {kvp.Key} with value: {kvp.Value}");
                            continue;
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Error(ex, $"Exception when converting {kvp.Value}");
                        unprocessedData[FailedParameter + kvp.Key] = ex.Message;
                        continue;
                    }
                    try
                    {
                        ApplyAdditionalParam(kvp, convertedValue, data, unprocessedData);
                    }
                    catch (Exception ex)
                    {
                        // The supplier's other parameters still apply.
                        _logger.Error(ex, $"Error applying parameter {kvp.Key}");
                        unprocessedData[FailedParameter + kvp.Key] = ex.Message;
                    }
                }
                additionalParam.Remove(kvp.Key);
            }
        }

        private void ApplyAdditionalParam(KeyValuePair<string, string> kvp, object convertedValue, Invoice data, Dictionary<string, string> unprocessedData)
        {
            if (convertedValue is false && ActionFlags.Contains(kvp.Key)) return;
            switch (kvp.Key)
            {
                case ApplicationConstant.ADDITIONAL_PARAMETER.IS_LINE_TOTAL_TAX_EXCLUSIVE:
                    data.IsLineTotalTaxExclusive = (bool)(convertedValue ?? data.IsLineTotalTaxExclusive);
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.IS_LINE_ITEM_UNIT_PRICE_TAX_INCLUSIVE:
                    data.IsLineItemUnitPriceTaxInclusive = (bool)(convertedValue ?? data.EffectiveLineItemUnitPriceTaxInclusive);
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.IS_LINE_ITEM_UNIT_PRICE_SPECIAL_TAX_INCLUSIVE:
                    data.IsLineItemUnitPriceSpecialTaxInclusive = (bool)(convertedValue ?? data.EffectiveLineItemUnitPriceSpecialTaxInclusive);
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.IS_DISCOUNT_PERCENTAGE:
                    data.IsDiscountPercentage = (bool)(convertedValue ?? data.IsDiscountPercentage);
                    if (data.IsDiscountPercentage)
                    {
                        // As if the column were headed "%", which is where the calculation looks.
                        foreach (var li in data.LineItems.Where(li => !li.IsLineItemDiscountInPercentage)) li.SectionDiscount.KeywordFound += "%";
                    }
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.INVOICE_DECIMAL_POINT:
                    data.DecimalPoint = (int)(convertedValue ?? data.DecimalPoint);
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.UNIT_PRICE_DECIMAL:
                    data.DecimalPointUnitPrice = (int)(convertedValue ?? data.DecimalPointUnitPrice);
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.QUANTITY_DECIMAL_POINT:
                    data.DecimalPointQuantity = (int)convertedValue;
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.IS_DISCOUNT_IN_UNIT_PRICE:
                    data.IsDiscountInUnitPrice = (bool)(convertedValue ?? data.IsDiscountInUnitPrice);
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.APPLY_TAX_TO_ADDITIONAL_FEES:
                    data.ApplyTaxToAdditionalFees = (bool)(convertedValue ?? data.ApplyTaxToAdditionalFees);
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.APPLY_TAX_TO_FREIGHT:
                    data.ApplyTaxToFreight = (bool)(convertedValue ?? data.ApplyTaxToFreight);
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.IS_DISCOUNT_INCLUDE_ADDITIONAL_FEE:
                    data.IsDiscountIncludeAdditionalFee = (bool)(convertedValue ?? data.IsDiscountIncludeAdditionalFee);
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.DEFAULT_QUANTITY:
                    data.DefaultMissingQuantity = (decimal)convertedValue;
                    if (data.DefaultMissingQuantity != 0)
                    {
                        foreach (var li in data.LineItems.Where(HasNoQuantity)) li.Quantity = data.DefaultMissingQuantity;
                    }
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.FREIGHT_TAX_TYPE:
                    data.FreightTaxType = (byte)(HandleAdditionalParamTaxType(convertedValue?.ToString()));
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.ADDITIONAL_FEE_TAX_TYPE:
                    data.AdditionalFeeTaxType = (byte)(HandleAdditionalParamTaxType(convertedValue?.ToString()));
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.PRICE_DECIMAL_POINT:
                    data.DecimalPointUnitPrice = (int)(convertedValue ?? data.DecimalPointQuantity);
                    data.DecimalPointTax = (int)(convertedValue ?? data.DecimalPointTax);
                    data.DecimalPointSubtotal = (int)(convertedValue ?? data.DecimalPointSubtotal);
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.APPLY_TAX_TO_ALL_ITEMS:
                    data.LineItems = data.LineItems!.Select(x => { x.HasTax = true; return x; }).ToList();
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.APPLY_SPECIAL_TAX_TO_ALL_ITEMS:
                    data.LineItems = data.LineItems!.Select(x => { x.HasSpecialTax = true; return x; }).ToList();
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.ADD_DISCOUNT_TO_UNITPRICE:
                    data.IsDiscountInUnitPrice = true;
                    if (data.LineItems != null && data.LineItems.Count > 0)
                    {
                        data.LineItems = data.LineItems.Select(li =>
                        {
                            if(Math.Abs(li.Discount) >= 0.01m && li.IsLineItemDiscountInPercentage)
                            {
                                // A 100% discount leaves nothing to work the price before it back from.
                                decimal multiply = GetDiscountMultiplyForPercentage(li.Discount);
                                if (multiply != 0) li.UnitPrice = li.UnitPrice / multiply;
                                li.SectionDiscount.OriginalString += "%";
                            }
                            else if(Math.Abs(li.Discount) >= 0.01m)
                            {
                                li.UnitPrice = li.UnitPrice + li.Discount;
                            }
                            return li;
                        }).ToList();
                    }
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.ADD_LINE_ITEM_ADDITIONAL_FEE_TO_UNIT_PRICE:
                    if (data.LineItems != null && data.LineItems.Count > 0)
                    {
                        data.LineItems = data.LineItems.Select(li =>
                        {
                            if (Math.Abs(li.AdditionalFees) >= 0.01m && Math.Abs(li.Quantity) >= 0.01m)
                            {
                                decimal additionalFeesPerUnit = (li.AdditionalFees / li.Quantity);
                                li.UnitPrice = li.UnitPrice + additionalFeesPerUnit;
                            }
                            return li;
                        }).ToList();
                    }
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.LINE_ITEM_DISCOUNT_AS_FINAL_UNIT_PRICE:
                    if (data.LineItems != null && data.LineItems.Count > 0)
                    {
                        data.LineItems = data.LineItems.Select(li =>
                        {
                            if (Math.Abs(li.Discount) >= 0.01m && Math.Abs(li.UnitPrice) >= 0.01m)
                            {
                                data.IsDiscountInUnitPrice = true;
                                // An amount now, whatever the column was taken for.
                                li.SectionDiscount = new SectionDetail<decimal>(string.Empty, string.Empty, li.UnitPrice - li.Discount);
                            }
                            return li;
                        }).ToList();
                    }
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.FREIGHT_IN_LAST_LINE_ITEM:
                    SetFreightInLineItems(data, ApplicationConstant.FREIGHT_OR_FUEL_LEVY_KEYWORDS);
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.TAX_INDICATOR:
                    if (string.IsNullOrEmpty(kvp.Value))
                    {
                        unprocessedData.Add($"[ERR]{kvp.Key}", "[EMPTY_STRING_EXCEPTION]");
                        break;
                    }
                    data.LineItems = data.LineItems!.Select(x =>
                    {
                        if (!x.Indicators.Any() || x.Indicators.Count == 0) return x;
                        if (x.Indicators.Contains(kvp.Value))
                        {
                            x.HasTax = true;
                        }
                        return x;
                    }).ToList();
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.SPECIAL_TAX_INDICATOR:
                    if (string.IsNullOrEmpty(kvp.Value))
                    {
                        unprocessedData.Add($"[ERR]{kvp.Key}", "[EMPTY_STRING_EXCEPTION]");
                        break;
                    }
                    data.LineItems = data.LineItems!.Select(x =>
                    {
                        if (!x.Indicators.Any() || x.Indicators.Count == 0) return x;
                        if (x.Indicators.Contains(convertedValue))
                        {
                            x.HasSpecialTax = true;
                        }
                        return x;
                    }).ToList();
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.APPLY_DISCOUNT_TO_ALL_ITEMS:
                    decimal discVal = (decimal)convertedValue;
                    if (discVal > 0)
                    {
                        data.LineItems = data.LineItems!.Select(x =>
                        {
                            x.SectionDiscount.OriginalString += "%";
                            x.Discount = discVal;
                            return x;
                        }).ToList();
                    }
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.DISCOUNT_INDICATOR:

                    SortedDictionary<string, string>? subDict = null;
                    string? discText;
                    string? discIndicator;
                    decimal discount = 0;
                    try
                    {
                        subDict = ValueParser.JsonToDictionary(kvp.Value, false);
                    }
                    catch (Exception ex)
                    {
                        unprocessedData.Add($"[ERR]{kvp.Key}", ex.Message);
                    }
                    if (subDict == null) break;
                    if (subDict.TryGetValue(ApplicationConstant.ADDITIONAL_PARAMETER.DEFAULT_DISCOUNT_PER_ITEM, out discText))
                    {
                        discount = decimal.Parse(discText, System.Globalization.CultureInfo.InvariantCulture);
                    }
                    // Older templates name the mark DiscountIndicator, like the parameter itself. Without a discount
                    // to give, the lines keep what they print.
                    if (discount > 0 && (subDict.TryGetValue(ApplicationConstant.ADDITIONAL_PARAMETER.DISCOUNT_SYMBOL, out discIndicator)
                        || subDict.TryGetValue(ApplicationConstant.ADDITIONAL_PARAMETER.DISCOUNT_INDICATOR, out discIndicator)))
                    {
                        data.LineItems = data.LineItems!.Select(x =>
                        {
                            if (!x.Indicators.Any() || x.Indicators.Count == 0) return x;
                            if (!string.IsNullOrEmpty(discIndicator) && x.Indicators.Contains(discIndicator))
                            {
                                x.SectionDiscount.OriginalString += "%";
                                x.Discount = discount;
                            }
                            return x;
                        }).ToList();
                    }

                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.FREIGHT_AS_LINE_ITEM:

                    SortedDictionary<string, string>? freightLineItem = null;
                    string? freightKeywords;
                    string? freightTaxType;

                    try
                    {
                        freightLineItem = ValueParser.JsonToDictionary(kvp.Value, false);
                    }
                    catch (Exception ex)
                    {
                        unprocessedData.Add($"[ERR]{kvp.Key}", ex.Message);
                    }
                    if (freightLineItem == null) break;
                    if (freightLineItem.TryGetValue(ApplicationConstant.ADDITIONAL_PARAMETER.LINE_ITEM_KEYWORDS, out freightKeywords))
                    {

                        //data.FreightAsLineItemKeywords = freightKeywords;
                        var keywordArray = freightKeywords.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                            .Where(k => !string.IsNullOrWhiteSpace(k))
                            .ToArray();

                        if (keywordArray.Length > 0)
                        {
                            SetFreightInLineItems(data, keywordArray);
                        }
                    }
                    if (freightLineItem.TryGetValue(ApplicationConstant.ADDITIONAL_PARAMETER.LINE_ITEM_TAX_TYPE, out freightTaxType))
                    {
                        data.FreightTaxType = HandleAdditionalParamTaxType(freightTaxType);
                    }

                    break;

                case ApplicationConstant.ADDITIONAL_PARAMETER.ADDITIONAL_FEE_AS_LINE_ITEM:

                    SortedDictionary<string, string>? additionalFeeAsLine = null;
                    string? additionalFeeKeywords;
                    string? additionalFeeTaxType;
                    try
                    {
                        additionalFeeAsLine = ValueParser.JsonToDictionary(kvp.Value, false);
                    }
                    catch (Exception ex)
                    {
                        unprocessedData.Add($"[ERR]{kvp.Key}", ex.Message);
                    }
                    if (additionalFeeAsLine == null) break;
                    if (additionalFeeAsLine.TryGetValue(ApplicationConstant.ADDITIONAL_PARAMETER.LINE_ITEM_KEYWORDS, out additionalFeeKeywords))
                    {
                        data.AdditionalFeeAsLineItemKeywords = additionalFeeKeywords;
                    }
                    if (additionalFeeAsLine.TryGetValue(ApplicationConstant.ADDITIONAL_PARAMETER.LINE_ITEM_TAX_TYPE, out additionalFeeTaxType))
                    {
                        data.AdditionalFeeTaxType = HandleAdditionalParamTaxType(additionalFeeTaxType);
                    }
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.EXCLUDE_FROM_CALCULATION_IF_LINE_TOTAL_IS_ZERO:
                    if (data.LineItems != null && data.LineItems.Any())
                    {
                        data.LineItems = data.LineItems.Select(x =>
                        {
                            if (Math.Abs(x.LineTotal) < 0.01m)
                            {
                                x.ExcludeFromCalculations = true;
                            }
                            return x;
                        }).ToList();
                    }
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.FETCH_DISCOUNT_PER_LINE_ITEM_USING_INVOICE_TOTAL_AND_DISCOUNT:
                    if (data.LineItems != null && data.LineItems.Any())
                    {
                        if (Math.Abs(data.TotalDiscount) >= 0.01m && data.TotalAmount >= 0.01m)
                        {
                            decimal decimalDiscount = data.TotalAmount / ((Math.Abs(data.TotalDiscount) + data.TotalAmount));
                            decimal discountPercentage = GetRounding((1 - decimalDiscount) * 100, 1);
                            data.LineItems = data.LineItems.Select(x =>
                            {
                                x.Discount = discountPercentage;
                                x.SectionDiscount.KeywordFound = "%";
                                x.SectionDiscount.OriginalString = $"{discountPercentage}%";
                                x.SectionDiscount.Value = discountPercentage;
                                return x;
                            }).ToList();
                        }
                    }
                    break;
                //case ApplicationConstant.ADDITIONAL_PARAMETER.CASE_BOTTLE_SEPARATOR:
                //    ReCalculateQuantityUisngCaseBottleSeparator(data, convertedValue);
                //    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.EXCLUDE_SPECIAL_TAX_IN_LINE_ITEMS:
                    if (data.LineItems != null && data.LineItems.Any())
                    {
                        data.LineItems = data.LineItems.Select(x =>
                        {
                            x.HasSpecialTax = false;
                            return x;
                        }).ToList();
                    }
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.CALCULATE_UNIT_PRICE_FROM_LINE_TOTAL_AND_QUANTITY:
                    CalculateUnitPriceFromLineTotalAndQuantity(data);
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.CALCULATE_QUANTITY_FROM_LINE_TOTAL_AND_UNIT_PRICE: 
                    CalculateQuantityFromLineTotalAndUntiPrice(data);
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.LINE_ITEM_WITH_JUST_LINE_TOTAL:
                    if (data.LineItems != null && data.LineItems.Any())
                    {
                        data.LineItems = data.LineItems.Select(x =>
                        {
                            var absLineTotal = Math.Abs(x.LineTotal);
                            var absUnitPrice = Math.Abs(x.UnitPrice);
                            var absTax = Math.Abs(x.Tax);
                            if (absLineTotal >= 0.01m && ((absUnitPrice == absLineTotal) || (absTax >= 0.01m && absUnitPrice == absLineTotal /GetTaxMultiply())) && x.Quantity <= 0.01m)
                            {
                                x.Quantity = 1;
                                return x;
                            }
                            if (absLineTotal >= 0.01m && absUnitPrice <= 0.01m && (x.Quantity <= 0.01m || x.Quantity == 1))
                            {
                                x.Quantity = 1;
                                x.UnitPrice = x.LineTotal;
                                return x;
                            }
                            return x;
                        }).ToList();
                    }
                    break;
                case ApplicationConstant.ADDITIONAL_PARAMETER.LINE_ITEM_WITH_JUST_LINE_TOTAL_AND_TAX_INCLUDED:
                    if (data.LineItems != null && data.LineItems.Any())
                    {
                        data.LineItems = data.LineItems.Select(x =>
                        {
                            var absLineTotal = Math.Abs(x.LineTotal);
                            var absUnitPrice = Math.Abs(x.UnitPrice);
                            var absTax = Math.Abs(x.Tax);
                            if (absTax >= 0.01m)
                            {
                                if (absLineTotal >= 0.01m && absUnitPrice <= 0.01m && (x.Quantity <= 0.01m || x.Quantity == 1))
                                {
                                    x.Quantity = 1;
                                    x.UnitPrice = x.LineTotal / GetTaxMultiply();
                                    x.HasTax = true;
                                    return x;
                                }
                            }
                            return x;
                        }).ToList();
                    }
                    break;
                default:
                    if (unprocessedData.ContainsKey(kvp.Key))
                    {
                        unprocessedData[kvp.Key] = kvp.Value;
                    }
                    else
                    {
                        unprocessedData.Add(kvp.Key, kvp.Value);
                    }
                    break;
            }
        }

        private void CalculateUnitPriceFromLineTotalAndQuantity(Invoice data)
        {
            if (data.LineItems != null && data.LineItems.Any())
            {
                var doesLineTotalsHaveTaxIncluded = data.LineItems.Sum(x => x.LineTotal) == data.TotalAmount;
                data.LineItems = data.LineItems.Select(x =>
                {
                    if (Math.Abs(x.Quantity) >= 0.01m && Math.Abs(x.LineTotal) >= 0.01m)
                    {
                        var lineTotal = Math.Abs(x.LineTotal);
                        if (x.HasTax == true && doesLineTotalsHaveTaxIncluded)
                        {
                            lineTotal = GetRounding(x.LineTotal / GetTaxMultiply(), data.DecimalPointUnitPrice);
                        }
                        if (x.HasSpecialTax == true)
                        {
                            lineTotal = GetRounding(lineTotal / GetSpecialTaxMultiply(), data.DecimalPointUnitPrice);
                        }
                        x.UnitPrice = GetRounding(lineTotal / x.Quantity, data.DecimalPointUnitPrice);
                    }
                    return x;
                }).ToList();
            }
        }

        private void CalculateQuantityFromLineTotalAndUntiPrice(Invoice data)
        {
            if (data.LineItems != null && data.LineItems.Any())
            {
                data.LineItems = data.LineItems.Select(x =>
                {
                    if (Math.Abs(x.UnitPrice) >= 0.01m && Math.Abs(x.LineTotal) >= 0.01m)
                    {
                        var lineTotal = Math.Abs(x.LineTotal);
                        if (x.HasTax == true)
                        {
                            lineTotal = GetRounding(x.LineTotal / GetTaxMultiply(), data.DecimalPointSubtotal);
                        }
                        if (x.HasSpecialTax == true)
                        {
                            lineTotal = GetRounding(lineTotal / GetSpecialTaxMultiply(), data.DecimalPointSubtotal);
                        }
                        x.Quantity = GetRounding(lineTotal / x.UnitPrice, data.DecimalPointQuantity);
                    }
                    return x;
                }).ToList();
            }
        }

        private static void ReCalculateQuantityUisngCaseBottleSeparator(Invoice data, object convertedValue)
        {
            var caseBottleSeparator = convertedValue.ToString();
            if (!string.IsNullOrEmpty(caseBottleSeparator) && data.LineItems != null && data.LineItems.Any())
            {
                data.LineItems = data.LineItems.Select(x =>
                {

                    if (!string.IsNullOrEmpty(x.WeightOrVolume))
                    {
                        var weightOrVolumeValue = ApplicationConstant.REGEX_PATTERN.GetQuantityFromWeightOrVolume(x.WeightOrVolume);
                        if (Money.TryParse(weightOrVolumeValue, out decimal weightOrVolume))
                        {
                            var splitQuantity = x.SectionQuantity.OriginalString.Split(new[] { caseBottleSeparator }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                            // we expect the length to be 2
                            if (splitQuantity.Length == 2)
                            {
                                if (Money.TryParse(splitQuantity[0], out decimal caseQty) && Money.TryParse(splitQuantity[1], out decimal bottleQty))
                                {
                                    x.Quantity = GetRounding((caseQty * weightOrVolume) + bottleQty, data.DecimalPointQuantity);
                                }
                            }
                            else if (splitQuantity.Length == 1)
                            {
                                if (Money.TryParse(splitQuantity[0], out decimal caseQty))
                                {
                                    x.Quantity = GetRounding(caseQty * weightOrVolume, data.DecimalPointQuantity);
                                }
                            }
                        }

                    }
                    return x;
                }).ToList();
            }
        }

        public virtual Invoice Execute(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam = null)
        {
            logBuilder.AppendInfo("Executing extraction; no implementation");
            return data;
        }

        private static void ConvertNegativeCreditNote(Invoice data)
        {
            foreach (var item in data.LineItems)
            {
                // Quantity x price must change sign once: a negative price is made positive, else the quantity is turned.
                // The line's discount is a percentage and its discount amount is always positive: neither changes.
                if (item.UnitPriceTaxExclusive < 0 || item.UnitPriceTaxInclusive < 0)
                {
                    item.UnitPriceTaxExclusive *= -1;
                    item.UnitPriceTaxInclusive *= -1;
                }
                else
                {
                    item.Quantity *= -1;
                }
                item.LineTotalTaxExclusive *= -1;
                item.LineTotalTaxInclusive *= -1;
                item.LineTotal *= -1;
                item.Tax *= -1;
                item.SpecialTax *= -1;
            }
            data.TotalAmount *= -1;
            data.TotalTax *= -1;
            data.TotalDiscount *= -1;
            data.Freight *= -1;
            data.TaxExclusiveFreight *= -1;
            data.TaxInclusiveFreight *= -1;
            data.AdditionalFees *= -1;
            data.TaxExclusiveAdditionalFee *= -1;
            data.TaxInclusiveAdditionalFee *= -1;
            data.RoundingAmount *= -1;
            data.CalculatedLinesTotal *= -1;
            // SubTotal is deliberately NOT flipped: it is left as derived, to match the shape of the CTB logic
            // (user decision, 2026-10-18). Don't "fix" this to mirror the totals above.
            data.Memo += "Converted negative credit note to positive values.";
        }
        public virtual Invoice Finalize(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam = null)
        {
            _logger.Info("Executing Finalize");
            // Note: SetTaxRates must run here because Execute and Finalize are invoked on
            // separate instances (see ProcessAttachments.ExecuteFile), so the TaxRate field set
            // during Execute does not survive into Finalize.
            SetTaxRates(data);
            // Additional parameters are applied once, up front, in InitializeDefaults (during Execute).
            // They are deliberately NOT re-processed here so non-idempotent flags are not applied twice.

            if (!string.IsNullOrWhiteSpace(data.AdditionalFeeAsLineItemKeywords))
            {
                LineItem? additionalFeeLineItem = data.LineItems.FirstOrDefault(x => $"{x.ProductCode} {x.Description}".Contains(data.AdditionalFeeAsLineItemKeywords, StringComparison.OrdinalIgnoreCase));
                if (additionalFeeLineItem != null)
                {
                    HandleAdditionalFeeAsLineItem(data, additionalFeeLineItem);
                }
            }

            if (!string.IsNullOrWhiteSpace(data.FreightAsLineItemKeywords))
            {
                LineItem? freightLineItem = data.LineItems.FirstOrDefault(x => $"{x.ProductCode} {x.Description}".Contains(data.FreightAsLineItemKeywords, StringComparison.OrdinalIgnoreCase));
                if (freightLineItem != null)
                {
                    HandleFreightAsLineItem(data, freightLineItem);
                }
            }

            List<LineItem> invalidLines = data.LineItems.Where(x => x.ExcludeFromCalculations).ToList();
            if (invalidLines.Any())
            {
                using (logBuilder.BeginScope($"{invalidLines.Count} Invalid line(s) / {data.LineItems.Count} total extracted lines: "))
                {
                    foreach (var line in invalidLines)
                    {
                        string identifer = $"{line.ProductCode} {line.Description}";
                        logBuilder.AppendWarning(string.IsNullOrWhiteSpace(identifer) ? "No line item identifier" : identifer.Trim());
                    }
                }
            }
            //filter invalid data
            //from execute logics
            var query = data.LineItems.Where(x => !x.ExcludeFromCalculations);

            //from allowZero properties:
            if (!data.IsAllowZeroQuantity)
            {
                query = query.Where(x => GetRounding(x.Quantity, data.DecimalPointQuantity) != 0);
            }
            if (!data.IsAllowZeroUnitPrice)
            {
                query = query.Where(x => GetRounding(x.UnitPriceTaxExclusive, data.DecimalPointUnitPrice) != 0 && GetRounding(x.UnitPriceTaxInclusive, data.DecimalPointUnitPrice) != 0);
            }
            data.LineItems = query.ToList();

            //If lineItems after filter is empty, then return data with no changes
            if (data.LineItems.Count == 0)
            {
                logBuilder.AppendWarning("Processed invoice has no valid line item.");
                _logger.Warn("Processed invoice has no valid line item");
                return data;
            }


            var lineItemsDiscount = data.LineItems.Sum(x => x.DiscountAmount);

            if (lineItemsDiscount != data.TotalDiscount)
            {
                HandleInvoiceDiscount(data, logBuilder);
            }


            var taxAmount = GetRounding(data.LineItems.Sum(x => x.Tax), data.DecimalPoint, MidpointRounding.AwayFromZero); // after discount 

            //If calculated tax is 0 but extracted tax is not; assume that tax is declared in invoice summary but not in line items
            if (taxAmount == 0 && data.TotalTax != 0)
            {
                taxAmount = HandleTaxSummary(data);
            }
            GetInvoiceFreightTaxType(data);
            //Get total before and after tax (using unit price * quantity for cross-check)
            //var invoiceTotalBeforeTax = GetRounding(data.LineItems.Sum(x => (x.Quantity * x.UnitPriceTaxExclusive * 1 - x.Discount / 100)), data.DecimalPoint, MidpointRounding.AwayFromZero);
            //var invoiceTotalAfterTax = GetRounding(data.LineItems.Sum(x => (x.Quantity * x.UnitPriceTaxInclusive * 1 - x.Discount / 100)), data.DecimalPoint, MidpointRounding.AwayFromZero);

            var invoiceTotalBeforeTax = GetRounding(
                data.LineItems.Sum(x => GetRounding((x.Quantity * x.UnitPriceTaxExclusive), data.DecimalPoint)),
                data.DecimalPoint, MidpointRounding.AwayFromZero);

            var invoiceTotalAfterTax = GetRounding(
                data.LineItems.Sum(x => GetRounding((x.Quantity * x.UnitPriceTaxInclusive), data.DecimalPoint)),
                data.DecimalPoint, MidpointRounding.AwayFromZero);

            // Tax figure used to reconcile the goods total. Each branch is paired with the discount basis that
            // naturally follows the invoice basis (the discount is derived from the extracted, basis-matching
            // LineTotal): a tax-INCLUSIVE invoice carries an inclusive discount and reconciles against the
            // pre-discount (gross) tax; a tax-EXCLUSIVE invoice carries an exclusive discount and reconciles
            // against the post-discount tax. Both collapse to the same goods total, so this is NOT literally
            // "tax before discount" for the exclusive branch - see GetPostDiscountPreTaxSubTotal.
            decimal taxAmountBeforeDiscount = data.IsSubtotalTaxInclusive ? invoiceTotalAfterTax - invoiceTotalBeforeTax : taxAmount; // negative on a negative credit note

            var totalDiscount = data.TotalDiscount;
            if (data.DocType == DocumentType.Type.CreditNote)
            {

                if (invoiceTotalBeforeTax < 0 && totalDiscount > 0) totalDiscount *= -1;  //credit note
                if (invoiceTotalBeforeTax > 0 && totalDiscount < 0) totalDiscount *= -1;  //credit note
                invoiceTotalAfterTax = GetRounding(invoiceTotalAfterTax - totalDiscount, data.DecimalPoint, MidpointRounding.AwayFromZero);
                data.TotalDiscount = totalDiscount; // the same sign as the lines, for the subtotal below
            }
            //Overwrite extracted with recalculated data
            //Keep copy of original extracted totalAmount
            data.CalculatedLinesTotal = invoiceTotalBeforeTax;
            // SubTotal is reported POST-discount and PRE-tax (goods, exclusive), so the summary reconciles as
            // TotalAmount = SubTotal + TotalTax (+ freight/additional-fee, + rounding).
            data.SubTotal = GetPostDiscountPreTaxSubTotal(invoiceTotalBeforeTax, data.TotalDiscount, taxAmountBeforeDiscount, taxAmount, data.DecimalPoint);
            data.TotalTax = taxAmount;
            decimal actualTotalAmount = data.TotalAmount;
            data.TotalAmount = invoiceTotalAfterTax;

            RecalculateFreight(data, data.FreightTaxType, actualTotalAmount);
            RecalculateAdditionalFee(data, data.AdditionalFeeTaxType);

            //Clean data before rounding
            CleanExtractData(data);

            data = InvoiceHelper.RoundWithExtractedTotal(data, actualTotalAmount, taxAmountBeforeDiscount, data.DecimalPoint);
            LineAgreement.Mark(data, GetSpecialTaxMultiply());
            data.Confidence = GetRecalculateConfidence(data);

            //If the docType is Credit Note and the total amount is negative, "revert" all the document values
            bool isNegativeCreditNote = data.DocType == DocumentType.Type.CreditNote && data.TotalAmount < 0;
            if (isNegativeCreditNote)
            {
                ConvertNegativeCreditNote(data);
            }
            return data;
        }

        /// <summary>
        /// Restates the invoice SubTotal on a POST-discount, PRE-tax (goods, tax-exclusive) basis - i.e. the taxable
        /// goods price AFTER discount - so the summary reconciles as
        ///     TotalAmount = SubTotal + TotalTax (+ freight / additional fee, + rounding).
        ///
        /// It is derived from the same building blocks the total reconciliation uses, and is therefore independent of
        /// whether the stored discount is on a tax-inclusive or tax-exclusive basis:
        ///     goodsFinalInclusive = calculatedLinesTotal - totalDiscount + taxForReconciliation
        ///     SubTotal            = goodsFinalInclusive - totalTax
        /// For a tax-EXCLUSIVE invoice, taxForReconciliation is the post-discount tax paired with an exclusive
        /// discount; for a tax-INCLUSIVE invoice it is the pre-discount (gross) tax paired with an inclusive discount.
        /// Both collapse to (calculatedLinesTotal - exclusive discount), the post-discount pre-tax goods subtotal.
        ///
        /// Freight and additional fee are intentionally excluded: they are separate summary categories with their own
        /// tax treatment. Credit-note sign normalisation is left to the caller.
        /// </summary>
        /// <param name="calculatedLinesTotal">Pre-discount, tax-exclusive goods total (Σ Quantity × UnitPriceExc).</param>
        /// <param name="totalDiscount">Invoice discount on its stored basis (inclusive or exclusive per invoice basis).</param>
        /// <param name="taxForReconciliation">The tax figure paired with the discount basis (see Finalize).</param>
        /// <param name="totalTax">Reported total tax (post-discount, Σ line tax).</param>
        /// <param name="decimalPoint">Rounding precision for the invoice total.</param>
        private static decimal GetPostDiscountPreTaxSubTotal(decimal calculatedLinesTotal, decimal totalDiscount, decimal taxForReconciliation, decimal totalTax, int decimalPoint)
        {
            decimal goodsFinalInclusive = calculatedLinesTotal - totalDiscount + taxForReconciliation;
            return GetRounding(goodsFinalInclusive - totalTax, decimalPoint, MidpointRounding.AwayFromZero);
        }

        private static void HandleInvoiceDiscount(Invoice data, LogHelper logger)
        {
            var invoiceDiscount = Math.Abs(data.TotalDiscount);
            var calculatedLineItemsDiscount = data.LineItems.Sum(x => x.DiscountAmount);
            var invoiceTotalBeforeTax = data.LineItems.Sum(x => (x.Quantity * x.UnitPriceTaxExclusive));
            var invoiceTotalAfterTax = data.LineItems.Sum(x => (x.Quantity * x.UnitPriceTaxInclusive));

            var totalAfterDiscount = data.IsDiscountAppliedAfterTax ? invoiceTotalAfterTax : invoiceTotalBeforeTax;
            //If this function is trigger because discount is found in line items but not specified in invoice sumamry
            // --> assign total discount 
            if (calculatedLineItemsDiscount != 0 && invoiceDiscount == 0)
            {
                data.TotalDiscount = calculatedLineItemsDiscount;
                return;
            }
            //If this function is triggered because discount not presented in line item level, but in invoice level
            // --> Distribute discount to line items based on their values
            if (calculatedLineItemsDiscount == 0 && invoiceDiscount != 0)
            {
                // The summary's discount is always an amount: IsDiscountPercentage is about the lines.
                var discountPercentage = 0.0m;
                if (totalAfterDiscount != 0) // else there is nothing to share the discount over
                {
                    discountPercentage = (invoiceDiscount / Math.Abs(totalAfterDiscount)) * 100;
                }
                if (discountPercentage > 0)
                {
                    decimal discountMultiply = 1 - (discountPercentage / 100.0m);
                    data.LineItems = data.LineItems
                        .Select(lineItem =>
                        {
                            lineItem.Tax = GetRounding(lineItem.Tax * discountMultiply, data.DecimalPointTax, MidpointRounding.AwayFromZero);
                            return lineItem;
                        })
                        .ToList();
                    // if this flag is used for something else in CTB or has other implications we need to revisit this
                    data.IsSubtotalTaxInclusive = false; // Ensure tax is treated as exclusive after discount
                }
                return;
            }
            //Will look further If the issue is value mismatch; currently there's no use case yet.
            logger.AppendWarning($"Mismatch between calculated discount ({calculatedLineItemsDiscount:0.####}) and extracted discount({invoiceDiscount:0.####})");
        }

        /// <summary>
        /// Summary-scope freight handling: infers the freight tax type when freight is stated only in the invoice
        /// summary (no per-line freight column) by comparing the summed line tax against the invoice total tax.
        /// The per-line freight scope (line-level freight column) is handled during Execute via the line's own
        /// freight tax breakdown instead.
        /// </summary>
        private void GetInvoiceFreightTaxType(Invoice data)
        {
            if (data.ApplyTaxToFreight)
            {
                data.FreightTaxType = (byte)ApplicationConstant.FEE_TAX_TYPE.EXCLUSIVE;
                return;
            }
            var lineTotal = GetRounding(data.LineItems.Sum(x => x.LineTotalTaxExclusive), data.DecimalPoint, MidpointRounding.AwayFromZero);
            var lineTax = GetRounding(data.LineItems.Sum(x => x.Tax), data.DecimalPoint, MidpointRounding.AwayFromZero);
            var freight = GetRounding(data.Freight, data.DecimalPoint, MidpointRounding.AwayFromZero);

            // Check if there is freight to process
            if (Math.Abs(freight) <= 0)
            {
                data.FreightTaxType = (byte)ApplicationConstant.FEE_TAX_TYPE.UNDEFINED;
                return;
            }

            // Tolerance for rounding errors
            var tolerance = Money.Unit(data.DecimalPoint - 1);

            // NoTax: when lineTax == data.TotalTax and there is freight
            if (Math.Abs(lineTax - data.TotalTax) <= tolerance)
            {
                data.FreightTaxType = (byte)ApplicationConstant.FEE_TAX_TYPE.NOTAX;
                return;
            }
            var freightTaxExclusive = GetRounding(freight / GetTaxMultiply(), data.DecimalPoint, MidpointRounding.AwayFromZero);
            var freightTax = GetRounding(freight - freightTaxExclusive, data.DecimalPoint, MidpointRounding.AwayFromZero);
            if (Math.Abs(lineTax + freightTax - data.TotalTax) <= tolerance)
            {
                data.FreightTaxType = (byte)ApplicationConstant.FEE_TAX_TYPE.INCLUSIVE;
                return;
            }


        }

        private decimal HandleTaxSummary(Invoice data)
        {
            var lineTotal = GetRounding(data.LineItems.Sum(x => (x.LineTotal)), data.DecimalPoint, MidpointRounding.AwayFromZero);
            var freight = GetRounding(data.TaxExclusiveFreight == 0 ? data.Freight : data.TaxExclusiveFreight, data.DecimalPoint, MidpointRounding.AwayFromZero);
            var additionalFee = GetRounding(data.AdditionalFees, data.DecimalPoint, MidpointRounding.AwayFromZero);
            var taxMulti = GetTaxMultiply();
            bool isTaxInAllItems = false;
            bool isTaxInFreight = false;
            //bool isTaxInAdditionalFee = false;
            decimal adjustedTax = 0;

            //If extracted total match all items assumed tax
            if (Math.Abs(data.TotalTax - lineTotal * TaxRate / 100) <= Money.Unit(Math.Max(data.DecimalPoint - 1, 0)))
            {
                isTaxInAllItems = true;
            }
            if (Math.Abs(data.TotalTax - (freight + lineTotal) * TaxRate / 100) <= Money.Unit(Math.Max(data.DecimalPoint - 1, 0)))
            {
                if(freight >= 0.01m)
                {
                    isTaxInFreight = true;
                }
                isTaxInAllItems = true;
            }
            ////If extracted tax match calculated line items subtotal and freight, then use it as total tax
            //if (Math.Abs(data.TotalTax - (freight + lineTotal + additionalFee) * TaxRate / 100) <= Math.Pow(0.1, Math.Max(data.DecimalPoint - 1, 0)))
            //{
            //    //isTaxInFreight = true;
            //    //isTaxInAllItems = true;
            //    isTaxInAdditionalFee = Math.Abs(additionalFee) > 0;
            //}


            if (isTaxInAllItems)
            {
                if (data.IsTaxExclusive)
                {
                    data.LineItems = data.LineItems.Select(x =>
                    {
                        x.LineTotalTaxExclusive = x.LineTotalTaxExclusive == 0 ? x.LineTotal : x.LineTotalTaxExclusive;
                        x.UnitPriceTaxExclusive = x.UnitPriceTaxExclusive == 0 ? x.UnitPrice : x.UnitPriceTaxExclusive;
                        x.UnitPriceTaxInclusive = GetRounding(x.UnitPriceTaxExclusive * taxMulti, data.DecimalPointUnitPrice, MidpointRounding.AwayFromZero);
                        x.LineTotalTaxInclusive = GetRounding(x.LineTotalTaxExclusive * taxMulti, data.DecimalPointSubtotal, MidpointRounding.AwayFromZero);
                        x.Tax = GetRounding((x.LineTotalTaxInclusive - x.LineTotalTaxExclusive), data.DecimalPointTax, MidpointRounding.AwayFromZero);
                        return x;
                    }).ToList();
                }
                else
                {
                    data.LineItems = data.LineItems.Select(x =>
                    {
                        x.LineTotalTaxInclusive = x.LineTotalTaxInclusive == 0 ? x.LineTotal : x.LineTotalTaxInclusive;
                        x.UnitPriceTaxInclusive = x.UnitPriceTaxInclusive == 0 ? x.UnitPrice : x.UnitPriceTaxInclusive;
                        x.UnitPriceTaxExclusive = GetRounding(x.UnitPriceTaxInclusive / taxMulti, data.DecimalPointUnitPrice, MidpointRounding.AwayFromZero);
                        x.LineTotalTaxExclusive = GetRounding(x.LineTotalTaxInclusive / taxMulti, data.DecimalPointSubtotal, MidpointRounding.AwayFromZero);
                        x.Tax = GetRounding((x.LineTotalTaxInclusive - x.LineTotalTaxExclusive), data.DecimalPointTax, MidpointRounding.AwayFromZero);
                        return x;
                    }).ToList();
                }
                adjustedTax += GetRounding(data.LineItems.Sum(x => (x.Tax)), data.DecimalPointTax, MidpointRounding.AwayFromZero);
            }
            if (Math.Abs(data.Freight) > 0)
            {
                if (data.ApplyTaxToFreight || isTaxInFreight)
                {
                    data.TaxExclusiveFreight = data.Freight;
                    data.TaxInclusiveFreight = GetRounding(data.Freight * taxMulti, data.DecimalPoint);
                }
                else
                {
                    data.TaxExclusiveFreight = data.Freight;
                    data.TaxInclusiveFreight = data.Freight;
                }
                adjustedTax += GetRounding(data.TaxInclusiveFreight - data.TaxExclusiveFreight, data.DecimalPointTax, MidpointRounding.AwayFromZero);
                if(isTaxInAllItems && isTaxInFreight)
                {
                    data.IsSubtotalTaxInclusive = true;
                }
                //GetInvoiceFreightTaxType(data);
                //if (data.FreightTaxType == (byte)ApplicationConstant.FEE_TAX_TYPE.EXCLUSIVE)
                //{
                //    data.TaxExclusiveFreight = data.TaxExclusiveFreight == 0 ? data.Freight : data.TaxExclusiveFreight;
                //    data.TaxInclusiveFreight = GetRounding(data.TaxExclusiveFreight * taxMulti, data.DecimalPoint, MidpointRounding.AwayFromZero);
                //}
                //else if (data.FreightTaxType == (byte)ApplicationConstant.FEE_TAX_TYPE.INCLUSIVE)
                //{
                //    data.TaxInclusiveFreight = data.TaxInclusiveFreight == 0 ? data.Freight : data.TaxInclusiveFreight;
                //    data.TaxExclusiveFreight = GetRounding(data.TaxInclusiveFreight / taxMulti, data.DecimalPoint, MidpointRounding.AwayFromZero);
                //}
                //else
                //{
                //    data.TaxInclusiveFreight = data.TaxInclusiveFreight == 0 ? data.Freight : data.TaxInclusiveFreight;
                //    data.TaxExclusiveFreight = data.TaxInclusiveFreight;
                //}
                //adjustedTax += GetRounding(data.TaxInclusiveFreight - data.TaxExclusiveFreight, data.DecimalPointTax, MidpointRounding.AwayFromZero);
            }
            // Summary-scope additional-fee tax is folded into the invoice total tax by RecalculateAdditionalFee
            // (called from Finalize); it is deliberately not reconstructed here to avoid double-counting.

            return adjustedTax;
        }

        private static void CleanExtractData(Invoice data)
        {
            data.InvoiceNumber = TextHelper.GetCleanText(data.InvoiceNumber);
            data.OrderReferenceNumber = TextHelper.GetCleanText(data.OrderReferenceNumber);
            data.LineItems = data.LineItems.Select(x =>
            {
                x.Description = TextHelper.GetCleanText(x.Description);
                x.ProductCode = TextHelper.GetCleanText(x.ProductCode);
                x.UnitOfMeasure = TextHelper.GetCleanText(x.UnitOfMeasure);
                x.UnitPriceTaxExclusive = GetRounding(x.UnitPriceTaxExclusive, data.DecimalPointUnitPrice);
                x.UnitPriceTaxInclusive = GetRounding(x.UnitPriceTaxInclusive, data.DecimalPointUnitPrice);
                x.LineTotalTaxExclusive = GetRounding(x.LineTotalTaxExclusive, data.DecimalPointSubtotal);
                x.LineTotalTaxInclusive = GetRounding(x.LineTotalTaxInclusive, data.DecimalPointSubtotal);
                x.Quantity = GetRounding(x.Quantity, data.DecimalPointQuantity);
                x.Discount = GetRounding(x.Discount, data.DecimalPoint);
                x.DiscountAmount = GetRounding(x.DiscountAmount, data.DecimalPoint);
                x.AdditionalFees = GetRounding(x.AdditionalFees, data.DecimalPoint);
                x.Tax = GetRounding(x.Tax, data.DecimalPointTax);
                return x;
            }).ToList();
        }

        public decimal GetTaxMultiply()
        {
            return 1 + TaxRate / 100.0m;
        }

        /// <summary>
        /// Collapses the tri-state <see cref="LineItem.HasTax"/> into a definite decision for the recalculation math.
        /// When the extraction gave a confident value (true/false) it is honoured as-is; only when it is null
        /// (unknown - no tax column / empty cell) does the caller's inference take over. A non-zero extracted
        /// <see cref="LineItem.Tax"/> is treated as evidence of GST even in the unknown case.
        /// This is the single boundary where the nullable flag becomes a bool; downstream math keeps using a plain bool.
        /// </summary>
        /// <param name="item">The line item being processed.</param>
        /// <param name="inferredFromResidual">
        /// The processor's own residual/mismatch inference, consulted only when <see cref="LineItem.HasTax"/> is null.
        /// Pass false for logics that deliberately trust the flag and do not infer (e.g. the derive-unit-price logics).
        /// </param>
        protected bool ResolveHasTax(LineItem item, bool inferredFromResidual = false)
        {
            return item.HasTax ?? (Math.Abs(item.Tax) > 0.0m || inferredFromResidual);
        }

        public decimal GetDiscountMultiplyForPercentage(decimal discountPercentage)
        {
            return (1 - discountPercentage / 100);
        }

        /// <summary>
        /// Get discount amount from line item value, in flat amount.
        ///     i.e 50%  -> subtotal * 0.5
        ///         0.5% -> subtotal * 0.005
        ///         0.5  -> 0.5
        /// Consolidated from the (deprecated) InvoiceHelper; uses the country-aware tax multiply.
        /// </summary>
        public decimal GetDiscountAmount(Invoice data, LineItem lineItem)
        {
            // An amount off each unit becomes one off the line; a percentage is the same for both.
            if (data.IsDiscountInUnitPrice && !lineItem.IsLineItemDiscountInPercentage)
            {
                decimal unitPriceAfterDiscount = Math.Abs(lineItem.UnitPrice - Math.Abs(lineItem.Discount));
                decimal discountAmount = Math.Abs((lineItem.Quantity * lineItem.UnitPrice) - (lineItem.Quantity * unitPriceAfterDiscount));
                lineItem.Discount = discountAmount;
            }
            if (lineItem.Discount == 0)
            {
                return lineItem.Discount;
            }

            bool isDiscountBeforeTax = data.IsDiscountAppliedBeforeTax;
            var isDiscountAppliedBeforeTax = isDiscountBeforeTax ? true : IsDiscountAppliedBeforeTax(lineItem);

            decimal discountRecorded = Math.Abs(lineItem.Discount);
            decimal totalRecorded = Math.Abs(lineItem.LineTotal);

            if (lineItem.IsLineItemDiscountInPercentage)
            {
                decimal discountMultiply = GetDiscountMultiplyForPercentage(ReadPercentage(lineItem));
                decimal total = lineItem.UnitPrice * lineItem.Quantity * discountMultiply;
                if (Math.Abs(Math.Round(total, data.DecimalPointSubtotal) - lineItem.LineTotal) <= 0.02m)
                {
                    totalRecorded = lineItem.LineTotal;//total / discountMultiply;
                    data.IsLineTotalTaxExclusive = true;
                }
            }

            if (isDiscountAppliedBeforeTax && lineItem.IsLineItemDiscountInPercentage)
            {
                // Without a quantity or a price there is nothing to compare the total with: the strategies that work the
                // missing figure out take the total on the price's own basis, so the discount does too.
                bool nothingToCompare = lineItem.Quantity == 0 || lineItem.UnitPrice == 0;
                if (!data.IsLineTotalTaxExclusive && !nothingToCompare)
                {
                    decimal totalBeforeTax = totalRecorded / GetTaxMultiply(lineItem);
                    if (totalBeforeTax == 0)
                    {
                        return 0.0m; // Avoid division by zero
                    }
                    totalRecorded = totalBeforeTax;
                }
            }

            //If it's percentage => convert to amount from subtotal
            if (lineItem.IsLineItemDiscountInPercentage)
            {
                decimal percentage = ReadPercentage(lineItem);
                // Everything is off: the total can't tell what it was before, the price can.
                if (percentage == 100)
                {
                    return Math.Round(Math.Abs(lineItem.UnitPrice * lineItem.Quantity), 3);
                }
                return Math.Round((totalRecorded / (1 - percentage / 100)) - totalRecorded, 3);
            }
            //If it's amount => return the amount
            return Math.Round(discountRecorded, 3);
        }

        /// <summary>
        /// Get discount percentage from line item value, in rate format.
        ///     i.e 50%  -> 50
        ///         0.5% -> 0.5
        /// Consolidated from the (deprecated) InvoiceHelper.
        /// </summary>
        public decimal GetDiscountPercentage(Invoice data, LineItem detail)
        {
            decimal discountRecorded = Math.Abs(detail.Discount);
            decimal totalRecorded = Math.Abs(detail.LineTotal);
            if (discountRecorded == 0 || totalRecorded + discountRecorded == 0) return 0.0m;
            //If it's percentage => convert to amount from subtotal
            if (detail.IsLineItemDiscountInPercentage)
            {
                return Math.Round(ReadPercentage(detail), 3, MidpointRounding.ToZero);
            }
            //If it's amount => return the percentage by using subtotal
            return Math.Round((discountRecorded / (totalRecorded + discountRecorded)) * 100, 3);
        }

        /// <summary>
        /// A percentage discount, in percent: 5 for "5%" and for "-5%". What the cell prints with a "%" is meant as printed.
        /// Under a "%" header a bare 0.05 may also be a fraction (5%): it is one only when the line total says so.
        /// </summary>
        private decimal ReadPercentage(LineItem item)
        {
            decimal read = Math.Abs(item.Discount);
            if (read >= 1 || item.SectionDiscount.OriginalString.Contains('%')) return read;

            decimal price = Math.Abs(item.Quantity * item.UnitPrice), total = Math.Abs(item.LineTotal), tax = GetTaxMultiply(item);
            // How far the line total is from the price less the percentage, without or with tax.
            decimal Off(decimal percentage)
            {
                decimal net = price * GetDiscountMultiplyForPercentage(percentage);
                return Math.Min(Math.Abs(total - net), Math.Abs(total - net * tax));
            }
            decimal fraction = Off(read * 100);
            return price > 0 && total > 0 && fraction <= Math.Max(0.05m, 0.005m * total) && fraction < Off(read) ? read * 100 : read;
        }

        private bool IsDiscountAppliedBeforeTax(LineItem item)
        {
            var lineTotal = item.LineTotal;
            var tolerance = Money.Unit(1);
            decimal lineTotalWithDiscount;
            if (item.IsLineItemDiscountInPercentage)
            {
                // Percentage discount
                lineTotalWithDiscount = item.Quantity * item.UnitPrice * GetDiscountMultiplyForPercentage(ReadPercentage(item));
            }
            else
            {
                // Flat amount discount
                lineTotalWithDiscount = (item.Quantity * item.UnitPrice) - item.Discount;
            }
            var lineTotalWithDiscountAndTax = lineTotalWithDiscount * GetTaxMultiply(item);
            if (Math.Abs(lineTotal - lineTotalWithDiscountAndTax) <= tolerance)
            {
                return true;
            }
            return false;
        }

        public decimal GetTaxMultiply(LineItem item)
        {
            return ResolveHasTax(item) ? GetTaxMultiply() : 1.0m;
        }

        public decimal GetSpecialTaxMultiply()
        {
            return 1 + SpecialTaxRate / 100;
        }

        public decimal GetSpecialtaxMultiply(LineItem item)
        {
            return item.HasSpecialTax == true ? GetSpecialTaxMultiply() : 1.0m;
        }

        /// <summary>
        /// Hanlde situation where freight is found in line items
        /// Determine tax type and values to get total tax, then exclude from calculations
        /// </summary>
        /// <param name="data"></param>
        /// <param name="item"></param>
        public void HandleFreightAsLineItem(Invoice data, LineItem item)
        {
            //Usually if freight declared as line item in invoice, it is stored in total value
            decimal freightCost = item.LineTotal;
            if (freightCost == 0 && item.UnitPrice != 0)
            {
                freightCost = item.UnitPrice;
            }
            //Deermine tax type, based on conversion result of extraction -> Invoice object
            //Only when it is not defined in invoice object before
            if (data.FreightTaxType == (byte)ApplicationConstant.FEE_TAX_TYPE.UNDEFINED && item.HasTax == true)
            {
                data.FreightTaxType = (byte)(data.IsTaxExclusive ? ApplicationConstant.FEE_TAX_TYPE.EXCLUSIVE : ApplicationConstant.FEE_TAX_TYPE.INCLUSIVE);
            }
            data.Freight = GetRounding(freightCost, data.DecimalPoint);
            item.ExcludeFromCalculations = true; //Exclude from calculations;

        }

        /// <summary>
        /// Hanlde situation where additional fee is found in line items
        /// Determine tax type and values to get total tax
        /// </summary>
        /// <param name="data"></param>
        /// <param name="item"></param>
        public void HandleAdditionalFeeAsLineItem(Invoice data, LineItem item)
        {
            //Usually if freight declared as line item in invoice, it is stored in total value
            decimal additionalFee = item.LineTotal;

            //Unless specified from additional parameter handling, if Freight tax type is not defined, defaulted to noTax
            if (data.AdditionalFeeTaxType == (byte)ApplicationConstant.FEE_TAX_TYPE.UNDEFINED)
            {
                data.AdditionalFeeTaxType = (byte)(ApplicationConstant.FEE_TAX_TYPE.NOTAX);
            }
            decimal exGstCost = additionalFee;
            decimal incGstCost = additionalFee;
            switch ((byte)data.AdditionalFeeTaxType)
            {
                case (byte)ApplicationConstant.FEE_TAX_TYPE.EXCLUSIVE:
                    exGstCost = additionalFee;
                    incGstCost = additionalFee * GetTaxMultiply();
                    break;
                case (byte)ApplicationConstant.FEE_TAX_TYPE.INCLUSIVE:
                    incGstCost = additionalFee;
                    exGstCost = additionalFee / GetTaxMultiply();
                    break;
                default:
                    break;
            }
            item.UnitPriceTaxExclusive = exGstCost;
            item.UnitPriceTaxInclusive = incGstCost;
            item.LineTotalTaxExclusive = exGstCost;
            item.LineTotalTaxInclusive = incGstCost;
            item.Quantity = 1.0m;
            item.Tax = incGstCost - exGstCost;
            //If for some reason it is exclude from calculation previously, then include it back
            item.ExcludeFromCalculations = false;
        }

        /// <summary>
        /// Splits a freight / additional-fee amount into its (exclusive, inclusive, tax) triple under its own
        /// <see cref="ApplicationConstant.FEE_TAX_TYPE"/>, independent of the goods tax basis. Pure math, no rounding.
        /// UNDEFINED is treated as NOTAX (passthrough) at line scope; the invoice-level heuristic still resolves
        /// any rolled-up freight in Finalize.
        /// </summary>
        protected (decimal exclusive, decimal inclusive, decimal tax) ApplyFeeTax(decimal amount, byte feeTaxType)
        {
            decimal taxMultiply = GetTaxMultiply();
            switch (feeTaxType)
            {
                case (byte)ApplicationConstant.FEE_TAX_TYPE.EXCLUSIVE:
                    decimal exc = amount;
                    decimal incFromExc = exc * taxMultiply;
                    return (exc, incFromExc, incFromExc - exc);
                case (byte)ApplicationConstant.FEE_TAX_TYPE.INCLUSIVE:
                    decimal inc = amount;
                    decimal excFromInc = inc / taxMultiply;
                    return (excFromInc, inc, inc - excFromInc);
                case (byte)ApplicationConstant.FEE_TAX_TYPE.NOTAX:
                case (byte)ApplicationConstant.FEE_TAX_TYPE.UNDEFINED:
                default:
                    return (amount, amount, 0.0m);
            }
        }

        /// <summary>
        /// Computes and stores the full exc/incl/tax breakdown for a line item's freight and additional fee,
        /// each under its own tax type (per-line override, else the invoice-level type). The values are stored
        /// on the line as a parallel set to the goods figures; how they fold into the invoice summary
        /// (merge into subtotal/total tax, emit as a line item, etc.) is decided separately, later.
        /// </summary>
        protected void PopulateFeeAndFreightTax(Invoice data, LineItem item)
        {
            byte freightType = item.FreightTaxType ?? data.FreightTaxType;
            byte feeType = item.AdditionalFeeTaxType ?? data.AdditionalFeeTaxType;
            item.FreightTaxType = freightType;
            item.AdditionalFeeTaxType = feeType;

            var freight = ApplyFeeTax(item.Freight, freightType);
            item.FreightTaxExclusive = GetRounding(freight.exclusive, data.DecimalPoint);
            item.FreightTaxInclusive = GetRounding(freight.inclusive, data.DecimalPoint);
            item.FreightTax = GetRounding(freight.tax, data.DecimalPointTax);

            var fee = ApplyFeeTax(item.AdditionalFees, feeType);
            item.AdditionalFeeTaxExclusive = GetRounding(fee.exclusive, data.DecimalPoint);
            item.AdditionalFeeTaxInclusive = GetRounding(fee.inclusive, data.DecimalPoint);
            item.AdditionalFeeTax = GetRounding(fee.tax, data.DecimalPointTax);
        }


        public static decimal GetRounding(decimal value, int decimalPoint = ApplicationConstant.DEFAULT_ROUNDING, MidpointRounding option = MidpointRounding.ToZero)
        {
            // A division leaves 99.999... where the sum is 100, which ToZero would cut to 99.99: settle that first.
            return Math.Round(Math.Round(value, 12), decimalPoint, option);
        }

        public bool IsLineItemAccurate(LineItem item, out decimal variance, bool usingLineTotal = true, bool discountIncludeAdditionalFee = false, decimal margin = 0.3m)
        {
            //Compare the actual total vs recalculated total
            //Margin of error = 0.1
            decimal discountMultiply = 1 - item.Discount / 100;

            decimal calculatedSubTotal = discountIncludeAdditionalFee ?
                (item.UnitPriceTaxInclusive * item.Quantity + item.AdditionalFees + item.Freight) * discountMultiply
                :
                (item.UnitPriceTaxInclusive * item.Quantity) * discountMultiply + item.AdditionalFees + item.Freight;
            decimal calculatedSubTotalBeforeSpecialTax = calculatedSubTotal / this.GetSpecialtaxMultiply(item);
            variance = usingLineTotal ?
                Math.Abs(item.LineTotal - calculatedSubTotal) //Using LineTotal as reference
                :
                Math.Abs(item.LineTotalTaxInclusive - calculatedSubTotal); // using Recalculated total (variance due to rounding)
            decimal varianceBeforeSpecialTax = usingLineTotal
                ?
                Math.Abs(item.LineTotal - calculatedSubTotalBeforeSpecialTax) //Using LineTotal as reference
                :
                Math.Abs(item.LineTotalTaxInclusive - calculatedSubTotalBeforeSpecialTax); // using Recalculated total (variance due to rounding)
            bool res = Math.Abs(variance) <= margin || Math.Abs(varianceBeforeSpecialTax) <= margin;
            return res;
        }

        /// <summary>
        /// Get original subtotal for the line item before considering additionalFee and discount, assuming for a line item:
        /// (Original Total + AdditionalFee + Freight) * (1 - Discount Percentage) = LineTotal (discountIncludeAdditionalFee = true)
        ///OR
        /// Original Total * (1 - Discount Percentage) + AdditionalFee + Freight = LineTotal (discountIncludeAdditionalFee = false)
        /// (Note: The later is more in standard principle, which set as default calculation)
        /// </summary>
        /// <param name="item"></param>
        /// <param name="discountIncludeAdditionalFee"></param>
        /// <returns></returns>
        public virtual decimal GetCalclulatedLineTotal(Invoice data, LineItem item)
        {
            bool isTaxInclusive = data.IsSubtotalTaxInclusive;
            decimal calclulatedLinetTotal = 0.0m;
            if (item.LineTotal == 0 && data.IsProcessedUsingRawExtraction)
            {
                if (isTaxInclusive)
                {
                    item.LineTotal = item.LineTotalTaxInclusive;
                }
                else
                {
                    item.LineTotal = item.LineTotalTaxExclusive;
                }
            }
            if (item.Discount == 100)
            {
                calclulatedLinetTotal = item.LineTotal;
            }
            else
            {
                calclulatedLinetTotal = item.LineTotal / (1 - item.Discount / 100);
            }
            return GetRounding(calclulatedLinetTotal, data.DecimalPoint);
        }

        /// <summary>
        /// Adjust line item's details based on tax indication
        /// Implemented when all missing fields in line item are filled
        /// // DEPRECATED: Due to Special tax not considered
        /// </summary>
        /// <param name="item"></param>
        /// <param name="hasTax"></param>
        /// <param name="isTaxInclusive">true => using inclusive prices as placeholder, false => exclusive prices</param>
        /// <returns></returns>
        //public virtual void AdjustLineItem(LineItem item, bool isTaxInclusive = false, bool discountIncludeAdditionalFee = false, bool taxAfterDiscount = true)
        //{
        //    double discountMultiply = 1 - item.Discount / 100;
        //    double taxDiscountMultiply = taxAfterDiscount ? discountMultiply : 1;
        //    if (isTaxInclusive)
        //    {
        //        //Exlcusive unit price and total before discount
        //        item.UnitPriceTaxExclusive = GetRounding(item.HasTax ? item.UnitPriceTaxInclusive / GetTaxMultiply() : item.UnitPriceTaxInclusive, Rounding);
        //        item.LineTotalTaxExclusive = GetRounding(item.UnitPriceTaxExclusive * item.Quantity, Rounding);
        //        //Tax after discount
        //        item.Tax = GetRounding((item.LineTotalTaxInclusive - item.LineTotalTaxExclusive) * taxDiscountMultiply, Rounding);
        //        var adjustedLineTotal = discountIncludeAdditionalFee ?
        //            (item.UnitPriceTaxInclusive * item.Quantity + item.AdditionalFees + item.Freight) * discountMultiply
        //            :
        //            (item.UnitPriceTaxInclusive * item.Quantity) * discountMultiply + item.AdditionalFees + item.Freight;
        //        item.LineTotal = GetRounding(adjustedLineTotal, Rounding);
        //    }
        //    else
        //    {
        //        //Like above, but for tax exclusive specifically
        //        item.UnitPriceTaxInclusive = GetRounding(item.HasTax ? item.UnitPriceTaxExclusive * GetTaxMultiply() : item.UnitPriceTaxExclusive, Rounding);
        //        item.LineTotalTaxInclusive = GetRounding(item.UnitPriceTaxInclusive * item.Quantity, Rounding);
        //        item.Tax = GetRounding((item.LineTotalTaxInclusive - item.LineTotalTaxExclusive) * taxDiscountMultiply, Rounding);
        //        var adjustedLineTotal = discountIncludeAdditionalFee ?
        //            (item.UnitPriceTaxExclusive * item.Quantity + item.AdditionalFees + item.Freight) * discountMultiply
        //            :
        //            (item.UnitPriceTaxExclusive * item.Quantity) * discountMultiply + item.AdditionalFees + item.Freight;
        //        item.LineTotal = GetRounding(adjustedLineTotal, Rounding);
        //    }
        //}

        /// <summary>
        /// Checking Tax indicator for a line item (may get overwritten by core logic
        /// Call it after GetDiscountAmount, and before item.Discount is overwritten with the percentage.
        /// </summary>
        /// <param name="item"></param>
        /// <param name="exceptionError"></param>
        /// <param name="discountIncludeAdditionalFee"></param>
        /// <returns></returns>
        public virtual bool lineItemHasTax(LineItem item, out Exception? exceptionError, out bool mismatch, bool discountIncludeAdditionalFee = false)
        {
            mismatch = false;
            exceptionError = null;
            decimal margin = 0.3m;
            bool hasTax = false;

            // Goods less the line's discount: a percentage of them, or an amount (off the size of a negative line too).
            decimal LessDiscount(decimal goods) => item.IsLineItemDiscountInPercentage
                ? goods * GetDiscountMultiplyForPercentage(ReadPercentage(item))
                : goods - Math.Sign(goods) * Math.Abs(item.Discount);
            try
            {
                if (ResolveHasTax(item))
                {
                    hasTax = true;
                }
                //if (item.Quantity == 0 && item.UnitPrice != 0)
                //{
                //    item.Quantity = GetRounding(item.LineTotal / item.UnitPrice);
                //}
                //Consider taxable subtotal as price after freight and additional fee, and discount
                decimal calculatedLineTotal = discountIncludeAdditionalFee ?
                    LessDiscount(item.UnitPrice * item.Quantity + item.AdditionalFees + item.Freight) // AdditionalFees have discount applied
                    :
                    LessDiscount(item.UnitPrice * item.Quantity) + item.AdditionalFees + item.Freight;// AdditionalFees doesn't included in discount
                //If for some reason calculated total is 0 but not extracted line total, then mismatch.
                //A missing quantity or price says nothing about tax: the line's own flag still stands.
                if (calculatedLineTotal == 0 && item.LineTotal != 0)
                {
                    mismatch = true;
                    return hasTax;
                }


                mismatch = Math.Abs(calculatedLineTotal - item.LineTotal) > margin; //only return mismatch if hasTax is true after checking margin
                return hasTax;
            }
            catch (Exception ex)
            {
                exceptionError = ex;
                return false;
            }

        }

        //public virtual bool AllLineItemHasTax(Invoice data, out Exception? exceptionError, out bool mismatch, bool discountIncludeAdditionalFee = false)
        //{
        //    mismatch = false;
        //    exceptionError = null;
        //    try
        //    {

        //        if (data.TotalTax == 0)
        //        {
        //            return false;
        //        }
        //        double assumedTax = data.TotalAmount - (data.SubTotal ?? 0);



        //    }
        //    catch (Exception ex)
        //    {
        //        exceptionError = ex;
        //        return false;
        //    }

        //}

        public virtual decimal GetTax(LineItem item, bool isTaxExlusive, bool isTaxIncludeFreight, bool isTaxIncludeAdditionalFee)
        {
            decimal tax = 0.0m;
            //Get taxable income
            decimal taxableIncome = isTaxExlusive ?
                item.UnitPriceTaxExclusive * item.Quantity
                :
                item.UnitPriceTaxInclusive * item.Quantity;
            if (isTaxIncludeFreight) { taxableIncome += item.Freight; }
            if (isTaxIncludeAdditionalFee) { taxableIncome += item.AdditionalFees; }
            tax = GetRounding(taxableIncome * GetTaxMultiply(), Rounding);
            return tax;
        }
        /// <summary>
        /// Summary-scope freight handling: resolves the summary freight into its exclusive/inclusive split and
        /// folds its tax into the invoice total, for the case where freight is stated only in the invoice summary
        /// (no per-line freight column) with a has-tax / no-tax indicator. The per-line freight scope is handled
        /// during Execute via the line's own freight tax breakdown.
        /// Note: the `data.Freight == 0 => sum of line freight` rollup below is the current bridge from the
        /// line scope; once per-line freight is folded into the line total it must be gated so a per-line freight
        /// is not also counted here.
        /// </summary>
        /// <param name="data"></param>
        /// <param name="feeTaxType"></param>
        /// <param name="actualTotalAmount"></param>
        public virtual void RecalculateFreight(Invoice data, byte feeTaxType, decimal actualTotalAmount)
        {
            //GetInvoiceFreightTaxType(data);
            //If freight in invoice summary is 0 but line item has freight, then recalculate freight
            if (Math.Abs(data.Freight) == 0)
            {
                data.Freight = data.LineItems.Sum(item => item.Freight);
            }
            //If freight is found, then recalculate tax exclusive and inclusive freight based on tax type indicator
            if (Math.Abs(data.Freight) > 0 || Math.Abs(data.TaxExclusiveFreight) > 0 || Math.Abs(data.TaxInclusiveFreight) > 0)
            {
                switch (feeTaxType)
                {
                    case (byte)ApplicationConstant.FEE_TAX_TYPE.EXCLUSIVE:
                        data.TaxExclusiveFreight = GetRounding(data.Freight, this.Rounding, MidpointRounding.AwayFromZero);
                        data.TaxInclusiveFreight = GetRounding(data.TaxExclusiveFreight * GetTaxMultiply(), this.Rounding, MidpointRounding.AwayFromZero);
                        data.TotalTax += GetRounding(data.TaxInclusiveFreight - data.TaxExclusiveFreight, data.DecimalPoint, MidpointRounding.AwayFromZero);
                        break;
                    case (byte)ApplicationConstant.FEE_TAX_TYPE.INCLUSIVE:
                        data.TaxInclusiveFreight = GetRounding(data.Freight, this.Rounding, MidpointRounding.AwayFromZero);
                        data.TaxExclusiveFreight = GetRounding(data.TaxInclusiveFreight / GetTaxMultiply(), this.Rounding, MidpointRounding.AwayFromZero);
                        data.TotalTax += GetRounding(data.TaxInclusiveFreight - data.TaxExclusiveFreight, data.DecimalPoint, MidpointRounding.AwayFromZero);
                        break;
                    case (byte)ApplicationConstant.FEE_TAX_TYPE.NOTAX:
                        data.TaxExclusiveFreight = GetRounding(data.Freight, this.Rounding, MidpointRounding.AwayFromZero);
                        data.TaxInclusiveFreight = GetRounding(data.Freight, this.Rounding, MidpointRounding.AwayFromZero);
                        break;
                    default:
                        InvoiceHelper.CalculateFreight(data, actualTotalAmount, this.TaxRate / 100, this.Rounding);
                        break;
                }
            }
        }

        /// <summary>
        /// Summary-scope additional-fee handling: resolves the summary additional fee (data.AdditionalFees) into its
        /// exclusive/inclusive split and folds its tax into the invoice total, for the case where the fee is stated
        /// only in the invoice summary (no per-line additional-fee column) with a tax-type indicator. The per-line
        /// additional-fee scope is handled during Execute via the line's own tax breakdown. Unlike freight, this does
        /// NOT roll up per-line fees - those belong to the line scope.
        /// </summary>
        public virtual void RecalculateAdditionalFee(Invoice data, byte feeTaxType)
        {
            if (Math.Abs(data.AdditionalFees) == 0) return;
            var (exclusive, inclusive, tax) = ApplyFeeTax(data.AdditionalFees, feeTaxType);
            data.TaxExclusiveAdditionalFee = GetRounding(exclusive, this.Rounding, MidpointRounding.AwayFromZero);
            data.TaxInclusiveAdditionalFee = GetRounding(inclusive, this.Rounding, MidpointRounding.AwayFromZero);
            data.TotalTax += GetRounding(tax, data.DecimalPointTax, MidpointRounding.AwayFromZero);
        }
        /// <summary>
        /// The invoice's confidence (0.0-1.0): line items 40 (IsAccurate share), tax 40 (declared vs line tax), rounding 20.
        /// The formula and its breakdown for the UI live in <see cref="InvoiceConfidence"/> (moved there 2026-10-18,
        /// unchanged), so what the UI explains is what was computed.
        /// </summary>
        private double GetRecalculateConfidence(Invoice data) => InvoiceConfidence.Explain(data).Confidence;

        public virtual void HandleInvoiceDiscountAsLineItem(Invoice invoice, decimal lineItemsDiscount)
        {
            //Handling discount
            //If line item don't have discount, but invoice has discount, treat it as separate line item for now
            if (lineItemsDiscount == 0 && invoice.TotalDiscount != 0)
            {
                decimal discountAmount = -1 * Math.Abs(invoice.TotalDiscount);
                invoice.LineItems.Add(new LineItem()
                {
                    Description = "Discount",
                    Tax = 0,
                    Quantity = 1,
                    Discount = 0,
                    LineTotal = discountAmount,
                    LineTotalTaxExclusive = discountAmount,
                    LineTotalTaxInclusive = discountAmount,
                    UnitPrice = discountAmount,
                    UnitPriceTaxExclusive = discountAmount,
                    UnitPriceTaxInclusive = discountAmount,
                });

            }
            //If there's calculated discount value -> Overwrite invoice discount; further processing will be considered if rounding issues arise
            else if (lineItemsDiscount != 0.0m)
            {
                invoice.TotalDiscount = lineItemsDiscount;
            }
        }


        public bool ApplyTaxToAllLineItems(Invoice invoice)
        {
            if (invoice.TotalTax <= 0)
            {
                return false;
            }
            decimal tolerance = Money.Unit(Math.Max(invoice.DecimalPoint - 1, 0));

            decimal additionalFeeTax = invoice.ApplyTaxToAdditionalFees
                ? (invoice.AdditionalFees * TaxRate / 100.0m)
                : 0.0m;

            decimal freightTax = invoice.ApplyTaxToFreight
                ? (invoice.Freight * TaxRate / 100.0m)
                : 0.0m;

            // If total tax is fully explained by either additional fees or freight alone, nothing to apply to items.
            if (Math.Abs(invoice.TotalTax - additionalFeeTax) <= tolerance ||
                Math.Abs(invoice.TotalTax - freightTax) <= tolerance)
            {
                return false;
            }

            decimal lineItemsTax = invoice.LineItems.Sum(x => x.Tax);
            decimal remainingTax = invoice.TotalTax - additionalFeeTax - freightTax;

            // Apply only if line items have no tax yet and remaining tax is significant.
            return lineItemsTax == 0 && remainingTax > tolerance;
        }
        //public void ApplyWetToItem(LineItem item, bool hasWet, bool hasGst, double taxRate, int decimalPoint, bool isWetInAdditionalFee = true, bool isTaxInclusive = false, bool isGstIncludeWET = true)
        //{
        //    double discountMultiply = 1 - item.Discount / 100;
        //    double taxMultiply = hasGst ? GetTaxMultiply() : 1;
        //    if (hasWet)
        //    {
        //        if (isTaxInclusive)
        //        {
        //            item.UnitPriceTaxExclusive = GetRounding(item.UnitPriceTaxInclusive / taxMultiply * ApplicationConstant.DEFAULT_TAX_RATE.WET_MULTIPLY, decimalPoint);
        //        }
        //        else
        //        {
        //            item.UnitPriceTaxExclusive = GetRounding(item.UnitPriceTaxExclusive * ApplicationConstant.DEFAULT_TAX_RATE.WET_MULTIPLY, decimalPoint);
        //        }

        //        // Determine whether GST should be applied after WET
        //        item.LineTotalTaxExclusive = GetRounding(item.UnitPriceTaxExclusive * item.Quantity, decimalPoint);
        //        item.UnitPriceTaxInclusive = GetRounding(item.UnitPriceTaxExclusive * taxMultiply, decimalPoint);
        //        item.LineTotalTaxInclusive = GetRounding(item.LineTotalTaxExclusive * taxMultiply, decimalPoint);
        //        // Compute the tax based on the discount multiplier
        //        item.Tax = GetRounding((item.LineTotalTaxInclusive - item.LineTotalTaxExclusive) / discountMultiply, decimalPoint);

        //    }
        //}
    }

    public abstract class BaseCustomLogicClass : BaseLogicClass
    {
#pragma warning disable CS0809
        [Obsolete("Custom Codes should not have Finalize().", true)]
        public override Invoice Finalize(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam = null)
        {
            throw new NotSupportedException("No Finalize execution in custom logic ");
        }
#pragma warning restore CS0809
    }
}
