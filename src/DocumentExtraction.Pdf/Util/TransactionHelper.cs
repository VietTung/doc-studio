using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Transactions;

namespace DocumentExtraction.Pdf.Util
{
    public static class TransactionHelper
    {
        public static TransactionScope NewReadUncommittedTransactionScope()
        {
            return new TransactionScope(TransactionScopeOption.Required, new TransactionOptions() { IsolationLevel = IsolationLevel.ReadUncommitted });
        }
    }
}
