namespace BotManager.Models;

/// <summary>
/// Đại diện cho một cửa sổ hiển thị thuộc tiến trình .exe đang chạy.
/// </summary>
public sealed class WindowInfo
{
    public bool IsSelected { get; set; }
    public bool IsControlled { get; set; }
    public IntPtr Hwnd { get; init; }
    public uint ProcessId { get; init; }
    public string ProcessName { get; init; } = string.Empty;
    public string? ExePath { get; init; }
    public string Title { get; set; } = string.Empty;
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }

    public string HwndHex => $"0x{Hwnd.ToInt64():X8}";
    public string GeometryText => $"{Width} × {Height} @ ({X}, {Y})";
    public string ControlStatusText => IsControlled ? "● Đang điều khiển" : "—";
}
