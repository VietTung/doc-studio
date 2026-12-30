using DocumentExtraction.Pdf.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DocumentExtraction.Pdf.Util
{
    public static class TaskHelper
    {
        public static T RunTask<T>(Func<T> function, CancellationTokenSource tokenSource, int timeoutInSecs = 0)
        {
            timeoutInSecs = timeoutInSecs == 0 ? 10 : timeoutInSecs;

            Task<T> task = Task.Run(function);
            if (task.Wait(TimeSpan.FromSeconds(timeoutInSecs)))
            {
                return task.Result;
            }
            else
            {
                tokenSource.Cancel();
                return default(T);
            }
        }
    }
}
