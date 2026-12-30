using InvoiceRipperV3.Domain.DataTransfer;
using InvoiceRipperV3.Shared.Utilities.Library;
namespace InvoiceRipperV3.Domain.Entities
{
    public class EmailAttachment
    {
        public Guid EmailAttachmentId { get; set; }
        public Guid EmailMetadataId { get; set; }
        public string OriginalFileName { get; set; }
        public string ContentType { get; set; }
        public ApplicationConstant.ProcessingStateType ProcessingState { get; set; }
        public DateTime CreatedDateTime { get; set; }
        public DateTime LastUpdatedDateTime { get; set; }
        public DocumentType.Type DocumentType { get; set; }

        public EmailAttachment(Guid emailAttachmentId, Guid emailMetadataId, string originalFileName, string contentType, ApplicationConstant.ProcessingStateType processingState, DateTime createdDateTime, DateTime lastUpdatedDateTime, DocumentType.Type documentType)
        {
            EmailAttachmentId = emailAttachmentId;
            EmailMetadataId = emailMetadataId;
            OriginalFileName = originalFileName;
            ContentType = contentType;
            ProcessingState = processingState;
            CreatedDateTime = createdDateTime;
            LastUpdatedDateTime = lastUpdatedDateTime;
            DocumentType = documentType;
        }
    }
}
