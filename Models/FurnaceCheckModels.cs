using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace BotManager.Models;

/// <summary>
/// Trạng thái kiểm tra & mua của một vật phẩm trong chức năng Check Lò.
/// </summary>
public enum FurnaceCheckActionStatus
{
    /// <summary>Đã kiểm tra Thùng đồ: CHƯA có trong thùng đồ (mặc định tick sẵn để mua).</summary>
    NotInInventory,

    /// <summary>Đã kiểm tra Thùng đồ: ĐÃ CÓ sẵn trong thùng đồ.</summary>
    OwnedInInventory,

    /// <summary>Không đọc được tab Thùng đồ -> Bảng nên chưa rõ đã có hay chưa.</summary>
    UnknownInventory,

    /// <summary>Người dùng đã chọn và Bot Manager đã double-click mua thành công.</summary>
    AutoBought,

    /// <summary>Thao tác double-click mua bị lỗi (có thể tick chọn lại để thử mua lại).</summary>
    BuyFailed
}

/// <summary>
/// Một dòng vật phẩm được quét trực tiếp từ bảng Lò thường / Lò hoàng kim trên cửa sổ Alla AI.
/// </summary>
public sealed record FurnaceItemMatch(
    string FurnaceTabName,
    string FurnaceSectionName,
    string ItemId,
    string ItemDisplayName,
    string PriceText,
    AutomationElement RowElement,
    AutomationElement ClickTargetElement);

/// <summary>
/// Một dòng kết quả thống kê trong chức năng Check Lò (có lưu chính xác vị trí tài khoản phụ AccountSlot: 1, 2, 3, 4, 5).
/// </summary>
public sealed record FurnaceCheckReportEntry(
    uint ProcessId,
    string WindowTitle,
    int AccountSlot,
    string AccountName,
    string FurnaceTabName,
    string FurnaceSectionName,
    string ItemId,
    string ItemDisplayName,
    string PriceText,
    FurnaceCheckActionStatus Status,
    string Note)
{
    private static readonly Regex LeadingBracketIdRegex = new(@"^\s*\[\d+\]\s*", RegexOptions.Compiled);
    private static readonly Regex ShortKimToaRegex = new(@"^K\.\s*T[ỏo]a\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex RecordNameFieldRegex = new(@"Name\s*=\s*([^,}]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Vị trí tài khoản phụ (1..5) để hiển thị trên bảng và chọn đúng tab khi mua.</summary>
    public string AccountSlotLabel => AccountSlot > 0 ? AccountSlot.ToString() : "-";

    /// <summary>Tên lò ngắn gọn để tiết kiệm không gian hiển thị (vd: "Lò bí cấp", "Lò kim tỏa HK").</summary>
    public string FurnaceShortName => string.IsNullOrWhiteSpace(FurnaceSectionName)
        ? FurnaceTabName
        : FurnaceSectionName;

    /// <summary>Tên vật phẩm sạch đã tách bỏ phần [ID] ở đầu (vd: "Bí Cấp Tôn Sách", "Kim Tỏa Thái Sử Từ").</summary>
    public string CleanItemName => FormatCleanItemName(ItemDisplayName);

    public bool IsSelectableForBuy => Status != FurnaceCheckActionStatus.AutoBought;

    public string StatusLabel => Status switch
    {
        FurnaceCheckActionStatus.NotInInventory => "Chưa có trong thùng",
        FurnaceCheckActionStatus.OwnedInInventory => "Đã có trong thùng",
        FurnaceCheckActionStatus.UnknownInventory => "Chưa rõ thùng đồ",
        FurnaceCheckActionStatus.AutoBought => "Đã mua",
        FurnaceCheckActionStatus.BuyFailed => "Lỗi mua",
        _ => Status.ToString()
    };

    public static string FormatCleanItemName(string rawDisplayName)
    {
        if (string.IsNullOrWhiteSpace(rawDisplayName))
            return string.Empty;

        string working = rawDisplayName.Trim();

        // Phòng thủ nếu chuỗi vẫn là C# record dump kiểu "Item: FurnaceOffer { ..., Name = [51648] Bí Cấp Tôn Sách, Icon = ... }"
        if (working.Contains("Name =", StringComparison.OrdinalIgnoreCase)
            || working.StartsWith("Item:", StringComparison.OrdinalIgnoreCase))
        {
            var m = RecordNameFieldRegex.Match(working);
            if (m.Success)
                working = m.Groups[1].Value.Trim();
        }

        string cleaned = LeadingBracketIdRegex.Replace(working, string.Empty).Trim();
        if (string.IsNullOrEmpty(cleaned))
            return working;

        cleaned = ShortKimToaRegex.Replace(cleaned, "Kim Tỏa");
        return cleaned;
    }
}

/// <summary>
/// Tùy chọn loại lò cần quét trong Check Lò.
/// </summary>
public sealed record FurnaceScanOptions(
    bool ScanSkillAndSealFurnace = true,
    bool ScanEquipmentFurnace = false,
    string TargetEquipmentPriceDigits = "1340",
    bool BypassEquipmentPriceFilter = false)
{
    public bool HasAnySelected => ScanSkillAndSealFurnace || ScanEquipmentFurnace;
}

/// <summary>
/// Kết quả tổng hợp sau khi chạy Check Lò trên một tiến trình Alla AI.
/// </summary>
public sealed record FurnaceWindowCheckResult(
    bool Success,
    int AccountsScanned,
    List<FurnaceCheckReportEntry> Entries,
    string? Error);
