using System.Globalization;
using System.Text.RegularExpressions;
using DocumentExtraction.Domain.Shared.Helpers;
using Microsoft.Extensions.Configuration;

namespace DocumentExtraction.Domain.Shared.Utilities.Library
{
    public static class ApplicationConstant
    {
        public static class DEFAULT_TAX_RATE
        {
            /// <summary>
            /// Australia
            /// </summary>
            public const int AUS = 10;
            public const double AUS_PERCENTAGE = 0.1;
            public const double GST_MULTIPLY = 1.1;
            public const int WET = 29;
            public const double WET_MULTIPLY = 1.29;
            public const double WET_PERCENTAGE = 0.29;
            public const double WET_PLUS_GST = 41.9;
            /// <summary>
            /// New Zealand
            /// </summary>
            public const int NZL = 15;
            public const double NZL_PERCENTAGE = 0.15;

            /// <summary>
            /// Germany
            /// </summary>
            public const double DEU = 19;           //Standard rate
            public const double DEU_SPECIAL = 7;    //Reduced rate based on customer and product type

            /// <summary>
            /// Vietnam
            /// </summary>
            public const double VNM = 10;           // 10% VAT
            public const double VNM_SPECIAL = 5;    // 5% VAT  


            /// <summary>
            /// Norway
            /// </summary>
            public const int NORWAY_FOOD_RATE = 15;
            public const double NORWAY_FOOD_RATE_MULTIPLY = 1.15;
            public const double NORWAY_FOOD_RATE_PERCENTAGE = 0.15;
            public const int NORWAY_NORMAL_RATE = 25;
            public const double NORWAY_NORMAL_RATE_MULTIPLY = 1.25;
            public const double NORWAY_NORMAL_RATE_PERCENTAGE = 0.25;

            /// <summary>
            /// Japan
            /// </summary>
            public const int JP = 10;               //general rate
            public const int JP_SPECIAL_RATE = 8;   //special rate for food and beverage

        }

        public static class INVOICE_DATA_SOURCE
        {
            public const byte V1 = 1;
            public const byte V2 = 2;
            public const byte VNext = 3;
        }

        public static class COUNTRY_CODES
        {
            public const string AUSTRALIA = "AUS";
            public const string NEWZEALAND = "NZL";
            public const string GERMANY = "DEU";
            public const string VIETNAM = "VN";
            public const string NORWAY = "NB";
            public const string JAPAN = "JP";
            /// <summary>A country with no rules of its own here: the tax rate must come with the invoice.</summary>
            public const string UNIVERSAL = "UNIVERSAL";
        }

        public static class COUNTRY_CULTURE_INFO_CODES
        {
            public const string AUSTRALIA = "en-AU";
            public const string NEWZEALAND = "en-NZ";
            public const string GERMANY = "de-DE";
            public const string VIETNAM = "vi-VN";
            public const string NORWAY = "nb-NO";
            public const string JAPAN = "ja-JP";
        }

