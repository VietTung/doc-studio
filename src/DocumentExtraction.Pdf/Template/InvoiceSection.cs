using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Runtime.Serialization;

using DocumentExtraction.Pdf.Util;
using DocumentExtraction.Pdf.Common;
using RegexPattern = DocumentExtraction.Domain.Shared.Helpers.RegexPattern;
using RegexPatternType = DocumentExtraction.Domain.Shared.Helpers.RegexPatternType;
using System.Drawing;

namespace DocumentExtraction.Pdf.Template
{
    [DataContract]
    public class InvoiceSection
    {
        
        private List<InvoiceSection> children;

        [DataMember]
        public string Title { get; set; }

        [DataMember]
        public string Keywords { get; set; }

        [DataMember]
        public string Text {get; set;}

        [DataMember]
        public SectionDataFormat DataFormat { get; set; }

        [DataMember]
        public SectionRegion Region { get; set; }

        public RectangleF ExtractedRegion { get; set; }

        [DataMember]
        public List<RegexPattern> RegexPatterns { get; set; }

        private bool? _enableShrinkSpaces = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_SHRINK_SPACES;
        [DataMember]
        public bool? EnableShrinkSpaces
        {
            get { return _enableShrinkSpaces ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_SHRINK_SPACES; }
            set { _enableShrinkSpaces = value; }
        }

        private bool? _enableAdjustAxisX = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_ADJUST_AXIS_X;
        [DataMember]
        public bool? EnableAdjustAxisX
        {
            get { return _enableAdjustAxisX ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_ADJUST_AXIS_X; }
            set { _enableAdjustAxisX = value; }
        }

        private int? _ocrMode = ApplicationConstant.DEFAULT_TEMPLATE.OCR_MODE;
        [DataMember]
        public int? OCRMode
        {
            get { return _ocrMode ?? ApplicationConstant.DEFAULT_TEMPLATE.OCR_MODE; }
            set { _ocrMode = value; }
        }

        private float? _ocrResolution = ApplicationConstant.DEFAULT_TEMPLATE.OCR_RESOLUTION;
        [DataMember]
        public float? OCRResolution
        {
            get { return _ocrResolution ?? ApplicationConstant.DEFAULT_TEMPLATE.OCR_RESOLUTION; }
            set { _ocrResolution = value; }
        }

        private bool? _enableFixDistortedNumbers = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_FIX_DISTORTED_NUMBERS;
        [DataMember]
        public bool? EnableFixDistortedNumbers
        {
            get { return _enableFixDistortedNumbers ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_FIX_DISTORTED_NUMBERS; }
            set { _enableFixDistortedNumbers = value; }
        }

        private bool? _enableReadTextFrom = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_READ_TEXT_FROM;
        [DataMember]
        public bool? EnableReadTextFrom
        {
            get { return _enableReadTextFrom ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_READ_TEXT_FROM; }
            set { _enableReadTextFrom = value; }
        }

        private int? _readTextFrom = (int)ApplicationConstant.DEFAULT_TEMPLATE.READ_TEXT_FROM_CURRENT_LINE;
        [DataMember]
        public int? ReadTextFrom
        {
            get { return _readTextFrom ?? (int)ApplicationConstant.DEFAULT_TEMPLATE.READ_TEXT_FROM_CURRENT_LINE; }
            set { _readTextFrom = value; }
        }

        private bool? _enableReadTextFromCurrentLine = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_READ_TEXT_FROM_CURRENT_LINE;
        [DataMember]
        public bool? EnableReadTextFromCurrentLine
        {
            get { return _enableReadTextFromCurrentLine ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_READ_TEXT_FROM_CURRENT_LINE; }
            set { _enableReadTextFromCurrentLine = value; }
        }

        private bool? _enableReadTextFromNextLine = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_READ_TEXT_FROM_NEXT_LINE;
        [DataMember]
        public bool? EnableReadTextFromNextLine
        {
            get { return _enableReadTextFromNextLine ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_READ_TEXT_FROM_NEXT_LINE; }
            set { _enableReadTextFromNextLine = value; }
        }

        private bool? _enableReadTextFromPreviousLine = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_READ_TEXT_FROM_PREVIOUS_LINE;
        [DataMember]
        public bool? EnableReadTextFromPreviousLine
        {
            get { return _enableReadTextFromPreviousLine ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_READ_TEXT_FROM_PREVIOUS_LINE; }
            set { _enableReadTextFromPreviousLine = value; }
        }

