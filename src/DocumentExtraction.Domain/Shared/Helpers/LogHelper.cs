using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocumentExtraction.Domain.Shared.Helpers
{
    public class LogHelper 
    {
        private enum LogType
        {
            Info,
            Warning,
            Error
        }
        private int _indentLevel = 0;

        private bool _isTestMode = false;
        private class LogAnalysis
        {
            public LogType logLevel { get; set; } = LogType.Info;

            public int logScopeLevel { get; set; } = 0;
            public string Message { get; set; } = null!;
        }

        private List<LogAnalysis> _logAnalyses = new List<LogAnalysis>();

        private StringBuilder _logBuilder = new StringBuilder();

        private readonly string _inddentString = "  ";

        public int GetWarningCount() => _logAnalyses.Count(x => x.logLevel == LogType.Warning);
        public int GetErrorCount() => _logAnalyses.Count(x => x.logLevel == LogType.Error);

        public void PushIndent() => _indentLevel++;

        public void PopIndent() => _indentLevel = Math.Max(0, _indentLevel - 1);

        public void AppendWarning(string message)
        {
            AppendLine(message, LogType.Warning);
        }

        public void AppendError(string message)
        {
            AppendLine(message, LogType.Error);
        }

        public void AppendInfo(string message)
        {
            AppendLine(message, LogType.Info);
        }

        //Redirect previous use cases of AppendLine method to AppendInfo
        public void AppendLine(string message)
        {
            AppendInfo(message);
        }

        private void AppendLine(string message, LogType type = LogType.Info)
        {
            _logAnalyses.Add(new LogAnalysis { logLevel = type, logScopeLevel = _indentLevel, Message = message });
            var indent = string.Concat(Enumerable.Repeat(_inddentString, _indentLevel));
            _logBuilder.AppendLine(indent + type.ToString().ToUpper() + ":" + message);
        }

        public LogHelper() { }
        public LogHelper(LogHelper helper) 
        { 
            this._logBuilder = helper._logBuilder; 
            this._indentLevel = helper._indentLevel; 
            this._isTestMode = helper._isTestMode; 
        }

        public override string ToString() => _logBuilder.ToString();

        public IDisposable BeginScope(string? title = null)
        {
            if (!string.IsNullOrEmpty(title))
                AppendInfo(title);

            PushIndent();
            return new IndentedLog(this);
        }

        private class IndentedLog : IDisposable
        {
            private readonly LogHelper _logger;
            public IndentedLog(LogHelper logger) => _logger = logger;

            public void Dispose() { _logger.AppendLine("DONE");  _logger.PopIndent(); }
        }
    }
}
