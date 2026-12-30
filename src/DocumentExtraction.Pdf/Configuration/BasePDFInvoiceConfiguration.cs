namespace DocumentExtraction.Pdf.Configuration
{
    // Superseded by PdfAppConfiguration / appsettings.json — kept for reference only.
    public class BasePDFInvoiceConfiguration
    {
        public virtual BaseGeneralSettingsConfiguration GeneralSettings { get; set; } = new();
    }
}
