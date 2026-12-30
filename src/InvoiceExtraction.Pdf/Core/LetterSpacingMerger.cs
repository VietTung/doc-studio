using InvoiceRipper.Abstractions;

namespace InvoiceRipper.Core
{
    /// <summary>
    /// Re-joins "letter-spaced" text: headings typeset with a real space glyph between every letter, e.g.
    /// <c>T␣A␣X␣␣␣I␣N␣V␣O␣I␣C␣E</c>. PdfOxide returns these as
    /// single-letter words, or as a broken grouping (<c>TAX</c>, <c>INVOIC</c>,
    /// zero-width <c>E</c>), and every text path then reads <c>T A X I N V O I C E</c> or <c>TAX INVOIC E</c>.
    /// Templates and keyword matching expect <c>TAX INVOICE</c>.
    ///
    /// <para><b>Evidence (2026-10-07, PdfOxide 0.3.78, 2,202 unique sample PDFs).</b> Glyph gaps around the
    /// single spaces are exactly 0.0, and the word break is 2–3 space glyphs. Neither text path keeps that boundary:
    /// page text collapses it to one space, and the region path rounds it to one space. So chains are found in the
    /// <b>glyph stream</b>, independent of how PdfOxide grouped the glyphs into words, and every word overlapping
    /// a chain is replaced by the merged word.</para>
    ///
    /// <para><b>Not Bytescout parity.</b> The v8.0 decompile has no such collapse. Its run splitter (<c>_EA3C._E019</c>)
    /// keeps the PDF's spaces. This is a deliberate improvement, requested by the user. Switch it off with
    /// <see cref="InvoiceRipper.Abstractions.PdfReaderOptions.RepairLetterSpacing"/>.</para>
    ///
    /// <para><b>Rule.</b> In a glyph row (same baseline and point size), a <i>chain</i> is a run of <b>isolated
    /// letters</b> (digits excluded) in one font, joined by exactly one space glyph each, with no wider gap than
    /// 1.5 space widths. Chains linked by two or more space glyphs (gap at most 6 space widths) form a
    /// <i>phrase</i>. A phrase merges only if (1) one chain has 3 or more letters, which keeps initials such as
    /// <c>A B</c>, and (2) no chain sits within a normal word space (under 0.5 em) of an ordinary multi-character
    /// word, which keeps text such as <c>EXAMPLE R S L CLUB</c>. Guards (1) and (2) and letters-only came from
    /// reviewing every merge over the corpus: an earlier version joined pack sizes (<c>6 X 2 KG</c>) and addresses
    /// (<c>RM 1 L 2</c>).</para>
    /// </summary>
    internal static class LetterSpacingMerger
    {
        /// <summary>A merged phrase: its letters as text extraction renders them (single spaces), and the repaired words.</summary>
        internal readonly record struct Phrase(string Spaced, string Joined);

        private readonly record struct Chain(List<PdfGlyph> Letters, float SpaceWidth);

        internal static (List<PdfWordInfo> Words, List<Phrase> Phrases) Merge(
            IReadOnlyList<PdfWordInfo> words, Func<IReadOnlyList<PdfGlyph>> getGlyphs)
        {
            var phrases = new List<Phrase>();
            var glyphs = getGlyphs();
            words = JoinTcSplitWords(words, glyphs);
            if (!HasCandidates(glyphs)) return (words.ToList(), phrases);

            var merged = new List<(Chain Chain, PdfWordInfo Word)>();
            foreach (var row in Rows(glyphs))
            {
                var phrase = new List<Chain>();
                Chain? prev = null;
                foreach (var chain in Chains(row))
                {
                    if (prev is Chain p && LinksAsWordBreak(row, p, chain)) phrase.Add(chain);
                    else { Flush(words, phrase, merged, phrases); phrase = new List<Chain> { chain }; }
                    prev = chain;
                }
                Flush(words, phrase, merged, phrases);
            }
            if (merged.Count == 0) return (words.ToList(), phrases);

            // Replace every word overlapping a merged chain (same row) with the merged word, at the first one's position.
            var replaceAt = new Dictionary<int, PdfWordInfo>();
            var drop = new HashSet<int>();
            foreach (var (chain, word) in merged)
            {
                var hits = Enumerable.Range(0, words.Count).Where(i => Overlaps(words[i], chain)).ToList();
                if (hits.Count == 0) continue;
                // Already one correct word (e.g. monospaced LucidaConsole, whose glyph stream has
                // spaced letters while PdfOxide's word is whole). Keep PdfOxide's word and geometry untouched.
                if (hits.Count == 1 && words[hits[0]].Text == word.Text) continue;
                replaceAt[hits[0]] = word;
                foreach (var i in hits.Skip(1)) drop.Add(i);
            }
            var result = new List<PdfWordInfo>(words.Count);
            for (int i = 0; i < words.Count; i++)
            {
                if (drop.Contains(i)) continue;
                result.Add(replaceAt.TryGetValue(i, out var m) ? m : words[i]);
            }
            return (result, phrases);
        }

