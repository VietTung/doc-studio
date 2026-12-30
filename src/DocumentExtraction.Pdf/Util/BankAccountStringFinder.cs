using DocumentExtraction.Pdf.Common;
using System.Text.RegularExpressions;

namespace DocumentExtraction.Pdf.Util
{
    public class BankAccountStringFinder : IStringFinder
    {
        //private string[] patterns =
        //{
        //    //@"\d{3}[\-| ]?\d{3}\[\-| ]?\d{3}",
        //    //@"\d{2}[\-| ]?\d{3}\[\-| ]?\d{4}",
        //    //@"\d{5}[\-| ]?\d{4}",
        //    //@"\d{4}[\-| ]?\d{4}",
        //    //@"\d{3}[\-| ]?\d{3}"
        //};

        public FindStringResult FindText(string text, string keywords, int startat = 0)
        {
            FindStringResult result = new FindStringResult();
            result.Found = false;
            result.Text = text;

            if(string.IsNullOrWhiteSpace(text)) return result;
            if (startat >= text.Length) return result;

            var regx = new Regex(@"\d([- ]*\d){5,50}");  //find any number in the text

            var match = regx.Match(text, startat);
            if(match.Success)
            {
                result.Found = true;
                result.Match = match.Value;
                result.Text = match.Value;
                result.Index = match.Index;
                result.Length = match.Length;
            }

            return result;
            /*  
            if (string.IsNullOrEmpty(keywords)) keywords = InvoiceKeywords.BankAccount;
            //working on keyword + partterns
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
                        .Replace("#", "")
                        .Replace("-", "")
                        .Replace(" ", "")
                        .Trim(new char[] { ' ', '.' });
                    if (result.Text.Length >= 6 && result.Text.Length <= 10)
                    {
                        return result;
                    }
                }
            }
            //working on patterns if can't find with a condition that bank account length will be in range 6 - 10 digits
            foreach (var pattern in patterns)
            {
                result = TextHelper.FindMatchString(text, @"\b" + pattern + @"\b", RegexOptions.None, 0, startat);
                if (result.Found && result.Length >= 6 && result.Length <= 10) return result;
            }
            return result;
            */
        }
    }
}
