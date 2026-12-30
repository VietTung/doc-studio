using DocumentExtraction.Pdf.Core;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocumentExtraction.Pdf.Common
{
    public class ApplicationConstant
    {   
        public static class DEFAULT_TAX_RATE
        {
            /// <summary>
            /// Australia
            /// </summary>
            public const int AUS = 10;
            /// <summary>
            /// Australia
            /// </summary>
            public const double AUS_PERCENTAGE = 0.1;
            /// <summary>
            /// New Zealand
            /// </summary>
            public const int NZL = 15;
            /// <summary>
            /// New Zealand
            /// </summary>
            public const double NZL_PERCENTAGE = 0.15;

            public const int WET = 29;
            public const double WET_MULTIPLY = 1.29;
            public const double WET_PERCENTAGE = 0.29;
            public const double WET_PLUS_GST = 41.9;

            public const int NORWAY_FOOD_RATE = 15;
            public const double NORWAY_FOOD_RATE_MULTIPLY = 1.15;
            public const double NORWAY_FOOD_RATE_PERCENTAGE = 0.15;
            public const int NORWAY_NORMAL_RATE = 25;
            public const double NORWAY_NORMAL_RATE_MULTIPLY = 1.25;
            public const double NORWAY_NORMAL_RATE_PERCENTAGE = 0.25;
        }

        public static class COUNTRY_CODES
        {
            public const string AUSTRALIA = "AUS";
            public const string NEWZEALAND = "NZL";
            public const string GERMANY = "DEU";
            public const string VIETNAM = "VN";
            public const string NORWAY = "NB";
        }

        public static class COUNTRY_CULTURE_INFO_CODES
        {
            public const string AUSTRALIA = "en-AU";
            public const string NEWZEALAND = "en-NZ";
            public const string GERMANY = "de-DE";
            public const string VIETNAM = "vi-VN";
            public const string NORWAY = "nb-NO";
        }

        public static readonly Dictionary<string, CultureInfo> COUNTRY_CULTURE_INFOS = new Dictionary<string, CultureInfo>() {
            { COUNTRY_CODES.AUSTRALIA, CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.AUSTRALIA) },
            { COUNTRY_CODES.NEWZEALAND, CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.NEWZEALAND) },
            { COUNTRY_CODES.GERMANY, CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.GERMANY) },
            { COUNTRY_CODES.VIETNAM, CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.VIETNAM) },
            { COUNTRY_CODES.NORWAY, CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.NORWAY) }
        };

        public static class DEFAULT_TEMPLATE
        {
            public const float OCR_SECTION_Y_OFFSET = -3.0f;
            public const int ROW_DETECTION_EMPTY_AREA_LIMIT_MIN = 25;
            public const int ROW_DETECTION_EMPTY_AREA_LIMIT = 100;
            public const float ROW_DETECTION_FONT_SIZE_RATIO_MIN = 0.5f;
            public const float ROW_DETECTION_FONT_SIZE_RATIO = 0.75f;
            public const float ROW_DETECTION_ROW_HEIGHT_OFFSET_MIN = -10.0f;
            public const float ROW_DETECTION_ROW_HEIGHT_OFFSET = 0.0f;
            public const int ROW_DETECTION_UNIT_PRECISION = 2;
            public const int INVOICE_DECIMAL_POINT = 3;
            public const bool ENABLE_ROW_DETECTION_BY_FONT_SIZE = true;
            public const bool ENABLE_PREVIOUS_ROW_DUPLICATION_CHECKING = true;
            public const bool ENABLE_ADDITIONAL_FEE_TO_LINE_ITEM_CHECKING = false;
            public const bool ENABLE_UNIT_CONVERSION_FOR_UNIT_CODES = false;
            public const bool ENABLE_SPLIT_ITEM_DESC = false;
            public const bool ENABLE_APPLY_NEXTLINE_DICOUNT = false;
            public const bool ENABLE_DISCOUNTED_UNIT_PRICE = false;
            public const bool ALLOW_ZERO_LINE_ITEM = false;
            public const bool ENABLE_SHRINK_SPACES = false;
            public const bool ENABLE_ADJUST_AXIS_X = false;
            public const int OCR_MODE = 0;
            public const float OCR_RESOLUTION = 300;
            public const bool ENABLE_FIX_DISTORTED_NUMBERS = false;
            public const bool ENABLE_EXTRACTION_IGNORE_MARGINS = false;
            public const bool ENABLE_WET_ITEMS_ALLOCATION = false;
            public const bool ENABLE_READ_TEXT_FROM = false;
            public const int READ_TEXT_FROM_CURRENT_LINE = (int)TemplateConfigReadTextFrom.CurrentLine;
            public const bool ENABLE_READ_TEXT_FROM_CURRENT_LINE = true;
            public const bool ENABLE_READ_TEXT_FROM_NEXT_LINE = false;
            public const bool ENABLE_READ_TEXT_FROM_PREVIOUS_LINE = false;
            public const bool ENABLE_MERGE_OPTION_SINGLE_SPACE = false;
            public const bool ENABLE_MERGE_OPTION_CHECK_DUPLICATE = true;
            public const int READ_TEXT_FROM_LOOKUP_MAX_LINE = 1;
            public const bool ENABLE_READ_TEXT_FROM_LOOKUP_STOP_IF_EMPTY = false;
            public const bool ENABLE_AUTO_DETECT_DETAILS_TABLE = true;
            public const bool ENABLE_ENSURE_OCR_DECIMAL_NUMBER = false;
            public const bool ENABLE_OCR_NUMBER_OPTIONS = false;
            public const int SECTION_DECIMAL_POINT = 3;
            public const int SECTION_TAX_DECIMAL_POINT = 2;
            public const bool ENABLE_SECTION_DECIMAL_POINT = false;
            public const bool ENABLE_REMOVE_NEWLINE_CODE_OPTION = false;
            public const bool ENABLE_REMOVE_NEWLINE_CODE = false;
            public const bool ENABLE_FOLLOWING_MONTH_DUE_DATE_OPTION = false;
            public const bool ENABLE_FOLLOWING_MONTH_DUE_DATE = false;
            public const bool ENABLE_TAX_TYPE_OPTION = false;
            public const bool ENABLE_TAX_TYPE_NO_TAX = true;
            public const bool ENABLE_TAX_TYPE_TAX_EXCLUSIVE = false;
            public const bool ENABLE_TAX_TYPE_TAX_INCLUSIVE = false;
            public const bool REGEX_OPTION_RIGHT_TO_LEFT = true;
            public const bool REGEX_OPTION_IGNORE_CASE = true;
            public const bool ENABLE_PRESERVE_TEXT_FORMAT_OPTION = false;
            public const bool ENABLE_PRESERVE_TEXT_FORMAT = false;
            public const bool ENABLE_TOTAL_DISCOUNT_TO_LINE_ITEMS_ALLOCATION = false;
            public const bool ENABLE_UNIT_CONVERSION_OPTION = false;
            public const bool ENABLE_UNIT_CONVERSION_NO_CONVERSION = true;
            public const bool ENABLE_UNIT_CONVERSION_TO_BOTTLE = false;
            public const bool ENABLE_UNIT_CONVERSION_TO_CASE = false;
            public const int DEFAULT_UNIT_CONVERSION_SIZE = 12;
            public const int DEFAULT_UNIT_CONVERSION_QUANTITY_PRECISION = 1;
            public const int DEFAULT_UNIT_CONVERSION_IF_QUANTITY_MORE_THAN = 0;
            public const string DEFAULT_TEXT_REPLACEMENT = null;
        }

        public static string SERVER_DB_EXPIRED = "Database is expired";

        public static string SERVER_NO_ABN = "Supplier ABN can not be null";

        public static string DUPLICATE_DOCUMENT_NUMBER = "Duplicated Invoice Number";

        public static string DUPLICATE_CREDIT_DOCUMENT_NUMBER = "Duplicated Credit Note Number";

        public static string NON_TAXABLE_KEYWORD_DECLARATION = "{{NOTAX}}";

        public static readonly string[] NON_TAX_KEYWORD = { "no gst", "nogst", "gst free", "gstfree", "fre" };

        public static readonly string[] TAX_KEYWORD = { "gst", "y", "*", "x", "gw", "gwi", "t", "tax", "#", "wine tax", "wg", "wc", "%", "wet", "wet&gst", "gwc", "wet &", "wet&", "10%", "15%", "gst&wet" }; // some suppliers mark taxable lines with "%"

        public static readonly string[] WET_TAX_KEYWORD = { "gw", "gwi", "wine tax", "wg", "wc", "wet", "wet&gst", "gwc", "wet &", "wet&", "41.9%", "48.35%", "gst&wet" };

        public static readonly string[] FREIGHT_KEYWORD = { "freight", "delivery", "deliveries", "fuel", "ship" };

        public static readonly string[] UNIT_KEYWORD = { "tray", "kg", "box", "bunch", "bulk", "bag", "each" };

        public static readonly string[] ROUNDING_ITEM_KEYWORDS = { "invoicerounding", "rounding" };

        public static readonly char[] TRIMMING_INVOICE_NO_CHARS = { ' ', '|', '*', ',', '.', ':', '#', ';', '/', '\\', '@', '!', '&', '%', '$' };

        public static readonly char[] KEYWORD_SEPARATORS = { ';', ',' };

        public static readonly Dictionary<string, string> OCR_DISTORTED_NUMBERS = new Dictionary<string, string>() {
            { "s", "5" },
            { "o", "0" },
            { "l", "1" },
            { "i", "1" },
        };

        public static readonly Dictionary<string, Dictionary<string, int>> COUNTRY_SPECIAL_TAX_RATES = new Dictionary<string, Dictionary<string, int>>() {
            { 
                COUNTRY_CODES.NORWAY, new Dictionary<string, int>() {
                    { "25%", DEFAULT_TAX_RATE.NORWAY_NORMAL_RATE },
                    { "25.00%", DEFAULT_TAX_RATE.NORWAY_NORMAL_RATE },
                    { "25,00%", DEFAULT_TAX_RATE.NORWAY_NORMAL_RATE }
                }
            }
        };

        public static class REGEX_PATTERN
        {
            // Number Patterns
            public static string UNIT_IN_CURRENCY = @"(?!\s?(L|ML|KG|LUC))";
            public static string UNIT_IN_CURRENCY_NO_SPACE = @"(?!(L|ML|KG|LUC))";
            public static string CURRENCY = @"\-?\$?(\d*\,)*\d+\.{1}\d*";
            public static string CURRENCY_BRACKET_NEGATIVE = @"[\-|\(]?\$?(\d*\,)*\d+\.{1}\d*[\)]?";
            public static string CURRENCY_BACK_BRACKET_NEGATIVE = @"[\-\(]?\$?(\d*\,)*\d+\.{1}\d*[\-|\)]?";
            public static string CURRENCY_DIGIT_BRACKET_NEGATIVE_WITH_SIGN = @"[\-?\(]?\$\-?(\d*\,)*\d+\.{1}\d+[\)]?";
            public static string CURRENCY_BACK_BRACKET_NEGATIVE_NO_LEADING_ZERO = @"[\-\(]?\$?(\d*\,)*\d*\.{1}\d*[\-|\)]?";
            public static string CURRENCY_2_DIGIT = @"\-?\$?(\d*\,)*\d+\.{1}\d{2,}";
            public static string CURRENCY_2_DIGIT_BRACKET_NEGATIVE = @"[\-?\(]?\$?(\d*\,)*\d+\.{1}\d{2,}[\)]?";
            public static string CURRENCY_2_DIGIT_BRACKET_NEGATIVE_NO_LEADING_ZERO = @"[\-?\(]?\$?(\d*\,)*\d*\.{1}\d{2,}[\)]?";
            public static string CURRENCY_2_DIGIT_BACK_BRACKET_NEGATIVE = @"[\-\(]?\$?(\d*\,)*\d+\.{1}\d{2,}[\-|\)]?";
            public static string CURRENCY_2_DIGIT_BACK_BRACKET_NEGATIVE_NO_LEADING_ZERO = @"[\-\(]?\$?(\d*\,)*\d*\.{1}\d{2,}[\-|\)]?";
            public static string CURRENCY_2_DIGIT_BRACKET_NEGATIVE_WITH_SIGN = @"[\-?\(]?\$\-?(\d*\,)*\d+\.{1}\d{2,}[\)]?";
            public static string CURRENCY_2_DIGIT_BRACKET_NEGATIVE_WITH_SIGN_NO_LEADING_ZERO = @"[\-?\(]?\$(\d*\,)*\d*\.{1}\d{2,}[\)]?";
            public static string CURRENCY_2_DIGIT_BRACKET_NEGATIVE_NO_UNIT_SUFFIX = CURRENCY_2_DIGIT_BRACKET_NEGATIVE + UNIT_IN_CURRENCY;
            public static string CURRENCY_2_DIGIT_BRACKET_NEGATIVE_NO_UNIT_SUFFIX_NO_SPACE = CURRENCY_2_DIGIT_BRACKET_NEGATIVE + UNIT_IN_CURRENCY_NO_SPACE;
            public static string CURRENCY_2_DIGIT_BRACKET_NEGATIVE_NO_UNIT_SUFFIX_NO_LEADING_ZERO = CURRENCY_2_DIGIT_BRACKET_NEGATIVE_NO_LEADING_ZERO + UNIT_IN_CURRENCY;
            public static string CURRENCY_2_DIGIT_BACK_CR_BRACKET_NEGATIVE = @"(?:\-|\(|CR)?\$?(\d*\,)*\d+\.{1}\d{2,}(?:\-|\)|CR)?";

            public static string NUMBER = @"\-?(\d*\,)*\d+(\.{1}\d+)?";
            public static string NUMBER_WITH_UNIT = @"(?:\-?(\d*\,)*\d+(\.{1}\d+)?(L|ML|KG|LUC))";
            public static string NUMBER_BRACKET_NEGATIVE = @"[\-?\(]?\$?(?:\d*\,)*\d+(?:\.{1}\d+)?[\)]?";
            public static string NUMBER_BACK_BRACKET_NEGATIVE = @"[\-?\(]?\$?(?:\d*\,)*\d+(?:\.{1}\d+)?[\-|\)]?";
            public static string NUMBER_NO_NEGATIVE = @"(\d*\,)*\d+(\.{1}\d+)?";
            public static string NUMBER_ALLOW_DECIMAL_ONLY = @"(\-?\.{1}\d+)|(\-?(\d*\,)*\d+(\.{1}\d+)?)";
            public static string NUMBER_BRACKET_NEGATIVE_NO_LEADING_ZERO = @"[\-?\(]?\$?(?:\d*\,)*\d*(?:\.{1}\d+)?[\)]?";
            public static string NUMBER_SHORT_FORMAT = @"-?([1-9],?)\d+(.\d+)";

            public static string REVERSE_FORMAT_NUMBER = @"\-?(\d*\.)*\d+(\,{1}\d+)?";

            public static string IS_NEGATIVE_NUMBER = @"\(\s?\S+\s?\)|\-\s?\S+|\S+\s?\-|\−\s?\S+|\S+\s?\−|credit\s?\$?\S+|\S+\s?cr";
            public static string IS_NEGATIVE_NUMBER_WITH_CREDIT = @"CR\d+|\d+CR";

            public static string NUMBER_WRONG_FORMAT = @"^\-?(\d*\.)*\d+(\,{1}\d+)?$";

            // Date Patterns
            public static string DATE = @"\d{1,2}(?:\/|\-|\s|\.)(?:\d{1,2}|\S{3})(?:\/|\-|\s|\.)(?:\d{2}){1,2}"; // can match formats e.g. 30/1/18, 30-1-2015, 2 12 2018, 30-Oct-18, 30 Oct 18
            public static string DATE_YEAR_MONTH_DAY = @"(?:\d{2}){1,2}(?:\/|\-|\s|\.)(?:\d{1,2}|\S{3})(?:\/|\-|\s|\.)\d{1,2}"; // can match formats e.g. 18/1/30, 2015-1-30, 2018 12 2
            public static string DATE_IN_SHORT = @"\d{1,2}[\s\W]?(Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Sept|Oct|Nov|Dec)[\s\W]?(?:\d{2}){1,2}";
            public static string DATE_IN_FULL = @"\d{1,2}[\s\W]?(January|February|March|April|May|June|July|August|September|October|November|December)[\s\W]?(?:\d{2}){1,2}";
            public static string DATE_NUMERIC_YEAR_MONTH_NO_DAY = @"\d{6}";
            public static string DATE_SHORTMONTH_DAY_YEAR = @"(Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Sept|Oct|Nov|Dec)[\s\W]?\d{1,2}\,?[\s\W]?(?:\d{2}){1,2}";

            // DueDate Patterns
            public static string DUE_DATE = @"(?:Net|Day)+[\s\W]?\d{1,2}|\d{1,2}[\s\W]?(?:Net|Day)+|\d{1,2}";
            public static string DUE_DATE_DAY_AMOUNT = @"\d{1,2}";

            // DocumentNumber Patterns
            public static string DOC_NUMBER_INVOICE = @"(?:\w*[\-\/]?)+(?:INVOICE|INV|IN)+\S(?:\d+\S*)";
            public static string DOC_NUMBER_CREDIT = @"(?:\w*[\-\/]?)+(?:CREDIT|CRE|CR|CN)+\S(?:\d+\S*)";
            public static string DOC_NUMBER_ANY_PREFIX = @"(?:\w*[\-\/])+(?:\S*\d+\S*)+";
            public static string DOC_NUMBER = @"(?:\S*\d+\S*)+";
            public static string DOC_NUMBER_ONLY_DIGITS = @"\d+";

            public static string ITEM_CODE_ONLY_PREFIX_NUMBER = @"^\d+";
            public static string ITEM_CODE_ANY_BEFORE = @".+(?=[:\,])";
            public static string ITEM_DESCRIPTION_NO_PREFIX_NUMBER = @"(?!\d+).+";
            public static string ITEM_DESCRIPTION_ANY_AFTER = @"(?<=[:\,]).+";

            public static string TEXT_CAMEL = @"((?<=[a-z])[A-Z]|[A-Z](?=[a-z]))";

            public static string DISCOUNT_PERCENTAGE = @"\d+(?:\.\d+)?%";

            public static string SINGLE_DOT = @"\.";

            public static string HTML_SCRIPT_TAG = @"<script\b[^<]*(?:(?!<\/script>)<[^<]*)*<\/script>";
            public static string HTML_LINK_TAG = @"(?<!--)<link\b[^<]*>";
            public static string HTML_HREF_IN_A_TAG = @"(<a[^>]*href="")[^""]*(""[^>]*>)"; // <a[^>]*href=""\K[^""]* => .NET does not support \K

            public static string KEY_VALUE_RELATIVE_SECTION = @"(?<=RELATIVE_SECTION:)\w+(?=;)";

            public static string REPLACING_VALUE_FORMAT = "{{.*}}";
            public static string REPLACING_VALUE = "(?<={{).+(?=}})";

            public static string RECEIPT_DEFAULT_LINE_TOTAL = CURRENCY_2_DIGIT_BRACKET_NEGATIVE + "$";
            public static string RECEIPT_DEFAULT_QTY = @"(?<=Qty)\s*" + NUMBER;
            public static string RECEIPT_DEFAULT_UNIT_PRICE = @"(?<=@)\s?" + CURRENCY_2_DIGIT;

            public static string GetNegativeNumberPattern(double number)
            {
                string pattern = @"\(\s?\$?\s?{0}\s?\)|\(\s?{0}\s?\$?\s?\)|\-\s?\$?\s?{0}|\-\s?{0}\s?\$?|\$?\s?{0}\s?\-|{0}\s?\$?\s?\-|credit\s?\$?{0}|{0}\s?cr";
                return String.Format(pattern, number);
            }

            public static string GetNegativeNumberPattern(string numberText)
            {
                string pattern = @"\(\s?\$?\s?{0}\s?\)|\(\s?{0}\s?\$?\s?\)|\-\s?\$?\s?{0}|\-\s?{0}\s?\$?|\$?\s?{0}\s?\-|{0}\s?\$?\s?\-|credit\s?\$?{0}|{0}\s?cr";
                return String.Format(pattern, numberText);
            }

            public static string GetInlineImagePattern(string contentId)
            {
                string pattern = @"(?<=&quot;)cid:{0}.*?(?=&quot;)";
                return String.Format(pattern, System.Text.RegularExpressions.Regex.Escape(contentId));
            }
        }

        public static class STATEMENT
        {
            public static readonly string[] PAYMENT_KEYWORDS = { "payment", "pmt", "pay", "rcpt", "receipt", "eft" };
        }

        public static class INVOICE
        {
            public static readonly string[] WET_ITEM_KEYWORDS = { "Wine Equalisation Tax", "Wine Equalis", "WET", "29%" };
            public static readonly string[] FREIGHT_ITEM_KEYWORDS = { "Shipping", "Delivery", "Freight" };
        }


        public static readonly string[] UNEXPECTED_ATTACHMENT_NAMES = {
            "how to read"
        };

        public static class AI_REQUEST_STATUS
        {
            public const int REQUEST_UNPROCESSED = 1;
            public const int REQUEST_PROCESSING = 2;
            public const int REQUEST_PROCESSED = 3;
        }
        public static class AI_RESPONSE_STATUS
        {

            public const int RESPONSE_STATUS_INITIAL = 1;
            public const int RESPONSE_SUCCEED = 1;
            public const int RESPONSE_FAILED = 2;
        }

        public static int ROUNDING_LIMIT = 1;

        public static int AUTO_ROUNDING_TIMEOUT = 10;

        public static int DUE_DATE_AMOUNT_LIMIT = 60;

        public static int LINE_ITEM_QUANTITY_LIMIT = 10000;

        public static int ROW_EXTRACTION_FAILED_COUNT_LIMIT_MIN = 100;

        public static int DEFAULT_INVOICE_FILE_QUEUE_PRIORITY = 0;

        public static int GET_MESSAGE_TIMEOUT_MIN = 10;
        public static int GET_MESSAGE_TIMEOUT_MAX = 300;

        public static class InvoiceAttachmentFilterTypeId
        {
            public const int EmailSubject = 1;
            public const int EmailContent = 2;
            public const int FileName = 3;
        }

        public static class INVOICE_DOC_TYPE
        {
            public const string INVOICE = "INVOICE";
            public const string CREDIT_NOTE = "CREDIT_NOTE";
            public const string STATEMENT = "STATEMENT";
            public const string IMAGE = "IMAGE";
        }

        public static class INVOICE_FILE_SOURCE
        {
            public const string EMAIL_ENGINE = "CheckingEmailEngine";
            public const string FILE_UPLOAD = "APIUpload";
        }

        public static class INVOICE_FILE_STATUS
        {
            public const int V3_UPLOADED = -1; //V3Uploaded
            public const int V3_PROCESSED = -2; //V3Processed
            public const int V1_IN_QUEUE = 0;
            public const int V1_PROCESSED = 1;
            public const int V1_SENT_FAILED = 8;
            public const int V1_SENT = 9;
            public const int V1_EXTRACT_FAILED = 5;
            public const int V1_SEND_QUEUED = 14;
            public const int V1_FAILED_EXPIRED = 15;
            public const int V1_FAILED_DUPLICATED = 16;
            public const int V1_FAILED_IMAGE = 17;
            public const int V2_UPLOADED = 20;
            public const int V2_IN_QUEUE_EXTRACTION = 21;
            public const int V2_BEING_EXTRACTED = 22;
            public const int V2_FAILED_EXTRACTION = 23;
            public const int V2_EXTRACTED = 24;
            public const int V2_IN_QUEUE_SEND = 25;
            public const int V2_FAILED_IN_QUEUE_SEND = 26;
            public const int V2_BEING_SENT = 27;
            public const int V2_FAILED_SEND = 28;
            public const int V2_SENT = 29;
            public const int V2_IGNORED = 30;
            public const int V2_FORCE_SEND = 31; //V2ForceSend
            public const int V2_FAILED_EXPIRED = 32; //V2FailedExpired
            public const int V2_FAILED_DUPLICATE = 33; //V2FailedDuplicate
            public const int V2_FAILED_IMAGE = 34;//V2FailedImage
            public const int V2_NO_ABN = 35;
        }

        public enum INVOICE_FILE_STATUS_NAME
        {
            Queued = INVOICE_FILE_STATUS.V1_IN_QUEUE,
            Processed = INVOICE_FILE_STATUS.V1_PROCESSED,
            V1Sent = INVOICE_FILE_STATUS.V1_SENT,
            V1SendQueued = INVOICE_FILE_STATUS.V1_SEND_QUEUED,
            V1FailedExpired = INVOICE_FILE_STATUS.V1_FAILED_EXPIRED,
            Uploaded = INVOICE_FILE_STATUS.V2_UPLOADED,
            ExtractionQueued = INVOICE_FILE_STATUS.V2_IN_QUEUE_EXTRACTION,
            Extracting = INVOICE_FILE_STATUS.V2_BEING_EXTRACTED,
            ExtractionFailed = INVOICE_FILE_STATUS.V2_FAILED_EXTRACTION,
            Extracted = INVOICE_FILE_STATUS.V2_EXTRACTED,
            SendQueued = INVOICE_FILE_STATUS.V2_IN_QUEUE_SEND,
            SendQueueingFailed = INVOICE_FILE_STATUS.V2_FAILED_IN_QUEUE_SEND,
            Sending = INVOICE_FILE_STATUS.V2_BEING_SENT,
            SendFailed = INVOICE_FILE_STATUS.V2_FAILED_SEND,
            Sent = INVOICE_FILE_STATUS.V2_SENT,
            V2ForceSend = INVOICE_FILE_STATUS.V2_FORCE_SEND,
            V2FailedExpired = INVOICE_FILE_STATUS.V2_FAILED_EXPIRED,
            V2FailedDuplicate = INVOICE_FILE_STATUS.V2_FAILED_DUPLICATE,
            V2FailedImage = INVOICE_FILE_STATUS.V2_FAILED_IMAGE,
            V2NoABN = INVOICE_FILE_STATUS.V2_NO_ABN

        }

        public static List<int> PROCESSED_FILE_STATUS_V2_LIST = new List<int>()
        {
            INVOICE_FILE_STATUS.V2_UPLOADED,
            INVOICE_FILE_STATUS.V2_IN_QUEUE_EXTRACTION,
            INVOICE_FILE_STATUS.V2_BEING_EXTRACTED,
            INVOICE_FILE_STATUS.V2_FAILED_EXTRACTION,
            INVOICE_FILE_STATUS.V2_EXTRACTED,
            INVOICE_FILE_STATUS.V2_IN_QUEUE_SEND,
            INVOICE_FILE_STATUS.V2_FAILED_IN_QUEUE_SEND,
            INVOICE_FILE_STATUS.V2_BEING_SENT,
            INVOICE_FILE_STATUS.V2_FAILED_SEND,
            INVOICE_FILE_STATUS.V2_SENT,
            INVOICE_FILE_STATUS.V2_FORCE_SEND,
            INVOICE_FILE_STATUS.V2_FAILED_EXPIRED,
            INVOICE_FILE_STATUS.V2_FAILED_DUPLICATE,
            INVOICE_FILE_STATUS.V2_FAILED_IMAGE,
            INVOICE_FILE_STATUS.V2_NO_ABN
        };

        public static class EMAIL_PROCESS_STATUS
        {
            public const int EMAIL_UNPROCESSED = 0;
            public const int EMAIL_NOMAILBOX = 1;
            public const int EMAIL_SENT = 2;
            public const int EMAIL_SEND_FAILED = 3;
            public const int EMAIL_SENDING = 4;
        }

        public static class INVOICE_DATA_EXTRACTION_FIELD
        {
            public const string INVOICE_NUMBER = "InvoiceId";
            public const string INVOICE_DATE = "InvoiceDate";
            public const string INVOICE_SUPPLIER_NAME = "VendorName";
            public const string INVOICE_SUPPLIER_ABN = "VendorTaxId";
            public const string INVOICE_ORDER_REF_NUMBER = "PurchaseOrder";
            public const string INVOICE_PROMISED_DATE = "DueDate";
            public const string INVOICE_TOTAL_TAX = "TotalTax";
            public const string INVOICE_SUBTOTAL = "SubTotal";
            public const string INVOICE_TOTAL_AMOUNT = "InvoiceTotal";
            public const string INVOICE_ITEMS = "Items";
            public const string INVOICE_ITEM_NUMBER = "ProductCode";
            public const string INVOICE_ITEM_DESC = "Description";
            public const string INVOICE_ITEM_UNIT = "Unit";
            public const string INVOICE_ITEM_QTY = "Quantity";
            public const string INVOICE_ITEM_TAX_EXC_UNITPRICE = "UnitPrice";
            public const string INVOICE_ITEM_TAX_INC_UNITPRICE = "UnitPrice";
            public const string INVOICE_ITEM_TAX_AMOUNT = "Tax";
            public const string INVOICE_ITEM_TAX_RATE = "TaxRate";
            public const string INVOICE_ITEM_TAX_EXC_TOTAL = "Amount";
            public const string INVOICE_ITEM_TAX_INC_TOTAL = "Amount";
            public const string ITEM_SUBTOTAL = "Amount";

            public const string RECEIPT_NUMBER = "NO_NUMBER";
            public const string RECEIPT_DATE = "TransactionDate";
            public const string RECEIPT_TIME = "TransactionTime";
            public const string RECEIPT_SUPPLIER_NAME = "MerchantName";
            public const string RECEIPT_SUPPLIER_ABN = "NO_ABN";
            public const string RECEIPT_SUPPLIER_PHONE = "MerchantPhoneNumber";
            public const string RECEIPT_TOTAL_TAX = "TaxDetails";
            public const string RECEIPT_TOTAL_TAX_AMOUNT = "Amount";
            public const string RECEIPT_SUBTOTAL = "Subtotal";
            public const string RECEIPT_TOTAL_AMOUNT = "Total";
            public const string RECEIPT_ITEMS = "Items";
            public const string RECEIPT_ITEM_DESC = "Description";
            public const string RECEIPT_ITEM_UNIT = "QuantityUnit";
            public const string RECEIPT_ITEM_QTY = "Quantity";
            public const string RECEIPT_ITEM_UNITPRICE = "Price";
            public const string RECEIPT_ITEM_SUBTOTAL = "TotalPrice";
        }

        public static class DOCUMENT_TYPE
        {
            public const string INVOICE = "INVOICE";
            public const string RECEIPT = "RECEIPT";
            public const string CREDIT_NOTE = "CREDIT_NOTE";
            public const string STATEMENT = "STATEMENT";
        }
    }
}
