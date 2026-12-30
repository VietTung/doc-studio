using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocumentExtraction.Pdf.Util
{
    public static class TaxHelper
    {
        public const int WET_RATE = 29;

        public static double GetMultiply(int taxRate)
        {
            return 1 + (taxRate / 100.0);
        }

        public static double GetPercentage(int taxRate)
        {
            return taxRate / 100.0;
        }

        public static double GetWetMultiply()
        {
            return 1 + (TaxHelper.WET_RATE / 100.0);
        }

        public static double GetWetPercentage()
        {
            return TaxHelper.WET_RATE / 100.0;
        }
    }
}
