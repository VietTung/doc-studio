using System.Globalization;

namespace DocumentExtraction.Domain.Shared.Helpers
{
    public class TimezoneHelper
    {
        TimeZoneInfo ausEasternTimeZone;

        string[] formats = {
            "MM/dd/yy", "dd/MM/yy", "yy/MM/dd", "MMMM d, yyyy", "M/d/yy", "d/M/yy", "yy/M/d",
            "M/d/yy", "d/ M/yy", "yy/ M/d", "MMddyy", "ddMMyy", "yyMMdd", "MMMddyyyy", "ddMMMyyyy",
            "yyyyMMMdd", "D/yy", "yy/D", "d MMMM, yyyy", "yyyy, MMMM d", "MMM-dd-yyyy",
            "dd-MMM-yyyy", "yyyy,MMM-dd", "MMM dd, yyyy", "dd MMM, yyyy", "yyyy, MMM dd", "dd.MM.yyyy",
            "dd-MM-yyyy", "dd-MM-yyyy", "yyyy-MM-dd"
        };

        public static DateTime CurrentDateTime => DateTime.UtcNow;

        public TimezoneHelper()
        {
            ausEasternTimeZone = TimeZoneInfo.FindSystemTimeZoneById("AUS Eastern Standard Time");
        }

        public DateTime Convert(DateTime baseDT)
        {
            return TimeZoneInfo.ConvertTime(baseDT, ausEasternTimeZone);
        }

        public static DateTime ConvertDateTime(DateTime baseDT)
        {
            var th = new TimezoneHelper();
            return th.Convert(baseDT);
        }

        public static DateTime? ConvertToAEST(string dateString, bool allowWhitespace = true, bool assumeLocal = true)
        {
            DateTimeStyles styles = DateTimeStyles.None;
            if (allowWhitespace)
            {
                styles |= DateTimeStyles.AllowWhiteSpaces;
            }
            if (assumeLocal)
            {
                styles |= DateTimeStyles.AssumeLocal;
            }
            else
            {
                styles |= DateTimeStyles.AssumeUniversal;
            }
            var th = new TimezoneHelper();
            if (DateTime.TryParseExact(dateString, th.formats, CultureInfo.InvariantCulture, styles, out DateTime parsedDate))
            {
                return th.Convert(parsedDate);
            }
            return null;
        }

        public static DateOnly ConvertToDate(string dateString)
        {
            if (string.IsNullOrWhiteSpace(dateString))
            {
                return default;
            }

            var th = new TimezoneHelper();

            if (DateOnly.TryParseExact(dateString, th.formats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var dateOnly))
            {
                return dateOnly;
            }

            if (DateTime.TryParseExact(dateString, th.formats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal, out var dateTime))
            {
                return DateOnly.FromDateTime(dateTime);
            }

            if (DateOnly.TryParse(dateString, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out dateOnly))
            {
                return dateOnly;
            }

            if (DateTime.TryParse(dateString, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal, out dateTime))
            {
                return DateOnly.FromDateTime(dateTime);
            }

            return default;
        }

        #region Implementation

        static DateTime Conv(DateTime baseDT)
        {
            var th = new TimezoneHelper();
            return th.Convert(baseDT);
        }

        #endregion
    }
}
