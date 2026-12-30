namespace DocumentExtraction.Domain.Entities
{
    public class CustomProcessor
    {
        public int Id { get; set; }
        public int CoreProcessorId { get; set; }
        public string ClassName { get; set; }
        public int RunOrder { get; set; }
        public string AdditionalParams { get; set; }
        public int CustomerInformationId { get; set; }

        public CustomProcessor(int id, int coreProcessorId, string className, int runOrder, string additionalParams, int customerInformationId)
        {
            Id = id;
            CoreProcessorId = coreProcessorId;
            ClassName = className;
            RunOrder = runOrder;
            AdditionalParams = additionalParams;
            CustomerInformationId = customerInformationId;
        }
    }
}
