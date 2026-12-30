using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace DocumentExtraction.Domain.Shared.Helpers
{
    public static class TextHelper
    {
        public static string GetCleanText(string? orgText, string newLineReplacer = " ", string multiWhitespaceReplacer = " ")
        {
            if (string.IsNullOrWhiteSpace(orgText))
                return string.Empty;

            return Regex.Replace(Regex.Replace(orgText, @"\r\n|\n|\r", newLineReplacer), @"\s+", multiWhitespaceReplacer).Trim();
        }
    }
}
