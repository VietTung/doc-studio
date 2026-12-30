
namespace DocumentExtraction.Pdf.Util
{
    /// <summary>
    /// the function used to iterally replace the keyword in a regular expression
    /// </summary>
    /// <param name="keyword"></param>
    /// <returns></returns>
    public delegate string RegexPatternExpression(string keyword);

    /// <summary>
    /// define the interface of text finder
    /// </summary>
    public interface IStringFinder
    {
        /// <summary>
        /// Find text by using keywords in a regular expression
        /// </summary>
        /// <param name="text">the text string to be searched</param>
        /// <param name="keywords">the leading keywords used to locate the target string. multiple keywords are seperated by comma</param>
        /// <returns>the matching string</returns>
        FindStringResult FindText(string text, string keywords, int startat = 0);
    }
}
