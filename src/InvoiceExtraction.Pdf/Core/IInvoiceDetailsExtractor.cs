using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using InvoiceRipper.Core;

namespace InvoiceRipper.Core
{
    public interface IInvoiceDetailsExtractor
    {
        IList<InvoiceDetail> ExtractDetails();

        void LoadDocumentFromStream(Stream document);
    }
}
