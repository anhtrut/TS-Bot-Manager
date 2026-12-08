using System.Text;

namespace BotManager.Services;

public enum LogLevel
{
    Info,
    Warn,
    Error,
    Debug
}

/// <summary>
/// Ghi nhật ký debug phục vụ bảo trì và chẩn đoán lỗi Win32 / UIPI / hộp thoại nạp Config Bank.
/// Vừa phát sự kiện lên giao diện trực tiếp vừa lưu ra file logs/botmanager_debug.log.
/// </summary>
public static class DebugLogger
{
    private static readonly object SyncLock = new();
    private const long MaxLogFileBytes = 2 * 1024 * 1024; // 2 MB

    public static string LogDirectory => Path.Combine(AppContext.BaseDirectory, "logs");
    public static string LogFilePath => Path.Combine(LogDirectory, "botmanager_debug.log");

    public static event Action<string>? EntryLogged;

    public static void Info(string message) => Write(LogLevel.Info, message);
    public static void Warn(string message) => Write(LogLevel.Warn, message);
    public static void Error(string message) => Write(LogLevel.Error, message);
    public static void Debug(string message) => Write(LogLevel.Debug, message);

    public static void Write(LogLevel level, string message)
    {
        string tag = level switch
        {
            LogLevel.Info => "INFO ",
            LogLevel.Warn => "WARN ",
            LogLevel.Error => "ERROR",
            _ => "DEBUG"
        };

        string line = $"[{DateTime.Now:HH:mm:ss.fff}] [{tag}] {message}";

        lock (SyncLock)
        {
            try
            {
                Directory.CreateDirectory(LogDirectory);
                if (File.Exists(LogFilePath))
                {
                    var fi = new FileInfo(LogFilePath);
                    if (fi.Length > MaxLogFileBytes)
                    {
                        string archivePath = Path.Combine(LogDirectory, "botmanager_debug.old.log");
                        File.Copy(LogFilePath, archivePath, overwrite: true);
                        File.WriteAllText(LogFilePath, string.Empty, Encoding.UTF8);
                    }
                }

                File.AppendAllText(LogFilePath, line + Environment.NewLine, Encoding.UTF8);
            }
            catch
            {
                // Tránh làm gián đoạn luồng chính nếu ổ đĩa bị khóa ghi
            }
        }

        EntryLogged?.Invoke(line);
    }
}
