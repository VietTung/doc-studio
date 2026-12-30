using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Runtime.Remoting;

namespace InvoiceRipper.Template.CustomisedExtractors
{
    public class CustomisedExtractorFactory
    {
        public static CustomisedInvoiceExtractor GetExtractor(string code, InvoicePageTemplate template, Stream document)
        {
            CustomisedInvoiceExtractor result = null;     


            if (!string.IsNullOrEmpty(code))
            {
                string className = "InvoiceRipper.Template.CustomisedExtractors." + code + ".InvoiceExtractor";
                object[] objParams = { template, document };
                Type type = Type.GetType(className);
                if (type != null)
                {
                    try
                    {
                        //ref https://msdn.microsoft.com/en-us/library/d133hta4.aspx
                        result = (CustomisedInvoiceExtractor)Activator.CreateInstance(type, objParams);
                    }
                    catch (Exception ex)
                    {
                        return null;
                    }
                }
            }

            if (result == null)
            {
                result = new CustomisedInvoiceExtractor(template, document);
            }

            return result;

        }
    }
}
