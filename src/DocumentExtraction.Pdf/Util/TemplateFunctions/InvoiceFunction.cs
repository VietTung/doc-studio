using DocumentExtraction.Pdf.Common;
using RegexPattern = DocumentExtraction.Domain.Shared.Helpers.RegexPattern;
using RegexPatternType = DocumentExtraction.Domain.Shared.Helpers.RegexPatternType;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Pdf.Template;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace DocumentExtraction.Pdf.Util
{
    public class InvoiceFunction
    {
        /// <summary>
        /// calculate possible solution
        /// </summary>
        /// <param name="discountPercentage"></param>
        /// <param name="detail"></param>
        /// <param name="hasDiscount"></param>
        /// <returns></returns>
        public static bool CalculatePossibleDiscount(out double discountPercentage, InvoiceDetail detail)
        {
            bool hasDiscount = false;
            discountPercentage = 0;
            var diffSubTotal = (Math.Abs(detail.SubTotal - detail.TaxExclusiveTotal) / ((detail.SubTotal + detail.TaxExclusiveTotal) / 2)) * 100;
            if (diffSubTotal > 1)
            {
                if (detail.SubTotal < detail.TaxExclusiveTotal)
                {
                    bool hasInternalDiscount = false;
                    var totalNoTax = detail.SubTotal - detail.TaxBasisAmount;

                    double perDiscount = 0;
                    do
                    {
                        double totalAfterdiscount = detail.TaxExclusiveTotal * ((100 - perDiscount) / 100);
                        var diff = (Math.Abs(totalNoTax - totalAfterdiscount) / ((totalNoTax + totalAfterdiscount) / 2)) * 100;
                        if (totalNoTax == totalAfterdiscount || diff < 1) //diff in 1 percentage
                        {
                            hasInternalDiscount = true;
                            break;
                        }

                        perDiscount += 5;
                    } while (perDiscount <= 100);

                    if (hasInternalDiscount && perDiscount > 0)
                    {
                        detail.DiscountPercentage = perDiscount;
                        discountPercentage = perDiscount;
                        hasDiscount = true;
                    }
                }
            }

            return hasDiscount;
        }


        public static double CalculateDiffPercentage(double firstVal, double secondVal)
        {
            firstVal = Math.Abs(firstVal);
            secondVal = Math.Abs(secondVal);
            double diffVale = Math.Abs(firstVal - secondVal);
            double diffPercentage = ((diffVale / secondVal) * 100) * 100;
            return diffPercentage;
        }

        public static double CalculateDiscountPercentage(double discountVal, double totalVal)
        {
            return totalVal / discountVal;
        }

        /// <summary>
        /// validate number length
        /// </summary>
        /// <param name="listOfNumber"></param>
        /// <param name="listOfIsNumber"></param>
        /// <param name="lengthOfNo"></param>
        /// <returns></returns>
        public static bool ValidateNumber(List<string> listOfNumber, out List<double> listOfIsNumber, int lengthOfNo)
        {
            listOfIsNumber = new List<double>();
            //remove all of not number
            double tempNum = 0;
            foreach (var item in listOfNumber)
            {
                string temp = item.Replace(" ", "").Replace("$", "");
                var rs = double.TryParse(temp, NumberStyles.Currency, CultureInfo.CurrentCulture, out tempNum);
                if (rs)
                {
                    listOfIsNumber.Add(tempNum);
                }
                else
                {
                    return false;
                }
            }

            if (listOfIsNumber.Count != lengthOfNo) return false;

            return true;

        }

        public static bool ValidateNumber(List<string> listOfNumber, out List<double> listOfIsNumber, int lengthOfNo, CultureInfo cultureInfo)
        {
            listOfIsNumber = new List<double>();
            //remove all of not number
            double tempNum = 0;
            foreach (var item in listOfNumber)
            {
                string temp = item.Replace(" ", "").Replace("$", "");
                var rs = double.TryParse(temp, NumberStyles.Currency, cultureInfo, out tempNum);
                if (rs)
                {
                    listOfIsNumber.Add(tempNum);
                }
                else
                {
                    return false;
                }
            }

            if (listOfIsNumber.Count != lengthOfNo) return false;

            return true;

        }

        public static bool ValidateNumber(List<string> listOfNumber, out List<double> listOfIsNumber, int lengthOfNo, string negativeNumberRegexPattern)
        {
            listOfIsNumber = new List<double>();
            //remove all of not number
            double tempNum = 0;
            foreach (var item in listOfNumber)
            {
                string temp = item.Replace(" ", "").Replace("$", "");
                bool isNegative = false;
                if (Regex.IsMatch(temp, negativeNumberRegexPattern))
                {
                    isNegative = true;
                    temp = Regex.Match(temp, ApplicationConstant.REGEX_PATTERN.CURRENCY).Value;
                }

                var rs = double.TryParse(temp, out tempNum);

                if (rs)
                {
                    if (isNegative)
                        tempNum *= -1;

                    listOfIsNumber.Add(tempNum);
                }
            }

            if (listOfIsNumber.Count != lengthOfNo) return false;

            return true;

        }


        /// <summary>
        /// auto identify number but need to give position of quantity
        /// </summary>
        /// <param name="listOfNumber"></param>
        /// <param name="unitPrice"></param>
        /// <param name="substotal"></param>
        /// <param name="quantity"></param>
        /// <param name="tax"></param>
        /// <param name="isQuantityFirst"></param>
        /// <returns></returns>
        public static double FindNumber(List<string> listOfNumber, out double unitPrice, out double substotal, out double quantity, out double tax, bool isQuantityFirst = false)
        {
            substotal = 0;
            quantity = 0;
            tax = 0;
            unitPrice = 0;

            List<double> listOfIsNumber = new List<double>();
            //remove all of not number
            double tempNum = 0;
            foreach (var item in listOfNumber)
            {
                tempNum = 0;
                string temp = item.Replace(" ", "");
                var rs = double.TryParse(temp, out tempNum);
                if (rs && tempNum != 0)
                {
                    listOfIsNumber.Add(tempNum);
                }
            }


            var listOfNumberOrder = listOfIsNumber.OrderByDescending(c => c).ToArray();

            var length = listOfIsNumber.Count();

            double assumptionSubtotal = 0;
            for (int y = 0; y < length; y++)
            {
                assumptionSubtotal = listOfNumberOrder[y];
                for (int i = 0; i < length; i++)
                {
                    for (int ii = 0; ii < length; ii++)
                    {
                        //check have 10% tax 
                        if (listOfIsNumber[i] == Math.Round(assumptionSubtotal * 0.1, 2)) tax = 10;
                        //case 1: subtotal = quantity * unit price
                        if (assumptionSubtotal == Math.Round(listOfIsNumber[i] * listOfIsNumber[ii], 2, MidpointRounding.ToEven))
                        {

                            substotal = assumptionSubtotal;
                            if (isQuantityFirst)
                            {
                                quantity = listOfIsNumber[i];
                                unitPrice = listOfIsNumber[ii];
                            }
                            else
                            {
                                quantity = listOfIsNumber[ii];
                                unitPrice = listOfIsNumber[i];
                            }
                            //return substotal;
                        }
                    }

                }
            }
            return substotal;
        }

        public static string GetInvoiceNumber(string text, InvoiceSection? section = null)
        {
            Regex invoice_regex = new Regex(ApplicationConstant.REGEX_PATTERN.DOC_NUMBER_INVOICE, RegexOptions.IgnoreCase);
            Regex credit_regex = new Regex(ApplicationConstant.REGEX_PATTERN.DOC_NUMBER_CREDIT, RegexOptions.IgnoreCase);
            Regex code_regex = new Regex(ApplicationConstant.REGEX_PATTERN.DOC_NUMBER, RegexOptions.IgnoreCase);

            string invoiceNumber = String.Empty;

            if (section != null && section.RegexPatterns != null && section.RegexPatterns.Count() > 0)
            {
                foreach (var pattern in section.RegexPatterns)
                {
                    RegexOptions option = default(RegexOptions);
                    if ((bool)pattern.OptionRightToLeft && pattern.IsOptionRightToLeftDefined) option = option | RegexOptions.RightToLeft;
                    if ((bool)pattern.OptionIgnoreCase) option = option | RegexOptions.IgnoreCase;

                    if (Regex.IsMatch(text, pattern.Syntax, option))
                    {
                        invoiceNumber = Regex.Match(text, pattern.Syntax, option).Value;
                        break;
                    }
                }

                // Below is the old version
                //foreach (var pattern in section.RegexPatterns)
                //{
                //    if (Regex.IsMatch(text, pattern.Syntax, RegexOptions.IgnoreCase))
                //    {
                //        invoiceNumber = Regex.Match(text, pattern.Syntax, RegexOptions.IgnoreCase).Value;
                //        break;
                //    }
                //}
            }
            else
            {
                /*if (invoice_regex.IsMatch(text))
                    invoiceNumber = invoice_regex.Match(text).Value;
                else if (credit_regex.IsMatch(text))
                    invoiceNumber = credit_regex.Match(text).Value;
                else if (code_regex.IsMatch(text))
                    invoiceNumber = code_regex.Match(text).Value;*/

                if (code_regex.IsMatch(text))
                {
                    invoiceNumber = code_regex.Match(text).Value;
                }
            }

            return invoiceNumber.Trim(new char[] { ':', '.', '#', '-' });
        }

        public static DateTime GetInvoiceDate(string text)
        {
            DateTime invoiceDate = DateTime.Today;
            string dateText = string.Empty;
            Regex date_regex;

            date_regex = new Regex(ApplicationConstant.REGEX_PATTERN.DATE, RegexOptions.IgnoreCase);
            if (date_regex.IsMatch(text))
            {
                dateText = date_regex.Match(text).Value;
            }
            else
            {
                date_regex = new Regex(ApplicationConstant.REGEX_PATTERN.DATE_IN_SHORT, RegexOptions.IgnoreCase);
                if (date_regex.IsMatch(text))
                {
                    dateText = date_regex.Match(text).Value;
                }
                else
                {
                    date_regex = new Regex(ApplicationConstant.REGEX_PATTERN.DATE_IN_FULL, RegexOptions.IgnoreCase);
                    if (date_regex.IsMatch(text))
                    {
                        dateText = date_regex.Match(text).Value;
                    }
                }
            }

            if (!string.IsNullOrEmpty(dateText))
                DateTime.TryParse(dateText, out invoiceDate);

            return invoiceDate;
        }

        public static double GetCurrency(string text, RegexOptions regexOpion = RegexOptions.RightToLeft)
        {
            return InvoiceFunction.GetCurrency(text, new string[] {
                ApplicationConstant.REGEX_PATTERN.CURRENCY_BRACKET_NEGATIVE
                , ApplicationConstant.REGEX_PATTERN.NUMBER_BRACKET_NEGATIVE
            }, regexOpion);
        }
        public static double GetCurrency(string text, string currencyPattern, RegexOptions regexOpion = RegexOptions.RightToLeft)
        {
            return InvoiceFunction.GetCurrency(text, new string[] { currencyPattern }, regexOpion);
        }
        public static double GetCurrency(string text, string[] currencyPatterns, RegexOptions regexOpion = RegexOptions.RightToLeft)
        {
            double currency = 0;

            for (int i = 0; i < currencyPatterns.Length; i++)
            {
                Regex regex = new Regex(currencyPatterns[i], regexOpion);
                text = text.Trim();

                if (regex.IsMatch(text))
                {
                    string currencyText = regex.Match(text).Value;
                    if (Double.TryParse(currencyText
                        , NumberStyles.AllowCurrencySymbol | NumberStyles.AllowParentheses | NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign | NumberStyles.AllowTrailingSign | NumberStyles.AllowThousands
                        , CultureInfo.CreateSpecificCulture("en-US"), out currency))
                        break;
                }
            }

            return currency;
        }

        public static string GetMatchedText(string text, InvoiceSection section)
        {
            string matchedText = text;

            if (section != null && section.RegexPatterns != null && section.RegexPatterns.Any())
            {
                foreach (var pattern in section.RegexPatterns)
                {
                    RegexOptions option = default(RegexOptions);
                    if ((bool)pattern.OptionRightToLeft && pattern.IsOptionRightToLeftDefined) option = option | RegexOptions.RightToLeft;
                    if ((bool)pattern.OptionIgnoreCase) option = option | RegexOptions.IgnoreCase;

                    if (Regex.IsMatch(text, pattern.Syntax, option))
                    {
                        matchedText = Regex.Match(text, pattern.Syntax, option).Value;
                        break;
                    }
                }
            }

            return matchedText;
        }

        public static string RemoveNewLineCodes(string text)
        {
            text = text.Replace(Environment.NewLine, string.Empty);

            // Removing double-space that usually exists in multiple-line text
            const string PATTERN_DOUBLE_SPACE = @"\s{2}";
            const int COUNTER_LIMIT = 3;
            int counter = 0;

            while (counter < COUNTER_LIMIT)
            {
                if (Regex.IsMatch(text, PATTERN_DOUBLE_SPACE))
                {
                    text = Regex.Replace(text, PATTERN_DOUBLE_SPACE, " ");
                    counter++;
                }
                else
                {
                    break;
                }
            }

            return text;
        }
    }
}
