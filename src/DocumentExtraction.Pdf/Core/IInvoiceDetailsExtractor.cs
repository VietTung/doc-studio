using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using DocumentExtraction.Pdf.Core;

namespace DocumentExtraction.Pdf.Core
{
    public interface IInvoiceDetailsExtractor
    {
        IList<InvoiceDetail> ExtractDetails();

        void LoadDocumentFromStream(Stream document);
    }
}
