using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocumentExtraction.Domain.DataTransfer
{
    public class DocumentType
    {
        public enum Type
        {
            Invoice,
            CreditNote,
            Statement,
            Unknown
        }
    }
}
