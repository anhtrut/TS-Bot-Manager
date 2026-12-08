namespace BotManager.Models;

/// <summary>
/// Đại diện cho một mốc lịch trình Config Bank trong chế độ Luân phiên (vòng lặp 24h).
/// </summary>
public sealed class RotationScheduleSlot
{
    public int Hour { get; set; }
    public int Minute { get; set; }
    public string ConfigBankDir { get; set; } = string.Empty;
    public bool UseSpecial { get; set; }
    public int SpecialCount { get; set; } = 3;

    [System.Text.Json.Serialization.JsonIgnore]
    public int IniFileCount { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string RuntimeStatus { get; set; } = "Chờ lượt";

    [System.Text.Json.Serialization.JsonIgnore]
    public string SpecialDisplayText => UseSpecial ? $"Có (×{SpecialCount})" : "Không";

    [System.Text.Json.Serialization.JsonIgnore]
    public string FolderDisplayName =>
        string.IsNullOrWhiteSpace(ConfigBankDir)
            ? string.Empty
            : Path.GetFileName(ConfigBankDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

    [System.Text.Json.Serialization.JsonIgnore]
    public string TimeText => $"{Hour:00}:{Minute:00}";

    /// <summary>
    /// Tổng số phút chuẩn hóa trong ngày (0..1439; 24:00 = 0, HH:60 = (HH+1):00).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int NormalizedMinutesOfDay => ((Hour * 60) + Minute) % (24 * 60);

    public DateTime ComputeNextOccurrence(DateTime afterTime)
    {
        DateTime candidate = afterTime.Date.AddHours(Hour).AddMinutes(Minute);
        while (candidate <= afterTime)
            candidate = candidate.AddDays(1);
        return candidate;
    }
}
