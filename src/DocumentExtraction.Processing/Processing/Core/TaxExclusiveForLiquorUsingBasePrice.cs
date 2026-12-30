using DocumentExtraction.Domain.Shared.Utilities.Library;
using NLog;
using System.Text;
using System.Text.RegularExpressions;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Helpers;
namespace DocumentExtraction.Processing.Core
{
    public class TaxExclusiveForLiquorUsingBasePrice : BaseLogicClass
    {
        private readonly Logger _logger;
        private bool isCaseBottle = true;
        private bool isCaseSizeVolume = true;
        private string caseBottleSeparator = string.Empty;
        private readonly string SEPARATOR_REGEX = @"\d+([^\d]|\.)\d+";
        public TaxExclusiveForLiquorUsingBasePrice()
        {
            _logger = LogManager.GetCurrentClassLogger();
        }

        protected override  Dictionary<string, string>? AdditionalParams
        {
            get
            {
                Dictionary<string, string>? logicParams = base.AdditionalParams?.Concat(new Dictionary<string, string>
                {
                        {ApplicationConstant.ADDITIONAL_PARAMETER.IS_CASE_BOTTLE, ApplicationConstant.GetAdditionalParameterType(ApplicationConstant.ADDITIONAL_PARAMETER.IS_CASE_BOTTLE) ?? ApplicationConstant.DATATYPE.STRING  },
                        {ApplicationConstant.ADDITIONAL_PARAMETER.IS_DISCOUNT_PERCENTAGE, ApplicationConstant.GetAdditionalParameterType(ApplicationConstant.ADDITIONAL_PARAMETER.IS_DISCOUNT_PERCENTAGE) ?? ApplicationConstant.DATATYPE.STRING  },
                        {ApplicationConstant.ADDITIONAL_PARAMETER.CASE_BOTTLE_SEPARATOR, ApplicationConstant.GetAdditionalParameterType(ApplicationConstant.ADDITIONAL_PARAMETER.CASE_BOTTLE_SEPARATOR) ?? ApplicationConstant.DATATYPE.STRING  }

                }).ToDictionary<string,string>();
                return logicParams;
            }
        }
       
