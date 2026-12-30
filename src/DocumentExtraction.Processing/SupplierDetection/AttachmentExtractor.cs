using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace DocumentExtraction.Processing.SupplierDetection
{
    /// <summary>
    /// Supplier-independent text mining over an attachment's raw text.
    ///
    /// Consolidates the two regex passes that used to live apart:
    /// <c>DocumentExtraction.Pdf.Core.ABNExtractor</c> (supplier-seeded — it needed the
    /// Supplier list before it could find anything) and
    /// <c>DocumentExtraction.Pdf.Core.AbnScanner</c> (standalone, ATO checksum based).
    ///
    /// Nothing here touches the Supplier table or a PDF. Every Find* method takes
    /// text and returns a list; <see cref="Extract"/> runs them all and parks the
    /// results on the public properties for <see cref="SupplierResolver"/> to consume.
    /// </summary>
    public class AttachmentExtractor
    {
        /// <summary>
        /// The 11-digit ABN shapes (plus the ACN-like 9/10-digit ones) the whole-page
        /// scan has always used. Kept verbatim from the legacy extractor so that
        /// documents which matched before still match.
        /// </summary>
        public const string ABN_CANDIDATE_PATTERN = @"((\d{2}[ |\-]+\d{3}[ |\-]+\d{6})|(\d{2}[ |\-]+\d{3}[ |\-]+\d{3}[ |\-]+\d{3})|(\d{11})|(\d{3}[ |\-]+\d{3}[ |\-]+\d{3}[ |\-]+\d{2})|(\d{3}[ |\-]+\d{3}[ |\-]+\d{3})|\d{5}[ |\-]+\d{3}[ |\-]+\d{3})|(\d{8}[ |\-]+\d{3})|(\d{2}[ |\-]+\d{3}[ |\-]+\d{3}|\b\d{9}\b|\b\d{3}[ |\-]+\d{4}[ |\-]+\d{4}\b)|(\d{2}[ |\-]+\d{6}[ |\-]+\d{3})|\b\d{10}\b|(\d{2}[ |\-]+\d{7}[ |\-]+\d{1})";

        private static readonly int[] ABN_WEIGHTS = { 10, 1, 3, 5, 7, 9, 11, 13, 15, 17, 19 };

        /// <summary>A composed bsb+account longer than this is not a bank account.</summary>
        private const int MAX_BANK_ACCOUNT_LENGTH = 20;

        /// <summary>How far back from a candidate we look for an "ABN" / "A.B.N." label.</summary>
        private const int LABEL_WINDOW = 30;

        private static readonly Regex CandidateRegex = new Regex(ABN_CANDIDATE_PATTERN, RegexOptions.Compiled);
        private static readonly Regex LabelRegex = new Regex(@"\bA\.?\s*B\.?\s*N\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex BsbRegex = new Regex(@"\b\d{3}[\-| ]?\d{3}\b", RegexOptions.Compiled);
        private static readonly Regex AccountRegex = new Regex(@"\d([- ]*\d){5,20}", RegexOptions.Compiled);
        private static readonly Regex EmailRegex = new Regex(@"[_a-z0-9-]+(\.[a-z0-9-]+)?@[a-z0-9-]+(\.[a-z0-9-]+)*(\.[a-z]{2,4})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        #region result surface

        /// <summary>The text the current results were extracted from.</summary>
        public string Text { get; private set; } = string.Empty;

        /// <summary>
        /// ABN-shaped candidates in document order, normalised and de-duplicated.
        /// No checksum applied — 9-digit ACN fragments still count here, because the
        /// supplier cross-check matches them against stored values that may be either.
        /// </summary>
        public IList<string> AbnCandidates { get; private set; } = new List<string>();

        /// <summary>
        /// Checksum-valid ABNs only (ATO modulus 89), ordered with label-adjacent hits
        /// first — supplier details usually sit next to an "ABN:" label in the header.
        /// </summary>
        public IList<string> Abns { get; private set; } = new List<string>();

        /// <summary>Six-digit BSB-shaped hits, normalised (digits only).</summary>
        public IList<string> Bsbs { get; private set; } = new List<string>();

        /// <summary>Account-number-shaped hits, normalised (digits only).</summary>
        public IList<string> AccountNumbers { get; private set; } = new List<string>();

        /// <summary>
        /// Plausible &lt;bsb&gt;&lt;account&gt; composites built from the two lists above.
        /// This is the form the Supplier table stores in <c>BankAccount</c>, and the form
        /// <c>Invoice.GetAccountNumber()</c> produces, so it is what the lookup filters on.
        /// </summary>
        public IList<string> BankAccounts { get; private set; } = new List<string>();

        /// <summary>Email addresses appearing in the document body.</summary>
        public IList<string> Emails { get; private set; } = new List<string>();

        #endregion

        /// <summary>
        /// Runs every text pass once and populates the public properties.
        /// Safe to call repeatedly; each call replaces the previous results.
        /// </summary>
        public AttachmentExtractor Extract(string text)
        {
            Text = text ?? string.Empty;

            var occurrences = FindOccurrences(Text);

            AbnCandidates = occurrences.Select(x => x.Abn).Distinct().ToList();

            Abns = occurrences
                .Where(x => IsValidAbn(x.Abn))
                .GroupBy(x => x.Abn)
                .Select(g => new { Abn = g.Key, HasLabel = g.Any(x => x.HasLabel), FirstIndex = g.Min(x => x.Index) })
                .OrderByDescending(x => x.HasLabel)
                .ThenBy(x => x.FirstIndex)
                .Select(x => x.Abn)
                .ToList();

            Bsbs = FindBsbs(Text);
            AccountNumbers = FindAccountNumbers(Text);
            BankAccounts = ComposeBankAccounts(Bsbs, AccountNumbers);
            Emails = FindEmails(Text);

            return this;
        }

        #region text passes

        /// <summary>
        /// Official ATO check: 11 digits, subtract 1 from the first digit,
        /// weighted sum must be divisible by 89.
        /// </summary>
        public static bool IsValidAbn(string abn)
        {
            abn = NormaliseDigits(abn);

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

        public static IList<string> FindAbnCandidates(string text)
        {
            return FindOccurrences(text).Select(x => x.Abn).Distinct().ToList();
        }

        public static IList<string> FindValidAbns(string text)
        {
            return FindOccurrences(text).Where(x => IsValidAbn(x.Abn)).Select(x => x.Abn).Distinct().ToList();
        }

        public static IList<string> FindBsbs(string text)
        {
            return MatchDistinct(BsbRegex, text);
        }

        public static IList<string> FindAccountNumbers(string text)
        {
            return MatchDistinct(AccountRegex, text);
        }

        public static IList<string> FindEmails(string text)
        {
            if (string.IsNullOrEmpty(text)) return new List<string>();

            return EmailRegex.Matches(text)
                .Cast<Match>()
                .Select(m => m.Value.Trim().ToLowerInvariant())
                .Where(x => !string.IsNullOrEmpty(x))
                .Distinct()
                .ToList();
        }

        /// <summary>
        /// Pairs every BSB with every account number to produce the concatenated form the
        /// Supplier table stores. The empty BSB is included because plenty of documents
        /// print the full account in one run with no separate BSB line.
        /// </summary>
        public static IList<string> ComposeBankAccounts(IEnumerable<string> bsbs, IEnumerable<string> accounts)
        {
            var composed = new List<string>();
            if (accounts == null) return composed;

            var accountList = accounts.Select(NormaliseDigits).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            var bsbList = (bsbs ?? Enumerable.Empty<string>())
                .Select(NormaliseDigits)
                .Where(x => !string.IsNullOrEmpty(x))
                .Distinct()
                .ToList();
            bsbList.Add(string.Empty);

            foreach (var bsb in bsbList)
            {
                foreach (var account in accountList)
                {
                    if (bsb.Equals(account)) continue;

                    var candidate = bsb + account;
                    if (candidate.Length >= MAX_BANK_ACCOUNT_LENGTH) continue;
                    if (composed.Contains(candidate)) continue;

                    composed.Add(candidate);
                }
            }

            return composed;
        }

        /// <summary>Strips spaces, dashes and the non-breaking space (0xC2A0) legacy text carries.</summary>
        public static string NormaliseDigits(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;

            return value.Trim()
                .Replace(" ", string.Empty)
                .Replace("-", string.Empty)
                .Replace(" ", string.Empty);
        }

        #endregion

        private static IList<string> MatchDistinct(Regex regex, string text)
        {
            if (string.IsNullOrEmpty(text)) return new List<string>();

            return regex.Matches(text)
                .Cast<Match>()
                .Select(m => NormaliseDigits(m.Value))
                .Where(x => !string.IsNullOrEmpty(x))
                .Distinct()
                .ToList();
        }

        private static List<AbnOccurrence> FindOccurrences(string text)
        {
            var occurrences = new List<AbnOccurrence>();
            if (string.IsNullOrEmpty(text)) return occurrences;

            foreach (Match match in CandidateRegex.Matches(text))
            {
                var abn = NormaliseDigits(match.Value);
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
            public string Abn { get; set; } = string.Empty;
            public int Index { get; set; }
            public bool HasLabel { get; set; }
        }
    }
}
