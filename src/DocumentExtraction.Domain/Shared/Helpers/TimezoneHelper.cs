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

        /// <summary>The printed date, read the way <paramref name="culture"/> writes dates; default when it isn't one. See <see cref="DateTimeHelper.TryParseDate"/>.</summary>
        public static DateOnly ConvertToDate(string dateString, CultureInfo? culture = null) =>
            DateTimeHelper.TryParseDate(dateString, culture, out DateOnly date) ? date : default;

        #region Implementation

        static DateTime Conv(DateTime baseDT)
        {
            var th = new TimezoneHelper();
            return th.Convert(baseDT);
        }

        #endregion
    }
}
