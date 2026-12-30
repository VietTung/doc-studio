using System;
using System.Text.RegularExpressions;

namespace DocumentExtraction.Pdf.Util
{
    public class DateStringFinder : IStringFinder, IKeywordResolver
    {
        private string[] dateFormat = { @"\w{3,8}\s\d{1,2}[.|,|\s]{1,3}\d{2,4}",  // match format 'Date: Sep 20, 2014'
                                        @"\d{1,2}[\.|,|\s]{1,3}\w{3,8}[,|\s]*\d{2,4}",
                                        @"\d{1,2}[/]\d{1,2}[/]\d{2,4}", // match format 'Date: 20/11/2014'
                                        @"\d{1,2}[\-]\d{1,2}[\-]\d{2,4}" // match format 'Date: 20-11-2014'
                                      };

        public FindStringResult FindText(string text, string keywords, int startat = 0)
        {
            FindStringResult result;

            foreach (string format in dateFormat)
            {
                result = TextHelper.FindFollowingString(text,
                                keywords,
                                s => @"\b(" + s + @")\W+(" + format + ")",
                                RegexOptions.IgnoreCase,
                                startat);

                if (result.Found)
                {
                    DateTime date;
                    if (DateTime.TryParse(result.Text, out date))
                        return result;
                }
            }

            return new FindStringResult() {Found = false};
        }

        public string ResolveKeyword(string text)
        {
            string result = "";
            foreach (string format in dateFormat)
            {
                result = TextHelper.FindMatchString(text,
                                @"(.*)[\s](" + format + ")",
                                RegexOptions.RightToLeft,
                                1).Text;

                if (!string.IsNullOrWhiteSpace(result))
                {
                    result = result.Trim(new char[] { ' ', ':' });
                    break;
                }
            }

            return result;
        }
    }
}
