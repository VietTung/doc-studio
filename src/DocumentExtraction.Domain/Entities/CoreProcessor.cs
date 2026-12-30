using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocumentExtraction.Domain.Entities
{
    public class CoreProcessor
    {
        public int Id { get; set; }
        public string KeyName { get; set; }
        public string ClassName { get; set; }
        public string? AdditionalParams { get; set; }
        public DateTime? LastRunTime { get; set; } = null;

        public CoreProcessor()
        {
            KeyName = string.Empty;
            ClassName = string.Empty;
        }
        public CoreProcessor(int id, string keyName, string className, string? additionalParams)
        {
            Id = id;
            KeyName = keyName;
            ClassName = className;
            AdditionalParams = additionalParams;
        }
    }
}