        private bool? _enableMergeOptionSingleSpace = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_MERGE_OPTION_SINGLE_SPACE;
        [DataMember]
        public bool? EnableMergeOptionSingleSpace
        {
            get { return _enableMergeOptionSingleSpace ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_MERGE_OPTION_SINGLE_SPACE; }
            set { _enableMergeOptionSingleSpace = value; }
        }

        private bool? _enableMergeOptionCheckDuplicate = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_MERGE_OPTION_CHECK_DUPLICATE;
        [DataMember]
        public bool? EnableMergeOptionCheckDuplicate
        {
            get { return _enableMergeOptionCheckDuplicate ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_MERGE_OPTION_CHECK_DUPLICATE; }
            set { _enableMergeOptionCheckDuplicate = value; }
        }

        private int? _readTextFromLookupMaxLine = ApplicationConstant.DEFAULT_TEMPLATE.READ_TEXT_FROM_LOOKUP_MAX_LINE;
        [DataMember]
        public int? ReadTextFromLookupMaxLine
        {
            get { return _readTextFromLookupMaxLine ?? ApplicationConstant.DEFAULT_TEMPLATE.READ_TEXT_FROM_LOOKUP_MAX_LINE; }
            set { _readTextFromLookupMaxLine = value; }
        }

        private bool? _enableReadTextFromLookupStopIfEmpty = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_READ_TEXT_FROM_LOOKUP_STOP_IF_EMPTY;
        [DataMember]
        public bool? EnableReadTextFromLookupStopIfEmpty
        {
            get { return _enableReadTextFromLookupStopIfEmpty ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_READ_TEXT_FROM_LOOKUP_STOP_IF_EMPTY; }
            set { _enableReadTextFromLookupStopIfEmpty = value; }
        }

        private bool? _enableEnsureOcrDecimalNumber = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_ENSURE_OCR_DECIMAL_NUMBER;
        [DataMember]
        public bool? EnableEnsureOcrDecimalNumber
        {
            get { return _enableEnsureOcrDecimalNumber ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_ENSURE_OCR_DECIMAL_NUMBER; }
            set { _enableEnsureOcrDecimalNumber = value; }
        }

        private bool? _enableOcrNumberOptions = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_OCR_NUMBER_OPTIONS;
        [DataMember]
        public bool? EnableOcrNumberOptions
        {
            get { return _enableOcrNumberOptions ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_OCR_NUMBER_OPTIONS; }
            set { _enableOcrNumberOptions = value; }
        }

        private bool? _enableDecimalPoint = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_SECTION_DECIMAL_POINT;
        [DataMember]
        public bool? EnableDecimalPoint
        {
            get { return _enableDecimalPoint ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_SECTION_DECIMAL_POINT; }
            set { _enableDecimalPoint = value; }
        }

        private int? _decimalPoint = null;
        [DataMember]
        public int? DecimalPoint
        {
            get
            {
                if (_decimalPoint == null)
                {
                    if (this.GetType() == typeof(SectionInvoiceDetailsTaxAmount))
                    {
                        _decimalPoint = ApplicationConstant.DEFAULT_TEMPLATE.SECTION_TAX_DECIMAL_POINT;
                    }
                    else
                    {
                        _decimalPoint = ApplicationConstant.DEFAULT_TEMPLATE.SECTION_DECIMAL_POINT;
                    }
                }

                return _decimalPoint;
            }
            set { _decimalPoint = value; }
        }

        private bool? _enableRemoveNewLineCodeOption = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_REMOVE_NEWLINE_CODE_OPTION;
        [DataMember]
        public bool? EnableRemoveNewLineCodeOption
        {
            get { return _enableRemoveNewLineCodeOption ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_REMOVE_NEWLINE_CODE_OPTION; }
            set { _enableRemoveNewLineCodeOption = value; }
        }

        private bool? _enableRemoveNewLineCode = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_REMOVE_NEWLINE_CODE;
        [DataMember]
        public bool? EnableRemoveNewLineCode
        {
            get { return _enableRemoveNewLineCode ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_REMOVE_NEWLINE_CODE; }
            set { _enableRemoveNewLineCode = value; }
        }

        private bool? _enableFollowingMonthDueDateOption = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_FOLLOWING_MONTH_DUE_DATE_OPTION;
        [DataMember]
        public bool? EnableFollowingMonthDueDateOption
        {
            get { return _enableFollowingMonthDueDateOption ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_FOLLOWING_MONTH_DUE_DATE_OPTION; }
            set { _enableFollowingMonthDueDateOption = value; }
        }

