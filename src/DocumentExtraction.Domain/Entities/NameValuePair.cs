using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocumentExtraction.Domain.Entities
{
    public class NameValuePair
    {
        public string Name { get; set; }
        public string Value { get; set; }

        public NameValuePair()
        {
            Name = string.Empty;
            Value = string.Empty;
        }
    }
}
