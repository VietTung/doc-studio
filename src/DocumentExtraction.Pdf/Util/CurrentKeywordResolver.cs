using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DocumentExtraction.Pdf.Util
{
    public class CurrentKeywordResolver : IKeywordResolver
    {
        private string pattern = @"-?([0-9]{1,3},([0-9]{3},)*[0-9]{3}|[0-9]+)(.[0-9][0-9])?";

        public string ResolveKeyword(string text)
        {
            string result = TextHelper.FindMatchString(text,
                                @"(.*)[\s|\$](" + pattern + ")",
                                RegexOptions.RightToLeft,
                                1).Text;

            result = result.Trim(new char[] { ' ', ':', '$', '-' });
            return result;
        }
    }
}
