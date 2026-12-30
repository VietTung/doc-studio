using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace DocumentExtraction.Pdf.Common
{
    public class ListItem
    {
        public ListItem(string text, object value)
        {
            this.Text = text;
            this.Value = value;
        }

        public string Text { get; set; }

        public object Value { get; set; }

        public override string ToString()
        {
            return this.Text;
        }
    }
}
