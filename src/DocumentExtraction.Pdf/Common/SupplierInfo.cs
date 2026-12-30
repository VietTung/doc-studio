
using System.Globalization;

namespace DocumentExtraction.Pdf.Common
{
    public class SupplierInfo
    {
        public string Name { get; set; }

        public string Abn { get; set; }

        public string BankAccount { get; set; }

        public string EmailAddress { get; set; }

        public bool? ReadAbnFromImage { get; set; }

        public string Keyword { get; set; }
        /// <summary>
        /// tax rate
        /// </summary>
        private int _taxRate { get; set; }
        public int? TaxRate {
            get {
                return this._taxRate == 0 ? ApplicationConstant.DEFAULT_TAX_RATE.AUS : this._taxRate;
            }

            set {
                if (value.HasValue)
                {
                    this._taxRate = value.Value;
                }
                else
                {
                    this._taxRate = 0;
                }
            }
        }

        public string Country { get; set; }

        public CultureInfo CultureInfo
        {
            get
            {
                CultureInfo cultureInfo = null;
                if (!string.IsNullOrWhiteSpace(this.Country))
                {
                    if (!ApplicationConstant.COUNTRY_CULTURE_INFOS.TryGetValue(this.Country, out cultureInfo))
                    {
                        cultureInfo = CultureInfo.CurrentCulture;
                    }
                }
                else
                {
                    cultureInfo = CultureInfo.CurrentCulture;
                }

                return cultureInfo;
            }
        }
    }
}
