using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Globalization;
namespace DocumentExtraction.Domain.Shared.Helpers
{
    public class DateTimeHelper
    {
        public static string FORMAT_SHORT_DATE = "dd/MM/yyyy";
        public static string FORMAT_SHORT_DATE_TIME = "dd/MM/yyyy H:mm:ss";
        public static string FORMAT_NUMERIC_YEAR_MONTH_DAY_NO_SYMBOL = "yyyyMMdd";
        public static string IR_SERVER_TIMEZONE_ID = "AUS Eastern Standard Time"; //TimeZoneInfo z in TimeZoneInfo.GetSystemTimeZones()

        /// <summary>Two-digit years are 2000 to 2099: "26" is 2026, "50" is 2050.</summary>
        private const int TwoDigitYearMax = 2099;

        private const RegexOptions Ignore = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        private static readonly Regex DateLabel = new(@"^.*?dated?\b", Ignore | RegexOptions.Singleline);
        // Only after a digit, so "August", "Monday" and "Saturday" keep their letters.
        private static readonly Regex OrdinalSuffix = new(@"(?<=\d)(st|nd|rd|th)\b", Ignore);
        private static readonly Regex TimeOfDay = new(@"(?<=\d)(T|,?\s+)\d{1,2}:\d{2}.*$", Ignore);
        private static readonly Regex Dashes = new("[\u2010-\u2015\u2212]");
        private static readonly Regex Sept = new(@"\bsept\b\.?", Ignore);
        private static readonly Regex LatinWord = new("[a-z]{3,}", Ignore);

        /// <summary>
        /// Tried last, when neither the region nor the invariant culture reads the date. Day before month, since the
        /// invariant culture has already tried month before day.
        /// </summary>
        private static readonly string[] CommonFormats =
        {
            "d/M/yyyy", "d-M-yyyy", "d.M.yyyy", "d M yyyy", "d/M/yy", "d-M-yy", "d.M.yy", "d M yy",
            "yyyy/M/d", "yyyy-M-d", "yyyy.M.d", "yyyy'\u5e74'M'\u6708'd'\u65e5'",
            "dMMMyyyy", "dMMMMyyyy", "MMMdyyyy", "yyyyMMMd", "d MMMM, yyyy", "yyyy, MMMM d", "yyyy, MMM d", "yyyy,MMM-d",
        };

        /// <summary>
        /// Reads a printed date. The first reading that works wins:
        /// <list type="number">
        /// <item>the region's own order (<paramref name="culture"/>): 03/04/2026 is 3 April in Australia, 4 March in the US;</item>
        /// <item>the invariant culture (ISO, English month names, month before day);</item>
        /// <item>common formats (<see cref="CommonFormats"/>), so 13/04/2026 is still read for a month-first region.</item>
        /// </list>
        /// A label ("Date:"), an ordinal ("3rd") and a time of day are ignored; the date is taken as printed, never moved to
        /// another time zone. Text without a day, a month and a year is not a date: the missing part is not guessed.
        /// </summary>
        /// <param name="culture">The document's region; null goes straight to the invariant culture.</param>
        public static bool TryParseDate(string? text, CultureInfo? culture, out DateOnly date)
        {
            date = default;
            if (string.IsNullOrWhiteSpace(text)) return false;

            string unlabelled = DateLabel.Replace(text, string.Empty, 1);
            if (unlabelled.Any(char.IsDigit)) text = unlabelled;

            foreach (string line in text.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (TryParseLine(Clean(line), culture, out date)) return true;
            }
            return false;
        }

        /// <summary>True for text with a day, a month and a year, in any region's form and language ("3. Mai 2026").</summary>
        public static bool LooksLikeDate(string? text) =>
            TryParseDate(text, null, out _) || (!string.IsNullOrWhiteSpace(text) && HasDayMonthAndYear(Clean(text)));

        /// <summary><see cref="TryParseDate"/> for callers that keep a default; Australian order without a culture.</summary>
        public static DateTime ParseDateFromString(string datestr, DateTime defaultValue, CultureInfo? culture = null) =>
            TryParseDateFromString(datestr, out DateTime result, culture) ? result : defaultValue;

        /// <summary><see cref="TryParseDate"/> as a <see cref="DateTime"/>; Australian order without a culture.</summary>
        public static bool TryParseDateFromString(string datestr, out DateTime outVal, CultureInfo? culture = null)
        {
            bool read = TryParseDate(datestr, culture ?? CultureInfo.GetCultureInfo("en-AU"), out DateOnly date);
            outVal = read ? date.ToDateTime(TimeOnly.MinValue) : DateTime.Now;
            return read;
        }

        private static readonly Regex JapaneseForm = new(@"(?:(?<era>令和|平成)\s*(?<n>\d{1,2}|元)|(?<y>\d{4}))\s*年\s*(?<m>\d{1,2})\s*月\s*(?<d>\d{1,2})\s*日", RegexOptions.Compiled);

