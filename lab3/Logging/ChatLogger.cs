using System.Text;
using System.Net;

namespace lab3.Logging
{
    public class Logger(string filePath)
    {
        private readonly string _filePath = filePath;
        private readonly object _lock = new();

        public void LogActivity(string action, EndPoint endPoint, string messageType, int size, string? reason = null)
        {
            StringBuilder sb = new();
            string logTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            string endPointString = endPoint?.ToString() ?? "unknown";
            string sizeString = size.ToString();
            sb.Append(logTime + " | ").Append(action + " | ").Append(endPointString + " | ").Append(messageType + " | ").Append(sizeString + " | ");
            if (!string.IsNullOrEmpty(reason))
            {
                sb.Append(reason);
            }
            sb.Append('\n');
            lock (_lock)
            {
                File.AppendAllText(_filePath, sb.ToString());
            }
        }
    }
}

