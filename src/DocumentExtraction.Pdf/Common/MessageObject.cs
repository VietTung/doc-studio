using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocumentExtraction.Pdf.Common
{
    public class MessageObject
    {
        public bool isSuccess { get; set; }

        public string message { get; set; }

        public object AdditionalData { get; set; }

        public MessageObject()
        {
            
        }

        public MessageObject(bool success, string message)
        {
            this.isSuccess = success;
            this.message = message;
        }


        public MessageObject(bool success, Exception ex)
        {
            this.isSuccess = success;

            if(ex != null)
            {
                this.message = ex.Message;
                if(ex.InnerException != null)
                {
                    this.message += " InnerException:" + ex.InnerException.Message;
                }
            }
        }
    }
}
