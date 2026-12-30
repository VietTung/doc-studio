using DocumentExtraction.Pdf.Common;
using RegexPattern = DocumentExtraction.Domain.Shared.Helpers.RegexPattern;
using RegexPatternType = DocumentExtraction.Domain.Shared.Helpers.RegexPatternType;
using DocumentExtraction.Pdf.Util;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using System.Xml;

namespace DocumentExtraction.Pdf.Template
{
    [KnownType(typeof(SectionRoot))]
    [KnownType(typeof(SectionInvoiceDeliverTo))]
    [KnownType(typeof(SectionInvoiceIdentifier))]
    [KnownType(typeof(SectionInvoiceNumber))]
    [KnownType(typeof(SectionInvoiceDate))]
    [KnownType(typeof(SectionReferenceNumber))]
    [KnownType(typeof(SectionOrderReferenceNumber))]
    [KnownType(typeof(SectionPromisedDate))]
    [KnownType(typeof(SectionSupplierABN))]
    [KnownType(typeof(SectionSupplierName))]
    [KnownType(typeof(SectionTotalAmountExclGST))]
    [KnownType(typeof(SectionTotalGST))]
    [KnownType(typeof(SectionTotalAmountInclGST))]
    [KnownType(typeof(SectionInvoiceDetails))]
    [KnownType(typeof(SectionFreightExclGST))]
    [KnownType(typeof(SectionAdditionalFee))]

    [KnownType(typeof(SectionInvoiceDetailsSub))]
    [KnownType(typeof(SectionInvoiceDetailsItemNumber))]
    [KnownType(typeof(SectionInvoiceDetailsDescription))]
    [KnownType(typeof(SectionInvoiceDetailsQuantity))]
    [KnownType(typeof(SectionInvoiceDetailsWeight))]
    [KnownType(typeof(SectionInvoiceDetailsUnit))]
    [KnownType(typeof(SectionInvoiceDetailsUnitPrice))]
    [KnownType(typeof(SectionInvoiceDetailsBrand))]
    [KnownType(typeof(SectionInvoiceDetailsTaxInclusiveUnitPrice))]
    [KnownType(typeof(SectionInvoiceDetailsDiscount))]
    [KnownType(typeof(SectionInvoiceDetailsSubTotal))]
    [KnownType(typeof(SectionInvoiceDetailsTaxAmount))]
    [KnownType(typeof(SectionInvoiceDetailsWetAmount))]
    [KnownType(typeof(SectionInvoiceDetailsStockCategory))]

    [KnownType(typeof(SectionRounding))]
    [KnownType(typeof(SectionTotalDiscount))]

    [KnownType(typeof(SectionInvoiceAcceptValue))]
    [KnownType(typeof(SectionInvoiceUnacceptedValue))]
    [KnownType(typeof(SectionInvoiceReplacingValue))]
    [KnownType(typeof(SectionPageBreakValue))]

    [KnownType(typeof(RegexPattern))]

    [DataContract]
    public class InvoicePageTemplate
    {
        private InvoiceSection rootSection;

        public InvoicePageTemplate()
        {
            rootSection = new SectionRoot();
        }

        [DataMember]
        public string Title { get; set; }


        /// <summary>
        /// the document type of the invoice. See <see cref="DocumentExtraction.Pdf.Core.PdfDocumentType"/> for more information
        /// </summary>
        [DataMember]
        public string DocType { get; set; }


        [DataMember]
        public int RotateAngle { get; set; }


        [DataMember]
        public InvoiceSection RootSection
        {
            get { return rootSection; }
            set { rootSection = value; }
        }

        private bool? _enableRowDetectionByFontSize = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_ROW_DETECTION_BY_FONT_SIZE;
        [DataMember]
        public bool? EnableRowDetectionByFontSize
        {
            get { return _enableRowDetectionByFontSize ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_ROW_DETECTION_BY_FONT_SIZE; }
            set { _enableRowDetectionByFontSize = value; }
        }

        private bool? _enablePreviousRowDuplicationChecking = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_PREVIOUS_ROW_DUPLICATION_CHECKING;
        [DataMember]
        public bool? EnablePreviousRowDuplicationChecking
        {
            get { return _enablePreviousRowDuplicationChecking ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_PREVIOUS_ROW_DUPLICATION_CHECKING; }
            set { _enablePreviousRowDuplicationChecking = value; }
        }

