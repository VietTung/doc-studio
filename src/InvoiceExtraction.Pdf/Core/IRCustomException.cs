using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace InvoiceRipper.Core
{
    public class IRCustomException : Exception
    {
        public IRCustomException(string message) : base(message) { }
    }
}
