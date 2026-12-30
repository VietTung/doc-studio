using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.Core;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;

namespace DocumentExtraction.Pdf.Template
{
    public abstract class InvoiceDetailsExtractor
    {
        //NEVER change this, these are magic number
        public const float MINIMUM_ROW_HEIGHT = 6.0f;
        public const float MAXIMUM_ROW_HEIGHT = 15.0f;
        public const float MINIMUM_LINE_SPACE = 1.5f;

        public List<RectangleF> ExtractedRegions { get; set; }

        /// <summary>
        /// Each extracted line's tax and special-tax (WET) cells as printed, by the line's <c>UID</c>: what the V1-shaped
        /// <c>InvoiceDetail</c> can't carry (it keeps only a computed tax amount). Read by internal extraction to set the
        /// line's tax flags.
        /// </summary>
        public Dictionary<Guid, LineTaxCells> LineCells { get; } = new();

        private CultureInfo? _cultureInfo = null;
        public CultureInfo CultureInfo
        {
            get { return _cultureInfo ?? CultureInfo.CurrentCulture; }
            set { _cultureInfo = value; }
        }

        //protected IPdfTextReader textExtractor = null;

        //public virtual void LoadDocumentFromStream(Stream document)
        //{
        //    IPdfTextReader ext = new IPdfTextReader(ExtractorProductKey.RegName, ExtractorProductKey.RegKey);

        //    //
        //    document.Position = 0;
        //    ext.LoadDocumentFromStream(document);

        //    textExtractor = ext;
        //}

        public abstract IList<InvoiceDetail> ExtractDetails(int pageIndex);
    }
}