        private bool? _enableSplitItemDesc = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_SPLIT_ITEM_DESC;
        [DataMember]
        public bool? EnableSplittingItemDesc
        {
            get { return _enableSplitItemDesc ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_SPLIT_ITEM_DESC; }
            set { _enableSplitItemDesc = value; }
        }

        private float? _fontSizeRatio = ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_FONT_SIZE_RATIO;
        [DataMember]
        public float? FontSizeRatio
        {
            get { return _fontSizeRatio < ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_FONT_SIZE_RATIO_MIN ? ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_FONT_SIZE_RATIO_MIN : _fontSizeRatio; }
            set { _fontSizeRatio = value; }
        }

        private float? _rowHeightOffset = ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_ROW_HEIGHT_OFFSET;
        [DataMember]
        public float? RowHeightOffset
        {
            get { return _rowHeightOffset < ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_ROW_HEIGHT_OFFSET_MIN ? ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_ROW_HEIGHT_OFFSET_MIN : _rowHeightOffset; }
            set { _rowHeightOffset = value; }
        }

        private int? _unitPrecision = ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_UNIT_PRECISION;
        [DataMember]
        public int? UnitPrecision
        {
            get { return _unitPrecision < 0 ? ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_UNIT_PRECISION : _unitPrecision; }
            set { _unitPrecision = value; }
        }

        private int? _decimalPoint = ApplicationConstant.DEFAULT_TEMPLATE.INVOICE_DECIMAL_POINT;
        [DataMember]
        public int? DecimalPoint
        {
            // Never null (callers cast it): an unset or negative value means the default.
            get { return _decimalPoint is null or < 0 ? ApplicationConstant.DEFAULT_TEMPLATE.INVOICE_DECIMAL_POINT : _decimalPoint; }
            set { _decimalPoint = value; }
        }

        private int? _emptyAreaLimit = ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_EMPTY_AREA_LIMIT;
        [DataMember]
        public int? EmptyAreaLimit
        {
            get { return _emptyAreaLimit < ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_EMPTY_AREA_LIMIT_MIN ? ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_EMPTY_AREA_LIMIT_MIN : _emptyAreaLimit; }
            set { _emptyAreaLimit = value; }
        }

        private bool? _enableApplyNextLineDiscount = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_APPLY_NEXTLINE_DICOUNT;
        [DataMember]
        public bool? EnableApplyNextLineDiscount
        {
            get { return _enableApplyNextLineDiscount ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_APPLY_NEXTLINE_DICOUNT; }
            set { _enableApplyNextLineDiscount = value; }
        }

        private bool? _enableDiscountedUnitPrice = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_DISCOUNTED_UNIT_PRICE;
        [DataMember]
        public bool? EnableDiscountedUnitPrice
        {
            get { return _enableDiscountedUnitPrice ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_DISCOUNTED_UNIT_PRICE; }
            set { _enableDiscountedUnitPrice = value; }
        }

        private bool? _allowZeroLineItem = ApplicationConstant.DEFAULT_TEMPLATE.ALLOW_ZERO_LINE_ITEM;
        [DataMember]
        public bool? AllowZeroLineItem
        {
            get { return _allowZeroLineItem ?? ApplicationConstant.DEFAULT_TEMPLATE.ALLOW_ZERO_LINE_ITEM; }
            set { _allowZeroLineItem = value; }
        }

        private bool? _enableExtractionIgnoreMargins = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_EXTRACTION_IGNORE_MARGINS;
        [DataMember]
        public bool? EnableExtractionIgnoreMargins
        {
            get { return _enableExtractionIgnoreMargins ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_EXTRACTION_IGNORE_MARGINS; }
            private set { _enableExtractionIgnoreMargins = value; }
        }

        private bool? _enableWetItemsAllocation = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_WET_ITEMS_ALLOCATION;
        [DataMember]
        public bool? EnableWetItemsAllocation
        {
            get { return _enableWetItemsAllocation ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_WET_ITEMS_ALLOCATION; }
            set { _enableWetItemsAllocation = value; }
        }

        private bool? _enableAutoDetectDetailsTable = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_AUTO_DETECT_DETAILS_TABLE;
        [DataMember]
        public bool? EnableAutoDetectDetailsTable
        {
            get { return _enableAutoDetectDetailsTable ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_AUTO_DETECT_DETAILS_TABLE; }
            set { _enableAutoDetectDetailsTable = value; }
        }