        private bool? _enableFollowingMonthDueDate = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_FOLLOWING_MONTH_DUE_DATE;
        [DataMember]
        public bool? EnableFollowingMonthDueDate
        {
            get { return _enableFollowingMonthDueDate ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_FOLLOWING_MONTH_DUE_DATE; }
            set { _enableFollowingMonthDueDate = value; }
        }

        private bool? _enableTaxType = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_TAX_TYPE_OPTION;
        [DataMember]
        public bool? EnableTaxTypeOption
        {
            get { return _enableTaxType ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_TAX_TYPE_OPTION; }
            set { _enableTaxType = value; }
        }

        private bool? _enableTaxTypeNoTax = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_TAX_TYPE_NO_TAX;
        [DataMember]
        public bool? EnableTaxTypeNoTax
        {
            get { return _enableTaxTypeNoTax ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_TAX_TYPE_NO_TAX; }
            set { _enableTaxTypeNoTax = value; }
        }

        private bool? _enableTaxTypeTaxExclusive = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_TAX_TYPE_TAX_EXCLUSIVE;
        [DataMember]
        public bool? EnableTaxTypeTaxExclusive
        {
            get { return _enableTaxTypeTaxExclusive ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_TAX_TYPE_TAX_EXCLUSIVE; }
            set { _enableTaxTypeTaxExclusive = value; }
        }

        private bool? _enableTaxTypeTaxInclusive = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_TAX_TYPE_TAX_INCLUSIVE;
        [DataMember]
        public bool? EnableTaxTypeTaxInclusive
        {
            get { return _enableTaxTypeTaxInclusive ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_TAX_TYPE_TAX_INCLUSIVE; }
            set { _enableTaxTypeTaxInclusive = value; }
        }

        private bool? _enablePreserveTextFormatOption = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_PRESERVE_TEXT_FORMAT_OPTION;
        [DataMember]
        public bool? EnablePreserveTextFormatOption
        {
            get { return _enablePreserveTextFormatOption ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_PRESERVE_TEXT_FORMAT_OPTION; }
            set { _enablePreserveTextFormatOption = value; }
        }

        private bool? _enablePreserveTextFormat = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_PRESERVE_TEXT_FORMAT;
        [DataMember]
        public bool? EnablePreserveTextFormat
        {
            get { return _enablePreserveTextFormat ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_PRESERVE_TEXT_FORMAT; }
            set { _enablePreserveTextFormat = value; }
        }

        private bool? _enableUnitConversionOption = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_UNIT_CONVERSION_OPTION;
        [DataMember]
        public bool? EnableUnitConversionOption
        {
            get { return _enableUnitConversionOption ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_UNIT_CONVERSION_OPTION; }
            set { _enableUnitConversionOption = value; }
        }

        private bool? _enableUnitConversionNoConversion = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_UNIT_CONVERSION_NO_CONVERSION;
        [DataMember]
        public bool? EnableUnitConversionNoConversion
        {
            get { return _enableUnitConversionNoConversion ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_UNIT_CONVERSION_NO_CONVERSION; }
            set { _enableUnitConversionNoConversion = value; }
        }

        private bool? _enableUnitConversionToBottle = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_UNIT_CONVERSION_TO_BOTTLE;
        [DataMember]
        public bool? EnableUnitConversionToBottle
        {
            get { return _enableUnitConversionToBottle ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_UNIT_CONVERSION_TO_BOTTLE; }
            set { _enableUnitConversionToBottle = value; }
        }

        private bool? _enableUnitConversionToCase = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_UNIT_CONVERSION_TO_CASE;
        [DataMember]
        public bool? EnableUnitConversionToCase
        {
            get { return _enableUnitConversionToCase ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_UNIT_CONVERSION_TO_CASE; }
            set { _enableUnitConversionToCase = value; }
        }

        private int? _defaultUnitConversionSize = ApplicationConstant.DEFAULT_TEMPLATE.DEFAULT_UNIT_CONVERSION_SIZE;
        [DataMember]
        public int? DefaultUnitConversionSize
        {
            get { return _defaultUnitConversionSize ?? ApplicationConstant.DEFAULT_TEMPLATE.DEFAULT_UNIT_CONVERSION_SIZE; }
            set { _defaultUnitConversionSize = value; }
        }

