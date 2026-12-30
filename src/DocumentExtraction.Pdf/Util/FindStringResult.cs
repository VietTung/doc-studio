
namespace DocumentExtraction.Pdf.Util
{
    public class FindStringResult
    {
        /// <summary>
        /// indicator for the search result
        /// </summary>
        public bool Found { get; set; }

        /// <summary>
        ///  the whole string that match the expression
        /// </summary>
        public string Match { get; set; }

        /// <summary>
        /// the text that match the specified pattern
        /// </summary>
        public string Text { get; set; }

        /// <summary>
        /// leading keyword for this search result
        /// </summary>
        public string Keyword { get; set; }

        /// <summary>
        /// the position of the string to find in the input string
        /// </summary>
        public int Index { get; set; }

        /// <summary>
        /// the length of the matching string
        /// </summary>
        public int Length { get; set; }
    }
}