        /// <summary>Rewrites page text: each phrase's spaced form (as extraction renders it) becomes its joined form.</summary>
        internal static string Apply(string text, IReadOnlyList<Phrase> phrases)
        {
            foreach (var p in phrases.OrderByDescending(p => p.Spaced.Length))
                text = text.Replace(p.Spaced, p.Joined, StringComparison.Ordinal);
            return text;
        }

        /// <summary>
        /// Page-text repair for letter spacing done with the PDF's character spacing (<c>Tc</c>) rather than space
        /// glyphs. There, PdfOxide's <i>words</i> are right (<c>TAX</c>, <c>INVOICE</c>), but its own
        /// page text fragments them (<c>T A X I N V O I C E</c>, <c>IN VOI CE</c>), and no space-glyph phrase exists
        /// to replay. A page word found in the text split into single-spaced fragments is restored, but only
        /// if the word itself is <b>letter-spaced</b>: letters only, 3+ characters, and uniform positive gaps between its
        /// glyphs (see <see cref="IsLetterSpacedWord"/>). That geometric test is essential. A first version used any
        /// page word and joined ordinary text wherever PdfOxide had glued words together elsewhere on the page
        /// (<c>ON THE DAY</c> → <c>ONTHEDAY</c>, <c>Pay by Direct</c> → <c>PaybyDirect</c>). Only words present on the
        /// page are used, so no text is invented. Superseded once plan phase M3 builds page text from the reader's own words.
        /// </summary>
        internal static string RepairFragmentedWords(string text, IReadOnlyList<PdfWordInfo> words, IReadOnlyList<PdfGlyph> glyphs)
        {
            // Text match first (cheap), geometry only for words actually found fragmented. Checking every word's
            // geometry up front cost O(words × glyphs) per page and nearly doubled corpus time.
            foreach (var group in words.Where(w => w.Text.Length >= 3 && w.Text.All(char.IsLetter))
                                       .GroupBy(w => w.Text).OrderByDescending(g => g.Key.Length))
            {
                var word = group.Key;
                // A fragmented occurrence needs some proper prefix followed by a space ("T ", "IN ", "NOT ").
                bool maybe = false;
                for (int k = 1; k < word.Length && !maybe; k++)
                    maybe = text.Contains(string.Concat(word.AsSpan(0, k), " "), StringComparison.Ordinal);
                if (!maybe) continue;
                var pattern = @"(?<![\p{L}\p{N}])" + string.Join(" ?", word.Select(c => System.Text.RegularExpressions.Regex.Escape(c.ToString()))) + @"(?![\p{L}\p{N}])";
                var regex = new System.Text.RegularExpressions.Regex(pattern);
                if (!regex.Matches(text).Any(m => m.Value.Contains(' '))) continue;
                if (!group.Any(w => IsLetterSpacedWord(w, glyphs))) continue;
                // Any fragmentation (1+ inner space) is restored. The geometric letter-spacing test is the safeguard,
                // so two-fragment splits such as "NOT E" are fixed too.
                text = regex.Replace(text, m => m.Value.Contains(' ') ? word : m.Value);
            }
            return text;
        }