        public static readonly Dictionary<string, CultureInfo> COUNTRY_CULTURE_INFOS = new Dictionary<string, CultureInfo>() {
            { COUNTRY_CODES.AUSTRALIA, CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.AUSTRALIA) },
            { COUNTRY_CODES.NEWZEALAND, CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.NEWZEALAND) },
            { COUNTRY_CODES.GERMANY, CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.GERMANY) },
            { COUNTRY_CODES.VIETNAM, CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.VIETNAM) },
            { COUNTRY_CODES.NORWAY, CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.NORWAY) },
            { COUNTRY_CODES.JAPAN, CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.JAPAN) }
        };

        public static readonly Dictionary<CultureInfo, double> DEFAULT_COUNTRY_TAX_RATE = new Dictionary<CultureInfo, double>() {
            { CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.AUSTRALIA), DEFAULT_TAX_RATE.AUS },
            { CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.NEWZEALAND), DEFAULT_TAX_RATE.NZL },
            { CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.GERMANY), DEFAULT_TAX_RATE.DEU },
            { CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.VIETNAM), DEFAULT_TAX_RATE.VNM },
            { CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.NORWAY), DEFAULT_TAX_RATE.NORWAY_NORMAL_RATE },
            { CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.JAPAN), DEFAULT_TAX_RATE.JP }
        };

        public static readonly Dictionary<CultureInfo, double?> SPECIAL_COUNTRY_TAX_RATE = new Dictionary<CultureInfo, double?>() {
            { CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.AUSTRALIA), DEFAULT_TAX_RATE.WET },
            { CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.NEWZEALAND), null },
            { CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.GERMANY), DEFAULT_TAX_RATE.DEU_SPECIAL },
            { CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.VIETNAM), DEFAULT_TAX_RATE.VNM_SPECIAL },
            { CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.NORWAY), DEFAULT_TAX_RATE.NORWAY_FOOD_RATE },
            { CultureInfo.GetCultureInfo(COUNTRY_CULTURE_INFO_CODES.JAPAN), DEFAULT_TAX_RATE.JP_SPECIAL_RATE }
        };

        public static RegexPattern[] NUM_REGEX = {
            new RegexPattern(RegexPatternType.Number, "Number", REGEX_PATTERN.NUMBER),
            new RegexPattern(RegexPatternType.Number, "Number with unit no decimal", REGEX_PATTERN.NUMBER_NO_DECIMAL),
            new RegexPattern(RegexPatternType.Number, "Number with unit no negative", REGEX_PATTERN.NUMBER_NO_NEGATIVE),
            new RegexPattern(RegexPatternType.Number, "Number with unit bracket negative no leading zero", REGEX_PATTERN.NUMBER_BRACKET_NEGATIVE_NO_LEADING_ZERO),
            new RegexPattern(RegexPatternType.Number, "Number with unit short format", REGEX_PATTERN.NUMBER_SHORT_FORMAT),

        };

        public static readonly string[] NON_TAX_KEYWORD = { "no gst", "nogst", "gst free", "gstfree", "fre", "n-t", "n", "f", "false" };

        public static readonly string[] TAX_KEYWORD = { "gst", "y", "*", "x", "gw", "gwi", "t", "tax", "#", "wine tax", "wg", "wc", "%", "wet", "wet&gst", "gwc", "wet &", "wet&", "10%", "15%", "gst&wet", "true" }; // some suppliers mark taxable lines with "%"

        public static readonly string[] WET_TAX_KEYWORD = { "gxw", "gw", "gwi", "wine tax", "wg", "wc", "wet", "wet&gst", "gwc", "wet &", "wet&", "41.9%", "48.35%", "gst&wet", "true" };

        public static readonly string[] FREIGHT_KEYWORD = { "freight", "delivery", "deliveries", "fuel", "ship" };

        public static readonly string[] UNIT_KEYWORD = { "tray", "kg", "box", "bunch", "bulk", "bag", "each" };

        public static readonly string[] ROUNDING_ITEM_KEYWORDS = { "invoicerounding", "rounding" };

        public static readonly char[] TRIMMING_INVOICE_NO_CHARS = { ' ', '|', '*', ',', '.', ':', '#', ';', '/', '\\', '@', '!', '&', '%', '$' };

        public static readonly char[] KEYWORD_SEPARATORS = { ';', ',' };

        public static readonly string[] FREIGHT_OR_FUEL_LEVY_KEYWORDS = { "fuel", "levy" };


        public static readonly Dictionary<string, Dictionary<string, int>> COUNTRY_SPECIAL_TAX_RATES = new Dictionary<string, Dictionary<string, int>>() {
            {
                COUNTRY_CODES.NORWAY, new Dictionary<string, int>() {
                    { "25%", DEFAULT_TAX_RATE.NORWAY_NORMAL_RATE },
                    { "25.00%", DEFAULT_TAX_RATE.NORWAY_NORMAL_RATE },
                    { "25,00%", DEFAULT_TAX_RATE.NORWAY_NORMAL_RATE }
                }
            }
        };

        public static readonly string[] INVOICE_DOC_TYPE_KEYWORDS = {
            "taxinvoice", "invoiceno", "invoicenumber", "invoice#", "invno", "invnumber", "inv#", "saleinvoice", "frominvoice"
            , "creditnote", "creditno", "creditnumber", "credit#", "creditmemo", "adjustmentnote", "invoicedate", "taxcredit"
            , "deliveryorder", "invoice"
        };
        public static readonly string[] STATEMENT_DOC_TYPE_KEYWORDS = {
            "statement", "remittance", "accountsummary"
        };

        public static readonly string[] UNKNOWN_DOC_TYPE_KEYWORDS =  {
            "deliverydocket", "deliverydkt", "deliveryslip", "pickupslip", "pickingnote", "pickingslip", "pickslip", "pickingsheet",
            "paymentreceipt", "visitreport", "servicereport", "detailreport", "confirmationoforder"
            , "salesconfirmation", "serviceagreement"
            , "orderacknowledgement", "safetyinformation", "orderconfirmation", "pricelist"
            , "customercontactinfoupdate"
            , "pricefile", "quotation", "salesorder", "deliveryadvice", "weightlistdetailed"
        };

        public const int DEFAULT_ROUNDING = 3;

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
            public static string NUMBER_NO_DECIMAL = @"\-?(\d*)*\d+";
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
            public static string HTML_CHARSET = @"charset\s*=\s*""?([^""\s;]+)""?";
            public static string BASE_64_MIMETYPE = @"([A-Za-z0-9!#$&^_.+-]+)/([A-Za-z0-9!#$&^_.+-]+)";

            public static string KEY_VALUE_RELATIVE_SECTION = @"(?<=RELATIVE_SECTION:)\w+(?=;)";

            public static string REPLACING_VALUE_FORMAT = "{{.*}}";
            public static string REPLACING_VALUE = "(?<={{).+(?=}})";

            public static string RECEIPT_DEFAULT_LINE_TOTAL = CURRENCY_2_DIGIT_BRACKET_NEGATIVE + "$";
            public static string RECEIPT_DEFAULT_QTY = @"(?<=Qty)\s*" + NUMBER;
            public static string RECEIPT_DEFAULT_UNIT_PRICE = @"(?<=@)\s?" + CURRENCY_2_DIGIT;
            public static string COMMON_SEPARATOR = @"[;,]";

            public static string WEIGHT_OR_VOLUME_SEPARATOR = @"(?<!\d)(\d+)\s*(?:[^A-Za-z0-9]|[xX])\s*(\d+(?:\.\d+)?)?\s*([A-Za-z]+)?";


            public static string GetQuantityFromWeightOrVolume(string weightOrVolume)
            {
                var match = Regex.Match(weightOrVolume, WEIGHT_OR_VOLUME_SEPARATOR, RegexOptions.IgnoreCase);
                if (!match.Success)
                {
                    return weightOrVolume;
                }
                return match.Groups[1].Value;
            }
            public static string GetNegativeNumberPattern(double number)
            {
                string pattern = @"\(\s?\$?\s?{0}\s?\)|\(\s?{0}\s?\$?\s?\)|\-\s?\$?\s?{0}|\-\s?{0}\s?\$?|\$?\s?{0}\s?\-|{0}\s?\$?\s?\-|credit\s?\$?{0}|{0}\s?cr";
                return string.Format(pattern, number);
            }

            public static string GetNegativeNumberPattern(string numberText)
            {
                string pattern = @"\(\s?\$?\s?{0}\s?\)|\(\s?{0}\s?\$?\s?\)|\-\s?\$?\s?{0}|\-\s?{0}\s?\$?|\$?\s?{0}\s?\-|{0}\s?\$?\s?\-|credit\s?\$?{0}|{0}\s?cr";
                return string.Format(pattern, numberText);
            }

            public static string GetInlineImagePattern(string contentId)
            {
                string pattern = @"(?<=&quot;)cid:{0}.*?(?=&quot;)";
                return string.Format(pattern, System.Text.RegularExpressions.Regex.Escape(contentId));
            }
        }

        public static class STATEMENT
        {
            public static readonly string[] PAYMENT_KEYWORDS = { "payment", "pmt", "pay", "rcpt", "receipt", "eft" };
        }

        //public static class INVOICE
        //{
        //    public static readonly string[] WET_ITEM_KEYWORDS = { "Wine Equalisation Tax", "Wine Equalis", "WET", "29%" };
        //    public static readonly string[] FREIGHT_ITEM_KEYWORDS = { "Shipping", "Delivery", "Freight" };
        //}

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
        }

        public static class HTTP_CLIENT
        {
            public const string CTB = "ctb";
            public const string AI_EXTRACTION = "aiextraction";
            public const string AZURE_FUNC = "azurefunc";
            public const string V1_API = "irv1api";
            public const string API = "api";
            public const string DEFAULT = "default";

            public static TimeSpan GetConfiguredTimeout(IConfiguration config, string clientName)
            {
                var section = config.GetSection("HttpClientDefaultTimeoutInSeconds");
                if (int.TryParse(section[clientName], out var specific))
                    return TimeSpan.FromSeconds(specific);
                if (int.TryParse(section[DEFAULT], out var fallback))
                    return TimeSpan.FromSeconds(fallback);
                return TimeSpan.FromSeconds(30);
            }
        }

        public static class INVOICE_FILE_SOURCE
        {
            public const string EMAIL_ENGINE = "CheckingEmailEngine";
            public const string FILE_UPLOAD = "APIUpload";
        }

        public static class INVOICE_FILE_STATUS
        {
            public const int V1_IN_QUEUE = 0;
            public const int V1_PROCESSED = 1;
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

        public static class INVOICE_DATA_EXTRACTION_CONFIG
        {
            public const string CONFIG_SERVICE_ENDPOINT = "AzureFormRecognizer_DataExtraction_ServiceEndpoint";
            public const string CONFIG_SERVICE_KEY = "AzureFormRecognizer_DataExtraction_ServiceKey";
            public const string CONFIG_KEYWORDS_DOCTYPE_CREDITNOTE = "Keywords_DocType_CreditNote";
            public const string CONFIG_KEYWORDS_FIELD_FREIGHT = "Keywords_Field_Freight";
            public const string CONFIG_KEYWORDS_FIELD_DISCOUNT = "Keywords_Field_Discount";
            public const string CONFIG_REGEX_NONE_WORD_CHAR = "Regex_NoneWordChar";
            public const string CONFIG_REGEX_NEW_LINE_CHAR = "Regex_NewLineChar";
            public const string CONFIG_REGEX_ABN = "Regex_ABN";
            public const string INVOICE_MODEL_ID = "prebuilt-invoice";
            public const string RECEIPT_MODEL_ID = "prebuilt-receipt";
            public const string RECEIPT_NUMBER_FORMAT = "yyyyMMddhhmmss";
            public const string CONFIG_TRAINING_STORAGE = "IRAzureTrainingStorage";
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
        }
        public enum ProcessedThrough
        {
            IRVLegacy = 0,
            IRVNext = 1
        }
        public static class DATATYPE
        {
            public const string INT = "int";
            public const string STRING = "string";
            public const string BOOL = "bool";
            public const string DOUBLE = "double";
            public const string FLOAT = "float";
            public const string DECIMAL = "decimal";
            public const string DATETIME = "DateTime";
            public const string LONG = "long";
            public const string SHORT = "short";
            public const string BYTE = "byte";
            public const string CHAR = "char";
            public const string UINT = "uint";
            public const string ULONG = "ulong";
            public const string USHORT = "ushort";
            public const string SBYTE = "sbyte";
            public const string GUID = "Guid";
            public const string OBJECT = "object";
            public const string DICT = "dictionary";
            public const string DICT_LIST = "dictionaryList";
            public const string TAX_TYPE = "taxType";
        }

        public enum FEE_TAX_TYPE : byte
        {
            UNDEFINED = 0,
            NOTAX = 1,
            EXCLUSIVE = 2,
            INCLUSIVE = 3
        }

        public enum OPERATION_CONDITION_TYPE : byte
        {
            EQUAL = 0,
            NOT_EQUAL = 1,
            GREATER_THAN = 2,
            GREATER_THAN_OR_EQUAL = 3,
            LESS_THAN = 4,
            LESS_THAN_OR_EQUAL = 5,
            CONTAINS = 6,
            NOT_CONTAINS = 7,
            PATTERN_MATCH = 8,
        }

        public static class ADDITIONAL_PARAMETER
        {
            public const string INVOICE_DECIMAL_POINT = "InvoiceDecimal";
            public const string QUANTITY_DECIMAL_POINT = "QuantityDecimal";
            public const string UNIT_PRICE_DECIMAL = "UnitPriceDecimal";
            public const string SUBTOTAL_ROUNDING = "SubTotalDecimal";
            public const string TAX_ROUNDING = "TaxDecimal";
            public const string BENCHMARK_VALUE = "BenchmarkValue";
            public const string REGEXREPLACE = "RegexReplace";
            public const string IS_REPLACING_VALUE = "IsReplacingValue";
            public const string REGEX = "Regex";
            public const string REGEXPATTERN = "RegexPattern";
            public const string IGNORE_CASE = "IgnoreCase";
            public const string RIGHT_TO_LEFT = "RightToLeft";
            public const string REPLACE_TEXT = "ReplaceText";
            public const string SECTION = "Section";
            public const string CONDITION = "Condition";
            public const string CONDITION_OPERATOR = "ConditionOperator";
            public const string CONDITION_VALUE = "ConditionValue";
            public const string BLACKLIST_ITEM = "BlacklistItems";
            public const string WHITELIST_ITEM = "WhitelistItems";
            public const string UNIT_AS_QTY = "UnitAsQty";
            public const string UNIT_SIZE_DEFAULT = "UnitSize";
            public const string OPERATION = "Operation";
            public const string FREIGHT_TAX_TYPE = "FreightTaxType";
            public const string SUPPLIER_NAME = "SupplierName";
            public const string SUPPLIER_ABN = "SupplierABN";
            public const string IS_DISCOUNT_PERCENTAGE = "IsDiscountPercentage";
            public const string MERGE_PRICE_DIFF_AS_DISCOUNT = "MergePriceDiffAsDiscount";
            public const string RECALCULATE_MERGED_UNIT_PRICE = "RecalculateMergedUnitPrice";
            public const string APPLY_TO_PREV_ITEM = "ApplyToPreviousItem";
            public const string REMOVE_FROM_LINE_ITEM = "RemoveFromLineItem";
            public const string LINE_ITEM_INDICATOR = "LineItemIndicator";
            public const string IS_CASE_BOTTLE = "IsCaseBottle";
            public const string CASE_BOTTLE_SEPARATOR = "CaseBottleSeparator";
            public const string DEFAULT_QUANTITY = "DefaultQuantity";
            public const string PRICE_DECIMAL_POINT = "PriceDecimal";
            public const string IS_DISCOUNT_IN_UNIT_PRICE = "IsDiscountInUnitPrice";
            public const string APPLY_TAX_TO_ADDITIONAL_FEES = "ApplyTaxToAdditionalFees";
            public const string APPLY_TAX_TO_FREIGHT = "ApplyTaxToFreight";
            public const string IS_DISCOUNT_INCLUDE_ADDITIONAL_FEE = "IsDiscountIncludeAdditionalFee";
            public const string APPLY_TAX_TO_ALL_ITEMS = "ApplyTaxToAllItems";
            public const string APPLY_SPECIAL_TAX_TO_ALL_ITEMS = "ApplySpecialTaxToAllItems";
            public const string APPLY_DISCOUNT_TO_ALL_ITEMS = "ApplyDiscountToAllItems";
            public const string DEFAULT_DISCOUNT_ALL_ITEMS = "DefaultDiscountAllItems";
            public const string TAX_INDICATOR = "TaxIndicator";
            public const string SPECIAL_TAX_INDICATOR = "SpecialTaxIndicator";
            public const string DISCOUNT_INDICATOR = "DiscountIndicator";
            public const string DISCOUNT_SYMBOL = "DiscountSymbol";
            public const string DEFAULT_DISCOUNT_PER_ITEM = "DefaultDiscountPerItem";
            public const string FREIGHT_AS_LINE_ITEM = "FreightAsLineItem";
            public const string ADDITIONAL_FEE_AS_LINE_ITEM = "AdditionalFeeAsLineItem";
            public const string LINE_ITEM_KEYWORDS = "LineItemKeywords";
            public const string LINE_ITEM_TAX_TYPE = "LineItemTaxType";
            public const string ADD_DISCOUNT_TO_UNITPRICE = "AddDiscountToUnitPrice";
            public const string ADDITIONAL_FEE_TAX_TYPE = "AdditionalFeeTaxType";
            public const string ADD_LINE_ITEM_ADDITIONAL_FEE_TO_UNIT_PRICE = "AddLineItemAdditionalFeeToUnitPrice";
            public const string FREIGHT_IN_LAST_LINE_ITEM = "FreightInLastLineItem";
            public const string LINE_ITEM_DISCOUNT_AS_FINAL_UNIT_PRICE = "LineItemDiscountAsFinalUnitPrice";
            public const string EXCLUDE_FROM_CALCULATION_IF_LINE_TOTAL_IS_ZERO = "ExcludeFromCalculationIfLineTotalIsZero";
            public const string FETCH_DISCOUNT_PER_LINE_ITEM_USING_INVOICE_TOTAL_AND_DISCOUNT = "FetchDiscountPerLineItemUsingInvoiceTotalAndDiscount";
            public const string EXCLUDE_SPECIAL_TAX_IN_LINE_ITEMS = "ExcludeSpecialTaxInLineItems";
            public const string CALCULATE_UNIT_PRICE_FROM_LINE_TOTAL_AND_QUANTITY = "CalculateUnitPriceFromLineTotalAndQuantity";
            public const string CALCULATE_QUANTITY_FROM_LINE_TOTAL_AND_UNIT_PRICE = "CalculateQuantityFromLineTotalAndUnitPrice";
            public const string LINE_ITEM_WITH_JUST_LINE_TOTAL = "LineItemWithJustLineTotal";
            public const string LINE_ITEM_WITH_JUST_LINE_TOTAL_AND_TAX_INCLUDED = "LineItemWithJustLineTotalAndTaxIncluded";
            public const string IS_LINE_TOTAL_TAX_EXCLUSIVE = "IsLineTotalTaxExclusive";
            public const string IS_LINE_ITEM_UNIT_PRICE_TAX_INCLUSIVE = "IsLineItemUnitPriceTaxInclusive";
            public const string IS_LINE_ITEM_UNIT_PRICE_SPECIAL_TAX_INCLUSIVE = "IsLineItemUnitPriceSpecialTaxInclusive";
        }


        public static readonly Dictionary<string, string> ADDITIONAL_PARAM_TYPE = new Dictionary<string, string>
        {
            { ADDITIONAL_PARAMETER.QUANTITY_DECIMAL_POINT, DATATYPE.INT },
            { ADDITIONAL_PARAMETER.UNIT_PRICE_DECIMAL, DATATYPE.INT },
            { ADDITIONAL_PARAMETER.SUBTOTAL_ROUNDING, DATATYPE.INT },
            { ADDITIONAL_PARAMETER.TAX_ROUNDING, DATATYPE.INT },
            { ADDITIONAL_PARAMETER.BENCHMARK_VALUE, DATATYPE.DOUBLE },
            { ADDITIONAL_PARAMETER.REGEX, DATATYPE.DICT},
            { ADDITIONAL_PARAMETER.REGEXPATTERN, DATATYPE.STRING },
            { ADDITIONAL_PARAMETER.IGNORE_CASE, DATATYPE.BOOL },
            { ADDITIONAL_PARAMETER.RIGHT_TO_LEFT, DATATYPE.BOOL },
            { ADDITIONAL_PARAMETER.REPLACE_TEXT, DATATYPE.STRING },
            { ADDITIONAL_PARAMETER.CONDITION, DATATYPE.DICT },
            { ADDITIONAL_PARAMETER.BLACKLIST_ITEM, DATATYPE.STRING },
            { ADDITIONAL_PARAMETER.WHITELIST_ITEM, DATATYPE.STRING },
            { ADDITIONAL_PARAMETER.UNIT_AS_QTY, DATATYPE.STRING },
            { ADDITIONAL_PARAMETER.UNIT_SIZE_DEFAULT, DATATYPE.DOUBLE },
            { ADDITIONAL_PARAMETER.OPERATION, DATATYPE.STRING },
            { ADDITIONAL_PARAMETER.FREIGHT_TAX_TYPE, DATATYPE.BYTE },
            { ADDITIONAL_PARAMETER.REGEXREPLACE, DATATYPE.DICT_LIST },
            { ADDITIONAL_PARAMETER.SECTION, DATATYPE.STRING },
            { ADDITIONAL_PARAMETER.SUPPLIER_ABN, DATATYPE.STRING },
            { ADDITIONAL_PARAMETER.SUPPLIER_NAME, DATATYPE.STRING },
            { ADDITIONAL_PARAMETER.IS_DISCOUNT_PERCENTAGE, DATATYPE.BOOL },
            { ADDITIONAL_PARAMETER.INVOICE_DECIMAL_POINT, DATATYPE.INT   },
            { ADDITIONAL_PARAMETER.MERGE_PRICE_DIFF_AS_DISCOUNT, DATATYPE.BOOL },
            { ADDITIONAL_PARAMETER.RECALCULATE_MERGED_UNIT_PRICE, DATATYPE.BOOL },
            { ADDITIONAL_PARAMETER.APPLY_TO_PREV_ITEM, DATATYPE.BOOL },
            { ADDITIONAL_PARAMETER.REMOVE_FROM_LINE_ITEM, DATATYPE.BOOL },
            { ADDITIONAL_PARAMETER.LINE_ITEM_INDICATOR, DATATYPE.STRING },
            { ADDITIONAL_PARAMETER.IS_CASE_BOTTLE, DATATYPE.BOOL },
            { ADDITIONAL_PARAMETER.CASE_BOTTLE_SEPARATOR, DATATYPE.STRING },
            { ADDITIONAL_PARAMETER.DEFAULT_QUANTITY, DATATYPE.INT },
            { ADDITIONAL_PARAMETER.PRICE_DECIMAL_POINT, DATATYPE.INT },
            { ADDITIONAL_PARAMETER.IS_DISCOUNT_IN_UNIT_PRICE, DATATYPE.BOOL },
            { ADDITIONAL_PARAMETER.APPLY_TAX_TO_ADDITIONAL_FEES, DATATYPE.BOOL },
            { ADDITIONAL_PARAMETER.APPLY_TAX_TO_FREIGHT, DATATYPE.BOOL},
            { ADDITIONAL_PARAMETER.IS_DISCOUNT_INCLUDE_ADDITIONAL_FEE, DATATYPE.BOOL },
            { ADDITIONAL_PARAMETER.APPLY_TAX_TO_ALL_ITEMS, DATATYPE.BOOL },
            { ADDITIONAL_PARAMETER.APPLY_SPECIAL_TAX_TO_ALL_ITEMS, DATATYPE.BOOL },
            { ADDITIONAL_PARAMETER.APPLY_DISCOUNT_TO_ALL_ITEMS, DATATYPE.BOOL },
            { ADDITIONAL_PARAMETER.TAX_INDICATOR, DATATYPE.STRING },
            { ADDITIONAL_PARAMETER.SPECIAL_TAX_INDICATOR, DATATYPE.STRING },
            { ADDITIONAL_PARAMETER.DISCOUNT_INDICATOR, DATATYPE.DICT },
            { ADDITIONAL_PARAMETER.DEFAULT_DISCOUNT_ALL_ITEMS, DATATYPE.INT },
            { ADDITIONAL_PARAMETER.DEFAULT_DISCOUNT_PER_ITEM, DATATYPE.INT },
            { ADDITIONAL_PARAMETER.DISCOUNT_SYMBOL, DATATYPE.STRING },
            { ADDITIONAL_PARAMETER.FREIGHT_AS_LINE_ITEM, DATATYPE.DICT },
            { ADDITIONAL_PARAMETER.ADDITIONAL_FEE_AS_LINE_ITEM, DATATYPE.DICT },
            { ADDITIONAL_PARAMETER.LINE_ITEM_KEYWORDS, DATATYPE.STRING },
            { ADDITIONAL_PARAMETER.LINE_ITEM_TAX_TYPE, DATATYPE.STRING },
            { ADDITIONAL_PARAMETER.ADDITIONAL_FEE_TAX_TYPE, DATATYPE.TAX_TYPE },
            { ADDITIONAL_PARAMETER.ADD_DISCOUNT_TO_UNITPRICE, DATATYPE.BOOL },
            { ADDITIONAL_PARAMETER.ADD_LINE_ITEM_ADDITIONAL_FEE_TO_UNIT_PRICE, DATATYPE.BOOL },
            { ADDITIONAL_PARAMETER.FREIGHT_IN_LAST_LINE_ITEM, DATATYPE.BOOL},
            { ADDITIONAL_PARAMETER.LINE_ITEM_DISCOUNT_AS_FINAL_UNIT_PRICE, DATATYPE.BOOL},
            { ADDITIONAL_PARAMETER.EXCLUDE_FROM_CALCULATION_IF_LINE_TOTAL_IS_ZERO, DATATYPE.BOOL},
            { ADDITIONAL_PARAMETER.FETCH_DISCOUNT_PER_LINE_ITEM_USING_INVOICE_TOTAL_AND_DISCOUNT, DATATYPE.BOOL},
            { ADDITIONAL_PARAMETER.EXCLUDE_SPECIAL_TAX_IN_LINE_ITEMS, DATATYPE.BOOL},
            { ADDITIONAL_PARAMETER.CALCULATE_UNIT_PRICE_FROM_LINE_TOTAL_AND_QUANTITY, DATATYPE.BOOL},
            { ADDITIONAL_PARAMETER.CALCULATE_QUANTITY_FROM_LINE_TOTAL_AND_UNIT_PRICE, DATATYPE.BOOL},
            { ADDITIONAL_PARAMETER.LINE_ITEM_WITH_JUST_LINE_TOTAL, DATATYPE.BOOL},
            { ADDITIONAL_PARAMETER.LINE_ITEM_WITH_JUST_LINE_TOTAL_AND_TAX_INCLUDED, DATATYPE.BOOL},
            { ADDITIONAL_PARAMETER.IS_LINE_TOTAL_TAX_EXCLUSIVE, DATATYPE.BOOL},
            { ADDITIONAL_PARAMETER.IS_LINE_ITEM_UNIT_PRICE_TAX_INCLUSIVE, DATATYPE.BOOL},
            { ADDITIONAL_PARAMETER.IS_LINE_ITEM_UNIT_PRICE_SPECIAL_TAX_INCLUSIVE, DATATYPE.BOOL}

        };


        /// <summary>
        /// Returns the canonical data-type name (see <see cref="DATATYPE"/>) declared for an additional parameter,
        /// or null when the parameter is unknown.
        /// </summary>
        public static string? GetAdditionalParameterType(string parameter)
            => ADDITIONAL_PARAM_TYPE.TryGetValue(parameter, out string? dataType) ? dataType : null;

        public static object? ConvertStringToType(string value, string parameter)
        {
            string? dataType = GetAdditionalParameterType(parameter);
            if (dataType == null)
            {
                throw new ArgumentException($"Invalid parameter type for: {parameter}");
            }

            return dataType switch
            {
                DATATYPE.INT => Convert.ToInt32(value),
                DATATYPE.LONG => Convert.ToInt64(value),
                DATATYPE.SHORT => Convert.ToInt16(value),
                DATATYPE.BYTE => Convert.ToByte(value),
                DATATYPE.SBYTE => Convert.ToSByte(value),
                DATATYPE.UINT => Convert.ToUInt32(value),
                DATATYPE.ULONG => Convert.ToUInt64(value),
                DATATYPE.USHORT => Convert.ToUInt16(value),
                DATATYPE.DOUBLE => Convert.ToDouble(value),
                DATATYPE.FLOAT => Convert.ToSingle(value),
                DATATYPE.DECIMAL => Convert.ToDecimal(value),
                DATATYPE.BOOL => Convert.ToBoolean(value),
                DATATYPE.CHAR => Convert.ToChar(value),
                DATATYPE.DATETIME => Convert.ToDateTime(value),
                DATATYPE.GUID => Guid.Parse(value),
                DATATYPE.STRING or DATATYPE.OBJECT => value,
                DATATYPE.DICT => ValueParser.JsonToDictionary(value, false, false),
                // DICT_LIST / TAX_TYPE are parsed by their own custom processors, not here.
                _ => throw new ArgumentException($"Unsupported data type '{dataType}' for parameter: {parameter}")
            };
        }
        #region enums
        public enum ProcessingStateType
        {
            Created = 0,
            QueuedToExtraction = 1,
            Extracting = 2, // pdf to json by AI model - json file is stored in azure blob
            QueuedToDataProcessing = 3, // json to invoice object
            DataProcessing = 4, // doing math work 
            RequiredIntervention = 5, // if there is unknown expection
            Completed = 6,
            Ignored = 7,
            NoABN = 8,
            NoCoreProcessor = 9,
            ExtractionFailed = 10,
            CorruptedAttachment = 11,
            NoSupplierFound = 12,
            Statement = 13, // unsure if this status is required may be once the statements are handeled this will be depricated
            QueuedToV1Extraction = 14, // queued to v1 extraction flow
            ProcessedInV1 = 15, // processed in v1 extraction flow
        }
        #endregion

    }
}
