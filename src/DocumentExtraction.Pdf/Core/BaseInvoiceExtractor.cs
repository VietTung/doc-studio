using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Template;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace DocumentExtraction.Pdf.Core
{
    public abstract class BaseInvoiceExtractor : ExtractorBuilder
    {
        protected CancellationToken CancellationToken { get; set; }

        public int RowExtractionFailedCountLimit { get; set; }

        public int TaxRate { get; set; }

        public string CustomerEmail { get; set; }

        public double GetTaxMultiply()
        {
            return 1 + (double)TaxRate / 100; //1.1
        }
        public double GetTaxPercentage()
        {
            return (double)TaxRate / 100; //0.1
        }

        private int totalPage = 0;
        public int TotalPage
        {
            get
            {
                return totalPage;
            }
        }

        private IList<SupplierInfo> suppliers;
        public IList<SupplierInfo> Suppliers
        {
            get { return this.suppliers; }
            set { this.suppliers = value; }
        }

        public List<List<RectangleF>> PageExtractedRegions { get; set; }
        public List<RectangleF> ExtractedRegions { get; set; }

        private CultureInfo? _cultureInfo = null;

        /// <summary>The culture the caller set, or null: unlike <see cref="CultureInfo"/>, never the server's own.</summary>
        protected CultureInfo? RegionCulture => _cultureInfo;

        public CultureInfo CultureInfo
        {
            get { return _cultureInfo ?? CultureInfo.CurrentCulture; }
            set { _cultureInfo = value; }
        }

        //public BaseInvoiceExtractor() : base(null) { }

        public BaseInvoiceExtractor(Stream document, InvoicePageTemplate template)
            : this(document, template, null) { }

        /// <param name="readerOptions">Options for the readers this extractor opens (null: <see cref="PdfReaders.DefaultOptions"/>).</param>
        public BaseInvoiceExtractor(Stream document, InvoicePageTemplate template, PdfReaderOptions? readerOptions)
            : base(document, readerOptions)
        {
            bool isOCRTemplate = template.IsOCRTemplate();

            // The shared reader, which the extraction then uses: a separate reader here parsed the PDF once more for the
            // page count and was never disposed (2026-10-18).
            IPdfTextReader extractor = GetTextExtractor(false, isOCRTemplate);
            if (extractor != null)
            {
                totalPage = extractor.GetPageCount();
            }
            else
            {
                totalPage = 0;
            }

            // Flip top-left (screen-space) region coordinates to PDFOxide PDF-native space before
            // any extraction logic runs. Reuses the already-open reader; FlipRegionCoordinates
            // stamps CoordinateSystem = BottomLeft so this never runs twice on the same object.
            if (template.CoordinateSystem == null || template.CoordinateSystem == RegionCoordinates.TopLeft)
            {
                IPdfTextReader dimReader = extractor ?? GetTextExtractor();
                if (dimReader != null)
                    template.FlipRegionCoordinates(dimReader.GetPageHeight(0));
            }

            this.PageExtractedRegions = new List<List<RectangleF>>();
            this.ExtractedRegions = new List<RectangleF>();
        }

        public BaseInvoiceExtractor(Stream document)
            : base(document)
        {
            IPdfTextReader extractor = GetTextExtractor();
            if (extractor != null)
            {
                totalPage = extractor.GetPageCount();
            }
            else
            {
                totalPage = 0;
            }

            this.PageExtractedRegions = new List<List<RectangleF>>();
            this.ExtractedRegions = new List<RectangleF>();
        }

        public string ExtractTextFromPage(int pageIndex, RectangleF? rect = null)
        {
            if (pageIndex < 0 || pageIndex >= totalPage) throw new ArgumentOutOfRangeException("Page index is out of range.");

            IPdfTextReader extractor = GetTextExtractor();
            if (extractor != null)
            {
                //                //
                if (rect == null)
                    return extractor.GetTextFromPage(pageIndex);
                else
                    return extractor.GetTextFromPage(pageIndex, rect.Value);
            }
            else
            {
                return "Failed to extractor text from the file.";
            }
        }

        public ExtractResult ExtractPDF(CancellationToken token)
        {
            //this.document = document;            
            this.CancellationToken = token;

            var invoices = doExtraction();
            if (invoices != null && invoices.Count() > 0)
            {
                var invoice = invoices.First();

                if (invoice.DocumentType == PdfDocumentType.STATEMENT.ToString())
                {
                    var result = new ExtractResult(false, "Failed to extract invoice from the file.");
                    result.Info = " It looks like a statement.";
                    result.DocType = PdfDocumentType.STATEMENT.ToString();
                    return result;
                }

                return new ExtractResult()
                {
                    IsSuccess = true,
                    Info = "Success",
                    DocType = invoice.DocumentType,
                    invoices = invoices
                };
            }
            else
            {

                

                var result = new ExtractResult(false, "Failed to extract invoice from the file.");

                IPdfTextReader extractor = GetTextExtractor();

                //is it a statement?
                if (extractor != null && this.totalPage > 0)
                {

                    //save the matching mode as we will change it for this search
                    //var matchingMode = extractor.WordMatchingMode;
                    //extractor.WordMatchingMode = WordMatchingMode.ExactMatch;

                    //just need to check the first page
                    var found = extractor.Find(0, "STATEMENT", false);

                    //restore the previous settings
                    //extractor.WordMatchingMode = matchingMode;

                    if (found) // look like a statement
                    {
                        result.Info = " It looks like a statement.";
                        result.DocType = PdfDocumentType.STATEMENT.ToString();
                    }
                    else
                    {
                        string text = extractor.GetTextFromPage(0);

                        if (text.Length < 100) //if there is too little text in the file, it might be a image. the value is just a guess
                        {
                            result.DocType = PdfDocumentType.IMAGE.ToString();
                            result.Info = " Is it an scanned file?";
                        }
                        else
                        {
                            result.DocType = PdfDocumentType.UNKNOWN.ToString();

                            //re-validate by date and some of keyword.
                            string regex = @"(\b\d{1,2}(\.|\/)\d{1,2}(\.|\/)\d{1,2}\b)|(\b\d{1,2}(\.|\/)\d{1,2}(\.|\/)\d{4}\b)|(\b\d{1,2}(\.|\/|\ )([a-z]|[A-Z]){3}(\.|\/|\ )\d{4}\b)|(\b\d{1,2}(\.|\/|\ )([a-z]|[A-Z])]{3}(\.|\/|\ )\d{2}\b)";
                            string regexByWord = @"\bINV\b|\bINVOICE\b";
                            MatchCollection matchCollection = Regex.Matches(text, regex);
                            MatchCollection matchCollectionByWord = Regex.Matches(text.ToUpper(), regexByWord);

                            if (matchCollection.Count > 3 || matchCollectionByWord.Count > 3)
                            {
                                result.Info = " It looks like a statement.";
                                result.DocType = PdfDocumentType.STATEMENT.ToString();
                            }

                            
                        }
                    }

                }

                return result;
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

        protected abstract IEnumerable<Invoice> doExtraction();

    }
}

