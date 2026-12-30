using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocumentExtraction.Domain.Shared.Utilities.Library
{
    public class Template
    {
        public int Priority { get; set; }

        public string CoreLogic { get; set; } = "TaxExclusiveInvoice";
        public LibClass[] CustomCodes { get; set; } = Array.Empty<LibClass>();
    }

    //public class CustomAdjustment
    //{
    //    public string CoreLogic { get; set; } = "TaxExclusiveInvoice";
    //    public LibClass[] Custom { get; set; }
    //}

    public class LibClass
    {
        public string Name { get; set; } = null!;
        public List<Dictionary<string, string>>? AdditionalParameter { get; set; } = null;

        public LibClass() { }
        public LibClass(string name, List<Dictionary<string, string>> keyValuePairs)
        {
            Name = name;
            AdditionalParameter = keyValuePairs;
        }


    }

}