        /// <summary>
        /// Recalculates a tax-EXCLUSIVE liquor invoice priced off a per-unit BASE PRICE, where quantity is expressed
        /// as a combined case/bottle figure and the extracted "quantity" field actually carries the base cost.
        /// Per line item:
        ///  1. Parse the case and bottle counts out of the raw quantity string (via the case/bottle separator, either
        ///     supplied as a param or auto-detected by regex), then normalise to a single case-equivalent quantity
        ///     using the pack/unit size: totalCaseQty = caseQty + bottleQty / unitSize.
        ///  2. Take the base cost per case from the extracted quantity field and apply special tax (WET, unless the
        ///     base already includes it) and GST to produce the exclusive and inclusive unit prices, honouring the
        ///     unit-price tax basis (a GST-inclusive base is divided back out for the exclusive figure).
        ///  3. Build the line totals as unitPrice x totalCaseQty and set Tax = inclusive - exclusive, folding any
        ///     sub-margin variance versus the extracted line total into the tax.
        ///  4. When there is no case quantity, convert the result back to a per-bottle basis (multiply quantity by
        ///     unit size, scale the unit price down accordingly).
        /// </summary>
        public override Invoice Execute(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam = null)
        {
            _logger.Info("Executing InvoiceTaxInclusiveCalculateQuantity");
            data.IsSubtotalTaxInclusive = false;
            // Country defaults + generic invoice-flag params are applied centrally in InitializeDefaults.
            // This logic only needs to pick up its own (case/bottle) params from what the base handler
            // left unprocessed.
            InitializeDefaults(data, logBuilder, additionalParam, _logger, out var unprocessedParams);
            foreach (var kpv in unprocessedParams)
            {
                if (string.IsNullOrEmpty(kpv.Value)) continue;
                var convertedValue = ApplicationConstant.ConvertStringToType(kpv.Value, kpv.Key);
                if (convertedValue == null)
                {
                    logBuilder.AppendWarning($"Error converting {kpv.Key} to {kpv.Value}");
                    _logger.Warn($"Error converting {kpv.Key} to {kpv.Value}");
                }
                switch (kpv.Key)
                {
                    case ApplicationConstant.ADDITIONAL_PARAMETER.IS_CASE_BOTTLE:
                        isCaseBottle = (bool)(convertedValue ?? isCaseBottle);
                        break;
                    // NOTE: CASE_BOTTLE_SEPARATOR is currently consumed by the base HandleAdditionalParam
                    // switch (it drives ReCalculateQuantityUisngCaseBottleSeparator and is covered by a
                    // TaxExclusive test), so it does NOT arrive here. Kept for when that conflict is
                    // resolved; until then this logic falls back to regex auto-detection of the separator.
                    case ApplicationConstant.ADDITIONAL_PARAMETER.CASE_BOTTLE_SEPARATOR:
                        caseBottleSeparator = string.IsNullOrEmpty(convertedValue?.ToString()) ? caseBottleSeparator : convertedValue?.ToString() ?? caseBottleSeparator;
                        break;
                    default:
                        break;
                }
            }

            var lineItems = data.LineItems;
            //data.TotalDiscount = 0;
            double lineItemsDiscount = 0;
            foreach (var item in lineItems)
            {
                string lineItemIndicator = string.Format("{0} {1}", item.ProductCode, item.Description).Trim();
                if (string.IsNullOrWhiteSpace(lineItemIndicator))
                {
                    item.ExcludeFromCalculations = true;
                    continue;
                }
                if (item.Quantity == 0 && item.LineTotal == 0 && item.UnitPrice == 0)
                {
                    item.ExcludeFromCalculations = true;
                    logBuilder.AppendWarning($"Line item {lineItemIndicator} has no quantity, line total and unit price");
                    continue;
                }

                try
                {
                    double firstNum;
                    double secondNum;
                    //Step 1: Extract qty from case/bottle, convert all to bottles
                    double btlQty = 0;
                    double caseQty = 0;
                    string qtyString = item.SectionQuantity.OriginalString ?? string.Empty;
                    if (string.IsNullOrEmpty(caseBottleSeparator) && Regex.IsMatch(qtyString, SEPARATOR_REGEX))
                    {
                        caseBottleSeparator = Regex.Match(qtyString, SEPARATOR_REGEX).Groups[0].Captures[0].Value;
                    }
                    //If for some reason original string is empty, calculated based on quantity extraction (very unlikely)
                    if (string.IsNullOrEmpty(qtyString))
                    {
                        //Skip lineItem if qty is not found
                        if (item.Quantity == 0.0)
                        {
                            _logger.Warn($"Line item {lineItemIndicator} has no quantity");
                            logBuilder.AppendWarning($"Line item {lineItemIndicator} has no quantity");
                            continue;
                        }
                        //If qty has value for some reason (default to bottle or case qty)
                        else
                        {
                            if (isCaseBottle)
                            {
                                caseQty = item.Quantity;
                                btlQty = 0;
                            }
                            else
                            {
                                btlQty = item.Quantity;
                                caseQty = 0;
                            }
                        }
                    }
                    else
                    {

                        if (TryGetDoublesbySeparator(qtyString, caseBottleSeparator, SEPARATOR_REGEX, out firstNum, out secondNum))
                        {
                            if (isCaseBottle)
                            {
                                caseQty = firstNum;
                                btlQty = secondNum;
                            }
                            else
                            {
                                btlQty = firstNum;
                                caseQty = secondNum;
                            }
                        }
                    }
                    //(If bottle qty is 0, convert to case at final price)
                    bool convertToBtl = caseQty == 0;

                    //Get unit size -> convert case to bottle
                    double totalCaseQty = 0;
                    double unitSize = 0;
                    if (TryGetDoublesbySeparator((item.UnitPack) ?? string.Empty, caseBottleSeparator, SEPARATOR_REGEX, out firstNum, out secondNum))
                    {
                        unitSize = isCaseSizeVolume ? firstNum : secondNum;
                    }
                    else
                    {
                        unitSize = ValueParser.ConvertToDouble(item.UnitPack ?? string.Empty) ?? 0;
                    }
                    if (unitSize == 0 && (caseQty != 0 || btlQty != 0))
                    {
                        unitSize = 1;
                    }
                    if (unitSize == 0)
                    {
                        _logger.Warn($"Missing key value - Line item {lineItemIndicator} has no unit size");
                        logBuilder.AppendWarning($"Missing key value - Line item {lineItemIndicator} has no unit size");
                        continue;
                    }
                    totalCaseQty = caseQty + (btlQty / unitSize);
                    //item.Quantity = totalCaseQty);
                    //Get unit price by bottle
                    double base_cost = item.Quantity;
                    double caseUnitPrice = base_cost;

                    //Get discount as both percentage and amount
                    //Amount will be to be added in total discount, while discount percentage is for line item recalculation
                    double discount = GetDiscountAmount(data, item);
                    double discountPercentage = GetDiscountPercentage(data, item);
                    //Assigned extracted to recalculated value
                    item.Discount = discountPercentage;
                    item.DiscountAmount = discount;
                    //Check tax and wet indicator to update unit price
                    bool hasTax = lineItemHasTax(item, out Exception? ex, out bool mismatch);
                    //If the base cost already carries the special tax (WET), don't apply it again.
                    double wetMultiply = (item.HasSpecialTax == true && !data.EffectiveLineItemUnitPriceSpecialTaxInclusive) ? GetSpecialTaxMultiply() : 1.0;
                    double taxMultiply = hasTax ? GetTaxMultiply() : 1.0;
                    double unitPriceTaxExc;
                    double unitPriceTaxInc;
                    if (data.EffectiveLineItemUnitPriceTaxInclusive)
                    {
                        //Base cost already includes GST (e.g. landed unit cost): treat as GST-inclusive, back out GST for the exclusive.
                        unitPriceTaxInc = caseUnitPrice * wetMultiply;
                        unitPriceTaxExc = hasTax ? unitPriceTaxInc / taxMultiply : unitPriceTaxInc;
                    }
                    else
                    {
                        unitPriceTaxExc = caseUnitPrice * wetMultiply;
                        unitPriceTaxInc = unitPriceTaxExc * taxMultiply;
                    }
                    double lineTotalTaxExclusive = unitPriceTaxExc * totalCaseQty;
                    double lineTotalTaxInclusive = unitPriceTaxInc * totalCaseQty;

                    //Apply rounded calculation to invoice
                    item.UnitPriceTaxExclusive = unitPriceTaxExc;
                    item.UnitPriceTaxInclusive = unitPriceTaxInc;
                    item.LineTotalTaxExclusive = lineTotalTaxExclusive;
                    item.LineTotalTaxInclusive = lineTotalTaxInclusive;
                    item.Tax = lineTotalTaxInclusive - lineTotalTaxExclusive;
                    double variance;
                    //If there's variance of 0.01 or more, apply to tax
                    if (IsLineItemAccurate(item, out variance, usingLineTotal: item.LineTotal > 0, margin: 0.01))
                    {
                        item.Tax = item.Tax + variance;
                    }

                    //If need convert back to case, divide qty, multiply unit price by unit size
                    item.Quantity = totalCaseQty;
                    if (convertToBtl)
                    {
                        item.Quantity = totalCaseQty * unitSize;
                        //Keep WET consistent with the special-tax flag (gstInclusive + bottle-convert combo is not yet handled).
                        item.UnitPriceTaxExclusive = caseUnitPrice * wetMultiply * unitSize;
                        item.UnitPriceTaxInclusive = item.UnitPriceTaxExclusive * taxMultiply;
                    }
                    if (!IsLineItemAccurate(item, out variance))
                    {
                        //Log warning
                        _logger.Warn($"Line item {lineItemIndicator} might not be accurate - variance {variance}");
                        logBuilder.AppendWarning($"Line item {lineItemIndicator} might not be accurate");
                    }
                    //Added recalulcated discount + tax to invoice data
                    //data.TotalDiscount += discount;
                    lineItemsDiscount += item.DiscountAmount;
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, $"Error handling line item: {lineItemIndicator}");
                    logBuilder.AppendError($"Error handling line item: {lineItemIndicator} - {ex.Message}");
                }
            }
            HandleInvoiceDiscountAsLineItem(data, lineItemsDiscount);
            return data;
        }

