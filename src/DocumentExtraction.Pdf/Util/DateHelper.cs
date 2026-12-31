using System;
using System.Globalization;
using DocumentExtraction.Domain.Shared.Helpers;

namespace DocumentExtraction.Pdf.Util
{
    public class DateHelper
    {
        public static string FORMAT_SHORT_DATE = "dd/MM/yyyy";
        public static string FORMAT_SHORT_DATE_TIME = "dd/MM/yyyy H:mm:ss";
        public static string FORMAT_NUMERIC_YEAR_MONTH_DAY_NO_SYMBOL = "yyyyMMdd";
        public static string IR_SERVER_TIMEZONE_ID = "AUS Eastern Standard Time"; //TimeZoneInfo z in TimeZoneInfo.GetSystemTimeZones()

        /// <summary>See <see cref="DateTimeHelper.TryParseDate"/>: the region's date order first. Australian order without a culture.</summary>
        public static DateTime ParseDateFromString(string datestr, DateTime defaultValue, CultureInfo? culture = null) =>
            DateTimeHelper.ParseDateFromString(datestr, defaultValue, culture);

        /// <inheritdoc cref="ParseDateFromString"/>
        public static bool TryParseDateFromString(string datestr, out DateTime outVal, CultureInfo? culture = null) =>
            DateTimeHelper.TryParseDateFromString(datestr, out outVal, culture);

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
