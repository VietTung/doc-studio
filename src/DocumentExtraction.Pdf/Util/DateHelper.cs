using System;
using System.Globalization;

namespace DocumentExtraction.Pdf.Util
{
    public class DateHelper
    {
        public static string FORMAT_SHORT_DATE = "dd/MM/yyyy";
        public static string FORMAT_SHORT_DATE_TIME = "dd/MM/yyyy H:mm:ss";
        public static string FORMAT_NUMERIC_YEAR_MONTH_DAY_NO_SYMBOL = "yyyyMMdd";
        public static string IR_SERVER_TIMEZONE_ID = "AUS Eastern Standard Time"; //TimeZoneInfo z in TimeZoneInfo.GetSystemTimeZones()

        public static DateTime ParseDateFromString(string datestr, DateTime defaultValue)
        {
            //datestr = datestr.ToLower().Replace("january", "1");
            //datestr = datestr.ToLower().Replace("february", "2");
            //datestr = datestr.ToLower().Replace("march", "3");
            //datestr = datestr.ToLower().Replace("april", "4");
            //datestr = datestr.ToLower().Replace("may", "5");
            //datestr = datestr.ToLower().Replace("june", "6");
            //datestr = datestr.ToLower().Replace("july", "7");
            //datestr = datestr.ToLower().Replace("august", "8");
            //datestr = datestr.ToLower().Replace("september", "9");
            //datestr = datestr.ToLower().Replace("october", "10");
            //datestr = datestr.ToLower().Replace("november", "11");
            //datestr = datestr.ToLower().Replace("december", "12");

            datestr = datestr.ToLower().Replace("august", "xxx_aug");
            datestr = datestr.ToLower().Replace("monday", "xxx_mon");
            datestr = datestr.ToLower().Replace("saturday", "xxx_sat");
            datestr = datestr.ToLower().Replace("sunday", "xxx_sun");

            datestr = datestr.Replace("th", "").Replace("st", "").Replace("rd", "").Replace("nd", ""); //remove th st rd

            datestr = datestr.ToLower().Replace("xxx_aug", "august");
            datestr = datestr.ToLower().Replace("xxx_mon", "monday");
            datestr = datestr.ToLower().Replace("xxx_sat", "saturday");
            datestr = datestr.ToLower().Replace("xxx_sun", "sunday");


            //defaultValue = DateTime.Today;
            DateTime result;

            if (string.IsNullOrWhiteSpace(datestr))
                return defaultValue;

            //remove spare characters such as 'Date' or ':'
            string keyword = "date";
            int index = datestr.IndexOf(keyword, StringComparison.CurrentCultureIgnoreCase);
            if (index >= 0)
                datestr = datestr.Substring(index + keyword.Length);

            if (string.IsNullOrEmpty(datestr))
                return defaultValue;

            datestr = datestr.Trim(new char[] { ' ', ':', '.', '#', '-', '_' });
            if (string.IsNullOrEmpty(datestr))
                return defaultValue;

            string[] strs = datestr.Split(new string[] { "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries);



            foreach (string s in strs)
            {

                string str = s;
                str = str.Trim();
                str = str.Replace('-', ' ').Replace('−', ' ').Replace('‐', ' ').Replace('.', ' ');

                CultureInfo info = new CultureInfo("en-AU");
                info.Calendar.TwoDigitYearMax = 2099;

                if (DateTime.TryParse(str, info, DateTimeStyles.AllowInnerWhite, out result))
                    return result;

                info = new CultureInfo("en-US");
                info.Calendar.TwoDigitYearMax = 2099;

                if (DateTime.TryParse(str, info, DateTimeStyles.AllowInnerWhite, out result))
                {
                    if (result.Year < 2010 || result.Year > DateTime.Now.Year)
                    {
                        return new DateTime(DateTime.Now.Year, result.Month, result.Day);
                    }
                    else
                    {
                        return result;
                    }
                }
            }
            return defaultValue;
        }

        public static bool TryParseDateFromString(string datestr, out DateTime outVal)
        {
            outVal = DateTime.Now;

            datestr = datestr.Replace("th", "").Replace("st", "").Replace("rd", "").Replace("nd", ""); //remove th st rd

            //defaultValue = DateTime.Today;
            DateTime result;

            if (string.IsNullOrWhiteSpace(datestr))
                return false;

            //remove spare characters such as 'Date' or ':'
            string keyword = "date";
            int index = datestr.IndexOf(keyword, StringComparison.CurrentCultureIgnoreCase);
            if (index >= 0)
                datestr = datestr.Substring(index + keyword.Length);

            if (string.IsNullOrEmpty(datestr))
                return false;

            datestr = datestr.Trim(new char[] { ' ', ':' });
            if (string.IsNullOrEmpty(datestr))
                return false;

            string[] strs = datestr.Split(new string[] { "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries);



            foreach (string s in strs)
            {

                string str = s;
                str = str.Trim();
                str = str.Replace('-', ' ').Replace('−', ' ').Replace('.', ' ');

                CultureInfo info = new CultureInfo("en-AU");
                info.Calendar.TwoDigitYearMax = 2099;

                if (DateTime.TryParse(str, info, DateTimeStyles.AllowInnerWhite, out result))
                {
                    outVal = result;
                    return true;
                }


                info = new CultureInfo("en-US");
                info.Calendar.TwoDigitYearMax = 2099;

                if (DateTime.TryParse(str, info, DateTimeStyles.AllowInnerWhite, out result))
                {
                    outVal = result;
                    return true;
                }
            }

            return false;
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