        /// <summary>
        /// True when the word's letters are evenly spread out (character-spacing typography). Every gap between
        /// consecutive letters, with space glyphs counted as part of the gap, is at least 0.06 em, and the largest
        /// gap is at most 2.5× the smallest. One sample's 16 pt <c>INVOICE</c> has gaps of 1.6–2.3 pt (about
        /// 0.12 em). A word PdfOxide glued from separate words (<c>ONTHEDAY</c>, <c>PaybyDirect</c>) has ~0 gaps
        /// inside each real word and a word-space gap between them, so it fails.
        /// </summary>
        internal static bool IsLetterSpacedWord(PdfWordInfo w, IReadOnlyList<PdfGlyph> glyphs)
        {
            if (w.Rotation != 0f) return false;
            float fs = Math.Max(1f, w.FontSize);
            var letters = WordLetters(w, glyphs);
            // The glyphs found in the box must be exactly this word's letters. Otherwise an overprinted copy or a
            // neighbour's glyphs are mixed in, as with one sample's doubled "Direct", which
            // measured a 1.32 em "letter gap".
            if (letters.Count < 3 || letters.Count != w.Text.Length) return false;
            var gaps = new List<float>();
            for (int i = 1; i < letters.Count; i++) gaps.Add(letters[i].X - (letters[i - 1].X + letters[i - 1].W));
            float min = gaps.Min(), max = gaps.Max();
            // Character spacing seen in the corpus is 0.067–0.146 em. Above 0.3 em it's word spacing, not letter spacing.
            return min >= 0.06f * fs && max <= 0.3f * fs && max <= 2.5f * min;
        }

        // Glyphs whose origin lies in the word's box. PdfOxide 0.3.78 sometimes ends a word box at the last glyph's
        // origin rather than its right edge ("INVOICE" ending where its "E" starts, or with a
        // zero-width "E"), so containment of the whole glyph would drop the last letter.
        private static List<PdfGlyph> WordLetters(PdfWordInfo w, IReadOnlyList<PdfGlyph> glyphs)
        {
            float tolY = 0.3f * Math.Max(1f, w.FontSize);
            return glyphs.Where(g => g.Text != " " && Math.Abs(g.Y - w.Y) <= tolY
                                     && g.X >= w.X - 0.5f && g.X <= w.X + w.W + 0.5f)
                         .OrderBy(g => g.X).ToList();
        }

        /// <summary>
        /// Joins words PdfOxide split inside a character-spaced (<c>Tc</c>) word, e.g. a 16 pt
        /// <c>NOT</c> + <c>E</c>. Two neighbouring letter-only words in one font and size join when one of them is
        /// letter-spaced (<see cref="IsLetterSpacedWord"/>, or a lone letter next to one) and the gap between them is
        /// no wider than the letter spacing inside it (≤ 2.5× its smallest letter gap, and under 0.25 em). A real
        /// word space (<c>ADJUSTMENT</c> → <c>NOT</c>: 8.0 pt, 0.5 em) stays.
        /// </summary>
        private static IReadOnlyList<PdfWordInfo> JoinTcSplitWords(IReadOnlyList<PdfWordInfo> words, IReadOnlyList<PdfGlyph> glyphs)
        {
            var result = words.ToList();
            // Seeds: letter-spaced words with their smallest letter gap. Only their neighbours are examined.
            var seeds = new List<(PdfWordInfo Word, float Gap)>();
            foreach (var w in result)
                if (w.Text.Length >= 3 && w.Text.All(char.IsLetter) && IsLetterSpacedWord(w, glyphs))
                    seeds.Add((w, MinLetterGap(WordLetters(w, glyphs))));

            for (int s = 0; s < seeds.Count; s++)
            {
                var (seed, letterGap) = seeds[s];
                int si = result.IndexOf(seed);
                if (si < 0) continue;
                float fs = Math.Max(1f, seed.FontSize);
                for (int j = 0; j < result.Count; j++)
                {
                    if (j == si) continue;
                    var o = result[j];
                    if (o.Rotation != 0f || !o.Text.All(char.IsLetter)) continue;
                    if (o.FontName != seed.FontName || Math.Abs(o.FontSize - seed.FontSize) >= 0.1f) continue;
                    if (Math.Abs(o.Y - seed.Y) > 0.3f * fs) continue;
                    float gapRight = o.X - (seed.X + seed.W), gapLeft = seed.X - (o.X + o.W);
                    bool right = gapRight >= 0 && gapRight < 0.25f * fs && gapRight <= 2.5f * letterGap;
                    bool left = gapLeft >= 0 && gapLeft < 0.25f * fs && gapLeft <= 2.5f * letterGap;
                    if (!right && !left) continue;
                    var (a, b) = right ? (seed, o) : (o, seed);
                    var joined = new PdfWordInfo(a.Text + b.Text, a.X, Math.Min(a.Y, b.Y), b.X + b.W - a.X,
                        Math.Max(a.H, b.H), (a.FontSize + b.FontSize) / 2f, a.FontName, a.Bold && b.Bold);
                    int keep = Math.Min(si, j), remove = Math.Max(si, j);
                    result[keep] = joined;
                    result.RemoveAt(remove);
                    seeds[s] = (joined, letterGap);   // keep growing from the joined word (e.g. N O T + E)
                    s--;                              // re-examine this seed
                    break;
                }
            }
            return result;
        }

