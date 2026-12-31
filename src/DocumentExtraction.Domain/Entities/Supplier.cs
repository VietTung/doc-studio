using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocumentExtraction.Domain.Entities
{
    public class Supplier
    {
        public int SupplierId { get; set; }
        public string SupplierName { get; set; }
        public string SupplierABN { get; set; }
        public string SendEmail { get; set; }
        public string BankAccount { get; set; }
        public string Memo { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public DateTime CreatedTime { get; set; }
        public DateTime UpdateTime { get; set; }
        public bool IsCheckBeforeSending { get; set; }
        public string KeyWord { get; set; }
        /// <summary>The supplier's own tax rate (percent); null uses its country's standard rate.</summary>
        public int? TaxPercentage { get; set; }
        public string Country { get; set; }
        public string Address { get; set; }
        public string State { get; set; }
        public string ContactName { get; set; }
        public string ContactNumber { get; set; }
        public string ContactEmail { get; set; }
        public DateTime LastSearchTime { get; set; }
        public bool ReadAbnFromImage { get; set; }
        public bool IsProcessThroughV1 { get; set; }
        public Supplier(int supplierId, string supplierName, string supplierABN, string sendEmail, string bankAccount, string memo, bool isActive, DateTime createdTime, DateTime updateTime, bool isCheckBeforeSending, string keyWord, int? taxPercentage, string country, string address, string state, string contactName, string contactNumber, string contactEmail, DateTime lastSearchTime, bool readAbnFromImage, bool isProcessThroughV1)
        {
            SupplierId = supplierId;
            SupplierName = supplierName;
            SupplierABN = supplierABN;
            SendEmail = sendEmail;
            BankAccount = bankAccount;
            Memo = memo;
            IsActive = isActive;
            CreatedTime = createdTime;
            UpdateTime = updateTime;
            IsCheckBeforeSending = isCheckBeforeSending;
            KeyWord = keyWord;
            TaxPercentage = taxPercentage;
            Country = country;
            Address = address;
            State = state;
            ContactName = contactName;
            ContactNumber = contactNumber;
            ContactEmail = contactEmail;
            LastSearchTime = lastSearchTime;
            ReadAbnFromImage = readAbnFromImage;
            IsProcessThroughV1 = isProcessThroughV1;
        }
    }
}
