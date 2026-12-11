using System.Text;
using System.Text.RegularExpressions;

namespace BotManager.Services;

/// <summary>
/// Quản lý file cấu hình danh sách Item ID cho tính năng Check Lò (mặc định "item checker.ini").
/// Hỗ trợ lưu/mở từ bất kỳ thư mục nào người dùng muốn và parse linh hoạt danh sách ID cách nhau bằng dấu phẩy.
/// </summary>
public static class ItemCheckerConfigService
{
    public const string DefaultSampleFileName = "item checker.ini";

    public const string DefaultSampleItemsCsv =
        "51701,47082,47033,47064,51637,51147,51540,47033,51269,51198,51221,51616,51627,58096,58021,58033,51556,51153,47068,51648,51068,58028,58019,47048,47031,51192,51542,58024";

    private static readonly string SavedPathStoreFile = Path.Combine(
        AppContext.BaseDirectory,
        "botmanager_item_checker_path.txt");

    public static string DefaultSampleFilePath => Path.Combine(
        AppContext.BaseDirectory,
        DefaultSampleFileName);

    /// <summary>
    /// Đảm bảo file mẫu "item checker.ini" luôn tồn tại cạnh BotManager.exe với danh sách ID mặc định.
    /// </summary>
    public static string EnsureDefaultSampleFileExists()
    {
        string path = DefaultSampleFilePath;
        try
        {
            if (!File.Exists(path))
            {
                string? dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                File.WriteAllText(path, DefaultSampleItemsCsv + Environment.NewLine, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                DebugLogger.Info($"[Check Lò] Đã tự tạo file mẫu mặc định: {path}");
            }
        }
        catch (Exception ex)
        {
            DebugLogger.Warn($"[Check Lò] Không tạo được file mẫu '{path}': {ex.Message}");
        }

        return path;
    }

    /// <summary>
    /// Lấy đường dẫn file .ini cuối cùng người dùng đã chọn, hoặc quay về file mẫu "item checker.ini".
    /// </summary>
    public static string LoadLastOrDefaultFilePath()
    {
        string defaultPath = EnsureDefaultSampleFileExists();

        try
        {
            if (File.Exists(SavedPathStoreFile))
            {
                string saved = File.ReadAllText(SavedPathStoreFile).Trim().Trim('"');
                if (!string.IsNullOrWhiteSpace(saved) && File.Exists(saved))
                    return saved;
            }
        }
        catch { }

        return defaultPath;
    }

    public static void SaveLastFilePath(string filePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return;

            File.WriteAllText(SavedPathStoreFile, Path.GetFullPath(filePath), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch (Exception ex)
        {
            DebugLogger.Warn($"[Check Lò] Không lưu được đường dẫn file gần nhất: {ex.Message}");
        }
    }

    public static string ReadRawText(string filePath)
    {
        if (!File.Exists(filePath))
            return string.Empty;

        return File.ReadAllText(filePath, Encoding.UTF8);
    }

    public static void WriteRawText(string filePath, string content)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        File.WriteAllText(filePath, content ?? string.Empty, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    /// <summary>
    /// Phân tích danh sách Item ID từ nội dung file .ini (các ID ngăn cách bởi dấu phẩy, chấm phẩy hoặc xuống dòng;
    /// tự bỏ qua dòng chú thích ';', '#', tiêu đề '[Section]' và phần tên khóa trước dấu '=' nếu có).
    /// </summary>
    public static (List<string> OrderedUniqueIds, HashSet<string> IdSet) ParseItemIds(string rawContent)
    {
        var ordered = new List<string>();
        var set = new HashSet<string>(StringComparer.Ordinal);

        if (string.IsNullOrWhiteSpace(rawContent))
            return (ordered, set);

        string[] lines = rawContent.Split(["\r\n", "\n", "\r"], StringSplitOptions.RemoveEmptyEntries);
        foreach (string rawLine in lines)
        {
            string line = rawLine.Trim();
            if (string.IsNullOrEmpty(line))
                continue;

            // Bỏ qua dòng chú thích INI hoặc [Section]
            if (line.StartsWith(';') || line.StartsWith('#') || (line.StartsWith('[') && line.EndsWith(']')))
                continue;

            // Cắt chú thích inline nếu có
            int commentIdx = line.IndexOfAny([';', '#']);
            if (commentIdx >= 0)
                line = line[..commentIdx].Trim();

            // Nếu viết theo kiểu key=val (vd: Items=51701,47082,...) -> lấy phần sau dấu '='
            int eqIdx = line.IndexOf('=');
            if (eqIdx >= 0)
                line = line[(eqIdx + 1)..].Trim();

            string[] tokens = line.Split([',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            foreach (string rawToken in tokens)
            {
                string token = rawToken.Trim().Trim('[', ']', '"', '\'');
                if (string.IsNullOrEmpty(token))
                    continue;

                // Chấp nhận chuỗi số nguyên (tối thiểu 3 chữ số để tránh nhầm STT hoặc rác)
                if (Regex.IsMatch(token, @"^\d{3,8}$"))
                {
                    if (set.Add(token))
                        ordered.Add(token);
                }
            }
        }

        return (ordered, set);
    }
}
