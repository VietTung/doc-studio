using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using DocumentExtraction.Pdf.Common;
using RegexPattern = DocumentExtraction.Domain.Shared.Helpers.RegexPattern;
using RegexPatternType = DocumentExtraction.Domain.Shared.Helpers.RegexPatternType;

namespace DocumentExtraction.Pdf.Util
{
    public static class RegexHelper
    {
        public static string GetText(string text, List<RegexPattern> regexPatterns)
        {
            if (regexPatterns == null || !regexPatterns.Any()) return string.Empty;

            foreach (var pattern in regexPatterns)
            {
                RegexOptions option = default(RegexOptions);
                if ((bool)pattern.OptionRightToLeft && pattern.IsOptionRightToLeftDefined) option = option | RegexOptions.RightToLeft;
                if ((bool)pattern.OptionIgnoreCase) option = option | RegexOptions.IgnoreCase;

                if (Regex.IsMatch(text, pattern.Syntax, option))
                {
                    return Regex.Match(text, pattern.Syntax, option).Value;
                }
            }

            return string.Empty;
        }

        public static double? GetNullableDouble(string text, List<RegexPattern> regexPatterns, CultureInfo cultureInfo)
        {
            if (regexPatterns == null || !regexPatterns.Any()) return null;

            double? nullableNumber = null;

            foreach (var pattern in regexPatterns)
            {
                RegexOptions option = default(RegexOptions);
                if ((bool)pattern.OptionRightToLeft) option = option | RegexOptions.RightToLeft;
                if ((bool)pattern.OptionIgnoreCase) option = option | RegexOptions.IgnoreCase;

                var match = Regex.Match(text, pattern.Syntax, option);
                if (match.Success)
                {
                    string matchedText = match.Value;
                    double number;
                    if (MathHelper.TryParseDouble(matchedText, out number, cultureInfo))
                    {
                        nullableNumber = number;
                        break;
                    }
                }
            }

            return nullableNumber;
        }

        public static double? GetNullableDouble(string text, List<RegexPattern> regexPatterns)
        {
            return RegexHelper.GetNullableDouble(text, regexPatterns, CultureInfo.CurrentCulture);
        }

        public static string GetMatchValue(string input, string pattern, bool isIgnoreCase = true, bool isFromRightToLeft = false)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;
            if (string.IsNullOrWhiteSpace(pattern)) return string.Empty;

            RegexOptions option = default(RegexOptions);
            if (isIgnoreCase) option = option | RegexOptions.IgnoreCase;
            if (isFromRightToLeft) option = option | RegexOptions.RightToLeft;

            if (Regex.IsMatch(input, pattern, option))
            {
                return Regex.Match(input, pattern, option).Value;
            }

            return string.Empty;
        }

        public static string ReplaceMatchValue(string input, string pattern, string replacement, bool isIgnoreCase = true)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;
            if (string.IsNullOrWhiteSpace(pattern)) return input;

            RegexOptions option = default(RegexOptions);
            if (isIgnoreCase) option = option | RegexOptions.IgnoreCase;

            return Regex.Replace(input, pattern, replacement, option);
        }
    }
}
