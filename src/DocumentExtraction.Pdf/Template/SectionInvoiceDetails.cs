using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Util;

namespace DocumentExtraction.Pdf.Template
{
    public class SectionInvoiceDetails : InvoiceSection
    {
        //used in the IsValid function to determine whether a item is valid based on the number of valid sub-items
        protected static int MAX_INVALID_ITEMS = 2;

        public SectionInvoiceDetails()
        {
            this.DataFormat = SectionDataFormat.Table;
        }

        public override bool IsValid(string[]? except = null)
        {
            if(this.Children == null)
                return base.IsValid();

            int count = 0;
            foreach(var c in this.Children)
            {
                //ignore the weight section and discount section
                if (c is SectionInvoiceDetailsWeight ||
                    c is SectionInvoiceDetailsDiscount) continue;

                if( c is SectionInvoiceDetailsItemNumber || 
                    c is SectionInvoiceDetailsDescription)
                {
                    if (!string.IsNullOrEmpty(c.Text))
                    {
                        var text = c.Text.ToLower();
                        if (except != null)
                        {
                            if (except.Where(x => text.Contains(x.ToLower())).Count() > 0) return true;
                        }

                        if (text.Contains("discount") || text.Contains("delivery")) return true;
                    }
                }

                if (!c.IsValid()) count++;
            }

            return count <= MAX_INVALID_ITEMS;
        }

        public override FindStringResult FindString(string text)
        {
            return new FindStringResult()
            {
                Found = true,
                Keyword = string.Empty,
                Match = text,
                Text = text
            };
        }

    }

}