        /// <summary>2026年10月14日 or 令和8年10月14日 (元 is an era's first year) as 2026-10-14; null for any other text.</summary>
        public static string? JapaneseDate(string text)
        {
            if (JapaneseForm.Match(text) is not { Success: true } m) return null;
            int Number(string group) => int.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);
            int year = m.Groups["y"].Success ? Number("y") : (m.Groups["era"].Value == "令和" ? 2018 : 1988) + (m.Groups["n"].Value == "元" ? 1 : Number("n"));
            return $"{year}-{Number("m"):00}-{Number("d"):00}";
        }

        private static string Clean(string line)
        {
            line = JapaneseDate(line) ?? line;
            line = Dashes.Replace(line, "-");
            line = OrdinalSuffix.Replace(line, string.Empty);
            line = TimeOfDay.Replace(line, string.Empty);
            line = Sept.Replace(line, "September");
            return string.Join(' ', line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim(' ', ':', '.', ',', '#', '-', '_');
        }

        private static bool TryParseLine(string line, CultureInfo? culture, out DateOnly date)
        {
            date = default;
            var cultures = new List<CultureInfo> { CultureInfo.InvariantCulture };
            // A year-first region reads "3-Apr-26" as 26 April 2003. An English month name isn't in that region's own
            // form, so the invariant culture goes first there.
            bool yearFirst = culture != null && DateOrder(culture)[0] == 'y';
            if (culture != null) cultures.Insert(yearFirst && LatinWord.IsMatch(line) ? 1 : 0, culture);

            if (line.All(char.IsAsciiDigit)) return TryParseDigits(line, cultures, out date);
            if (!HasDayMonthAndYear(line)) return false;

            foreach (CultureInfo each in cultures)
            {
                if (DateOnly.TryParse(line, WithTwoDigitYears(each), DateTimeStyles.AllowWhiteSpaces, out date) && IsPlausible(date)) return true;
            }
            if (DateOnly.TryParseExact(line, CommonFormats, WithTwoDigitYears(CultureInfo.InvariantCulture), DateTimeStyles.AllowWhiteSpaces, out date) && IsPlausible(date)) return true;
            date = default;
            return false;
        }

        // "20260403" can only be year-first; "030426" and "03042026" follow the same order as a date with separators.
        private static bool TryParseDigits(string digits, List<CultureInfo> cultures, out DateOnly date)
        {
            date = default;
            if (digits.Length is not (6 or 8)) return false;
            string year = digits.Length == 8 ? "yyyy" : "yy";
            var formats = cultures.Select(DateOrder).Append("dMy").Append("yMd")
                .Select(order => string.Concat(order.Select(part => part switch { 'd' => "dd", 'M' => "MM", _ => year })));
            if (digits.Length == 8) formats = formats.Prepend("yyyyMMdd");
            foreach (string format in formats)
            {
                if (DateOnly.TryParseExact(digits, format, WithTwoDigitYears(CultureInfo.InvariantCulture), DateTimeStyles.None, out date) && IsPlausible(date)) return true;
            }
            date = default;
            return false;
        }

        // .NET fills in a missing year with this year and a missing day with the 1st.
        private static bool HasDayMonthAndYear(string line)
        {
            int numbers = Regex.Matches(line, @"\d+").Count;
            return numbers == 3 || (numbers == 2 && line.Any(char.IsLetter));
        }

        private static bool IsPlausible(DateOnly date) => date.Year is >= 1900 and <= 2100;

        /// <summary>The order the culture writes a short date in: "dMy", "Mdy" or "yMd".</summary>
        private static string DateOrder(CultureInfo culture) =>
            string.Concat(culture.DateTimeFormat.ShortDatePattern.Where(c => c is 'd' or 'M' or 'y').Distinct());

        private static CultureInfo WithTwoDigitYears(CultureInfo culture)
        {
            var copy = (CultureInfo)culture.Clone();
            if (copy.DateTimeFormat.Calendar is GregorianCalendar)
                copy.DateTimeFormat.Calendar = new GregorianCalendar { TwoDigitYearMax = TwoDigitYearMax };
            return copy;
        }

        public static DateTime GetFollowingMonthDueDate(DateTime currentDate, int duedateDay)
        {
            int year = currentDate.Year;
            int nextMonth = currentDate.Month + 1;
            int maxDaysInMonth = 0;

            if (nextMonth > 12)
            {
                nextMonth = 1;
                year++;
            }

            maxDaysInMonth = DateTime.DaysInMonth(year, nextMonth);

            if (duedateDay > maxDaysInMonth)
                duedateDay = maxDaysInMonth;

            return new DateTime(year, nextMonth, duedateDay);
        }

        public static bool TryParseExact(string datestr, string inputFormat, out DateTime outVal)
        {
            return DateTime.TryParseExact(datestr, inputFormat, CultureInfo.CurrentCulture, DateTimeStyles.None, out outVal);
        }
    }
}
