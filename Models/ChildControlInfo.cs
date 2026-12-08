namespace BotManager.Models;

public enum ControlKind
{
    Button,
    Edit,
    ComboBox,
    TabControl,
    Other
}

/// <summary>
/// Đại diện cho một control con (nút bấm, ô nhập, checkbox...) bên trong cửa sổ ứng dụng đích.
/// </summary>
public sealed class ChildControlInfo
{
    public IntPtr Hwnd { get; init; }
    public string Text { get; init; } = string.Empty;
    public string NormalizedText { get; init; } = string.Empty;
    public string ClassName { get; init; } = string.Empty;
    public ControlKind Kind { get; init; }
    public int RelX { get; init; }
    public int RelY { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public bool IsVisible { get; init; }
    public bool IsEnabled { get; init; }

    public int CenterX => RelX + Width / 2;
    public int CenterY => RelY + Height / 2;
    public int Right => RelX + Width;
    public string HwndHex => $"0x{Hwnd.ToInt64():X8}";
}
