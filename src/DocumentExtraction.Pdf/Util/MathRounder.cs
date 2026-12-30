using DocumentExtraction.Pdf.Template;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocumentExtraction.Pdf.Util
{
    public class MathRounder
    {
        public int DecimalPoint { get; set; }

        protected SectionInvoiceDetails SectionInvoiceDetails { get; set; }

        public MathRounder(int decimalPoint)
        {
            this.DecimalPoint = decimalPoint;
        }

        public MathRounder(int decimalPoint, SectionInvoiceDetails sectionInvoiceDetails) : this(decimalPoint)
        {
            this.SectionInvoiceDetails = sectionInvoiceDetails;
        }

        public double Round(double number)
        {
            return Math.Round(number, this.DecimalPoint, MidpointRounding.AwayFromZero);
        }

        public double Round<T>(double number) where T : InvoiceSection
        {
            if (this.SectionInvoiceDetails != null)
            {
                var section = this.SectionInvoiceDetails.FindChild<T>();
                if (section != null && (bool)section.EnableDecimalPoint)
                {
                    return Math.Round(number, (int)section.DecimalPoint, MidpointRounding.AwayFromZero);
                }
            }

            return Math.Round(number, this.DecimalPoint, MidpointRounding.AwayFromZero);
        }

        public int GetDecimalPoint<T>() where T : InvoiceSection
        {
            if (this.SectionInvoiceDetails != null)
            {
                var section = this.SectionInvoiceDetails.FindChild<T>();
                if (section != null && (bool)section.EnableDecimalPoint)
                {
                    return (int)section.DecimalPoint;
                }
            }

            return this.DecimalPoint;
        }

        public double RoundToZero<T>(double number) where T : InvoiceSection
        {
            if (this.SectionInvoiceDetails != null)
            {
                var section = this.SectionInvoiceDetails.FindChild<T>();
                if (section != null && (bool)section.EnableDecimalPoint)
                {
                    return MathHelper.RoundToZero(number, (int)section.DecimalPoint);
                }
            }

            return MathHelper.RoundToZero(number, this.DecimalPoint);
        }
    }
}
