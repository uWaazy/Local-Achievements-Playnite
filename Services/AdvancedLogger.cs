using Playnite.SDK;
using System;
using System.Diagnostics;
using System.IO;

namespace LocalAchievements.Services
{
    public static class AdvancedLogger
    {
        private static readonly ILogger playniteLogger = LogManager.GetLogger();
        private static readonly object fileLock = new object();
        private const long MaxLogBytes = 1024 * 1024;
        private static string logPath;

        public static string LogFilePath => logPath;

        public static void Initialize(string directory)
        {
            try
            {
                Directory.CreateDirectory(directory);
                logPath = Path.Combine(directory, "LocalAchievements.log");
            }
            catch { }
        }

        public static void Log(string message)
        {
            if (string.IsNullOrEmpty(message)) return;

            try { playniteLogger.Info(message); } catch { }

            if (logPath == null) return;

            lock (fileLock)
            {
                try
                {
                    var info = new FileInfo(logPath);
                    if (info.Exists && info.Length > MaxLogBytes)
                    {
                        string old = logPath + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(logPath, old);
                    }
                    File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
                }
                catch { }
            }
        }

        public static void OpenLogLocation()
        {
            try
            {
                if (string.IsNullOrEmpty(logPath)) return;

                if (File.Exists(logPath))
                    Process.Start("explorer.exe", $"/select,\"{logPath}\"");
                else
                    Process.Start("explorer.exe", $"\"{Path.GetDirectoryName(logPath)}\"");
            }
            catch (Exception ex)
            {
                playniteLogger.Error(ex, "Failed to open the log folder.");
            }
        }

        public static void LogBinaryDump(byte[] fileBytes) { }
        public static void LogMatchAttempt(string apiName, byte[] apiNameBytes, bool matchFound) { }

        public static string SanitizeText(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            string cleaned = text.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
            try
            {
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(profile))
                {
                    cleaned = ReplaceIgnoreCase(cleaned, profile, "%USERPROFILE%");
                    string forward = profile.Replace('\\', '/');
                    if (forward != profile)
                        cleaned = ReplaceIgnoreCase(cleaned, forward, "%USERPROFILE%");
                }
            }
            catch { }
            return cleaned;
        }

        public static string FormatException(Exception ex)
        {
            if (ex == null) return "Unknown error";
            string type = ex.GetType().Name;
            string msg = SanitizeText(ex.Message)?.Trim();
            return string.IsNullOrEmpty(msg) ? type : $"{type}: {msg}";
        }

        private static string ReplaceIgnoreCase(string input, string oldValue, string newValue)
        {
            if (string.IsNullOrEmpty(input) || string.IsNullOrEmpty(oldValue)) return input;
            int idx = input.IndexOf(oldValue, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return input;

            var sb = new System.Text.StringBuilder(input.Length);
            int pos = 0;
            while (idx >= 0)
            {
                sb.Append(input, pos, idx - pos);
                sb.Append(newValue);
                pos = idx + oldValue.Length;
                idx = input.IndexOf(oldValue, pos, StringComparison.OrdinalIgnoreCase);
            }
            sb.Append(input, pos, input.Length - pos);
            return sb.ToString();
        }
    }
}