        private int? _defaultUnitConversionIfSizeMoreThan = ApplicationConstant.DEFAULT_TEMPLATE.DEFAULT_UNIT_CONVERSION_IF_QUANTITY_MORE_THAN;
        [DataMember]
        public int? DefaultUnitConversionIfSizeMoreThan
        {
            get { return _defaultUnitConversionIfSizeMoreThan ?? ApplicationConstant.DEFAULT_TEMPLATE.DEFAULT_UNIT_CONVERSION_IF_QUANTITY_MORE_THAN; }
            set { _defaultUnitConversionIfSizeMoreThan = value; }
        }

        private bool? _defaultIsConvertible = null;
        [DataMember]
        public bool? DefaultIsConvertible
        {
            get { return _defaultIsConvertible; }
            set { _defaultIsConvertible = value; }
        }

        private int? _defaultUnitConversionQuantityPrecision = ApplicationConstant.DEFAULT_TEMPLATE.DEFAULT_UNIT_CONVERSION_QUANTITY_PRECISION;
        [DataMember]
        public int? DefaultUnitConversionQuantityPrecision
        {
            get { return _defaultUnitConversionQuantityPrecision ?? ApplicationConstant.DEFAULT_TEMPLATE.DEFAULT_UNIT_CONVERSION_QUANTITY_PRECISION; }
            set { _defaultUnitConversionQuantityPrecision = value; }
        }

        private string _defaultUnitConversionUnitCodeList = string.Empty;
        [DataMember]
        public string DefaultUnitConversionUnitCodeList
        {
            get { return _defaultUnitConversionUnitCodeList ?? string.Empty; }
            set { _defaultUnitConversionUnitCodeList = value; }
        }

        private bool? _enableUnitConversionOnlyForUnitCodes = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_UNIT_CONVERSION_FOR_UNIT_CODES;
        [DataMember]
        public bool? EnableUnitConversionOnlyForUnitCodes
        {
            get { return _enableUnitConversionOnlyForUnitCodes ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_UNIT_CONVERSION_FOR_UNIT_CODES; }
            set { _enableUnitConversionOnlyForUnitCodes = value; }
        }

        public InvoiceSection()
        {
            children = new List<InvoiceSection>();
        }

        [DataMember]
        public List<InvoiceSection> Children
        {
            get { return children; }
            set { children = value; }
        }

        public void AddChild(InvoiceSection section)
        {
            InvoiceSection sec = FindChildByType(section.GetType());
            if (sec != null)
            {
                children.Remove(section);
            }

            children.Add(section);
        }

        public InvoiceSection FindChildByType(Type type)
        {
            foreach (InvoiceSection sec in children)
            {
                if (sec == null)
                    continue;

                Type t = sec.GetType();
                if (t == type)
                    return sec;

                InvoiceSection result = sec.FindChildByType(type);
                if (result != null)
                    return result;
            }
            return null;
        }

        /// <summary>The first descendant of type <typeparamref name="T"/>; null when the template has none (guard the result).</summary>
        public T? FindChild<T>() where T: InvoiceSection
        {
            foreach (InvoiceSection sec in children)
            {
                if (sec == null)
                    continue;

                if(sec is T)
                    return sec as T;

                var result = sec.FindChild<T>();
                if (result != null)
                    return result;
            }

            return null;
        }

        /// <summary>
        /// Get the text value of a section
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <returns>If the sectio is not found, the return value is null</returns>
        public string GetChildText<T>() where T: InvoiceSection
        {
            var section = FindChild<T>();
            if (section != null)
                return section.Text;
            return null;
        }

        public virtual FindStringResult FindString(string text)
        {
            //return new DateStringFinder().FindText(text, "Date, Date:");
            return new FindStringResult()
            {
                 Found = false,
                 Text = text
            };
        }


        public virtual string ResolveKeyword(string text)
        {
            return "";
        }

        public virtual bool IsValid(string[]? except = null)
        {
            return true;
        }

        public bool IsMapped()
        {
            if (this.Region == null || this.Region.RectangleF == null || this.Region.RectangleF.IsEmpty) return false;
            return true;
        }

        public bool IsOCRSection()
        {
            if (OCRMode != null && OCRMode != 0)
            {
                return true;
            }
            else
            {
                if (Children != null && Children.Count() > 0)
                {
                    bool temp = false;

                    foreach (var child in Children)
                    {
                        temp = child.IsOCRSection();
                        if (temp)
                        {
                            break;
                        }
                    }

                    return temp;
                }
                else
                {
                    return false;
                }
            }
        }
    }

    public enum SectionDataFormat
    {
        Number,
        Word,
        Date,
        MultiWords,
        List,
        Table,
        Currency
    }

}
