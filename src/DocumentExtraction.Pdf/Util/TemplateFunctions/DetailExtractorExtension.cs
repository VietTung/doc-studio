using DocumentExtraction.Pdf.Common;
using RegexPattern = DocumentExtraction.Domain.Shared.Helpers.RegexPattern;
using RegexPatternType = DocumentExtraction.Domain.Shared.Helpers.RegexPatternType;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Pdf.Template;
using DocumentExtraction.Pdf.Template.CustomisedExtractors;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace DocumentExtraction.Pdf.Util.TemplateFunctions
{
    public static class DetailExtractorExtension
    {
        public static List<RegexPattern> DEFAULT_CURRENCY_REGEX_PATTERNS = new List<RegexPattern>() {
            new RegexPattern(RegexPatternType.Currency, string.Empty, ApplicationConstant.REGEX_PATTERN.CURRENCY_2_DIGIT_BACK_BRACKET_NEGATIVE, true, true),
            new RegexPattern(RegexPatternType.Currency, string.Empty, ApplicationConstant.REGEX_PATTERN.CURRENCY_2_DIGIT_BACK_BRACKET_NEGATIVE_NO_LEADING_ZERO, true, true),
            new RegexPattern(RegexPatternType.Currency, string.Empty, ApplicationConstant.REGEX_PATTERN.NUMBER_BACK_BRACKET_NEGATIVE, true, true)
        };

        public static Boolean isValidExtractedDetails(this CustomisedDetailsExtractor DetailExtractor, InvoiceDetail detail)
        {
            if (detail.ItemNumber == String.Empty && detail.Description == String.Empty) return false;

            //### IF QUANTITY AND UNIT PRICE ARE ZERO
            if (detail.Quantity == 0 && detail.TaxExclusiveUnitPrice == 0) return false;

            //### IF UNIT PRICE IS ZERO BUT SUBTOAL HAS SOMETHING
            if (detail.TaxExclusiveUnitPrice == 0 && detail.SubTotal != 0) return false;

            //### IF UNIT PRICE HAS SOMETHING AND SUBTOTAL IS ZERO
            if (detail.TaxExclusiveUnitPrice != 0 && detail.SubTotal == 0) return detail.DiscountPercentage == 100 ? true : false;

            //### IF UNIT PRICE AND SUBTOTAL ARE ZERO
            if (detail.TaxExclusiveUnitPrice == 0 && detail.SubTotal == 0) return false;

            return true;
        }

        /// <summary>
        /// Ultimately, quantity section MUST NOT be empty and MUST HAVE value (!= 0)
        /// </summary>
        public static bool isValidExtractedDetails(this CustomisedDetailsExtractor DetailExtractor, InvoiceDetail detail
            , SectionInvoiceDetailsQuantity quantitySection, SectionInvoiceDetailsUnitPrice priceSection, SectionInvoiceDetailsSubTotal subtotalSection)
        {
            bool isValid = true;
            bool isQuantityEmpty = GetNullableNumber(DetailExtractor, quantitySection) == null ? true : false;
            bool isPriceEmpty = GetNullableNumber(DetailExtractor, priceSection) == null ? true : false;
            bool isSubtotalEmpty = GetNullableNumber(DetailExtractor, subtotalSection) == null ? true : false;
            bool hasQuantity = detail.Quantity != 0 ? true : false;

            if (string.IsNullOrWhiteSpace(detail.Description))
            {
                isValid = false;
            }
            else
            {
                if (isQuantityEmpty && isPriceEmpty && isSubtotalEmpty)
                {
                    isValid = false;
                }
                else
                {
                    if (!isQuantityEmpty)
                    {
                        if (!hasQuantity)
                        {
                            isValid = false;
                        }
                        else
                        {
                            if (isPriceEmpty && isSubtotalEmpty)
                            {
                                isValid = false;
                            }
                        }
                    }
                    else
                    {
                        isValid = false;
                    }
                }
            }

            return isValid;
        }

        public static bool isValidExtractedDetails(this CustomisedDetailsExtractor DetailExtractor, InvoiceDetail detail
            , SectionInvoiceDetailsQuantity quantitySection, SectionInvoiceDetailsUnitPrice priceSection, SectionInvoiceDetailsSubTotal subtotalSection
            , bool allowZeroLineItem)
        {
            if (allowZeroLineItem)
            {
                return isValidExtractedDetails(DetailExtractor, detail, quantitySection, priceSection, subtotalSection);
            }
            else
            {
                return isValidExtractedDetails(DetailExtractor, detail);
            }
        }

        public static bool isValidExtractedDetails(this CustomisedDetailsExtractor DetailExtractor, InvoiceDetail detail, bool allowZeroLineItem)
        {
            if (allowZeroLineItem)
            {
                bool isValid = true;
                bool hasQuantity = detail.Quantity != 0 ? true : false;
                bool hasPrice = detail.TaxExclusiveUnitPrice != 0 ? true : false;
                bool hasSubtotal = detail.SubTotal != 0 ? true : false;

                if (string.IsNullOrWhiteSpace(detail.Description))
                {
                    isValid = false;
                }
                else
                {
                    if (!hasQuantity && !hasPrice && !hasSubtotal)
                    {
                        isValid = false;
                    }
                    else
                    {
                        if (!hasQuantity)
                        {
                            isValid = false;
                        }
                    }
                }

                return isValid;
            }
            else
            {
                return isValidExtractedDetails(DetailExtractor, detail);
            }
        }

        public static string GetText(this CustomisedDetailsExtractor DetailExtractor, InvoiceSection? section, bool removeEmptySpace = false)
        {
            string text = String.Empty;
            if (section != null && section.IsMapped())
            {
                if (section.RegexPatterns != null && section.RegexPatterns.Count() > 0)
                {
                    foreach (var pattern in section.RegexPatterns)
                    {
                        RegexOptions option = default(RegexOptions);
                        if ((bool)pattern.OptionRightToLeft && pattern.IsOptionRightToLeftDefined) option = option | RegexOptions.RightToLeft;
                        if ((bool)pattern.OptionIgnoreCase) option = option | RegexOptions.IgnoreCase;

                        if (Regex.IsMatch(section.Text, pattern.Syntax, option))
                        {
                            text = Regex.Match(section.Text, pattern.Syntax, option).Value;
                            break;
                        }
                    }
                }

                // Double-check whether the "text" has been assigned
                if (string.IsNullOrWhiteSpace(text))
                {
                    text = section.Text;
                }

                if (removeEmptySpace)
                {
                    text = text.ShrinkSpaces();
                }
                else if (section.EnableShrinkSpaces ?? false)
                {
                    text = text.ShrinkSpaces();
                }
            }

            return text?.Trim();
        }

        public static string GetItemCode(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsItemNumber? codeSection)
        {
            string itemCode = String.Empty;
            if (codeSection != null && codeSection.IsMapped())
            {
                if (codeSection.RegexPatterns != null && codeSection.RegexPatterns.Count() > 0)
                {
                    foreach (var pattern in codeSection.RegexPatterns)
                    {
                        RegexOptions option = default(RegexOptions);
                        if ((bool)pattern.OptionRightToLeft && pattern.IsOptionRightToLeftDefined) option = option | RegexOptions.RightToLeft;
                        if ((bool)pattern.OptionIgnoreCase) option = option | RegexOptions.IgnoreCase;

                        if (Regex.IsMatch(codeSection.Text, pattern.Syntax, option))
                        {
                            itemCode = Regex.Match(codeSection.Text, pattern.Syntax, option).Value;
                            break;
                        }
                    }
                }
                else
                {
                    itemCode = codeSection.Text;
                }

                if (codeSection.EnableShrinkSpaces ?? false)
                {
                    itemCode = itemCode.ShrinkSpaces();
                }

                if (!string.IsNullOrWhiteSpace(itemCode))
                {
                    itemCode = itemCode.NormaliseSpecialDashes();
                    itemCode = itemCode.NormaliseNewLineCodes();
                    itemCode = itemCode.NormaliseUnnecessarySpaces();
                }
            }

            return itemCode?.Trim();
        }

        public static string GetDescription(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsDescription? descriptionSection, bool enableSplittingItemDesc = false, bool allowNoDescription = false)
        {
            string description = String.Empty;
            if (descriptionSection != null && descriptionSection.IsMapped())
            {
                //description = descriptionSection.Text.Replace("", "");
                var originalDesc = descriptionSection.Text.Replace("", "");

                if (descriptionSection.EnableRemoveNewLineCode ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_REMOVE_NEWLINE_CODE)
                {
                    originalDesc = InvoiceFunction.RemoveNewLineCodes(originalDesc);
                }

                if (descriptionSection.RegexPatterns != null && descriptionSection.RegexPatterns.Count() > 0)
                {
                    foreach (var pattern in descriptionSection.RegexPatterns)
                    {
                        RegexOptions option = default(RegexOptions);
                        if ((bool)pattern.OptionRightToLeft && pattern.IsOptionRightToLeftDefined) option = option | RegexOptions.RightToLeft;
                        if ((bool)pattern.OptionIgnoreCase) option = option | RegexOptions.IgnoreCase;

                        if (Regex.IsMatch(originalDesc, pattern.Syntax, option))
                        {
                            description = Regex.Match(originalDesc, pattern.Syntax, option).Value;
                            break;
                        }
                    }
                }

                // Double-check whether the "itemCode" has been assigned
                if (string.IsNullOrWhiteSpace(description) && !allowNoDescription)
                {
                    description = originalDesc;
                }

                if (descriptionSection.EnableShrinkSpaces ?? false)
                {
                    description = description.ShrinkSpaces();
                }

                if (enableSplittingItemDesc)
                {
                    description = description.ShrinkSpaces();

                    // If there is no any space in the description, then try to split the text by using capital letters.
                    // This will normally happen on Xero's invoices
                    MatchCollection matchCollection = Regex.Matches(description, @"\s+");
                    if (matchCollection.Count == 0)
                    {
                        description = TextHelper.SplitCamelCase(description);
                    }
                }

                description = description.NormaliseSpecialDashes();
            }

            return description?.Trim();
        }

        public static string GetUnit(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsUnit? unitSection)
        {
            string unit = String.Empty;

            if (unitSection != null && unitSection.IsMapped())
            {
                if (unitSection.RegexPatterns != null && unitSection.RegexPatterns.Count() > 0)
                {
                    foreach (var pattern in unitSection.RegexPatterns)
                    {
                        RegexOptions option = default(RegexOptions);
                        if ((bool)pattern.OptionRightToLeft && pattern.IsOptionRightToLeftDefined) option = option | RegexOptions.RightToLeft;
                        if ((bool)pattern.OptionIgnoreCase) option = option | RegexOptions.IgnoreCase;

                        if (Regex.IsMatch(unitSection.Text, pattern.Syntax, option))
                        {
                            unit = Regex.Match(unitSection.Text, pattern.Syntax, option).Value;
                            break;
                        }
                    }
                }

                // If cannot extract with regex patterns, then read the whole text as unit
                if (string.IsNullOrWhiteSpace(unit))
                {
                    unit = unitSection.Text;
                }

                if (unitSection.EnableShrinkSpaces ?? false)
                {
                    unit = unit.ShrinkSpaces();
                }
            }

            return unit;
        }

        public static double? GetNullableNumber(this CustomisedDetailsExtractor DetailExtractor, InvoiceSection? section)
        {
            double? nullableNumber = null;
            double number = 0;
            //string[] DEFAULT_PATTERNS = {
            //    ApplicationConstant.REGEX_PATTERN.CURRENCY_2_DIGIT_BACK_BRACKET_NEGATIVE,
            //    ApplicationConstant.REGEX_PATTERN.CURRENCY_2_DIGIT_BACK_BRACKET_NEGATIVE_NO_LEADING_ZERO,
            //    ApplicationConstant.REGEX_PATTERN.NUMBER_BACK_BRACKET_NEGATIVE
            //};

            if (section != null && section.IsMapped())
            {
                string sectionText = section.Text;
                if ((bool)section.EnableShrinkSpaces)
                {
                    sectionText = sectionText.ShrinkSpaces();
                }

                List<RegexPattern> regexPatterns = TextHelper.GetDefaultCurrencyRegexPatterns(DetailExtractor.CultureInfo);
                if (section.RegexPatterns != null && section.RegexPatterns.Count() > 0)
                {
                    regexPatterns = section.RegexPatterns;
                }

                foreach (var pattern in regexPatterns)
                {
                    RegexOptions option = default(RegexOptions);
                    if ((bool)pattern.OptionRightToLeft) option = option | RegexOptions.RightToLeft;
                    if ((bool)pattern.OptionIgnoreCase) option = option | RegexOptions.IgnoreCase;

                    var match = Regex.Match(sectionText, pattern.Syntax, option);
                    if (match.Success)
                    {
                        string matchedText = match.Value;
                        if (MathHelper.TryParseDouble(matchedText, out number, DetailExtractor.CultureInfo))
                        {
                            nullableNumber = number;
                            break;
                        }
                    }
                }

                // Below is the old version
                //if (section.RegexPatterns != null && section.RegexPatterns.Count() > 0)
                //{
                //    DEFAULT_PATTERNS = section.RegexPatterns.Select(s => s.Syntax).ToArray();
                //}

                //for (int i = 0; i < DEFAULT_PATTERNS.Length; i++)
                //{
                //    string pattern = DEFAULT_PATTERNS[i];

                //    var match = Regex.Match(sectionText, pattern, RegexOptions.RightToLeft | RegexOptions.IgnoreCase);
                //    if (match.Success)
                //    {
                //        string matchedText = match.Value;
                //        if (MathHelper.TryParseDouble(matchedText, out number, DetailExtractor.CultureInfo))
                //        {
                //            nullableNumber = number;
                //            break;
                //        }
                //    }
                //}
            }

            return nullableNumber;
        }

        public static double GetNumber(this CustomisedDetailsExtractor DetailExtractor, InvoiceSection? section)
        {
            return GetNullableNumber(DetailExtractor, section) ?? 0;
        }

        public static double GetQuantity(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsQuantity? quantitySection, bool usingNegative = false)
        {
            var weightTemp = 0d;
            double quantity = 0;
            if (quantitySection != null && quantitySection.IsMapped())
            {
                if (quantitySection.Text.Contains("+"))
                {
                    string[] strQuantity = quantitySection.Text.Trim().Split('+');

                    if (strQuantity.Length == 2)
                    {
                        double.TryParse(strQuantity[0], out weightTemp);
                        double.TryParse(strQuantity[1], out quantity);
                    }
                }
                else if (usingNegative && TextHelper.IsNegativeNumber(quantitySection.Text) && quantitySection.GetValue() >= 0)
                {
                    quantity = quantitySection.GetValue() * -1;
                    return quantity;
                }
                else quantity = quantitySection.GetValue();
            }
            return usingNegative ? quantity : Math.Abs(quantity);
        }        

        public static double GetUnitPrice(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsUnitPrice? priceSection, bool usingNegative = false)
        {
            double unitPrice = 0;
            if (priceSection != null && priceSection.IsMapped())
            {
                priceSection.Text = priceSection.Text.Replace(" ", "").Replace(",", "");
                var isZero = System.Text.RegularExpressions.Regex.IsMatch(priceSection.Text, @"^\-?\$?\.\d*$");

                if (isZero)
                {
                    priceSection.Text = "0" + priceSection.Text.Replace("$", string.Empty);
                }

                var stringNumber = System.Text.RegularExpressions.Regex.Match(priceSection.Text, @"\-?\d+\.{0,1}\d*").Value;

                double number = 0f;
                bool isNumeric = double.TryParse(stringNumber, out number);
                if (isNumeric)
                {
                    //the case: credit note: number got is positive, need to change back to negative so later we know this credit note
                    if (usingNegative && TextHelper.IsNegativeNumber(priceSection.Text) && number > 0)
                    {
                        number *= -1;

                        return number;
                    }
                    unitPrice = number;
                }
            }
            return usingNegative ? unitPrice : Math.Abs(unitPrice);
        }

        public static double GetUnitPrice(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsUnitPrice priceSection, string regexPattern)
        {
            return GetUnitPrice(DetailExtractor, priceSection, new string[] { regexPattern });
        }

        public static double GetUnitPrice(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsUnitPrice priceSection, string[] regexPatterns)
        {
            double unitPrice = 0;
            if (priceSection != null && priceSection.IsMapped())
            {
                string text = priceSection.Text;

                if (regexPatterns.Length == 0)
                    regexPatterns = new string[] { ApplicationConstant.REGEX_PATTERN.CURRENCY_2_DIGIT_BRACKET_NEGATIVE_NO_LEADING_ZERO };

                foreach (var pattern in regexPatterns)
                {
                    if (Regex.IsMatch(text, pattern))
                    {
                        string numText = Regex.Match(text, pattern).Value;
                        if (Double.TryParse(numText, NumberStyles.Currency, CultureInfo.CurrentCulture, out unitPrice))
                            break;
                    }
                }
            }

            return unitPrice;
        }        

        public static double GetSubtotal(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsSubTotal? totalSection, bool usingNegative = false)
        {
            double subtotal = 0;
            if (totalSection != null && totalSection.IsMapped())
            {
                totalSection.Text = totalSection.Text.Replace(",", "").Replace(" ", "");
                var isZero = System.Text.RegularExpressions.Regex.IsMatch(totalSection.Text, @"^\-?\$?\.\d*$");

                if (isZero)
                {
                    totalSection.Text = "0" + totalSection.Text.Replace("$", string.Empty);
                }

                var stringNumber = System.Text.RegularExpressions.Regex.Match(totalSection.Text, @"\-?\d+\.{0,1}\d*").Value;
                double number = 0f;
                bool isNumeric = double.TryParse(stringNumber, out number);
                if (isNumeric)
                {
                    //the case: credit note: number got is positive, need to change back to negative so later we know this credit note
                    if (usingNegative && TextHelper.IsNegativeNumber(totalSection.Text) && number > 0)
                    {
                        number *= -1;
                        return number;
                    }
                    subtotal = number;
                }
            }
            return usingNegative ? subtotal : Math.Abs(subtotal);
        }

        public static double GetDiscountPercentage(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsDiscount? discountSection, Boolean requirePercentSign = false)
        {
            double discountPercentage = 0;
            if (discountSection != null && discountSection.IsMapped() && discountSection.IsValid())
            {
                //discountPercentage = discountSection.GetValue();
                discountPercentage = GetNumber(DetailExtractor, discountSection);
                //validate the value is percentage
                if (requirePercentSign)
                {
                    if (!discountSection.Text.Contains("%")) discountPercentage = 0;
                }
            }
            return Math.Abs(discountPercentage);
        }

        public static double GetDiscountAmount(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsDiscount? discountSection)
        {
            double discountAmount = 0;
            if (discountSection != null && discountSection.IsMapped() && discountSection.IsValid())
            {
                discountAmount = discountSection.GetValue();
            }
            return discountAmount;
        }

        public static Boolean itemHasTax(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsTaxAmount taxSection, InvoiceDetail detail, double taxRate = ApplicationConstant.DEFAULT_TAX_RATE.AUS)
        {
            Boolean hasTax = false;
            var noTaxIndicators = taxSection.Keywords.Split(ApplicationConstant.KEYWORD_SEPARATORS)
                            .Where(x => x.Contains(ApplicationConstant.NON_TAXABLE_KEYWORD_DECLARATION))
                            .Select(x => x.Replace(ApplicationConstant.NON_TAXABLE_KEYWORD_DECLARATION, string.Empty).Trim())
                            .ToList();
            if (noTaxIndicators.Any())
            {
                hasTax = !noTaxIndicators.Exists(x => (detail.Description ?? string.Empty).Contains(x));
            }
            else if (taxSection != null && taxSection.IsMapped())
            {
                var percent = GetNumber(DetailExtractor, taxSection);
                var text = (GetText(DetailExtractor, taxSection, true) ?? string.Empty).ToLower();

                //percentage case
                var taxIndicators = ApplicationConstant.TAX_KEYWORD;
                if (percent == taxRate || taxIndicators.Contains(text) || (text.Length == 1 && text.Contains("g")))
                {
                    if (text.Contains("free"))
                    {
                    }
                    else
                    {
                        hasTax = true;
                    }
                }
                else if (percent == detail.TaxExclusiveUnitPrice || Math.Round(percent, 2, MidpointRounding.ToEven) == Math.Round(detail.TaxExclusiveUnitPrice * (taxRate/100), 2, MidpointRounding.ToEven))
                {
                    hasTax = true;
                }
                else if (percent != 0)
                {
                    hasTax = true;
                }
            }

            return hasTax;
        }

        public static Boolean itemHasTax(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsTaxAmount? taxSection)
        {
            bool hasTax = false;

            if (taxSection != null && taxSection.IsMapped())
            {
                var percent = GetNumber(DetailExtractor, taxSection);
                var text = (GetText(DetailExtractor, taxSection, true) ?? string.Empty).ToLower();

                if (ApplicationConstant.TAX_KEYWORD.Contains(text) || (text.Length == 1 && text.Contains("g")))
                {
                    if (ApplicationConstant.NON_TAX_KEYWORD.Contains(text))
                    {
                        hasTax = false;
                    }
                    else
                    {
                        hasTax = true;
                    }
                }
                else if (percent != 0)
                {
                    hasTax = true;
                }
            }

            return hasTax;
        }

        public static Boolean itemHasTax(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsTaxAmount? taxSection, List<string> gstKeywords)
        {
            bool hasTax = false;

            if (taxSection != null && taxSection.IsMapped())
            {
                var text = (GetText(DetailExtractor, taxSection, true) ?? string.Empty).ToLower();

                if (gstKeywords == null)
                {
                    gstKeywords = new List<string>();
                }

                gstKeywords.AddRange(ApplicationConstant.TAX_KEYWORD);

                if (gstKeywords.Contains(text) || (text.Length == 1 && text.Contains("g")))
                {
                    if (ApplicationConstant.NON_TAX_KEYWORD.Contains(text))
                    {
                        hasTax = false;
                    }
                    else
                    {
                        hasTax = true;
                    }
                }
            }

            return hasTax;
        }

        public static Boolean itemHasWET(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsTaxAmount? taxSection, SectionInvoiceDetailsSubTotal? subtotalSection = null, int taxRate = ApplicationConstant.DEFAULT_TAX_RATE.AUS, int decimalPoint = ApplicationConstant.DEFAULT_TEMPLATE.INVOICE_DECIMAL_POINT)
        {
            Boolean hasWET = false;
            if (taxSection != null && taxSection.IsMapped())
            {
                var text = (GetText(DetailExtractor, taxSection, true) ?? string.Empty).ToLower();

                if (ApplicationConstant.WET_TAX_KEYWORD.Contains(text))
                {
                    hasWET = true;
                }
                else
                {
                    if (subtotalSection != null && subtotalSection.IsMapped())
                    {
                        double actualGstAmt = GetNumber(DetailExtractor, taxSection);
                        double subtotal = GetNumber(DetailExtractor, subtotalSection);
                        double wetGstAmt = MathHelper.Round((subtotal * ApplicationConstant.DEFAULT_TAX_RATE.WET_MULTIPLY * TaxHelper.GetMultiply(taxRate)) - subtotal, decimalPoint);

                        if (wetGstAmt != 0)
                        {
                            if (MathHelper.IsAbsoluteRoundingEqual(wetGstAmt, actualGstAmt, decimalPoint))
                            {
                                hasWET = true;
                            }
                        }
                    }
                }
            }

            return hasWET;
        }

        public static bool HasWET(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsWetAmount wetSection)
        {
            Boolean hasWET = false;
            if (wetSection != null && wetSection.IsMapped())
            {
                var text = wetSection.Text.Trim().Replace(" ", string.Empty).ToLower();

                if (ApplicationConstant.WET_TAX_KEYWORD.Contains(text))
                {
                    hasWET = true;
                }
                else
                {
                    double? wetAmount = DetailExtractor.GetNullableNumber(wetSection);

                    if (wetAmount != null && wetAmount != 0)
                    {
                        hasWET = true;
                    }
                }
            }

            return hasWET;
        }

        public static void CalculateTaxExclusiveItem(this CustomisedDetailsExtractor DetailExtractor, InvoiceDetail detail, bool hasWet, bool hasGst, int taxRate, int decimalPoint)
        {
            double actualSubtotal = detail.TaxExclusiveTotal;

            detail.TaxExclusiveUnitPrice = hasWet ? MathHelper.Round(detail.TaxExclusiveUnitPrice * ApplicationConstant.DEFAULT_TAX_RATE.WET_MULTIPLY, decimalPoint) : detail.TaxExclusiveUnitPrice;

            if (detail.Quantity != 0)
            {
                detail.TaxExclusiveTotal = MathHelper.Round(detail.Quantity * detail.TaxExclusiveUnitPrice, decimalPoint);
            }
            else
            {
                detail.Quantity = MathHelper.Round(detail.TaxExclusiveTotal / detail.TaxExclusiveUnitPrice, decimalPoint);
            }

            detail.TaxInclusiveUnitPrice = hasGst ? MathHelper.Round(detail.TaxExclusiveUnitPrice * TaxHelper.GetMultiply(taxRate), decimalPoint) : detail.TaxExclusiveUnitPrice;
            detail.TaxInclusiveTotal = hasGst ? MathHelper.Round(detail.TaxExclusiveTotal * TaxHelper.GetMultiply(taxRate), decimalPoint) : detail.TaxExclusiveTotal;

            if (detail.DiscountPercentage > 0)
            {
                double subtotal = detail.TaxExclusiveTotal;
                subtotal = MathHelper.Round(subtotal * (1 - (detail.DiscountPercentage / 100)), decimalPoint);
                detail.TaxBasisAmount = MathHelper.Round(subtotal * TaxHelper.GetPercentage(taxRate), decimalPoint);
                detail.SubTotal = MathHelper.Round(subtotal * TaxHelper.GetMultiply(taxRate), decimalPoint);
            }
            else
            {
                detail.TaxBasisAmount = MathHelper.Round(detail.TaxInclusiveTotal - detail.TaxExclusiveTotal, decimalPoint);
                detail.SubTotal = detail.TaxInclusiveTotal;
            }
        }

        public static void CalculateTaxExclusiveItem(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsTaxAmount taxSection, InvoiceDetail detail, bool hasWet, bool hasGst, int taxRate, int decimalPoint)
        {
            double actualSubtotal = detail.TaxExclusiveTotal;

            int originalTaxRate = taxRate;
            int specialTaxRate = GetSpecialTaxRate(DetailExtractor, taxSection);
            bool hasSpecialTaxRate = specialTaxRate > 0;

            if (hasSpecialTaxRate)
            {
                taxRate = specialTaxRate;
            }

            detail.TaxExclusiveUnitPrice = hasWet ? MathHelper.Round(detail.TaxExclusiveUnitPrice * ApplicationConstant.DEFAULT_TAX_RATE.WET_MULTIPLY, decimalPoint) : detail.TaxExclusiveUnitPrice;

            if (detail.Quantity != 0)
            {
                detail.TaxExclusiveTotal = MathHelper.Round(detail.Quantity * detail.TaxExclusiveUnitPrice, decimalPoint);
            }
            else
            {
                detail.Quantity = MathHelper.Round(detail.TaxExclusiveTotal / detail.TaxExclusiveUnitPrice, decimalPoint);
            }

            detail.TaxInclusiveUnitPrice = hasGst ? MathHelper.Round(detail.TaxExclusiveUnitPrice * TaxHelper.GetMultiply(taxRate), decimalPoint) : detail.TaxExclusiveUnitPrice;
            detail.TaxInclusiveTotal = hasGst ? MathHelper.Round(detail.TaxExclusiveTotal * TaxHelper.GetMultiply(taxRate), decimalPoint) : detail.TaxExclusiveTotal;

            if (hasGst && hasSpecialTaxRate)
            {
                detail.TaxExclusiveUnitPrice = MathHelper.Round(detail.TaxInclusiveUnitPrice / TaxHelper.GetMultiply(originalTaxRate), decimalPoint);
                detail.TaxExclusiveTotal = MathHelper.Round(detail.TaxInclusiveTotal / TaxHelper.GetMultiply(originalTaxRate), decimalPoint);
            }

            if (detail.DiscountPercentage > 0)
            {
                double subtotal = detail.TaxExclusiveTotal;
                subtotal = MathHelper.Round(subtotal * (1 - (detail.DiscountPercentage / 100)), decimalPoint);
                detail.TaxBasisAmount = MathHelper.Round(subtotal * TaxHelper.GetPercentage(taxRate), decimalPoint);
                detail.SubTotal = MathHelper.Round(subtotal * TaxHelper.GetMultiply(taxRate), decimalPoint);
            }
            else
            {
                detail.TaxBasisAmount = MathHelper.Round(detail.TaxInclusiveTotal - detail.TaxExclusiveTotal, decimalPoint);
                detail.SubTotal = detail.TaxInclusiveTotal;
            }
        }

        public static int GetSpecialTaxRate(this CustomisedDetailsExtractor DetailExtractor, SectionInvoiceDetailsTaxAmount taxSection)
        {
            if (taxSection != null && taxSection.IsMapped())
            {
                var text = (GetText(DetailExtractor, taxSection, true) ?? string.Empty).ToLower();

                var countryCode = DetailExtractor.CultureInfo.TwoLetterISOLanguageName.ToUpper();

                Dictionary<string, int> dicSpecialTaxRates;
                if (ApplicationConstant.COUNTRY_SPECIAL_TAX_RATES.TryGetValue(countryCode, out dicSpecialTaxRates))
                {
                    text = TextHelper.ShrinkSpaces(text.ToUpper());

                    int specialTaxRate;
                    dicSpecialTaxRates.TryGetValue(text, out specialTaxRate);

                    return specialTaxRate;
                }
            }

            return 0;
        }
    }
}
