using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Template;
using DocumentExtraction.Pdf.Util;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace DocumentExtraction.Pdf.Core
{
    public class InvoiceDetector : ExtractorBuilder, IInvoiceDetector
    {
        public CancellationToken CancellationToken { get; set; }

        private const int MAX_DISTANCE = 200;
        //the minimum width of a row in the details table
        private const int MIN_DETAILS_WIDTH = 400;

        //private TableDetector tableDetector;

        public InvoiceDetector(Stream document, InvoicePageTemplate? template = null) : base(document)
        {
            // It used to open a new reader here and drop it (a full parse, never disposed); readers open on first use.
        }

        private string foundText;
        public string FoundText
        {
            get { return foundText; }
        }

        private RectangleF foundRectangle;
        public System.Drawing.RectangleF FoundRectangle
        {
            get { return foundRectangle; }
        }

        private int _rowExtractionFailedCountLimit = ApplicationConstant.ROW_EXTRACTION_FAILED_COUNT_LIMIT_MIN;

        public int RowExtractionFailedCountLimit
        {
            get { return _rowExtractionFailedCountLimit < ApplicationConstant.ROW_EXTRACTION_FAILED_COUNT_LIMIT_MIN ? ApplicationConstant.ROW_EXTRACTION_FAILED_COUNT_LIMIT_MIN : _rowExtractionFailedCountLimit; }
            set { _rowExtractionFailedCountLimit = value; }
        }

        public bool FindSectionRectangle(int pageIndex, InvoiceSection section)
        {
            if (section is SectionInvoiceDetails)
                return FindInvoiceDetailsTable(pageIndex, section as SectionInvoiceDetails);
            
            IPdfTextReader extractor = GetTextExtractor();
            string text = extractor.GetTextFromPage(pageIndex);

            FindStringResult result = section.FindString(text);
            if (!result.Found)
                return false;

            var rects = findTextRectangle(result.Keyword, result.Text, pageIndex);
            if (rects != null && rects.Count > 0)
            {
                foundText = result.Keyword;
                if (!string.IsNullOrEmpty(result.Text))
                {
                    if (!string.IsNullOrEmpty(foundText)) foundText += ":" + result.Text;
                    else foundText = result.Text;
                }

                foundRectangle = rects[0];

                return true;
            }
            else
            {
                foundText = string.Empty;
                foundRectangle = RectangleF.Empty;
                return false;
            }
        }

        public bool FindInvoiceDetailsTable(int pageIndex, InvoiceSection root)
        {
            if (root == null) return false;

            SectionInvoiceDetails section = null;
            //SectionTotalAmountExclGST totalExclGst = null;
            //SectionTotalAmountInclGST totalInclGst = null;

            if (root is SectionInvoiceDetails)
            {
                section = (SectionInvoiceDetails)root;
            }
            else
            {
                InvoiceSection sect = root.FindChildByType(typeof(SectionInvoiceDetails));
                if (sect != null) section = sect as SectionInvoiceDetails;

                //sect = root.FindChildByType(typeof(SectionTotalAmountExclGST));
                //if (sect != null) totalExclGst = sect as SectionTotalAmountExclGST;

                //sect = root.FindChildByType(typeof(SectionTotalAmountInclGST));
                //if (sect != null) totalInclGst = sect as SectionTotalAmountInclGST;
            }

            if (section == null || section.Region == null || section.Region.IsEmpty) return false;

            var keywords = FindHeadingKeywords(section);

            if (keywords != null && keywords.Count >= 3)
            {
                var keywordPositions = new Dictionary<string, IList<RectangleF>>();
                int count = 0;

                foreach (var key in keywords)
                {
                    if (key.Length < 3) continue; //if the keywork is too short, ignore it
                    if (keywordPositions.ContainsKey(key)) continue;

                    var positions = findTextPositions(key, pageIndex);
                    if (positions == null || positions.Count == 0) continue;

                    keywordPositions.Add(key, positions);
                    count++;
                    if (count >= 3) break; //only find three keywords
                }

                if (keywordPositions.Count >= 3)
                {
                    //now find the top position of the keywords on the same line
                    var top = findTopPosition(keywordPositions);
                    if (top > 0)
                    {
                        float bottom = FindInvoiceDetailsTableBottom(pageIndex, section);

                        //try to detect the bottom of the table by using the keywords of total amount
                        //string totalKeywords = string.Empty;
                        //int MIN_LENGTH = 5;
                        //if (totalExclGst != null)
                        //{
                        //    totalKeywords = totalExclGst.Keywords;
                        //    if (string.IsNullOrWhiteSpace(totalKeywords) || totalKeywords.Length < MIN_LENGTH) totalKeywords = string.Empty;
                        //}

                        //if (string.IsNullOrEmpty(totalKeywords) && totalInclGst != null)
                        //{
                        //    totalKeywords = totalInclGst.Keywords;
                        //    if (string.IsNullOrWhiteSpace(totalKeywords) || totalKeywords.Length < MIN_LENGTH) totalKeywords = string.Empty;
                        //}

                        //if (!string.IsNullOrEmpty(totalKeywords))
                        //{
                        //    var rects = findTextRectangle(totalKeywords, string.Empty, pageIndex);
                        //    if (rects != null && rects.Count > 0)
                        //    {
                        //        var r = rects.Last();
                        //        bottom = r.Y;
                        //    }
                        //}
                        var rectangleF = section.Region.RectangleF;
                        // PDFOxide coords: top = HIGH pdf-Y (header row), bottom = LOW pdf-Y (footer row).
                        // Table content spans [bottom, top]. If footer was not found (bottom=0 or bottom>=top),
                        // fall back to the user-configured section bottom as the lower bound.
                        RectangleF rect;
                        if (bottom > 0 && bottom < top)
                        {
                            rect = new RectangleF(rectangleF.X, bottom, rectangleF.Width, top - bottom);
                        }
                        else
                        {
                            rect = new RectangleF(rectangleF.X, rectangleF.Y, rectangleF.Width, top - rectangleF.Y);
                        }

                        foundRectangle = rect;
                        foundText = "Details Table";

                        return true;
                    }
                }
            }
            return false;
        }

        public float FindInvoiceDetailsTableBottom(int pageIndex, InvoiceSection section)
        {
            float result = 0f;

            if (section == null || section is SectionInvoiceDetails) return result;

            SectionTotalAmountExclGST exclGstSection = section.FindChildByType(typeof(SectionTotalAmountExclGST)) as SectionTotalAmountExclGST;
            SectionTotalAmountInclGST inclGstSection = section.FindChildByType(typeof(SectionTotalAmountInclGST)) as SectionTotalAmountInclGST;

            if (exclGstSection == null && inclGstSection == null) return result;

            float bottom = 0;

            //try to detect the bottom of the table by using the keywords of total amount
            string totalKeywords = string.Empty;
            int MIN_LENGTH = 5;
            if (exclGstSection != null)
            {
                totalKeywords = exclGstSection.Keywords;
                if (string.IsNullOrWhiteSpace(totalKeywords) || totalKeywords.Length < MIN_LENGTH) totalKeywords = string.Empty;
            }

            if (string.IsNullOrEmpty(totalKeywords) && inclGstSection != null)
            {
                totalKeywords = inclGstSection.Keywords;
                if (string.IsNullOrWhiteSpace(totalKeywords) || totalKeywords.Length < MIN_LENGTH) totalKeywords = string.Empty;
            }

            if (!string.IsNullOrEmpty(totalKeywords))
            {
                var rects = findTextRectangle(totalKeywords, string.Empty, pageIndex);
                if (rects != null && rects.Count > 0)
                {
                    var r = rects.Last();
                    result = r.Y;
                }
            }

            return result;

        }

        public bool FindInvoiceDetailsTable(int pageIndex)
        {
            for (int columns = 6; columns >= 4; columns--)
            {
                var result = RectangleF.Empty;
                foreach (var location in FindColumnAlignedRegions(pageIndex, columns, 2))
                {
                    if (!IsInvoiceDetailsTable(location, pageIndex)) continue;
                    if (result.IsEmpty)
                        result = location;
                    else
                    {
                        var distance = location.Top - result.Bottom;
                        if (distance > 0 && distance <= 2 * InvoiceDetailsExtractor.MAXIMUM_ROW_HEIGHT)
                            result.Height = location.Bottom - result.Top;
                    }
                }
                if (!result.IsEmpty)
                {
                    foundRectangle = result;
                    foundText = "Details Table";
                    return true;
                }
            }
            foundRectangle = RectangleF.Empty;
            foundText = "Not Found";
            return false;
        }

        private IReadOnlyList<RectangleF> FindColumnAlignedRegions(int pageIndex, int minColumns, int minRows)
        {
            var reader = GetTextExtractor();
            if (reader == null) return Array.Empty<RectangleF>();
            var allWords = reader.ExtractWords(pageIndex);
            if (allWords == null || allWords.Count == 0) return Array.Empty<RectangleF>();

            const float ROW_Y_TOLERANCE   = 4f;
            const float COL_GAP_THRESHOLD = 15f;

            var rows = new List<(float Top, float Bottom, float Left, float Right, int ColCount)>();
            var sorted = allWords.OrderBy(w => w.Y).ThenBy(w => w.X).ToList();
            var cur = new List<(string Text, float X, float Y, float W, float H)>();
            float rowBot = float.MinValue;

            void Flush() {
                if (cur.Count == 0) return;
                var xs = cur.Select(w => w.X).OrderBy(x => x).ToList();
                int cols = 1;
                for (int i = 1; i < xs.Count; i++)
                    if (xs[i] - xs[i-1] > COL_GAP_THRESHOLD) cols++;
                rows.Add((cur.Min(w => w.Y), cur.Max(w => w.Y + w.H), cur.Min(w => w.X), cur.Max(w => w.X + w.W), cols));
            }

            foreach (var w in sorted) {
                if (cur.Count > 0 && w.Y > rowBot + ROW_Y_TOLERANCE) { Flush(); cur.Clear(); rowBot = float.MinValue; }
                cur.Add(w);
                if (w.Y + w.H > rowBot) rowBot = w.Y + w.H;
            }
            Flush();

            var result = new List<RectangleF>();
            int start = -1;
            for (int i = 0; i <= rows.Count; i++) {
                bool isTableRow = i < rows.Count && rows[i].ColCount >= minColumns;
                if (isTableRow && start < 0) start = i;
                else if (!isTableRow && start >= 0) {
                    if (i - start >= minRows) {
                        var seg = rows.Skip(start).Take(i - start).ToList();
                        result.Add(new RectangleF(seg.Min(r => r.Left), seg[0].Top,
                            seg.Max(r => r.Right) - seg.Min(r => r.Left), seg[seg.Count-1].Bottom - seg[0].Top));
                    }
                    start = -1;
                }
            }
            return result;
        }

        public RectangleF AdjustSectionRectangleByKeywords(int pageIndex, InvoiceSection section, bool isOCRTemplate)
        {
            if (section == null || section.Region == null) return RectangleF.Empty;

            RectangleF origin = section.Region.RectangleF;
            //if the original position is not defined, then return an empty area, for this function is used for 'adjusting', not for 'detecting'
            if (origin.IsEmpty) return origin;

            //we only try to adjust sections with data format shown below
            if (section.DataFormat != SectionDataFormat.Currency && section.DataFormat != SectionDataFormat.Date && section.DataFormat != SectionDataFormat.Number)
                return origin;

            //get the keyword of this function
            //if the keyword is too short to identify a section, we just ignore it
            string keyword = section.Keywords;
            if (string.IsNullOrWhiteSpace(keyword)) return section.Region.RectangleF;
            if (keyword.Length < 3) return origin;

            IList<RectangleF> rects = new List<RectangleF>();

            // handling multiple keywords
            string[] keywords = Regex.Split(section.Keywords, ",");
            foreach (var key in keywords)
            {
                //find all areas that contain the keyword on this page
                rects = findTextPositions(key.Trim(), pageIndex, section);

                if (rects != null && rects.Count() > 0)
                    break;
            }

            //if no area is found, then return the original area
            if (rects == null || rects.Count == 0) return origin;

            if (section.EnableAdjustAxisX != null && section.EnableAdjustAxisX == true)
            {
                foreach (var foundRect in rects)
                {
                    if (this.IsMatchedAxisY(origin, foundRect) && this.IsMatchedAxisX(origin, foundRect))
                    {
                        origin.Y = foundRect.Y;
                        origin.X = foundRect.X;
                        return origin;
                    }
                }

                origin.X = rects.First().X;
                origin.Y = rects.First().Y;

                return origin;
            }
            else
            {
                //if we find an area that is almost at the same place, then return the orinal one
                foreach (var r in rects)
                {
                    if ((r.Y >= origin.Y && r.Y < origin.Y + origin.Height) ||
                        (origin.Y >= r.Y && origin.Y < r.Y + r.Height))
                    {
                        //return origin; // commented on 27 Nov 2015 
                        origin.Y = r.Y;

                        // If the section is being adjusted in an OCR template, then the Y axis will be moved up a bit
                        if (isOCRTemplate)
                        {
                            origin.Y += ApplicationConstant.DEFAULT_TEMPLATE.OCR_SECTION_Y_OFFSET;
                        }

                        return origin;
                        //return new RectangleF(origin.X, r.Y, origin.Width, origin.Height); 
                    }
                }

                //now try to find the most likely area for this section
                //we assue the same section should stay at the same position on x dimension
                //so we try to find the one which is closet to the original area on x dimension

                float distance = 1000;
                RectangleF result = RectangleF.Empty;

                foreach (var r in rects)
                {
                    float d = Math.Abs(r.X - origin.X);
                    if (d < distance)
                    {
                        result = r;
                        distance = d;
                    }
                }

                if (distance < MAX_DISTANCE) //it cannot be 0, and a slight offset is acceptable because when mapping, the position cannot be specified as accurate like the computer does
                {
                    //change the position
                    //origin.X = result.X;
                    float height = origin.Height;

                    origin.Y = result.Y;
                    origin.Height = height; //we cannot change the original value of height because the keyword and the text might be in two rows

                    // If the section is being adjusted in an OCR template, then the Y axis will be moved up a bit
                    if (isOCRTemplate)
                    {
                        origin.Y += ApplicationConstant.DEFAULT_TEMPLATE.OCR_SECTION_Y_OFFSET;
                    }
                }

                return origin;
            }
        }
        public RectangleF AdjustSectionRectangleByKeywords(int pageIndex, InvoiceSection section)
        {
            return AdjustSectionRectangleByKeywords(pageIndex, section, false);
        }

        //find all rectangle that contains the specified text on a page
        public IList<RectangleF> findTextPositions(string text, int pageIndex, InvoiceSection? section = null)
        {
            IList<RectangleF> result = new List<RectangleF>();
            IPdfTextReader ext;

            if (section != null)
            {
                ext = GetTextExtractor(section.OCRMode, section.OCRResolution);
            }
            else
            {
                ext = GetTextExtractor();
            }

            // Resetting "ExtractionArea" as whole page before finding a text position

            if (ext == null) return result;

            try
            {
                foreach (var r in ext.FindAll(pageIndex, text, true)) result.Add(r);

                if (result.Count() == 0)
                {
                    text = text.Replace(" ", string.Empty);

                    foreach (var r in ext.FindAll(pageIndex, text, true)) result.Add(r);
                }
            }
            catch (Exception ex)
            {
                // Suppress any error thrown by IPdfTextReader.Find()
            }

            return result;
        }


        private int findTopPosition(IDictionary<string, IList<RectangleF>> positions)
        {
            int result = -1;
            if (positions == null || positions.Count == 0) return result;

            //all top positions, the key is the position, the value is the mininmum distance of each top value to this position
            IList<int> topValues = new List<int>();
            foreach(var position in positions)
            {
                foreach(var rect in position.Value)
                {
                    int top = (int)rect.Top;
                    if (!topValues.Contains(top)) topValues.Add(top);
                }
            }
            if (topValues.Count == 0) return result;

            //now calculate the minimum distance to each top position
            IList<KeyValuePair<int, float>> topPositions = new List<KeyValuePair<int, float>>();
            foreach(var top in topValues)
            {
                float totalDistance = 0;
                foreach (var position in positions)
                {
                    float distance = MAX_DISTANCE; 
                    foreach(var rect in position.Value)
                    {
                        var d  = Math.Abs(rect.Top - top);
                        if (d < distance) distance = d;
                    }
                    totalDistance += distance;
                }
                topPositions.Add(new KeyValuePair<int,float>(top, totalDistance));
            }

            //now find the top position with the minimum distance
            var candidate = topPositions.OrderBy(x => x.Value).First();
            if (candidate.Value < MAX_DISTANCE)
                return candidate.Key;
            else
                return result;
        }


        private IList<RectangleF> findTextRectangle(string keyword, string text, int pageIndex)
        {
            keyword = keyword.Trim();
            text = text.Trim();

            // both arguments are empty
            if (string.IsNullOrEmpty(keyword) && string.IsNullOrEmpty(text))
                return null;

            IList<RectangleF> result = new List<RectangleF>();
            
            // none of the arguments is empty, find the area that contains both the keyword and text
            if (!string.IsNullOrEmpty(keyword) && !string.IsNullOrEmpty(text))
            {
                IList<RectangleF> keyrects = findTextPositions(keyword, pageIndex);
                IList<RectangleF> textrects = findTextPositions(text, pageIndex);

                RectangleF rect = findClosestRectangle(keyrects, textrects);
                if (!rect.IsEmpty)
                {
                    //foundText = keyword + ": " + text;
                    //foundRectangle = result;
                    result.Add(rect);
                }
            }
            else  // one of the arguments is empty, find all areas that contains the text
            {
                string str = string.IsNullOrEmpty(text) ? keyword : text;

                IPdfTextReader ext = GetTextExtractor();
                foreach (var r in ext.FindAll(pageIndex, str, true)) result.Add(r);
            }

            return result;
        }

        

        private RectangleF findClosestRectangle(IList<RectangleF> rk, IList<RectangleF> rt)
        {
            RectangleF result = new RectangleF();
            // check the result
            if (rk.Count + rt.Count == 0) //both empty
                return result;

            if (rk.Count == 0)  // rk is empty
            {
                if (rt.Count == 0)
                    return result;
                else
                    return rt[0];
            }
            else if(rt.Count == 0)  //rt is empty
            {
                if (rk.Count == 0)
                    return result;
                else
                    return rk[0];
            }

            // find the pair that in the same line

            RectangleF rectKeyword = new RectangleF();
            RectangleF rectText = new RectangleF();
            float distance = float.MaxValue; // (rectText.Right - rectKeyword.Left) * (rectText.Bottom - rectKeyword.Top);

            float linespan = 5;

            for(int i=0; i<rk.Count; i++)
                for (int j = 0; j < rt.Count; j++)
                {
                    if (rt[j].Top - rk[i].Top > linespan)
                        continue;

                    float d = (rt[j].Right - rk[i].Left) * (rt[j].Right - rk[i].Left) + (rt[j].Bottom - rk[i].Top) * (rt[j].Bottom - rk[i].Top);  // r*r = x*x + y*y

                    if (d < distance)
                    {
                        distance = d;
                        rectKeyword = rk[i];
                        rectText = rt[j];
                    }
                }

            result = new RectangleF(rectKeyword.X, rectKeyword.Y, rectText.Right - rectKeyword.Left, rectText.Bottom - rectKeyword.Top);
            return result;
        }

        private IList<string> FindHeadingKeywords(SectionInvoiceDetails section)
        {
            //IList<string> result = new List<string>();

            //try to use keywords to identify the beginning of the table
            string text = section.Text;
            if (string.IsNullOrWhiteSpace(text)) return null;

            TextReader reader = new StringReader(text);
            string line = reader.ReadLine();

            IList<string> result = FindHeadingKeywords(line, section.Keywords);
            //try the second line if the first line is failed
            if(result == null || result.Count < 3)
            {
                line = reader.ReadLine();
                result = FindHeadingKeywords(line, section.Keywords);
            }

            return result;
        }

        private IList<string> FindHeadingKeywords(string line, string keywordsList)
        {
            if(string.IsNullOrEmpty(line)) return null;

            string[] keywords = line.Split(new char[] {' '}, StringSplitOptions.RemoveEmptyEntries);
            if (keywords.Length == 0) return null;

            if (string.IsNullOrWhiteSpace(keywordsList))
                keywordsList = "QTY Quantity Code Item UOM Description Unit Price Total Amount Discount DISC Tax GST G.S.T Extended Product Pack Size Ordered Supplied Value Net Incl Excl Stock Tag";

            IList<string> result = new List<string>();

            foreach(var key in keywords)
            {
                if (key.Length >= 3)
                {
                    var word = key.Replace("($)", "").Trim();
                    word = TextHelper.ReplaceRegularSpecialCharacters(word);
                    Regex r = new Regex(string.Format(@"\b{0}\b", word), RegexOptions.IgnoreCase);
                    if(r.IsMatch(keywordsList)) result.Add(key);
                }
            }

            return result;
        }

        private bool IsInvoiceDetailsTable(RectangleF location, int pageIndex)
        {
            if (location.IsEmpty) return false;

            if (location.Width < MIN_DETAILS_WIDTH) return false;

            var extractor = GetTextExtractor();
            if (extractor == null) return false;

            var text = extractor.GetTextFromPage(pageIndex, location);

            //try to find a currency string. 
            //If we cannot find at least one string contains a currency number, then it might not be a details table.
            //This is a basic check only, it might need improvement
            var currency = TextHelper.FindCurrencyInText(text);
            if (string.IsNullOrEmpty(currency)) 
                return false;
            else 
                return true;
        }

        private bool IsMatchedAxisY(RectangleF originRec, RectangleF foundRec)
        {
            if ((foundRec.Y >= originRec.Y && foundRec.Y < originRec.Y + originRec.Height) 
                || (originRec.Y >= foundRec.Y && originRec.Y < foundRec.Y + foundRec.Height))
            {
                return true;
            }
            else
            {
                return false;
            }
        }

        private bool IsMatchedAxisX(RectangleF originRec, RectangleF foundRec)
        {
            if ((foundRec.X >= originRec.X && foundRec.X < originRec.X + originRec.Width)
                || (originRec.X >= foundRec.X && originRec.X < foundRec.X + foundRec.Width))
            {
                return true;
            }
            else
            {
                return false;
            }
        }

        /// <summary>
        /// Will throw OperationCanceledException if the main service is being stopped
        /// </summary>
        public void CancelExtractionIfRequested()
        {
            if (this.CancellationToken.CanBeCanceled
                && this.CancellationToken.IsCancellationRequested)
            {
                this.CancellationToken.ThrowIfCancellationRequested();
            }
        }
    }
}
