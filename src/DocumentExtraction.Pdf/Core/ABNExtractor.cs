using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Util;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace DocumentExtraction.Pdf.Core
{
    public class ABNExtractor : ExtractorBuilder
    {
        private List<string> INVOICE_DOC_TYPES = new List<string>() {
            "taxinvoice", "invoiceno", "invoicenumber", "invoice#", "invno", "invnumber", "inv#", "saleinvoice", "frominvoice"
            , "creditnote", "creditno", "creditnumber", "credit#", "creditmemo", "adjustmentnote", "invoicedate", "taxcredit"
            , "deliveryorder"
        };
        private List<string> STATEMENT_DOC_TYPES = new List<string>() {
            "statement", "remittance", "accountsummary", "balancedue"
        };
        private List<string> DOCKET_DOC_TYPES = new List<string>() {
            "deliverydocket", "deliverydkt", "deliveryslip", "pickupslip", "pickingnote", "pickingslip", "pickslip", "pickingsheet"
        };
        private List<string> UNKNOWN_DOC_TYPES = new List<string>() {
            "paymentreceipt", "visitreport", "servicereport", "detailreport", "confirmationoforder"
            , "salesconfirmation", "serviceagreement"
            , "orderacknowledgement", "safetyinformation", "orderconfirmation", "pricelist"
            , "customercontactinfoupdate"
            , "pricefile", "quotation", "salesorder", "deliveryadvice", "weightlistdetailed"
        };

        public ABNExtractor(Stream document) : base(document)
        {
        }

        private IList<SupplierInfo> _suppliers;
        public IList<SupplierInfo> Suppliers
        {
            get { return this._suppliers; }
            set { this._suppliers = value; }
        }

        public string GetDocType(int page = 0)
        {
            var extractor = GetTextExtractor();

            int noOfPage = extractor.GetPageCount();
            if (noOfPage > 0)
            {
                if (noOfPage >= 2)
                {
                    noOfPage = 2;
                }
                var text = extractor.GetTextFromPage(page).ToLower();
                if (text.LongCount() > 150)
                {
                    text = Regex.Replace(text, @"[\t\r\n\a\ ]*", "", RegexOptions.Multiline);

                    if (IsStatementType(text))
                    {
                        return PdfDocumentType.STATEMENT.ToString();
                    }
                    else if (IsInvoiceType(text))
                    {
                        return PdfDocumentType.INVOICE.ToString();
                    }
                    else if (IsDocketType(text))
                    {
                        return PdfDocumentType.DELIVERY_DOCKET.ToString();
                    }
                    else if (IsUnknownType(text))
                    {
                        return PdfDocumentType.UNKNOWN.ToString();
                    }
                    else
                    {
                        return PdfDocumentType.INVOICE.ToString();
                    }
                }
                else if (text.LongCount() < 150 && noOfPage == (page + 2))
                {
                    page += 1;
                    return GetDocType(page);
                }
                else
                {
                    return PdfDocumentType.IMAGE.ToString();
                }
            }

            return PdfDocumentType.INVOICE.ToString();
        }

        

        public bool NeedReadABNFromImageContent(string invoiceContent)
        {
            bool readABNFromImage = false;
            if (!string.IsNullOrEmpty(invoiceContent))
            {
                var theSupplierHavingKeyword = this.Suppliers.Where(x => !string.IsNullOrEmpty(x.Keyword)).ToList();

                if (theSupplierHavingKeyword != null)
                {
                    theSupplierHavingKeyword = theSupplierHavingKeyword.Where(x => SplitKeywords(x.Keyword).Any(key => Regex.IsMatch(invoiceContent, Regex.Escape(key)))).ToList();
                    if (theSupplierHavingKeyword != null && theSupplierHavingKeyword.Count > 0)
                    {
                        var theSupplierReadABNFromImageList = this.Suppliers.Where(x => x.ReadAbnFromImage.HasValue && x.ReadAbnFromImage.Value == true).ToList();
                        if (theSupplierReadABNFromImageList.Any())
                        {
                            var theSupplierReadABNNumberList = theSupplierReadABNFromImageList.Select(x => x.Abn).ToArray();
                            foreach (var aSupplier in theSupplierHavingKeyword)
                            {
                                int checkExist = Array.IndexOf(theSupplierReadABNNumberList, aSupplier.Abn);
                                if (checkExist > -1)
                                {
                                    return true;
                                }
                            }
                        }
                    }
                }
            }
            return readABNFromImage;
        }

        public string GetInvoiceContentFromText()
        {
            string invoiceContent = "";
            var extractor = GetTextExtractor();
            int noOfPage = extractor.GetPageCount();
            if (noOfPage >= 3)
            {
                noOfPage = 3;
            }
            if (noOfPage < 1) return invoiceContent;

            for (int i = 0; i < noOfPage; i++)
                invoiceContent += extractor.GetTextFromPage(i);

            if (!string.IsNullOrWhiteSpace(invoiceContent))
            {
                var regx = new Regex(@"(\d)(\t\r )");
                var replacement = "$1";
                invoiceContent = regx.Replace(invoiceContent, replacement);
                invoiceContent = invoiceContent.Replace("", "");
            }

            return invoiceContent;
        }

        public string GetAbn(string emailFrom, string[]? replyToEmails = null, bool useOcr = false, string invoiceTextContent = "")
        {
            List<FoundABN> foundABNList = new List<FoundABN>();

            string ABN = "";

            var extractor = GetTextExtractor();

            int noOfPage = extractor.GetPageCount();
            if (noOfPage >= 3)
            {
                noOfPage = 3;
            }
            if (noOfPage < 1) return ABN;

            string invoiceContent = invoiceTextContent;

            if (useOcr)
            {
                var extractorOcr = GetTextExtractor(getNewInstance: true);
                for (int i = 0; i < noOfPage; i++)
                    invoiceContent += extractorOcr.GetTextFromPage(i);
                extractorOcr.Dispose();
            }
            else
            {
                if (string.IsNullOrEmpty(invoiceTextContent))
                {
                    for (int i = 0; i < noOfPage; i++)
                        invoiceContent += extractor.GetTextFromPage(i);

                    if (!string.IsNullOrWhiteSpace(invoiceContent))
                    {
                        var regx = new Regex(@"(\d)(\t\r )");
                        var replacement = "$1";
                        invoiceContent = regx.Replace(invoiceContent, replacement);
                        invoiceContent = invoiceContent.Replace("", "");
                    }
                }
            }

            List<string> listABNFound = new List<string>();

            string regex = @"((\d{2}[ |\-]+\d{3}[ |\-]+\d{6})|(\d{2}[ |\-]+\d{3}[ |\-]+\d{3}[ |\-]+\d{3})|(\d{11})|(\d{3}[ |\-]+\d{3}[ |\-]+\d{3}[ |\-]+\d{2})|(\d{3}[ |\-]+\d{3}[ |\-]+\d{3})|\d{5}[ |\-]+\d{3}[ |\-]+\d{3})|(\d{8}[ |\-]+\d{3})|(\d{2}[ |\-]+\d{3}[ |\-]+\d{3}|\b\d{9}\b|\b\d{3}[ |\-]+\d{4}[ |\-]+\d{4}\b)|(\d{2}[ |\-]+\d{6}[ |\-]+\d{3})|\b\d{10}\b|(\d{2}[ |\-]+\d{7}[ |\-]+\d{1})";
            MatchCollection listOfABNMaches = Regex.Matches(invoiceContent, regex);
            listOfABNMaches = removeDuplicate(listOfABNMaches);

            foreach (Match match in listOfABNMaches)
            {
                foreach (Capture capture in match.Captures)
                {
                    var abn = TextHelper.NormaliseABN(capture.Value);
                    if (!TextHelper.ValidateABN(abn)) continue;

                    if (this.Suppliers != null)
                    {
                        var theSupppliers = this.Suppliers.Where(x => x.Abn.Replace(" ", string.Empty).Contains(abn)).ToList();
                        if (theSupppliers != null && theSupppliers.Any())
                        {
                            foreach (var foundSupplier in theSupppliers)
                            {
                                foundABNList.Add(new FoundABN() { abn = foundSupplier.Abn, priority = 5 });
                            }
                        }
                    }
                }
            }

            foundABNList = foundABNList.GroupBy(x => x.abn).Select(x => x.First()).ToList();

            if (foundABNList.Count == 0)
            {
                goto checkByOthers;
            }
            else if (foundABNList.Count == 1)
            {
                return foundABNList.First().abn;
            }
            else if (foundABNList.Count > 1)
            {
                foundABNList = evaluatePriority(foundABNList, invoiceContent, emailFrom, replyToEmails);
                return foundABNList.OrderByDescending(x => x.priority).FirstOrDefault().abn;
            }

            goto checkByOthers;

            checkByOthers:
            {
                if (this.Suppliers != null && this.Suppliers.Count > 0)
                {
                    var suppliersHavingBank = this.Suppliers.Where(x => !string.IsNullOrEmpty(x.Abn) && string.IsNullOrWhiteSpace(x.BankAccount) == false).ToList();
                    if (suppliersHavingBank.Count > 0)
                    {
                        var foundBSBs = FindBSBInText(invoiceContent);
                        var foundAccounts = FindAccountInText(invoiceContent);

                        if (foundBSBs != null && foundAccounts != null && foundBSBs.Count > 0 && foundAccounts.Count > 0)
                        {
                            foundBSBs.Add("");
                            foreach (var bsb in foundBSBs)
                            {
                                foreach (var acct in foundAccounts)
                                {
                                    string account = bsb + acct;
                                    account = account.Replace(" ", "").Replace("-", "");
                                    if (account.Length < 20 && !bsb.Equals(acct))
                                    {
                                        foreach (var supplier in suppliersHavingBank)
                                        {
                                            var supplierAccount = supplier.BankAccount.Replace(" ", "").Replace("-", "");

                                            if (account.Equals(supplierAccount))
                                            {
                                                foundABNList.Add(new FoundABN() { abn = supplier.Abn, priority = 15 });
                                                goto checkByOthersNext;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }

                    goto checkByOthersNext;

                    checkByOthersNext:
                    {
                        if (!string.IsNullOrEmpty(emailFrom))
                        {
                            var supplier = this.Suppliers.Where(x => !string.IsNullOrEmpty(x.Abn)
                                                && string.IsNullOrEmpty(x.EmailAddress) == false
                                                && emailFrom.EndsWith(x.EmailAddress))
                                            .FirstOrDefault();
                            if (supplier != null)
                            {
                                foundABNList.Add(new FoundABN() { abn = supplier.Abn, priority = 10 });
                            }
                        }

                        if (replyToEmails != null && replyToEmails.Length > 0)
                        {
                            var supplier = this.Suppliers.Where(x =>
                                !string.IsNullOrWhiteSpace(x.Abn)
                                && !string.IsNullOrWhiteSpace(x.EmailAddress)
                                && replyToEmails.Any(reply => reply.EndsWith(x.EmailAddress))
                            ).FirstOrDefault();

                            if (supplier != null)
                            {
                                foundABNList.Add(new FoundABN() { abn = supplier.Abn, priority = 10 });
                            }
                        }

                        var listOfEmails = FindEmailInText(invoiceContent);

                        if (listOfEmails != null && listOfEmails.Count() > 0)
                        {
                            foreach (var item in listOfEmails)
                            {
                                var supplier = this.Suppliers.Where(x => !string.IsNullOrEmpty(x.Abn)
                                              && string.IsNullOrEmpty(x.EmailAddress) == false
                                              && item.EndsWith(x.EmailAddress))
                                          .FirstOrDefault();

                                if (supplier != null)
                                {
                                    foundABNList.Add(new FoundABN() { abn = supplier.Abn, priority = 10 });
                                    break;
                                }
                            }
                        }
                    }

                    if (foundABNList != null && foundABNList.Count > 0)
                    {
                        var groupedABNList = foundABNList.GroupBy(i => i.abn).Select(s => new FoundABN { abn = s.Key, priority = s.Sum(i => i.priority) });
                        return groupedABNList.OrderByDescending(x => x.priority).FirstOrDefault().abn;
                    }
                    else
                    {
                        var theSupplierHavingKeyword = this.Suppliers.Where(x => !string.IsNullOrEmpty(x.Keyword)).ToList();

                        if (theSupplierHavingKeyword != null)
                        {
                            theSupplierHavingKeyword = theSupplierHavingKeyword.Where(x => SplitKeywords(x.Keyword).Any(key => Regex.IsMatch(invoiceContent, Regex.Escape(key)))).ToList();

                            if (theSupplierHavingKeyword != null && theSupplierHavingKeyword.Count == 1)
                            {
                                return theSupplierHavingKeyword.FirstOrDefault().Abn;
                            }
                            else if (theSupplierHavingKeyword != null && theSupplierHavingKeyword.Count > 1)
                            {
                                foreach (var item in theSupplierHavingKeyword)
                                {
                                    foundABNList.Add(new FoundABN() { abn = item.Abn, priority = 20 });
                                }

                                if (foundABNList != null && foundABNList.Count > 0)
                                {
                                    return foundABNList.OrderByDescending(x => x.priority).FirstOrDefault().abn;
                                }
                            }
                        }
                    }
                }
            }
            return "";
        }

        public int GetTaxRate(string abn)
        {
            if (string.IsNullOrEmpty(abn)) return ApplicationConstant.DEFAULT_TAX_RATE.AUS;

            abn = abn.Replace(" ", "");

            var theSupplier = this.Suppliers.Where(x => x.Abn.Replace(" ", "") == abn).FirstOrDefault();

            if (theSupplier != null)
            {
                return theSupplier.TaxRate.HasValue ? theSupplier.TaxRate.Value : ApplicationConstant.DEFAULT_TAX_RATE.AUS;
            }

            return ApplicationConstant.DEFAULT_TAX_RATE.AUS;
        }

        public CultureInfo GetCultureInfo(string abn)
        {
            CultureInfo cultureInfo = null;

            if (!string.IsNullOrWhiteSpace(abn))
            {
                abn = TextHelper.NormaliseABN(abn);

                var supplier = this.Suppliers.Where(x => TextHelper.NormaliseABN(x.Abn) == abn).FirstOrDefault();
                if (supplier != null)
                {
                    cultureInfo = supplier.CultureInfo;
                }
                else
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

        public SupplierInfo GetSupplierInfo(string senderEmail)
        {
            SupplierInfo supplierInfo = null;

            string abn = GetAbn(senderEmail);
            if (string.IsNullOrWhiteSpace(abn))
                abn = GetAbn(senderEmail, null, true);

            if (!string.IsNullOrWhiteSpace(abn))
            {
                supplierInfo = this.Suppliers.Where(x => x.Abn == abn).FirstOrDefault();
            }

            return supplierInfo;
        }

        private MatchCollection removeDuplicate(MatchCollection abns)
        {
            return abns;
        }

        private List<FoundABN> evaluatePriority(List<FoundABN> list, string invoiceContent, string emailFrom, string[] replyToEmails)
        {
            foreach (var item in list)
            {
                var supplier = _suppliers.FirstOrDefault(x => x.Abn.Equals(item.abn));
                if (supplier == null)
                {
                    supplier = _suppliers.FirstOrDefault(x => x.Abn.Equals(item.abn) || x.Abn.Contains(item.abn));
                }

                if (supplier == null) continue;

                if (!string.IsNullOrEmpty(emailFrom) && !string.IsNullOrEmpty(supplier.EmailAddress) && emailFrom.Contains(supplier.EmailAddress))
                {
                    item.priority += 10;
                }

                if (replyToEmails?.Any(replyTo => !string.IsNullOrEmpty(supplier.EmailAddress) && replyTo.EndsWith(supplier.EmailAddress)) == true)
                {
                    item.priority += 10;
                }

                var foundBSBs = FindBSBInText(invoiceContent);
                var foundAccounts = FindAccountInText(invoiceContent);
                foreach (var bsb in foundBSBs)
                {
                    foreach (var acct in foundAccounts)
                    {
                        string account = (bsb + acct).Replace(" ", "").Replace("-", "");
                        if (account.Length < 20 && !bsb.Equals(acct) && supplier.BankAccount == account)
                        {
                            item.priority += 15;
                        }
                    }
                }

                if (!string.IsNullOrEmpty(supplier.Keyword))
                {
                    var keywords = SplitKeywords(supplier.Keyword);
                    if (keywords.Any(key => Regex.IsMatch(invoiceContent, Regex.Escape(key))))
                    {
                        item.priority += 20;
                    }
                }
            }

            return list;
        }

        private IList<string> FindBSBInText(string text)
        {
            var foundAccounts = new List<string>();
            if (string.IsNullOrEmpty(text)) return foundAccounts;

            MatchCollection listOfABNMaches = Regex.Matches(text, @"\b\d{3}[\-| ]?\d{3}\b");
            foreach (Match match in listOfABNMaches)
            {
                foreach (Capture capture in match.Captures)
                {
                    if (!foundAccounts.Contains(capture.Value)) foundAccounts.Add(capture.Value);
                }
            }

            return foundAccounts;
        }

        private IList<string> FindAccountInText(string text)
        {
            var foundAccounts = new List<string>();
            if (string.IsNullOrEmpty(text)) return foundAccounts;

            MatchCollection listOfABNMaches = Regex.Matches(text, @"\d([- ]*\d){5,20}");
            foreach (Match match in listOfABNMaches)
            {
                foreach (Capture capture in match.Captures)
                {
                    if (!foundAccounts.Contains(capture.Value)) foundAccounts.Add(capture.Value);
                }
            }

            return foundAccounts;
        }

        private IList<string> FindEmailInText(string text)
        {
            var foundEmails = new List<string>();
            if (string.IsNullOrEmpty(text)) return foundEmails;

            MatchCollection listOfEmailMatches = Regex.Matches(text, @"[_a-z0-9-]+(.[a-z0-9-]+)?@[a-z0-9-]+(.[a-z0-9-]+)*(.[a-z]{2,4})");
            foreach (Match match in listOfEmailMatches)
            {
                foreach (Capture capture in match.Captures)
                {
                    if (!foundEmails.Contains(capture.Value)) foundEmails.Add(capture.Value);
                }
            }

            return foundEmails;
        }

        public bool IsInvoiceType(string text)
        {
            return INVOICE_DOC_TYPES.Any(key => Regex.IsMatch(text, key));
        }

        public bool IsStatementType(string text)
        {
            return STATEMENT_DOC_TYPES.Any(key => Regex.IsMatch(text, key));
        }

        public bool IsUnknownType(string text)
        {
            return UNKNOWN_DOC_TYPES.Any(key => Regex.IsMatch(text, key));
        }

        public bool IsDocketType(string text)
        {
            return DOCKET_DOC_TYPES.Any(key => Regex.IsMatch(text, key));
        }

        public string[] SplitKeywords(string supplierKeyword)
        {
            return supplierKeyword.Split(ApplicationConstant.KEYWORD_SEPARATORS)
                            .Where(x => !string.IsNullOrWhiteSpace(x))
                            .ToArray();
        }
    }

    public class FoundABN
    {
        public int priority { get; set; }
        public string abn { get; set; }
    }
}
