using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocumentExtraction.Domain.Shared.Helpers
{
    public class SectionDetail<T>
    {
        public string OriginalString { get; set; } = string.Empty;
        public string KeywordFound { get; set; } = string.Empty;
        public T Value { get; set; } = default!;

        public SectionDetail() { }

        public SectionDetail(string originalString, string keywordFound, T value)
        {
            OriginalString = originalString;
            KeywordFound = keywordFound;
            Value = value;
        }

        /// <summary>A separate copy, so that changing one line item's value never reaches another's.</summary>
        public SectionDetail<T> Copy() => new(OriginalString, KeywordFound, Value);
    }
}
