using InvoiceRipperV3.Shared.Utilities.Library;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using System.Threading.Tasks;

namespace InvoiceRipperV3.Shared.Helpers
{
    public enum RegexPatternType
    {
        Currency,
        Number,
        Date,
        Text,
        Custom
    }

    [DataContract]
    public class RegexPattern
    {
        public RegexPattern(RegexPatternType type, string desc, string syntax)
        {
            this.Type = type;
            this.Desc = desc;
            this.Syntax = syntax;
            // Parity with the legacy InvoiceRipper.Common.RegexPattern: the simple constructor marks the regex
            // options as defined (true) so IsOption*Defined-gated consumers apply RightToLeft / IgnoreCase.
            this.OptionRightToLeft = true;
            this.OptionIgnoreCase = true;
        }

        public RegexPattern(RegexPatternType type, string desc, string syntax, bool optionRightToLeft, bool optionIgnoreCase)
        {
            this.Type = type;
            this.Desc = desc;
            this.Syntax = syntax;
            this.OptionRightToLeft = optionRightToLeft;
            this.OptionIgnoreCase = optionIgnoreCase;
        }

        public RegexPattern(RegexPatternType type, string desc, string syntax, bool optionRightToLeft, bool optionIgnoreCase, string replacingText)
        {
            this.Type = type;
            this.Desc = desc;
            this.Syntax = syntax;
            this.OptionRightToLeft = optionRightToLeft;
            this.OptionIgnoreCase = optionIgnoreCase;
            this.TextReplace = replacingText;
        }

        [DataMember]
        public RegexPatternType Type { get; set; }

        [DataMember]
        public string Desc { get; set; }

        [DataMember]
        public string Syntax { get; set; }

        private bool? _optionRightToLeft = null;
        // [DataMember] sits on the property (not the backing field) so the serialized JSON key is "OptionRightToLeft",
        // matching the legacy InvoiceRipper.Common.RegexPattern and keeping stored templates round-trippable.
        [DataMember]
        public bool? OptionRightToLeft
        {
            get { return _optionRightToLeft ?? true; }
            set { _optionRightToLeft = value; }
        }

        private bool? _optionIgnoreCase = null;
        [DataMember]
        public bool? OptionIgnoreCase
        {
            get { return _optionIgnoreCase ?? true; }
            set { _optionIgnoreCase = value; }
        }

        public bool IsOptionRightToLeftDefined
        {
            get { return _optionRightToLeft != null; }
        }

        public bool IsOptionIgnoreCaseDefined
        {
            get { return _optionIgnoreCase != null; }
        }

        private string? _textReplace = null;
        private bool _isTextReplaceDefined = false;
        [DataMember]
        public string TextReplace
        {
            get { return _textReplace ?? string.Empty; }
            set { _textReplace = value; _isTextReplaceDefined = true; }
        }

        public bool IsTextReplaceDefined
        {
            get { return _isTextReplaceDefined; }
        }

    }
}
