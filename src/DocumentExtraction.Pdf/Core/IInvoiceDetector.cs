using DocumentExtraction.Pdf.Template;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace DocumentExtraction.Pdf.Core
{
    /// <summary>
    /// defines the interface of invoice content detector
    /// </summary>
    public interface IInvoiceDetector
    {
        CancellationToken CancellationToken { get; set; }

        /// <summary>
        /// the text that is found by a method
        /// </summary>
        string FoundText { get; }

        /// <summary>
        /// the rectangle/position of the text that is found
        /// </summary>
        RectangleF FoundRectangle { get; }

        /// <summary>
        /// This limit will be used to stop possible infinite loop while extracting a row details
        /// </summary>
        int RowExtractionFailedCountLimit { get; set; }

        /// <summary>
        /// find the position of a section defined in a template
        /// this function is used to find a suggested area when mapping
        /// </summary>
        /// <param name="section"></param>
        /// <returns></returns>
        bool FindSectionRectangle(int pageIndex, InvoiceSection section);

        /// <summary>
        /// find the position of the details table by using template information
        /// </summary>
        /// <param name="pageIndex"></param>
        /// <param name="section"></param>
        /// <returns></returns>
        bool FindInvoiceDetailsTable(int pageIndex, InvoiceSection section);

        /// <summary>
        /// find the position of the details table by using a table detector
        /// </summary>
        /// <param name="pageIndex"></param>
        /// <returns></returns>
        bool FindInvoiceDetailsTable(int pageIndex);

        /// <summary>
        /// find the bottom of the details table by using the keywords from the template 
        /// </summary>
        /// <param name="pageIndex"></param>
        /// <param name="section"></param>
        /// <returns></returns>
        float FindInvoiceDetailsTableBottom(int pageIndex, InvoiceSection section);

        /// <summary>
        /// adjust a section rectangle by searching the position of its keywords
        /// </summary>
        /// <param name="pageIndex"></param>
        /// <param name="section"></param>
        /// <returns></returns>
        RectangleF AdjustSectionRectangleByKeywords(int pageIndex, InvoiceSection section);
        RectangleF AdjustSectionRectangleByKeywords(int pageIndex, InvoiceSection section, bool isOCRTemplate);


        /// <summary>
        /// find all positions of a string on a given page
        /// </summary>
        /// <param name="text"></param>
        /// <param name="pageIndex"></param>
        /// <returns></returns>
        IList<RectangleF> findTextPositions(string text, int pageIndex, InvoiceSection? section = null);

        /// <summary>
        /// Will throw OperationCanceledException if the main service is being stopped
        /// </summary>
        void CancelExtractionIfRequested();
    }
}