        /// <summary>
        /// Get number from string with separator
        /// </summary>
        /// <param name="orgString"></param>
        /// <param name="separator"></param>
        /// <param name="pattern"></param>
        /// <param name="firstNum"></param>
        /// <param name="secondNum"></param>
        /// <returns></returns>
        private bool TryGetDoublesbySeparator(string orgString, string separator, string pattern, out double firstNum, out double secondNum)
        {
            firstNum = 0;
            secondNum = 0;
            if (string.IsNullOrEmpty(separator) && Regex.IsMatch(orgString, pattern))
            {
                separator = Regex.Match(orgString, pattern).Groups[0].Captures[0].Value;
            }
            if (string.IsNullOrEmpty(separator) || !orgString.Contains(separator)) return Double.TryParse(orgString, out firstNum);

            string[] split = orgString.Split(separator);
            switch (split.Length)
            {
                case 1:
                    firstNum = ValueParser.ConvertToDouble(split[0]) ?? 0;
                    secondNum = 0;
                    break;
                case 2:
                    firstNum = ValueParser.ConvertToDouble(split[0]) ?? 0;
                    secondNum = ValueParser.ConvertToDouble(split[1]) ?? 0;
                    break;
                default:
                    firstNum = ValueParser.ConvertToDouble(orgString) ?? 0;
                    secondNum = 0;
                    break;
            }
            return !(firstNum == 0 && secondNum == 0);
        }

        public override Invoice Finalize(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam = null)
        {
            return base.Finalize(data, logBuilder, additionalParam);
        }
    }
}
