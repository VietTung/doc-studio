using DocumentExtraction.Pdf.Common;
using RegexPattern = DocumentExtraction.Domain.Shared.Helpers.RegexPattern;
using RegexPatternType = DocumentExtraction.Domain.Shared.Helpers.RegexPatternType;
using DocumentExtraction.Pdf.Template;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace DocumentExtraction.Pdf.Util
{

    /// <summary>
    /// functions used to extract information from plain text
    /// </summary>
    public static class TextHelper
    {
        public static readonly string[] DEFAULT_CURRENCY_PATTERNS = {
            ApplicationConstant.REGEX_PATTERN.CURRENCY_2_DIGIT_BACK_CR_BRACKET_NEGATIVE,
            ApplicationConstant.REGEX_PATTERN.CURRENCY_2_DIGIT_BACK_BRACKET_NEGATIVE_NO_LEADING_ZERO,
            ApplicationConstant.REGEX_PATTERN.CURRENCY_BACK_BRACKET_NEGATIVE,
            ApplicationConstant.REGEX_PATTERN.NUMBER_BACK_BRACKET_NEGATIVE
        };

        public static readonly List<RegexPattern> DEFAULT_CURRENCY_REGEX_PATTERNS = new List<RegexPattern>() {
            new RegexPattern(RegexPatternType.Currency, string.Empty, ApplicationConstant.REGEX_PATTERN.CURRENCY_2_DIGIT_BACK_CR_BRACKET_NEGATIVE, true, true),
            new RegexPattern(RegexPatternType.Currency, string.Empty, ApplicationConstant.REGEX_PATTERN.CURRENCY_2_DIGIT_BACK_BRACKET_NEGATIVE_NO_LEADING_ZERO, true, true),
            new RegexPattern(RegexPatternType.Currency, string.Empty, ApplicationConstant.REGEX_PATTERN.CURRENCY_BACK_BRACKET_NEGATIVE, true, true),
            new RegexPattern(RegexPatternType.Currency, string.Empty, ApplicationConstant.REGEX_PATTERN.NUMBER_BACK_BRACKET_NEGATIVE, true, true),
        };

        public static readonly List<RegexPattern> DEFAULT_REVERSE_CURRENCY_REGEX_PATTERNS = new List<RegexPattern>() {
            new RegexPattern(RegexPatternType.Currency, string.Empty, ApplicationConstant.REGEX_PATTERN.REVERSE_FORMAT_NUMBER, true, true),
        };

        public static readonly Dictionary<string, List<RegexPattern>> DEFAULT_CURRENT_REGEX_PATTERNS_BY_CULTURE = new Dictionary<string, List<RegexPattern>>()
        {
            { ApplicationConstant.COUNTRY_CULTURE_INFO_CODES.AUSTRALIA, DEFAULT_CURRENCY_REGEX_PATTERNS },
            { ApplicationConstant.COUNTRY_CULTURE_INFO_CODES.NEWZEALAND, DEFAULT_CURRENCY_REGEX_PATTERNS },
            { ApplicationConstant.COUNTRY_CULTURE_INFO_CODES.GERMANY, DEFAULT_REVERSE_CURRENCY_REGEX_PATTERNS },
            { ApplicationConstant.COUNTRY_CULTURE_INFO_CODES.VIETNAM, DEFAULT_REVERSE_CURRENCY_REGEX_PATTERNS },
        };

        /// <summary>
        /// Temporarily used to remove the trial information in the text extracted by the API
        /// </summary>
        /// <param name="text">Text that might contain trial information</param>
        /// <returns></returns>
        public static string RemoveTrialVersionInfo(string text)
        {
            int position = text.LastIndexOf("(");

            if (position < 0)
                return text;

            string trialInfo = text.Substring(position);

            if (!trialInfo.Contains("PDF Extractor"))
                return text;

            text = text.Substring(0, position);

            return text;
        }

        /// <summary>
        /// check if a string is a abn number
        /// </summary>
        /// <param name="abn">the string contains the abn</param>
        /// <returns>true if the string is a valid abn number; otherwise false</returns>
        public static bool ValidateABN(string abn)
        {
            return !string.IsNullOrEmpty(NormaliseABN(abn));
        }

        /// <summary>
        /// normalise an abn number into a form without spaces in it
        /// </summary>
        /// <param name="abn"></param>
        /// <returns></returns>
        public static string NormaliseABN(string abn)
        {
            if (string.IsNullOrWhiteSpace(abn))
                return string.Empty;

            abn = abn.Trim();
            abn = abn.Replace(" ", "")
                    .Replace("-", "")
                    .Replace(" ", ""); // the value of this character is oxC2A0 

            //if (Regex.IsMatch(abn, @"\d{11}") || Regex.IsMatch(abn, @"\d{9}") || Regex.IsMatch(abn, @"\d{8}"))
            //    return abn;
            //return string.Empty;

            return abn;
        }


        /// <summary>
        /// Use Regular Expression to find a string
        /// </summary>
        /// <param name="text"></param>
        /// <param name="pattern"></param>
        /// <param name="options"></param>
        /// <returns></returns>
        public static FindStringResult FindMatchString(string text, string pattern, RegexOptions options, int groupIndex, int startat = 0)
        {
            FindStringResult result = new FindStringResult() { Found = false, Text = string.Empty };

            if (string.IsNullOrEmpty(text) || startat >= text.Length) return result;

            Regex r = new Regex(pattern, options);

            Match match;

            if (startat > 0)
                match = r.Match(text, startat);
            else
                match = r.Match(text);

            if (match.Success)
            {
                string matchvalue = null;

                if (groupIndex == 0)
                {
                    matchvalue = match.Value;
                }
                else
                {
                    matchvalue = match.Groups[groupIndex].Value;
                }

                result.Found = true;
                result.Keyword = string.Empty;
                result.Text = matchvalue;

                result.Index = match.Index;
                result.Length = match.Length;
            }
            return result;
        }

        /// <summary>
        /// Use Regular Expression to find a string that is lead by a series of specified keyword
        /// </summary>
        /// <param name="text">The text that is being checked</param>
        /// <param name="keywords">The keywords that lead the string looking for</param>
        /// <param name="expr">Always put the string that is looking for in second group</param>
        /// <param name="groupIndex">Indicate in which group the result is stored when using group in regular expression</param>
        /// <returns>The match string</returns>
        public static FindStringResult FindFollowingString(string text, string keywords, RegexPatternExpression expr, RegexOptions options, int startat = 0)//, int groupIndex)
        {
            FindStringResult result = new FindStringResult() { Found = false };

            if (string.IsNullOrWhiteSpace(text) || startat >= text.Length)
                return result;

            string[] array = keywords.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

            foreach (string k in array)
            {
                var key = k.Trim();
                string patKey = TextHelper.ReplaceRegularSpecialCharacters(key); // s.Trim().Replace("*", "").Replace(".", "");

                if (string.IsNullOrEmpty(patKey))
                {
                    patKey = @".*";
                }
                string pat = expr(patKey);

                Regex r = new Regex(pat, options);
                Match match;
                if (startat > 0)
                    match = r.Match(text, startat);
                else
                    match = r.Match(text);

                if (match.Success)
                {
                    // replace the keyword
                    //if (groupIndex < 0)
                    //    groupIndex = 0;

                    //if (groupIndex >= match.Groups.Count)
                    //    groupIndex = match.Groups.Count - 1;

                    //Group g = match.Groups[groupIndex];

                    string matchstring = match.Value;

                    string matchvalue = matchstring;
                    string matchkey = key;

                    if (!string.IsNullOrEmpty(key))
                    {
                        int pos = matchvalue.IndexOf(key, 0, StringComparison.OrdinalIgnoreCase);
                        if (pos >= 0)
                        {
                            if (matchvalue.Length > pos + key.Length)
                            {
                                matchkey = matchstring.Substring(0, key.Length);
                                matchvalue = matchvalue.Substring(pos + key.Length);

                            }
                        }
                    }

                    if (!string.IsNullOrEmpty(matchvalue))
                    {
                        matchvalue = matchvalue.Replace(Environment.NewLine, " ")
                                               .Replace("\n", " ")
                                               .Replace("\r", "")
                                               .Trim(new char[] { ' ', ':' });
                    }

                    result = new FindStringResult()
                    {
                        Found = true,
                        Match = matchstring,
                        Keyword = matchkey,
                        Text = matchvalue,
                        Index = match.Index,
                        Length = match.Length
                    };
                    break;
                }
            }

            return result;
        }

        public static string GetNumberStringFromText(string text, RegexOptions options = RegexOptions.None, bool removeSpace = true)
        {
            text = text.TrimEnd(new char[] { '.', '-' });
            if (removeSpace) text = text.Replace(" ", "");

            return FindMatchString(text, @"-?[0-9,\.]+", options, 0).Text;
        }

        public static string FixDistortedNegativeSymbol(string text)
        {
            return text.NormaliseEmptySpaceCodes().NormaliseSpecialDashes();
        }

        public static string FindCurrencyInText(string text, List<RegexPattern> regexPatterns, CultureInfo cultureInfo)
        {
            string currencyText = string.Empty;
            text = TextHelper.FixDistortedNegativeSymbol(text);

            var patterns = TextHelper.GetDefaultCurrencyRegexPatterns(cultureInfo);
            if (regexPatterns != null && regexPatterns.Any()) patterns = regexPatterns;

            foreach (var pattern in patterns)
            {
                RegexOptions option = default(RegexOptions);
                if ((bool)pattern.OptionRightToLeft) option = option | RegexOptions.RightToLeft;
                if ((bool)pattern.OptionIgnoreCase) option = option | RegexOptions.IgnoreCase;

                var match = Regex.Match(text, pattern.Syntax, option);
                if (match.Success)
                {
                    currencyText = match.Value; break;
                }
            }

            return currencyText;
        }

        public static string FindCurrencyInText(string text, List<RegexPattern>? regexPatterns = null, RegexOptions regexOption = RegexOptions.RightToLeft | RegexOptions.IgnoreCase)
        {
            string currencyText = string.Empty;
            text = TextHelper.FixDistortedNegativeSymbol(text);

            string[] patterns = TextHelper.DEFAULT_CURRENCY_PATTERNS;
            if (regexPatterns != null && regexPatterns.Count() > 0)
            {
                patterns = regexPatterns.Select(s => s.Syntax).ToArray();
            }

            for (int i = 0; i < patterns.Length; i++)
            {
                string pattern = patterns[i];

                var match = Regex.Match(text, pattern, regexOption);
                if (match.Success)
                {
                    currencyText = match.Value;break;
                }
            }

            return currencyText;
            /*
            var pat = @"-?(0|[1-9][0-9]{0,2}(?:(,[0-9]{3})*|[0-9]*))\.[0-9]{2,3}";

            //var result = FindMatchString(text, @"\$" + pat, RegexOptions.None, 0);
            //var result = FindMatchString(text, @"\$" + pat, regexOption, 0);
            FindStringResult result = FindMatchString(text, ApplicationConstant.REGEX_PATTERN.CURRENCY, regexOption, 0);

            if (result.Found && !string.IsNullOrEmpty(result.Text))
            {
                result.Text = result.Text.Replace("$", "");
                return result.Text;
            }
            else
            {
                result = FindMatchString(text, ApplicationConstant.REGEX_PATTERN.NUMBER_ALLOW_DECIMAL_ONLY, regexOption, 0);
                if (result.Found && !string.IsNullOrEmpty(result.Text))
                {
                    return result.Text;
                }
            }

            //return FindMatchString(text, pat, RegexOptions.None, 0).Text;
            return FindMatchString(text, pat, regexOption, 0).Text;
            */
        }

        public static string ReplaceRegularSpecialCharacters(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;

            var special = @"\[^$.|?*+(){}-";
            foreach (var c in special)
            {
                text = text.Replace(new string(c, 1), @"\" + c);
            }
            return text;
        }

        public static double GetNumberFromString(string text)
        {

            double result = 0.0;

            if (string.IsNullOrWhiteSpace(text)) return result;

            string number = GetNumberStringFromText(text);

            double.TryParse(number, out result);

            return result;
        }

        public static double GetCurrencyFromString(string text)
        {
            double result = 0;

            // A section that read nothing has a null Text (an empty line-total cell: the details extractor reads it unchecked).
            if (string.IsNullOrEmpty(text)) return result;
            text = text.Replace(" ", "");
            if (text.Length == 0) return result;

            var cur = FindCurrencyInText(text);
            if (string.IsNullOrEmpty(cur))
            {
                //in some case, the number is printed without a leading zero, like .34

                var special = @"\.\d{2,3}";
                var match = Regex.Match(text, special);
                if (!match.Success)
                    return result;
                else
                    cur = match.Value;
            }

            MathHelper.TryParseDouble(cur, out result);

            /*
            var index = text.IndexOf('(');
            if (index >= 0 && text.IndexOf(')') > index)  //this is for number inside a pair of bracket, a number like this is considered as negative
            {
                if (result > 0) result *= -1;
            }
            else if (text.IndexOf("-$") >= 0)  //this is for some ridiculous text like -$119.80
            {
                if (result > 0) result *= -1;
            }
            */

            return result;
        }


        /// <summary>
        /// read the price in a string extracted from an invoice
        /// </summary>
        /// <param name="text"></param>
        /// <returns></returns>
        public static double GetUnitPriceFromText(string text)
        {
            double result = 0;

            if (string.IsNullOrEmpty(text)) return result;
            text = text.Trim();

            var index = text.IndexOf('/');
            if (index <= 0) //the division operator should not be the first letter
                return GetCurrencyFromString(text);

            //now we need to deal with the situation of price-per-quantity
            var pricestring = text.Substring(0, index + 1);
            var qtystring = text.Substring(index + 1);

            result = GetCurrencyFromString(pricestring);

            if (string.IsNullOrWhiteSpace(qtystring))
                return result;

            double qty = GetNumberFromString(qtystring);
            if (qty <= 1) //it makes non-sense if the quantity is less than 1
                return result;

            return result / qty;
        }

        public static bool IsNegativeNumber(string text)
        {
            //return Regex.IsMatch(text.Replace(" ",""), @"\-|\(|\)|\−|\-+\$+");
            return Regex.IsMatch(text, ApplicationConstant.REGEX_PATTERN.IS_NEGATIVE_NUMBER);
        }

        public static bool IsNegativeNumber(string text, double number)
        {
            string pattern = ApplicationConstant.REGEX_PATTERN.GetNegativeNumberPattern(number.ToString("#.##"));

            if (Regex.IsMatch(text, pattern))
            {
                return true;
            }
            else
            {
                pattern = ApplicationConstant.REGEX_PATTERN.GetNegativeNumberPattern(number.ToString("#.#0"));
                if (Regex.IsMatch(text, pattern))
                {
                    return true;
                }
                else
                {
                    pattern = ApplicationConstant.REGEX_PATTERN.GetNegativeNumberPattern(number.ToString("#,###.##"));
                    if (Regex.IsMatch(text, pattern))
                    {
                        return true;
                    }
                    else
                    {
                        pattern = ApplicationConstant.REGEX_PATTERN.GetNegativeNumberPattern(number.ToString("#,###.#0"));
                        if (Regex.IsMatch(text, pattern))
                        {
                            return true;
                        }
                        else
                        {
                            return false;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Checking both integer and double
        /// </summary>
        /// <param name="text"></param>
        /// <returns></returns>
        public static bool IsNumber(string text)
        {
            double tempNumber;
            return Double.TryParse(text, out tempNumber);
        }

        public static string SplitCamelCase(string text)
        {
            string textNoSpace = Regex.Replace(text, @"\s+", string.Empty);
            string textAfterCamelSpliting = Regex.Replace(textNoSpace, ApplicationConstant.REGEX_PATTERN.TEXT_CAMEL, " $1").Trim();
            string textAfterNumberSpliting = Regex.Replace(textAfterCamelSpliting, ApplicationConstant.REGEX_PATTERN.NUMBER, " $0").Trim();

            string textAfterUnitSpliting = textAfterNumberSpliting;
            foreach (var unit in ApplicationConstant.UNIT_KEYWORD)
            {
                textAfterUnitSpliting = Regex.Replace(textAfterUnitSpliting, unit + "$", " $0", RegexOptions.IgnoreCase).Trim();
            }

            string textAfterSpecialCharacterSpliting = Regex.Replace(textAfterUnitSpliting, @"[-,&_]", " $0 ").Trim();

            return textAfterSpecialCharacterSpliting;
        }

        public static string ReplaceSingleQuotes(string text, char replacement = '"')
        {
            StringBuilder stringBuilder = new StringBuilder(text);
            stringBuilder.Replace('\'', replacement);

            return stringBuilder.ToString();
        }

        public static string EncodeHtml(string text)
        {
            return WebUtility.HtmlEncode(text);
        }

        public static string ShrinkSpaces(this string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }
            else
            {
                return value.Replace(" ", string.Empty);
            }
        }

        public static string ReplaceIgnoreCase(this string value, string oldValue, string newValue, bool ignoreWhiteSpace)
        {
            if (ignoreWhiteSpace)
            {
                //value = value.Replace(" ", string.Empty);
                oldValue = Regex.Escape(oldValue);
                oldValue = oldValue.Replace(@"\ ", @"\s?");
            }

            return Regex.Replace(value, oldValue, newValue, RegexOptions.IgnoreCase);
        }

        public static bool ContainsIgnoreCaseAndWhiteSpace(this string value, string toContain)
        {
            value = value.Replace(" ", string.Empty);
            toContain = toContain.Replace(" ", string.Empty);
            return value.IndexOf(toContain, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool ContainsIgnoreCaseAndWhiteSpace(this StringBuilder value, string toContain)
        {
            return TextHelper.ContainsIgnoreCaseAndWhiteSpace(value.ToString(), toContain);
        }

        public static bool ContainsIgnoreCase(this string value, string toContain)
        {
            return value.IndexOf(toContain, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool ContainsIgnoreCase(this StringBuilder value, string toContain)
        {
            return TextHelper.ContainsIgnoreCase(value.ToString(), toContain);
        }

        public static string GetExceptionMessages(Exception exception, bool includeStacktrace = true, int exceptionNo = 1)
        {
            try
            {
                StringBuilder msg = new StringBuilder();
                string innerEx = exceptionNo > 1 ? "Inner " : string.Empty;

                msg.Append($"<b>{innerEx}Exception #{exceptionNo}</b> => {exception.Message}<br>");

                if (includeStacktrace 
                    && !string.IsNullOrWhiteSpace(exception.StackTrace))
                {
                    //for (int i = 1; i < exceptionNo; i++)
                    //    msg.Append("\t");

                    msg.Append($"<b>{innerEx}Stacktrace #{exceptionNo}</b> => {exception.StackTrace.Replace("\r\n", "<br>")}");
                }

                if (exception.InnerException != null)
                {
                    msg.Append("<br>");
                    //for (int i = 0; i < exceptionNo; i++)
                    //    msg.Append("\t");

                    msg.Append(GetExceptionMessages(exception.InnerException, includeStacktrace, exceptionNo + 1));
                }

                return msg.ToString();
            }
            catch (Exception)
            {
                return "Failed getting exception messages.";
            }
        }

        public static string NormaliseSpecialDashes(this string value)
        {
            StringBuilder stringBuilder = new StringBuilder(value);
            char[] invalidDashes = new char[] {
                // *** These 2 dashes are different characters
                '−' // ASCII value is 8722
                , '–' // ASCII value is 8211
            };

            foreach (var c in invalidDashes)
            {
                stringBuilder.Replace(c, '-'); // Replaced with normal dash - (ASCII code 45)
            }

            return stringBuilder.ToString();
        }

        public static string NormaliseNewLineCodes(this string value)
        {
            StringBuilder stringBuilder = new StringBuilder(value);
            string[] invalidNewLineCodes = new string[] {
                "\u000d", // \r
                "\u000a", // \n
                "\u000b", // Vertical tab
                "\u0009" // Horizontal tab
            };

            foreach (var code in invalidNewLineCodes)
            {
                stringBuilder.Replace(code, string.Empty);
            }

            return stringBuilder.ToString();
        }

        public static string NormaliseEmptySpaceCodes(this string value)
        {
            StringBuilder stringBuilder = new StringBuilder(value);
            string[] invalidStringDashes = new string[] {
                "\u200b" // Unicode Character 'ZERO WIDTH SPACE'
            };

            foreach (var c in invalidStringDashes)
            {
                stringBuilder.Replace(c, string.Empty);
            }

            return stringBuilder.ToString();
        }

        public static string NormaliseUnnecessarySpaces(this string value)
        {
            return Regex.Replace(value, @"\s{2,}", " ");
        }

        public static string FixOcrDistortedNumbers(this string value, InvoicePageTemplate template, InvoiceSection section)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                bool isOCRTemplate = template != null ? template.IsOCRTemplate() : false;

                if (isOCRTemplate)
                {
                    if (section.EnableFixDistortedNumbers != null && section.EnableFixDistortedNumbers == true)
                    {
                        foreach (var distortedNumber in ApplicationConstant.OCR_DISTORTED_NUMBERS)
                        {
                            value = value.ReplaceIgnoreCase(distortedNumber.Key, distortedNumber.Value, false);
                        }
                    }
                }

                return value.Trim();
            }
            else
            {
                return string.Empty;
            }
        }

        public static string EnsureOcrDecimalNumber(this string value, InvoicePageTemplate template, InvoiceSection section)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                bool isOCRTemplate = template != null ? template.IsOCRTemplate() : false;

                if (isOCRTemplate)
                {
                    if (section.EnableEnsureOcrDecimalNumber != null && section.EnableEnsureOcrDecimalNumber == true)
                    {
                        // If the text does not have any . (dot), then conveting it to number and divide it by 100
                        if (!Regex.IsMatch(value, ApplicationConstant.REGEX_PATTERN.SINGLE_DOT))
                        {
                            var matches = Regex.Matches(value, ApplicationConstant.REGEX_PATTERN.NUMBER);
                            foreach (Match match in matches)
                            {
                                string matchedTextNumber = match.Value;
                                string newTextNumber = string.Empty;

                                double tempNumber;
                                if (Double.TryParse(matchedTextNumber, out tempNumber))
                                {
                                    tempNumber = tempNumber / 100.00;
                                    newTextNumber = tempNumber.ToString();

                                    value = Regex.Replace(value, Regex.Escape(matchedTextNumber), newTextNumber);
                                }
                            }
                        }
                    }
                }

                return value.Trim();
            }
            else
            {
                return string.Empty;
            }
        }

        public static string RemoveHtmlScriptTags(string html)
        {
            return Regex.Replace(html, ApplicationConstant.REGEX_PATTERN.HTML_SCRIPT_TAG, string.Empty, RegexOptions.IgnoreCase);
        }

        public static string RemoveHtmlLinkTags(string html)
        {
            return Regex.Replace(html, ApplicationConstant.REGEX_PATTERN.HTML_LINK_TAG, string.Empty, RegexOptions.IgnoreCase);
        }

        public static string ReplaceHrefInATags(string html, string replacingUrl)
        {
            return Regex.Replace(html, ApplicationConstant.REGEX_PATTERN.HTML_HREF_IN_A_TAG, "$1" + replacingUrl + "$2", RegexOptions.IgnoreCase);
        }

        public static string[] SplitStringKeywords(string stringKeywords)
        {
            string[] keywords = Regex.Split(stringKeywords, @"[,;]");
            return keywords?.Where(w => !string.IsNullOrWhiteSpace(w)).Select(s => s.Trim()).ToArray();
        }

        public static List<RegexPattern> GetDefaultCurrencyRegexPatterns(CultureInfo cultureInfo)
        {
            if (cultureInfo == null) return DEFAULT_CURRENCY_REGEX_PATTERNS;

            List<RegexPattern> regexPatterns;
            string cultureInfoCode = cultureInfo.ToString();

            if (DEFAULT_CURRENT_REGEX_PATTERNS_BY_CULTURE.TryGetValue(cultureInfoCode, out regexPatterns))
            {
                return regexPatterns;
            }

            return DEFAULT_CURRENCY_REGEX_PATTERNS;
        }
        public static bool IsDatabaseExpiredError(string error)
        {
            if (error.ContainsIgnoreCase(ApplicationConstant.SERVER_DB_EXPIRED))
                return true;
            else
                return false;
        }
        public static bool IsNoABN(string error)
        {
            if (error.ContainsIgnoreCase(ApplicationConstant.SERVER_NO_ABN))
                return true;
            else
                return false;
        }
        public static bool IsDuplicateInvoiceNumberError(string error)
        {
            if (error.ContainsIgnoreCase(ApplicationConstant.DUPLICATE_DOCUMENT_NUMBER) || error.ContainsIgnoreCase(ApplicationConstant.DUPLICATE_CREDIT_DOCUMENT_NUMBER))
                return true;
            else
                return false;
        }
    }
}
