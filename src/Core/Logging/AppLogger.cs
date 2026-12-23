using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SyncFrame.Core.Logging
{
    public static class AppLogger
    {
        private static readonly object SyncLock = new object();
        private static readonly List<string> TraceBuffer = new List<string>();
        private static string _baseDir = AppDomain.CurrentDomain.BaseDirectory;
        private static string _logFile = "";
        private static string _logDir = "";
        private static bool _jsonlCleaned = false;
        private static int _writeCount = 0;

        public static bool QuietMode { get; set; }
        public static string LastErrorMessage { get; private set; }

        public static void Initialize(string appDir)
        {
            lock (SyncLock)
            {
                _baseDir = string.IsNullOrEmpty(appDir) ? AppDomain.CurrentDomain.BaseDirectory : appDir;
                _logFile = Path.Combine(_baseDir, "syncframe_error.log");
                _logDir = Path.Combine(_baseDir, "logs");
                LastErrorMessage = "";
            }
        }

        public static void Info(string source, string message, string detail = "")
        {
            Write("INFO", source, message, detail);
        }

        public static void Warn(string source, string message, string detail = "")
        {
            if (QuietMode && source == "ADB") return;
            Write("WARN", source, message, detail);
        }

        public static void Error(string source, string message, string detail = "")
        {
            LastErrorMessage = "[" + source + "] " + message;
            Write("ERR", source, message, detail);
        }

        public static void Exception(string source, Exception ex)
        {
            if (ex == null) return;
            string inner = ex.InnerException != null ? (" | Inner: " + ex.InnerException.Message) : "";
            string stack = ex.StackTrace != null ? ex.StackTrace.Replace("\r", "").Replace("\n", " -> ") : "";
            if (stack.Length > 450) stack = stack.Substring(0, 450) + "...";
            Error(source, ex.Message + inner, stack);
        }

        private static void Write(string level, string source, string message, string detail)
        {
            try
            {
                DateTime now = DateTime.Now;
                string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] [{1}] [{2}] {3}", now, level, source, message);
                if (!string.IsNullOrWhiteSpace(detail))
                {
                    line += "\r\n    " + detail.Trim();
                }

                lock (SyncLock)
                {
                    if (TraceBuffer.Count >= 250) TraceBuffer.RemoveAt(0);
                    TraceBuffer.Add(line);

                    if (string.IsNullOrEmpty(_logFile))
                    {
                        _logFile = Path.Combine(_baseDir, "syncframe_error.log");
                        _logDir = Path.Combine(_baseDir, "logs");
                    }

                    _writeCount++;
                    if ((_writeCount % 25) == 1 && File.Exists(_logFile))
                    {
                        FileInfo fi = new FileInfo(_logFile);
                        if (fi.Length > 524288)
                        {
                            string[] all = File.ReadAllLines(_logFile, Encoding.UTF8);
                            int skip = Math.Max(0, all.Length - 250);
                            List<string> tail = new List<string>();
                            for (int i = skip; i < all.Length; i++) tail.Add(all[i]);
                            File.WriteAllLines(_logFile, tail.ToArray(), new UTF8Encoding(false));
                        }
                    }

                    File.AppendAllText(_logFile, line + "\r\n", new UTF8Encoding(false));

                    if (!Directory.Exists(_logDir)) Directory.CreateDirectory(_logDir);
                    if (!_jsonlCleaned)
                    {
                        _jsonlCleaned = true;
                        DateTime cutoff = now.AddDays(-7);
                        foreach (string jf in Directory.GetFiles(_logDir, "syncframe_*.jsonl"))
                        {
                            try
                            {
                                if (File.GetLastWriteTime(jf) < cutoff) File.Delete(jf);
                            }
                            catch { }
                        }
                    }
                    string jPath = Path.Combine(_logDir, "syncframe_" + now.ToString("yyyyMMdd") + ".jsonl");
                    string jLine = "{\"ts\":\"" + EscapeJson(now.ToString("o")) + "\",\"lvl\":\"" + EscapeJson(level) +
                                   "\",\"src\":\"" + EscapeJson(source) + "\",\"msg\":\"" + EscapeJson(message) +
                                   "\",\"det\":\"" + EscapeJson(detail) + "\"}\r\n";
                    File.AppendAllText(jPath, jLine, new UTF8Encoding(false));
                }
            }
            catch { }
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
        }

        public static List<string> GetRecentTrace(int maxLines)
        {
            lock (SyncLock)
            {
                int skip = Math.Max(0, TraceBuffer.Count - maxLines);
                List<string> outList = new List<string>();
                for (int i = skip; i < TraceBuffer.Count; i++) outList.Add(TraceBuffer[i]);
                return outList;
            }
        }

        public static string GetLogFileTail(int maxLines)
        {
            lock (SyncLock)
            {
                try
                {
                    if (string.IsNullOrEmpty(_logFile) || !File.Exists(_logFile)) return "";
                    string[] all = File.ReadAllLines(_logFile, Encoding.UTF8);
                    int skip = Math.Max(0, all.Length - maxLines);
                    StringBuilder sb = new StringBuilder();
                    for (int i = skip; i < all.Length; i++) sb.AppendLine(all[i]);
                    return sb.ToString().TrimEnd();
                }
                catch { return ""; }
            }
        }
    }
}
