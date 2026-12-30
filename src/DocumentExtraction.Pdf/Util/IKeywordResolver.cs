using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace DocumentExtraction.Pdf.Util
{
    /// <summary>
    /// resolve leading keyword from a text
    /// </summary>
    public interface IKeywordResolver
    {
        string ResolveKeyword(string text);
    }
}