        private bool? _enableWetItemsAllocationAllocaiton = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_TOTAL_DISCOUNT_TO_LINE_ITEMS_ALLOCATION;
        [DataMember]
        public bool? EnableTotalDiscountToLineItemsAllocation
        {
            get { return _enableWetItemsAllocationAllocaiton ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_TOTAL_DISCOUNT_TO_LINE_ITEMS_ALLOCATION; }
            set { _enableWetItemsAllocationAllocaiton = value; }
        }

        private bool? _enableAdditionalFeeToLineItemAllocation = ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_ADDITIONAL_FEE_TO_LINE_ITEM_CHECKING;
        [DataMember]
        public bool? EnableAdditionalFeeToLineItemAllocation
        {
            get { return _enableAdditionalFeeToLineItemAllocation ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_ADDITIONAL_FEE_TO_LINE_ITEM_CHECKING; }
            set { _enableAdditionalFeeToLineItemAllocation = value; }
        }

        /// <summary>
        /// Which corner the region coordinates stored in this template are measured from.
        /// Null means the template pre-dates this field and is read as TopLeft (screen-space Y).
        /// BottomLeft means coordinates are in PDF native space (bottom-left origin, Y increases upward).
        /// </summary>
        [DataMember]
        public RegionCoordinates? CoordinateSystem { get; set; }

        // The section types this template can hold are exactly its KnownType list above.
        private static readonly Dictionary<string, Type> SectionTypes =
            Attribute.GetCustomAttributes(typeof(InvoicePageTemplate), typeof(KnownTypeAttribute))
                .Select(a => ((KnownTypeAttribute)a).Type!)
                .Where(typeof(InvoiceSection).IsAssignableFrom)
                .ToDictionary(t => t.Name, StringComparer.Ordinal);

        /// <summary>The section type with this simple class name, or null when there is none.</summary>
        internal static Type? SectionTypeByName(string name) => SectionTypes.GetValueOrDefault(name);

        public InvoiceSection FindSectionByType(Type type)
        {
            return rootSection.FindChildByType(type);
        }

        public SectionInvoiceDetails FindSectionInvoiceDetails()
        {
            // Every template is built with a details section; say so plainly if one somehow isn't.
            return rootSection.FindChild<SectionInvoiceDetails>()
                ?? throw new InvalidOperationException("The template has no line-items (details) section.");
        }

        /// <summary>
        /// Converts all section regions from screen-space coordinates (top-left origin,
        /// Y increases downward) to PDFOxide PDF-native coordinates (bottom-left origin, Y increases
        /// upward) using the formula: newY = pageHeight - oldY - height.
        /// Also marks the template BottomLeft so the flip is never applied twice.
        /// </summary>
        public void FlipRegionCoordinates(float pageHeight)
        {
            FlipSectionRegion(rootSection, pageHeight);
            CoordinateSystem = RegionCoordinates.BottomLeft;
        }

        private static void FlipSectionRegion(InvoiceSection section, float pageHeight)
        {
            if (section == null) return;

            if (section.Region != null && !section.Region.IsEmpty)
            {
                var r = section.Region;
                r.Y = pageHeight - r.Y - r.Height;
                if (r.PureY != 0) r.PureY = pageHeight - r.PureY - r.Height;
                if (r.AdjustedY != 0) r.AdjustedY = pageHeight - r.AdjustedY - r.Height;
            }

            if (section.Children != null)
                foreach (var child in section.Children)
                    FlipSectionRegion(child, pageHeight);
        }

        public override string ToString()
        {
            return ToXml();
        }

        public string ToJson()
        {
            return JSONHelper.Serialize<InvoicePageTemplate>(this);
        }

