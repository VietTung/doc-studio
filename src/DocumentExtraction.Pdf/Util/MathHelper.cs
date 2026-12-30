using DocumentExtraction.Pdf.Common;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace DocumentExtraction.Pdf.Util
{
    public class MathHelper
    {
        public static double Round(double number, int digits = 3, bool roundToZero = false)
        {
            if (roundToZero)
            {
                MathHelper.RoundToZero(number, digits);
            }

            return Math.Round(number, digits, MidpointRounding.AwayFromZero);
        }

        public static double RoundDown(double i, int digits = 3)
        {
            double power = Math.Pow(10, digits);
            return Math.Floor(i * power) / power;
        }

        public static bool IsRoundingEqual(double num1, double num2, int decimalPoint, bool isAbs = false)
        {
            bool isEqual = false;
            int comparingDecimalPoint = decimalPoint - 1;
            double comparingEquivalentValue = MathHelper.GetAcceptedRoundingEquivalence(decimalPoint);

            num1 = isAbs ? Math.Abs(num1) : num1;
            num2 = isAbs ? Math.Abs(num2) : num2;

            num1 = MathHelper.Round(num1, comparingDecimalPoint);
            num2 = MathHelper.Round(num2, comparingDecimalPoint);

            double diffValue = isAbs ? Math.Abs(num1 - num2) : num1 - num2;

            if (diffValue <= comparingEquivalentValue)
                isEqual = true;

            return isEqual;
        }

        public static bool IsAbsoluteRoundingEqual(double num1, double num2, int decimalPoint)
        {
            return MathHelper.IsRoundingEqual(num1, num2, decimalPoint, true);
        }

        public static double GetAcceptedRoundingEquivalence(int decimalPoint)
        {
            if (decimalPoint >= 0)
            {
                int comparingDecimalPoint = decimalPoint - 1;
                if (comparingDecimalPoint < 1) comparingDecimalPoint = 0;

                return Math.Pow(10, comparingDecimalPoint * -1);

                /*
                 * This 2 lines yield the same result as the above code
                double divider = Math.Pow(10, acceptedRoundingDecimal);
                return 1 / divider;
                */
            }
            else
            {
                throw new ArithmeticException("Rounding Decimal must be more than zero.");
            }
        }

        public static bool TryParseDouble(string input, out double number, CultureInfo? cultureInfo = null)
        {
            bool succeeded = false;

            if (cultureInfo == null) cultureInfo = CultureInfo.CurrentCulture;
            if (cultureInfo.Name == ApplicationConstant.COUNTRY_CULTURE_INFO_CODES.NORWAY) {
                input = input.Replace(".", ",");
            }
            succeeded = Double.TryParse(input, System.Globalization.NumberStyles.Currency, cultureInfo, out number);

            if (!succeeded)
            {
                if (Regex.IsMatch(input, ApplicationConstant.REGEX_PATTERN.IS_NEGATIVE_NUMBER_WITH_CREDIT, RegexOptions.IgnoreCase))
                {
                    string trimmedInput = input.Trim().Trim('c', 'C', 'r', 'R');
                    succeeded = Double.TryParse(trimmedInput, System.Globalization.NumberStyles.Currency, cultureInfo, out number);
                    if (succeeded)
                    {
                        number *= -1;
                    }
                }
            }

            return succeeded;
        }

        public static double RoundToZero(double number, int decimalPoint)
        {
            try
            {
                string tempString = number.ToString();
                int decimalIndex = tempString.IndexOf(".");

                if (decimalIndex != -1)
                {
                    int roundNumLen = (decimalIndex + 1) + decimalPoint;
                    if (roundNumLen < tempString.Length)
                    {
                        string roundNumString = tempString.Substring(0, roundNumLen);
                        double tempRoundNum = 0;
                        if (double.TryParse(roundNumString, out tempRoundNum))
                        {
                            return tempRoundNum;
                        }
                    }
                }

                return number;
            }
            catch
            {
                return number;
            }
        }
    }
}
