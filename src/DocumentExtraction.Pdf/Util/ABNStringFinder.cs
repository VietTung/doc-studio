using DocumentExtraction.Pdf.Common;
using System.Text.RegularExpressions;

namespace DocumentExtraction.Pdf.Util
{
    public class ABNStringFinder : IStringFinder
    {
        private string[] patterns = 
        {
            @"\d{2}[\s|-]?\d{3}[\s|-]\d{3}[\s|-]\d{3}",
            @"\d{3}[\s|-]\d{3}[\s|-]\d{3}[\s|-]\d{2}",
            @"\d{2}\s?\d{3}\s?\d{3}\s?\d{3}",
            @"\d{3}\s?\d{3}\s?\d{3}"
        };
        //private string pattern = @"\d{2}\s?\d{3}\s?\d{3}\s?\d{3}";  // ABN format in 'A.B.N 12 345 678 901'

        public FindStringResult FindText(string text, string keywords, int startat = 0)
        {
            //string defaultPattern = @"\d{2}[\s|-]\d{3}[\s|-]\d{3}[\s|-]\d{3}";

            //FindStringResult result = TextHelper.FindMatchString(text, @"\b" + defaultPattern + @"\b", RegexOptions.None, 0, startat);
            //if (result.Found) return result;

            FindStringResult result = new FindStringResult();
            result.Found = false;
            result.Text = text;

            if (string.IsNullOrEmpty(keywords)) keywords = InvoiceKeywords.SupplierABN;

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
                        .Replace('#', ' ')
                        .Replace('-', ' ')
                        .Trim(new char[] { ' ', '.' });

                    return result;
                }
                else
                {
                    result = TextHelper.FindMatchString(text, @"\b" + pattern + @"\b", RegexOptions.None, 0, startat);
                    if (result.Found) return result;
                }
            }
            return result;
        }
    }
}
