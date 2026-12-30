using DocumentExtraction.Pdf.Common;
using System.Text.RegularExpressions;

namespace DocumentExtraction.Pdf.Util
{
    public class BSBStringFinder : IStringFinder
    {
        //private string[] patterns = 
        //{
        //    @"\d{3}[\-| ]?\d{3}"
        //};
        //private string pattern = @"\d{2}\s?\d{3}\s?\d{3}\s?\d{3}";  // ABN format in 'A.B.N 12 345 678 901'

        public FindStringResult FindText(string text, string keywords, int startat = 0)
        {
            FindStringResult result = new FindStringResult();
            result.Found = false;
            result.Text = text;

            if (string.IsNullOrWhiteSpace(text)) return result;
            if (startat >= text.Length) return result;

            var regx = new Regex(@"\b\d{3}[\-| ]?\d{3}\b");

            var match = regx.Match(text, startat);
            if (match.Success)
            {
                result.Found = true;
                result.Match = match.Value;
                result.Text = match.Value;
                result.Index = match.Index;
                result.Length = match.Length;
            }

            return result;
            /*
            if (string.IsNullOrEmpty(keywords)) keywords = InvoiceKeywords.BSB;
            //working on keyword + pattern
            foreach (var pattern in patterns)
            {
                result = TextHelper.FindFollowingString(text,
                                    keywords,
                                    //s => @"\b(" + s + @")\W+(" + pattern + ")",
                                    s => "(" + s + @")[\s|:|#]*(" + pattern + ")",
                                    RegexOptions.IgnoreCase,
                                    startat);

                if (result.Found && !string.IsNullOrEmpty(result.Text))
                {
                    result.Text = result.Text
                        .Replace(" ", "")
                        .Replace("#", "")
                        .Replace("-", "")
                        .Trim(new char[] { ' ', '.' });

                    return result;
                }
            }
            //working on pattern with a condition that BSB number only have 6 digits
            foreach (var pattern in patterns)
            {
                result = TextHelper.FindMatchString(text, @"\b" + pattern + @"\b", RegexOptions.None, 0, startat);
                if (result.Found && result.Length == 6) return result;
            }
            return result;
            */
        }
    }
}
