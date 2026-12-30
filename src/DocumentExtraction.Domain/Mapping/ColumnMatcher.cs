using System.Text;

namespace DocumentExtraction.Domain.Mapping
{
    /// <summary>Result of matching one extracted column header against one field's keyword set.</summary>
    public readonly struct ColumnMatch
    {
        public ColumnMatchStrength Strength { get; }
        public string? Keyword { get; }
        /// <summary>Match-tier score (0 .. 1): exact 1.0, contains 0.8, fuzzy 0.4-0.7 (similarity-scaled), none 0.</summary>
        public double Score { get; }
        /// <summary>Raw Jaro-Winkler similarity when <see cref="Strength"/> is Fuzzy; 1.0 for exact/contains; 0 for none.</summary>
        public double Similarity { get; }

        public ColumnMatch(ColumnMatchStrength strength, string? keyword, double score, double similarity)
        {
            Strength = strength;
            Keyword = keyword;
            Score = score;
            Similarity = similarity;
        }

        public static readonly ColumnMatch None = new(ColumnMatchStrength.None, null, 0.0, 0.0);
    }

    /// <summary>
    /// Tiered column-header → field-keyword matcher:
    ///   exact (1.0) > contains (0.8) > fuzzy Jaro-Winkler (0.4-0.7, opt-in) > none.
    /// The alias set (exact/contains) is intended to carry the load - supplier-configured headers and a feedback loop
    /// grow it. Fuzzy is a thin fallback for unseen near-misses (typos/punctuation), made safe by two guards:
    ///   - first-char blocking (shortlist candidates before the O(m*n) distance) keeps it cheap;
    ///   - a discriminative-token guard never lets fuzzy bridge GST ex/inc polarity (which value-validation can't catch).
    /// </summary>
    public static class ColumnMatcher
    {
        public const double ExactScore = 1.0;
        public const double ContainsScore = 0.8;
        /// <summary>Minimum Jaro-Winkler similarity to accept a fuzzy match.</summary>
        public const double FuzzyThreshold = 0.85;
        public const double FuzzyScoreMin = 0.4;
        public const double FuzzyScoreMax = 0.7;

        public static ColumnMatch Match(FieldSpec field, string column, bool enableFuzzy = false)
        {
            if (string.IsNullOrWhiteSpace(column)) return ColumnMatch.None;

            // Tier 1-2: exact / contains on the alias set (cheap; carries the load).
            ColumnMatch containsMatch = ColumnMatch.None;
            foreach (var keyword in field.Keywords)
            {
                if (string.Equals(column, keyword, StringComparison.OrdinalIgnoreCase))
                {
                    return new ColumnMatch(ColumnMatchStrength.Exact, keyword, ExactScore, 1.0); // strongest; stop
                }
                if (containsMatch.Strength == ColumnMatchStrength.None
                    && column.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                {
                    containsMatch = new ColumnMatch(ColumnMatchStrength.Contains, keyword, ContainsScore, 1.0);
                }
            }
            if (containsMatch.Strength != ColumnMatchStrength.None) return containsMatch;

            // Tier 3: fuzzy fallback - opt-in, only on miss.
            return enableFuzzy ? FuzzyMatch(field, column) : ColumnMatch.None;
        }

        private static ColumnMatch FuzzyMatch(FieldSpec field, string column)
        {
            string normColumn = Normalize(column);
            if (normColumn.Length == 0) return ColumnMatch.None;
            char block = normColumn[0]; // blocking key: first normalized char

            double bestSim = 0.0;
            string? bestKeyword = null;
            // Keywords and NormalizedKeywords are index-aligned; the normalized forms are precomputed on the spec so
            // this loop never re-normalises the keyword set per graded column.
            var keywords = field.Keywords;
            var normKeywords = field.NormalizedKeywords;
            for (int i = 0; i < normKeywords.Count; i++)
            {
                string normKeyword = normKeywords[i];
                if (normKeyword.Length == 0 || normKeyword[0] != block) continue;        // blocking: shortlist
                if (HasConflictingDiscriminativeToken(normColumn, normKeyword)) continue; // never bridge ex/inc
                double sim = JaroWinkler(normColumn, normKeyword);
                if (sim > bestSim)
                {
                    bestSim = sim;
                    bestKeyword = keywords[i];
                }
            }

            if (bestSim < FuzzyThreshold) return ColumnMatch.None;
            return new ColumnMatch(ColumnMatchStrength.Fuzzy, bestKeyword, ScaleFuzzy(bestSim), bestSim);
        }

        private static double ScaleFuzzy(double similarity)
        {
            double t = (similarity - FuzzyThreshold) / (1.0 - FuzzyThreshold);
            return Math.Clamp(FuzzyScoreMin + t * (FuzzyScoreMax - FuzzyScoreMin), FuzzyScoreMin, FuzzyScoreMax);
        }

        /// <summary>Lowercase, alphanumerics only - drops separators / punctuation / unit symbols.</summary>
        public static string Normalize(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        // --- Discriminative-token guard: GST exclusive vs inclusive must never fuzzy-bridge (value-validation can't
        //     tell them apart - both are currency). Markers are checked on the normalized (separator-stripped) forms. ---
        private static readonly string[] ExclusiveMarkers = { "excl", "exgst" };
        private static readonly string[] InclusiveMarkers = { "incl", "incgst" };

        private static bool HasConflictingDiscriminativeToken(string a, string b)
        {
            bool aExc = ContainsAny(a, ExclusiveMarkers), aInc = ContainsAny(a, InclusiveMarkers);
            bool bExc = ContainsAny(b, ExclusiveMarkers), bInc = ContainsAny(b, InclusiveMarkers);
            return (aExc && bInc) || (aInc && bExc);
        }

        private static bool ContainsAny(string s, string[] markers)
        {
            foreach (var m in markers)
            {
                if (s.Contains(m, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        // --- Jaro-Winkler similarity (prefix-weighted; good for short header strings + typos) ---
        public static double JaroWinkler(string s1, string s2)
        {
            double jaro = Jaro(s1, s2);
            if (jaro < 0.7) return jaro; // Winkler prefix boost only for already-similar strings
            int prefix = 0;
            int max = Math.Min(4, Math.Min(s1.Length, s2.Length));
            while (prefix < max && s1[prefix] == s2[prefix]) prefix++;
            return jaro + prefix * 0.1 * (1.0 - jaro);
        }

        private static double Jaro(string s1, string s2)
        {
            if (s1 == s2) return 1.0;
            int len1 = s1.Length, len2 = s2.Length;
            if (len1 == 0 || len2 == 0) return 0.0;

            int matchDistance = Math.Max(0, Math.Max(len1, len2) / 2 - 1);
            var s1Matches = new bool[len1];
            var s2Matches = new bool[len2];
            int matches = 0;

            for (int i = 0; i < len1; i++)
            {
                int start = Math.Max(0, i - matchDistance);
                int end = Math.Min(i + matchDistance + 1, len2);
                for (int j = start; j < end; j++)
                {
                    if (s2Matches[j] || s1[i] != s2[j]) continue;
                    s1Matches[i] = true;
                    s2Matches[j] = true;
                    matches++;
                    break;
                }
            }
            if (matches == 0) return 0.0;

            double transpositions = 0;
            int k = 0;
            for (int i = 0; i < len1; i++)
            {
                if (!s1Matches[i]) continue;
                while (!s2Matches[k]) k++;
                if (s1[i] != s2[k]) transpositions++;
                k++;
            }
            transpositions /= 2.0;

            return (matches / (double)len1 + matches / (double)len2 + (matches - transpositions) / matches) / 3.0;
        }
    }
}