        private static float MinLetterGap(List<PdfGlyph> letters)
        {
            float min = float.MaxValue;
            for (int i = 1; i < letters.Count; i++) min = Math.Min(min, letters[i].X - (letters[i - 1].X + letters[i - 1].W));
            return min;
        }

        // ── Chains and phrases ───────────────────────────────────────────────────

        /// <summary>Maximal runs of isolated letters joined by exactly one space glyph each.</summary>
        private static IEnumerable<Chain> Chains(List<PdfGlyph> row)
        {
            int i = 0;
            while (i < row.Count)
            {
                if (!IsIsolatedLetter(row, i)) { i++; continue; }
                var letters = new List<PdfGlyph> { row[i] };
                float spaceW = 0f;
                int j = i;
                // Link pattern: letter, one space glyph, letter, with no real gaps around the space.
                while (j + 2 < row.Count && row[j + 1].Text == " " && IsIsolatedLetter(row, j + 2)
                       && SameFace(row[j], row[j + 2]) && TightGap(row[j], row[j + 1], row[j + 2]))
                {
                    spaceW = Math.Max(spaceW, row[j + 1].W);
                    letters.Add(row[j + 2]);
                    j += 2;
                }
                yield return new Chain(letters, spaceW > 0 ? spaceW : 0.25f * Math.Max(1f, row[i].FontSize));
                i = j + 1;
            }
        }

        /// <summary>Two chains belong to one phrase when only 2+ space glyphs separate them and the gap is word-sized, not a column.</summary>
        private static bool LinksAsWordBreak(List<PdfGlyph> row, Chain a, Chain b)
        {
            var last = a.Letters[^1]; var first = b.Letters[0];
            if (!SameFace(last, first)) return false;
            int from = row.IndexOf(last), to = row.IndexOf(first);
            if (to - from - 1 < 2) return false;
            for (int k = from + 1; k < to; k++) if (row[k].Text != " ") return false;
            float gap = first.X - (last.X + last.W);
            return gap <= 6f * Math.Max(a.SpaceWidth, b.SpaceWidth);
        }

        private static void Flush(IReadOnlyList<PdfWordInfo> words, List<Chain> phrase,
            List<(Chain, PdfWordInfo)> merged, List<Phrase> phrases)
        {
            if (phrase.Count == 0 || !phrase.Any(c => c.Letters.Count >= 3)) return;
            if (phrase.Any(c => TouchesOrdinaryWord(words, c))) return;
            // A word reaching past a chain (PdfOxide glued the letters to a neighbour) can't be replaced cleanly,
            // and merging would duplicate its text. Leave the phrase as PdfOxide grouped it.
            if (phrase.Any(c => words.Any(w => Straddles(w, c)))) return;
            // Rotated text (some pages are 90°): glyph X/Y don't follow reading direction. Leave it alone.
            if (phrase.Any(c => words.Any(w => w.Rotation != 0f && Overlaps(w, c)))) return;

            var parts = new List<string>();
            foreach (var c in phrase)
            {
                string text = string.Concat(c.Letters.Select(g => g.Text));
                parts.Add(text);
                if (c.Letters.Count < 2) continue;
                var over = words.Where(w => Overlaps(w, c)).ToList();
                float x = c.Letters[0].X, right = c.Letters[^1].X + c.Letters[^1].W;
                float y = over.Count > 0 ? over.Min(w => w.Y) : c.Letters.Min(g => g.Y);
                float h = over.Count > 0 ? over.Max(w => w.H) : c.Letters.Max(g => g.FontSize);
                merged.Add((c, new PdfWordInfo(text, x, y, right - x, h,
                    c.Letters.Average(g => g.FontSize), c.Letters[0].FontName, over.Count > 0 && over.All(w => w.Bold))));
            }
            var letters = phrase.SelectMany(c => c.Letters).Select(g => g.Text);
            phrases.Add(new Phrase(string.Join(" ", letters), string.Join(" ", parts)));
        }

