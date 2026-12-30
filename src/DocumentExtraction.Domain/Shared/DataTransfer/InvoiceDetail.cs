using System.Runtime.Serialization;
using System.Text;

namespace DocumentExtraction.Domain.Shared.DataTransfer
{
    [DataContract]
    public class InvoiceDetail
    {
        public InvoiceDetail()
        {
            UID = Guid.NewGuid();
        }

        public InvoiceDetail(Guid uid)
        {
            UID = uid;
        }

        public InvoiceDetail(Guid uID, string? itemNumber, string? description, string? brandName, string? unit,
            double taxExclusiveTotal, double taxInclusiveTotal, double taxBasisAmount, double quantity,
            double taxExclusiveUnitPrice, double taxInclusiveUnitPrice, double discountPercentage,
            double subTotal, bool isGSTFree)
        {
            UID = uID;
            ItemNumber = itemNumber;
            Description = description;
            BrandName = brandName;
            Unit = unit;
            TaxExclusiveTotal = taxExclusiveTotal;
            TaxInclusiveTotal = taxInclusiveTotal;
            TaxBasisAmount = taxBasisAmount;
            Quantity = quantity;
            TaxExclusiveUnitPrice = taxExclusiveUnitPrice;
            TaxInclusiveUnitPrice = taxInclusiveUnitPrice;
            DiscountPercentage = discountPercentage;
            SubTotal = subTotal;
            IsGSTFree = isGSTFree;
        }

        [DataMember]
        public Guid UID { get; set; }

        [DataMember]
        public string? ItemNumber { get; set; }

        [DataMember]
        public string? Description { get; set; }

        [DataMember]
        public string? BrandName { get; set; }

        [DataMember]
        public string? Unit { get; set; }

        [DataMember]
        public double TaxExclusiveTotal { get; set; }

        [DataMember]
        public double TaxInclusiveTotal { get; set; }

        [DataMember]
        public double TaxBasisAmount { get; set; }

        [DataMember]
        public double Quantity { get; set; }

        [DataMember]
        public double TaxExclusiveUnitPrice { get; set; }

        [DataMember]
        public double TaxInclusiveUnitPrice { get; set; }

        [DataMember]
        public double DiscountPercentage { get; set; }

        public double DiscountMultiply => 1 - (DiscountPercentage / 100);

        [DataMember]
        public double SubTotal { get; set; }

        public bool IsValid
        {
            get
            {
                const double minValue = 0.01;
                return Math.Abs(Quantity) + Math.Abs(SubTotal) >= minValue;
            }
        }

        [DataMember]
        public bool IsGSTFree { get; set; }

        public void CalculateGSTAmountByTaxPercentage(double percent)
        {
            if (SubTotal == 0 || percent <= 0 || percent >= 100) return;

            if (TaxExclusiveUnitPrice > 0)
            {
                var taxExclPrice = TaxExclusiveUnitPrice;
                if (DiscountPercentage > 0 && DiscountPercentage < 100) taxExclPrice *= 1 - DiscountPercentage / 100;

                var total = Quantity * taxExclPrice;
                if (total == 0) return;

                var taxRate = Math.Abs((SubTotal - total) / total);
                if (taxRate >= 0.08)
                {
                    if (percent > 10) percent = 10;
                    TaxBasisAmount = Math.Round(SubTotal * percent / (100 + percent), 2, MidpointRounding.AwayFromZero);
                    TaxInclusiveUnitPrice = TaxExclusiveUnitPrice;
                    TaxExclusiveUnitPrice = Math.Round(TaxInclusiveUnitPrice * 100 / (100 + percent), 3, MidpointRounding.AwayFromZero);
                }
                else
                {
                    TaxBasisAmount = Math.Round(SubTotal * percent / 100, 2, MidpointRounding.AwayFromZero);
                    SubTotal += TaxBasisAmount;
                    if (percent > 10)
                    {
                        percent = 10;
                        TaxBasisAmount = Math.Round(SubTotal * percent / (100 + percent), 2, MidpointRounding.AwayFromZero);
                    }
                }
            }
            else if (TaxInclusiveUnitPrice > 0)
            {
                if (percent > 10) percent = 10;
                TaxBasisAmount = Math.Round(SubTotal * percent / (100 + percent), 2, MidpointRounding.AwayFromZero);
                TaxExclusiveUnitPrice = Math.Round(TaxInclusiveUnitPrice * 100 / (100 + percent), 3, MidpointRounding.AwayFromZero);
            }
        }