        public static InvoicePageTemplate BuildTemplateFromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                return JSONHelper.Deserialize<InvoicePageTemplate>(json);
            }
            catch
            {
                return null;
            }
        }

        public string ToXml()
        {
            DataContractSerializer serializer = new DataContractSerializer(typeof(InvoicePageTemplate));
            var settings = new XmlWriterSettings()
            {
                Indent = true,
                IndentChars = "\t"
            };
            settings.Encoding = Encoding.Unicode;

            StringBuilder result = new StringBuilder();
            using (var writer = XmlWriter.Create(result, settings))
            {
                serializer.WriteObject(writer, this);
            }

            return result.ToString();
        }

        public static InvoicePageTemplate BuildTemplateFromXml(string xml)
        {
            try
            {
                DataContractSerializer serializer = new DataContractSerializer(typeof(InvoicePageTemplate));
                // Patterns saved before the RegexPattern unification carry the legacy contract namespace.
                MemoryStream stream = new MemoryStream(Encoding.Unicode.GetBytes(DocumentExtraction.Pdf.Common.TemplateXmlCompatibility.Upgrade(xml)));
                InvoicePageTemplate template = (InvoicePageTemplate)serializer.ReadObject(stream);

                if (template != null)
                {
                    // Initializing the new options of InvoicePageTemplate for existing templates
                    template.DecimalPoint = template.DecimalPoint ?? ApplicationConstant.DEFAULT_TEMPLATE.INVOICE_DECIMAL_POINT;
                    template.FontSizeRatio = template.FontSizeRatio ?? ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_FONT_SIZE_RATIO;
                    template.RowHeightOffset = template.RowHeightOffset ?? ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_ROW_HEIGHT_OFFSET;
                    template.UnitPrecision = template.UnitPrecision ?? ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_UNIT_PRECISION;
                    template.EmptyAreaLimit = template.EmptyAreaLimit ?? ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_EMPTY_AREA_LIMIT;
                    template.EnableRowDetectionByFontSize = template.EnableRowDetectionByFontSize ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_ROW_DETECTION_BY_FONT_SIZE;
                    template.EnablePreviousRowDuplicationChecking = template.EnablePreviousRowDuplicationChecking ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_PREVIOUS_ROW_DUPLICATION_CHECKING;
                    template.EnableSplittingItemDesc = template.EnableSplittingItemDesc ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_SPLIT_ITEM_DESC;
                    template.EnableApplyNextLineDiscount = template.EnableApplyNextLineDiscount ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_APPLY_NEXTLINE_DICOUNT;
                    template.EnableDiscountedUnitPrice = template.EnableDiscountedUnitPrice ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_DISCOUNTED_UNIT_PRICE;
                    template.AllowZeroLineItem = template.AllowZeroLineItem ?? ApplicationConstant.DEFAULT_TEMPLATE.ALLOW_ZERO_LINE_ITEM;
                    template.EnableExtractionIgnoreMargins = template.EnableExtractionIgnoreMargins ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_EXTRACTION_IGNORE_MARGINS;
                    template.EnableWetItemsAllocation = template.EnableWetItemsAllocation ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_WET_ITEMS_ALLOCATION;
                    template.EnableAutoDetectDetailsTable = template.EnableAutoDetectDetailsTable ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_AUTO_DETECT_DETAILS_TABLE;

                    //Add the brand section if it hasn't been added before
                    InvoiceSection sectionInvoiceDetails = template.FindSectionByType(typeof(SectionInvoiceDetails));
                    if (sectionInvoiceDetails != null)
                    {
                        InvoiceSection detailSectionBrand = sectionInvoiceDetails.FindChildByType(typeof(SectionInvoiceDetailsBrand));
                        if (detailSectionBrand == null)
                        {
                            sectionInvoiceDetails.AddChild(new SectionInvoiceDetailsBrand()
                            {
                                Title = "Brand Name",
                                Keywords = InvoiceDetailKeywords.Brand
                            });
                        }
                    }
                }

                return template;
            }
            catch
            {
                return null;
            }
        }

        public static InvoicePageTemplate BuildDefaultTemplate(string docType = "INVOICE")
        {
            // When creating an instance of InvoicePageTemplate, the new options will be assigned the default values according to ApplicationConstant
            InvoicePageTemplate template = new InvoicePageTemplate();
            template.Title = "Default Template";
            template.DocType = docType;

            InvoiceSection root = template.RootSection;


         
            root.AddChild(new SectionInvoiceIdentifier()
            {
                Title = "Invoice Identifer",
                Keywords = ""
            });

            root.AddChild(new SectionSupplierABN()
            {
                Title = "Supplier ABN",
                Keywords = InvoiceKeywords.SupplierABN
            });

            root.AddChild(new SectionInvoiceNumber()
            {
                Title = "Invoice Number",
                Keywords = InvoiceKeywords.InvoiceNumber
            });

            root.AddChild(new SectionSupplierName()
            {
                Title = "Supplier Name",
                Keywords = InvoiceKeywords.SupplierName
            });


            root.AddChild(new SectionReferenceNumber()
            {
                Title = "Reference Number",
                Keywords = InvoiceKeywords.ReferenceNumber
            });


            root.AddChild(new SectionOrderReferenceNumber()
            {
                Title = "Order Reference Number",
                Keywords = InvoiceKeywords.OrderNumber
            });

            root.AddChild(new SectionInvoiceDate()
            {
                Title = "Invoice Date",
                Keywords = InvoiceKeywords.InvoiceDate
            });

            root.AddChild(new SectionPromisedDate()
            {
                Title = "Promised Date",
                Keywords = InvoiceKeywords.PromisedDate
            });

            root.AddChild(new SectionInvoiceDeliverTo()
            {
                Title = "Deliver To",
                Keywords = InvoiceKeywords.DelieverTo
            });


            root.AddChild(new SectionInvoiceAcceptValue()
            {
                Title = "Invoice Accepted Values",
                Keywords = ""
            });

            root.AddChild(new SectionInvoiceUnacceptedValue()
            {
                Title = "Invoice Unaccepted Values",
                Keywords = ""
            });

            root.AddChild(new SectionInvoiceReplacingValue()
            {
                Title = "Invoice Replacing Values",
                Keywords = ""
            });

            root.AddChild(new SectionPageBreakValue()
            {
                Title = "Page Break Values",
                Keywords = ""
            });

            // Invoice Details
            InvoiceSection details = new SectionInvoiceDetails()
            {
                Title = "Invoice Details",
                Keywords = InvoiceKeywords.InvoiceDetails
            };
            root.AddChild(details);

            details.AddChild(new SectionInvoiceDetailsItemNumber()
            {
                Title = "Item Number",
                Keywords = InvoiceDetailKeywords.ItemNumber
            });

            details.AddChild(new SectionInvoiceDetailsDescription()
            {
                Title = "Item Description",
                Keywords = InvoiceDetailKeywords.Description
            });

            details.AddChild(new SectionInvoiceDetailsQuantity()
            {
                Title = "Quantity",
                Keywords = InvoiceDetailKeywords.Quantity
            });

            details.AddChild(new SectionInvoiceDetailsWeight()
            {
                Title = "Weight",
                Keywords = InvoiceDetailKeywords.Quantity
            });

            details.AddChild(new SectionInvoiceDetailsUnit()
            {
                Title = "Unit",
                Keywords = InvoiceDetailKeywords.Unit
            });

            details.AddChild(new SectionInvoiceDetailsBrand()
            {
                Title = "Brand Name",
                Keywords = InvoiceDetailKeywords.Brand
            });

            details.AddChild(new SectionInvoiceDetailsUnitPrice()
            {
                Title = "Unit Price",
                Keywords = InvoiceDetailKeywords.UnitPrice
            });

            //details.AddChild(new SectionInvoiceDetailsTaxInclusiveUnitPrice()
            //{
            //    Title = "Unit Price Incl Tax",
            //    Keywords = InvoiceDetailKeywords.UnitPrice
            //});

            details.AddChild(new SectionInvoiceDetailsDiscount()
            {
                Title = "Discount Percentage",
                Keywords = InvoiceDetailKeywords.Discount
            });

            details.AddChild(new SectionInvoiceDetailsSubTotal()
            {
                Title = "Sub Total",
                Keywords = InvoiceDetailKeywords.SubTotal
            });

            details.AddChild(new SectionInvoiceDetailsTaxAmount()
            {
                Title = "Tax Amount",
                Keywords = InvoiceDetailKeywords.TaxAmount,
                DecimalPoint = ApplicationConstant.DEFAULT_TEMPLATE.SECTION_TAX_DECIMAL_POINT
            });

            details.AddChild(new SectionInvoiceDetailsWetAmount()
            {
                Title = "WET Amount",
                Keywords = InvoiceDetailKeywords.WetAmount
            });

            details.AddChild(new SectionInvoiceDetailsStockCategory()
            {
                Title = "Stock Category",
                Keywords = InvoiceDetailKeywords.StockCategory
            });

            //total discount
            root.AddChild(new SectionTotalDiscount()
            {
                Title = "Total Discount",
                Keywords = InvoiceKeywords.TotalDiscount
            });

            // Amount and GST
            root.AddChild(new SectionTotalAmountExclGST()
            {
                Title = "Sub-total Excl GST",
                Keywords = InvoiceKeywords.TotalAmountExclGST
            });

            root.AddChild(new SectionFreightExclGST()
            {
                Title = "Freight Excl GST",
                Keywords = InvoiceKeywords.FeightExclGST
            });

            root.AddChild(new SectionAdditionalFee()
            {
                Title = "Additional Fee",
                Keywords = InvoiceKeywords.AdditionalFee
            });

            root.AddChild(new SectionTotalGST()
            {
                Title = "Total GST",
                Keywords = InvoiceKeywords.TotalGST
            });

            //rounding
            root.AddChild(new SectionRounding()
            {
                Title = "Round",
                Keywords = InvoiceKeywords.Rounding
            });

            root.AddChild(new SectionTotalAmountInclGST()
            {
                Title = "Total Amount",
                Keywords = InvoiceKeywords.TotalAmountInclGST, 
            });

            return template;
        }

        public bool IsOCRTemplate()
        {
            bool isOCR = false;

            isOCR = RootSection.IsOCRSection();

            return isOCR;
        }

        /// <summary>
        /// areaNoMargins will be calculated from the template stream
        /// </summary>
        public void SetExtractionIgnoreMargins(bool enable, float offsetX, float offsetY)
        {
            this.EnableExtractionIgnoreMargins = enable;

            if (this.RootSection.Children != null && this.RootSection.Children.Count() > 0)
            {
                this.SetExtractionIgnoreMargins(this.RootSection.Children, enable, offsetX, offsetY);
                /*if (enable)
                {
                    // Call sections' method to calculate its area no margins
                    foreach (var section in this.rootSection.Children)
                    {
                        if (section.IsMapped())
                        {
                            section.Region.SetPureXY(offsetX, offsetY);
                        }
                    }
                }
                else
                {
                    foreach (var section in this.rootSection.Children)
                    {
                        if (section.IsMapped())
                        {
                            section.Region.ResetPureXY();
                        }
                    }
                }*/
            }
        }

        protected void SetExtractionIgnoreMargins(List<InvoiceSection> childSections, bool enable, float offsetX, float offsetY)
        {
            if (enable)
            {
                // Call sections' method to calculate its area no margins
                foreach (var section in childSections)
                {
                    if (section.IsMapped())
                    {
                        section.Region.SetPureXY(offsetX, offsetY);
                    }

                    if (section.Children != null && section.Children.Count() > 0)
                    {
                        SetExtractionIgnoreMargins(section.Children, enable, offsetX, offsetY);
                    }
                }
            }
            else
            {
                foreach (var section in childSections)
                {
                    if (section.IsMapped())
                    {
                        section.Region.ResetPureXY();
                    }

                    if (section.Children != null && section.Children.Count() > 0)
                    {
                        SetExtractionIgnoreMargins(section.Children, enable, offsetX, offsetY);
                    }
                }
            }
        }

        /// <summary>
        /// areaNoMargins will be calculated from the pdf being extracted
        /// </summary>
        public void ApplyExtractionIgnoreMargins(float offsetX, float offsetY)
        {
            if ((bool)this.EnableExtractionIgnoreMargins)
            {
                if (this.RootSection.Children != null && this.RootSection.Children.Count() > 0)
                {
                    // Using recursive method instead
                    ApplyExtractionIgnoreMargins(this.RootSection.Children, offsetX, offsetY);

                    // Call sections' method to calculate its new mapping area that include margins
                    //foreach (var section in this.RootSection.Children)
                    //{
                    //    if (section.IsMapped())
                    //    {
                    //        section.Region.ApplyPureXY(offsetX, offsetY);
                    //    }
                    //}
                }
            }
        }

        protected void ApplyExtractionIgnoreMargins(List<InvoiceSection> childSections, float offsetX, float offsetY)
        {
            foreach (var section in childSections)
            {
                if (section.IsMapped())
                {
                    section.Region.ApplyPureXY(offsetX, offsetY);
                }

                if (section.Children != null && section.Children.Count() > 0)
                {
                    ApplyExtractionIgnoreMargins(section.Children, offsetX, offsetY);
                }
            }
        }

        public List<RectangleF> GetMappedAreas()
        {
            List<RectangleF> areas = new List<RectangleF>();

            if (this.RootSection != null && this.RootSection.Children.Count() > 0)
            {
                MergeChildMappedAreas(this.RootSection.Children, areas);
            }

            return areas;
        }

        protected void MergeChildMappedAreas(List<InvoiceSection> childSections, List<RectangleF> areas)
        {
            foreach (var item in childSections)
            {
                if (item.IsMapped())
                {
                    areas.Add(item.Region.RectangleF);
                }

                if (item.Children != null && item.Children.Count() > 0)
                {
                    MergeChildMappedAreas(item.Children, areas);
                }
            }
        }
    }
}