        /// <summary>
        /// True when an ordinary multi-character word, other than words covering the chain itself, sits within a
        /// normal word space (under 0.5 em) of the chain. Then the letters are ordinary text, not a spaced heading.
        /// </summary>
        private static bool TouchesOrdinaryWord(IReadOnlyList<PdfWordInfo> words, Chain c)
        {
            var first = c.Letters[0]; var last = c.Letters[^1];
            float fs = Math.Max(1f, first.FontSize), near = 0.5f * fs, tolY = 0.3f * fs;
            float left = first.X, right = last.X + last.W;
            foreach (var w in words)
            {
                if (w.Text.Length < 2 || Math.Abs(w.Y - first.Y) > tolY || Overlaps(w, c)) continue;
                float gapLeft = left - (w.X + w.W), gapRight = w.X - right;
                if (gapLeft >= -0.5f && gapLeft < near) return true;
                if (gapRight >= -0.5f && gapRight < near) return true;
            }
            return false;
        }

        // ── Geometry helpers ─────────────────────────────────────────────────────

        private static IEnumerable<List<PdfGlyph>> Rows(IReadOnlyList<PdfGlyph> glyphs)
        {
            var rows = new List<List<PdfGlyph>>();
            foreach (var g in glyphs.OrderBy(g => MathF.Round(g.FontSize, 1)).ThenBy(g => g.Y).ThenBy(g => g.X))
            {
                var row = rows.LastOrDefault();
                if (row != null && Math.Abs(row[0].FontSize - g.FontSize) < 0.1f
                    && Math.Abs(row[0].Y - g.Y) <= 0.3f * Math.Max(1f, g.FontSize))
                    row.Add(g);
                else
                    rows.Add(new List<PdfGlyph> { g });
            }
            foreach (var row in rows) { row.Sort((a, b) => a.X.CompareTo(b.X)); yield return row; }
        }

        /// <summary>A letter with no letter or digit touching it on either side (only a space glyph or the row edge).</summary>
        private static bool IsIsolatedLetter(List<PdfGlyph> row, int i)
        {
            if (!IsLetter(row[i].Text)) return false;
            if (i > 0 && row[i - 1].Text != " " && Adjacent(row[i - 1], row[i])) return false;
            if (i + 1 < row.Count && row[i + 1].Text != " " && Adjacent(row[i], row[i + 1])) return false;
            return true;
        }

        // Glyphs closer than a normal word space count as touching (part of one word).
        private static bool Adjacent(PdfGlyph a, PdfGlyph b) => b.X - (a.X + a.W) < 0.2f * Math.Max(1f, a.FontSize);

        private static bool TightGap(PdfGlyph a, PdfGlyph space, PdfGlyph b)
        {
            float total = b.X - (a.X + a.W);
            return total <= 1.5f * Math.Max(space.W, 0.1f) + 0.5f;
        }

        private static bool SameFace(PdfGlyph a, PdfGlyph b) =>
            a.FontName == b.FontName && Math.Abs(a.FontSize - b.FontSize) < 0.1f;

        private static bool Overlaps(PdfWordInfo w, Chain c)
        {
            var first = c.Letters[0]; var last = c.Letters[^1];
            if (Math.Abs(w.Y - first.Y) > 0.3f * Math.Max(1f, first.FontSize)) return false;
            float mid = w.X + w.W / 2f;
            return mid >= first.X - 0.5f && mid <= last.X + last.W + 0.5f;
        }

        /// <summary>The word intersects the chain's span but isn't contained in it.</summary>
        private static bool Straddles(PdfWordInfo w, Chain c)
        {
            var first = c.Letters[0]; var last = c.Letters[^1];
            if (Math.Abs(w.Y - first.Y) > 0.3f * Math.Max(1f, first.FontSize)) return false;
            float left = first.X - 0.5f, right = last.X + last.W + 0.5f;
            bool intersects = w.X < right && w.X + w.W > left;
            bool inside = w.X >= left && w.X + w.W <= right;
            return intersects && !inside;
        }

        // Letters only: digits made every false positive in the first replay (pack sizes, addresses).
        private static bool IsLetter(string t) => t.Length > 0 && char.IsLetter(t, 0) && (t.Length == 1 || t.Length == 2 && char.IsSurrogatePair(t, 0));

        /// <summary>Cheap pre-check: some row has letter, space, letter, space, letter.</summary>
        private static bool HasCandidates(IReadOnlyList<PdfGlyph> glyphs)
        {
            for (int i = 0; i + 4 < glyphs.Count; i++)
                if (IsLetter(glyphs[i].Text) && glyphs[i + 1].Text == " " && IsLetter(glyphs[i + 2].Text)
                    && glyphs[i + 3].Text == " " && IsLetter(glyphs[i + 4].Text))
                    return true;
            return false;
        }
    }
}
