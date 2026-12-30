using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using DocumentExtraction.Pdf.Util;
namespace DocumentExtraction.Pdf.Core
{
    /// <summary>
    /// Supplier-independent ABN detection over raw invoice text.
    /// Unlike ABNExtractor.GetAbn(), this does not need the Supplier table:
    /// candidates are validated with the official ATO checksum (modulus 89)
    /// and ranked by proximity to an "ABN" label in the document.
    /// </summary>
    public static class AbnScanner
    {
        /// <summary>
        /// Same candidate pattern the whole-page scan has always used
        /// (11 digits in the various spacing/dash layouts, plus ACN-like shapes).
        /// </summary>
        public const string ABN_CANDIDATE_PATTERN = @"((\d{2}[ |\-]+\d{3}[ |\-]+\d{6})|(\d{2}[ |\-]+\d{3}[ |\-]+\d{3}[ |\-]+\d{3})|(\d{11})|(\d{3}[ |\-]+\d{3}[ |\-]+\d{3}[ |\-]+\d{2})|(\d{3}[ |\-]+\d{3}[ |\-]+\d{3})|\d{5}[ |\-]+\d{3}[ |\-]+\d{3})|(\d{8}[ |\-]+\d{3})|(\d{2}[ |\-]+\d{3}[ |\-]+\d{3}|\b\d{9}\b|\b\d{3}[ |\-]+\d{4}[ |\-]+\d{4}\b)|(\d{2}[ |\-]+\d{6}[ |\-]+\d{3})|\b\d{10}\b|(\d{2}[ |\-]+\d{7}[ |\-]+\d{1})";

        private static readonly int[] ABN_WEIGHTS = { 10, 1, 3, 5, 7, 9, 11, 13, 15, 17, 19 };

        // How far back from a candidate we look for an "ABN" / "A.B.N." label
        private const int LABEL_WINDOW = 30;
        private static readonly Regex LabelRegex = new Regex(@"\bA\.?\s*B\.?\s*N\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex CandidateRegex = new Regex(ABN_CANDIDATE_PATTERN, RegexOptions.Compiled);

        /// <summary>
        /// Official ATO ABN check: 11 digits, subtract 1 from the first digit,
        /// weighted sum must be divisible by 89.
        /// </summary>
        public static bool IsValidAbn(string abn)
        {
            abn = TextHelper.NormaliseABN(abn);

            if (abn.Length != 11 || !abn.All(char.IsDigit)) return false;

            int sum = 0;
            for (int i = 0; i < 11; i++)
            {
                int digit = abn[i] - '0';
                if (i == 0) digit -= 1;
                sum += digit * ABN_WEIGHTS[i];
            }

            return sum % 89 == 0;
        }

        /// <summary>
        /// All ABN-shaped candidates in document order, normalised and de-duplicated.
        /// No checksum applied — this feeds flows that do their own matching
        /// (e.g. the supplier cross-check, where 9-digit ACN fragments still count).
        /// </summary>
        public static IList<string> FindCandidates(string text)
        {
            return FindOccurrences(text)
                .Select(x => x.Abn)
                .Distinct()
                .ToList();
        }

        /// <summary>
        /// Checksum-valid ABNs in document order, de-duplicated.
        /// </summary>
        public static IList<string> FindValidAbns(string text)
        {
            return FindOccurrences(text)
                .Where(x => IsValidAbn(x.Abn))
                .Select(x => x.Abn)
                .Distinct()
                .ToList();
        }

        /// <summary>
        /// Picks the most likely supplier ABN from the text without any supplier list:
        /// checksum-valid candidates only, preferring ones sitting next to an "ABN" label,
        /// then the one appearing earliest (supplier details usually sit in the header).
        /// Returns an empty string when nothing valid is found.
        /// </summary>
        public static string FindAbn(string text)
        {
            var best = FindOccurrences(text)
                .Where(x => IsValidAbn(x.Abn))
                .GroupBy(x => x.Abn)
                .Select(g => new
                {
                    Abn = g.Key,
                    HasLabel = g.Any(x => x.HasLabel),
                    FirstIndex = g.Min(x => x.Index)
                })
                .OrderByDescending(x => x.HasLabel)
                .ThenBy(x => x.FirstIndex)
                .FirstOrDefault();

            return best == null ? string.Empty : best.Abn;
        }

        private static List<AbnOccurrence> FindOccurrences(string text)
        {
            var occurrences = new List<AbnOccurrence>();
            if (string.IsNullOrEmpty(text)) return occurrences;

            foreach (Match match in CandidateRegex.Matches(text))
            {
                var abn = TextHelper.NormaliseABN(match.Value);
                if (string.IsNullOrEmpty(abn)) continue;

                int windowStart = Math.Max(0, match.Index - LABEL_WINDOW);
                string window = text.Substring(windowStart, match.Index - windowStart);

                occurrences.Add(new AbnOccurrence
                {
                    Abn = abn,
                    Index = match.Index,
                    HasLabel = LabelRegex.IsMatch(window)
                });
            }

            return occurrences;
        }

        private class AbnOccurrence
        {
            public string Abn { get; set; }
            public int Index { get; set; }
            public bool HasLabel { get; set; }
        }
    }
}