        public void CalculateGSTAmountByTaxAmount(double amount)
        {
            if (amount == 0) return;

            if (TaxExclusiveUnitPrice > 0)
            {
                var taxExclPrice = TaxExclusiveUnitPrice;
                double discPercentage = 0;
                if (DiscountPercentage > 0 && DiscountPercentage < 100)
                {
                    discPercentage = 1 - DiscountPercentage / 100;
                    taxExclPrice *= discPercentage;
                }

                var total = Quantity * taxExclPrice;

                if (total == 0)
                {
                    TaxBasisAmount = amount;
                }
                else
                {
                    var ratio = Math.Abs(amount / total);
                    if (ratio > 0.41 && ratio < 0.42)
                    {
                        double wet = Math.Round(total * 0.29, 2, MidpointRounding.AwayFromZero);
                        double gst = (total + wet) * 0.1;
                        TaxBasisAmount = gst;

                        var wetOnPrice = Math.Round(wet / Quantity, 3, MidpointRounding.AwayFromZero);
                        if (discPercentage > 0) wetOnPrice /= discPercentage;
                        TaxExclusiveUnitPrice += wetOnPrice;
                    }
                    else
                    {
                        TaxBasisAmount = amount;
                    }

                    ratio = SubTotal / total;
                    if (ratio > 0.99 && ratio < 1.01) SubTotal += amount;
                }
            }
            else if (TaxInclusiveUnitPrice > 0)
            {
                var total = SubTotal;
                if (total != 0)
                {
                    var ratio = Math.Abs(amount / total);
                    if (ratio > 0.099 && ratio < 0.101)
                    {
                        TaxBasisAmount = amount;
                        if (Quantity != 0) TaxExclusiveUnitPrice = SubTotal / Quantity;
                        SubTotal += TaxBasisAmount;
                    }
                    else
                    {
                        total = SubTotal - amount;
                        if (total != 0)
                        {
                            ratio = Math.Abs(amount / total);
                            if (ratio > 0.099 && ratio < 0.101)
                            {
                                TaxBasisAmount = amount;
                                if (Quantity != 0) TaxExclusiveUnitPrice = total / Quantity;
                            }
                        }
                    }
                }
            }
        }

        public override string ToString()
        {
            var builder = new StringBuilder();
            builder.AppendLine("Item No.: " + ItemNumber);
            builder.AppendLine("Description: " + Description);
            builder.AppendLine("Quantity: " + Quantity);
            builder.AppendLine("Unit: " + Unit);
            builder.AppendLine("Tax Excl. Unit Price: " + TaxExclusiveUnitPrice.ToString("0.00###"));
            builder.AppendLine("Tax Incl. Unit Price: " + TaxInclusiveUnitPrice.ToString("0.00###"));
            builder.AppendLine("Tax Excl Total: " + TaxExclusiveTotal.ToString("0.00###"));
            builder.AppendLine("Tax Incl Total: " + TaxInclusiveTotal.ToString("0.00###"));
            builder.AppendLine("Discount %: " + DiscountPercentage);
            builder.AppendLine("Sub-Total: " + SubTotal.ToString("0.00###"));
            builder.AppendLine("Tax Amount: " + TaxBasisAmount.ToString("0.00###"));
            return builder.ToString();
        }

        public override bool Equals(object? obj)
        {
            if (obj == null) return false;
            if (obj is not InvoiceDetail detail) return false;

            bool equal = false;
            if (!string.IsNullOrWhiteSpace(detail.ItemNumber))
                equal = detail.ItemNumber.Equals(ItemNumber);
            else if (!string.IsNullOrWhiteSpace(detail.Description))
                equal = detail.Description.Equals(Description);

            if (!equal) return false;
            if (detail.TaxExclusiveUnitPrice != TaxExclusiveUnitPrice) return false;
            if (detail.Quantity != Quantity) return false;
            if (detail.SubTotal != SubTotal) return false;

            return true;
        }

        public override int GetHashCode() => HashCode.Combine(ItemNumber, Description, TaxExclusiveUnitPrice, Quantity, SubTotal);

        public InvoiceDetail Clone()
        {
            return new InvoiceDetail
            {
                ItemNumber = ItemNumber,
                Description = Description,
                Unit = Unit,
                Quantity = Quantity,
                TaxExclusiveUnitPrice = TaxExclusiveUnitPrice,
                TaxInclusiveUnitPrice = TaxInclusiveUnitPrice,
                TaxExclusiveTotal = TaxExclusiveTotal,
                TaxInclusiveTotal = TaxInclusiveTotal,
                DiscountPercentage = DiscountPercentage,
                TaxBasisAmount = TaxBasisAmount,
                SubTotal = SubTotal,
                IsGSTFree = IsGSTFree
            };
        }

        public InvoiceDetail Clone(Guid uid)
        {
            return new InvoiceDetail(uid)
            {
                ItemNumber = ItemNumber,
                Description = Description,
                Unit = Unit,
                Quantity = Quantity,
                TaxExclusiveUnitPrice = TaxExclusiveUnitPrice,
                TaxInclusiveUnitPrice = TaxInclusiveUnitPrice,
                TaxExclusiveTotal = TaxExclusiveTotal,
                TaxInclusiveTotal = TaxInclusiveTotal,
                DiscountPercentage = DiscountPercentage,
                TaxBasisAmount = TaxBasisAmount,
                SubTotal = SubTotal,
                IsGSTFree = IsGSTFree
            };
        }
    }
}
