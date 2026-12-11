using System.Drawing.Drawing2D;

namespace BotManager.UI;

public static class ThemeColors
{
    // 50% Trắng | 30% Xám trắng | 20% Xanh dương gradient nhẹ
    public static readonly Color PageBackground = Color.FromArgb(243, 244, 246);      // Gray 100 (xám trắng)
    public static readonly Color CardBackground = Color.White;                         // Trắng
    public static readonly Color CardHeaderBg = Color.FromArgb(248, 250, 252);        // Slate 50 (xám trắng)
    public static readonly Color Border = Color.FromArgb(226, 232, 240);              // Slate 200 (viền mảnh)
    public static readonly Color TextPrimary = Color.FromArgb(15, 23, 42);            // Slate 900
    public static readonly Color TextSecondary = Color.FromArgb(100, 116, 139);       // Slate 500
    public static readonly Color Primary = Color.FromArgb(37, 99, 235);               // Blue 600
    public static readonly Color PrimaryLight = Color.FromArgb(59, 130, 246);         // Blue 500
    public static readonly Color PrimaryDark = Color.FromArgb(30, 64, 175);           // Blue 800
    public static readonly Color PrimaryHover = Color.FromArgb(29, 78, 216);          // Blue 700
    public static readonly Color Success = Color.FromArgb(37, 99, 235);               // Đồng bộ xanh dương hiện đại
    public static readonly Color Warning = Color.FromArgb(71, 85, 105);               // Xám đậm tinh tế
    public static readonly Color Danger = Color.FromArgb(220, 38, 38);                // Red 600 (chỉ dùng cho Hủy/Đóng)
    public static readonly Color SecondaryBtnBg = Color.FromArgb(248, 250, 252);      // Xám trắng
    public static readonly Color SecondaryBtnHover = Color.FromArgb(241, 245, 249);   // Slate 100
    public static readonly Color GridAltRow = Color.FromArgb(248, 250, 252);
    public static readonly Color GridSelect = Color.FromArgb(219, 234, 254);          // Blue 100
}

public sealed class GradientPanel : Panel
{
    public Color StartColor { get; set; } = ThemeColors.PrimaryDark;
    public Color EndColor { get; set; } = ThemeColors.PrimaryLight;

    public GradientPanel()
    {
        DoubleBuffered = true;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (Width <= 0 || Height <= 0)
        {
            base.OnPaintBackground(e);
            return;
        }

        using var brush = new LinearGradientBrush(ClientRectangle, StartColor, EndColor, LinearGradientMode.Horizontal);
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }
}

/// <summary>
/// Khung Card hiện đại có tiêu đề phân khu và viền mảnh.
/// </summary>
public sealed class SectionCard : Panel
{
    private readonly Panel _headerPanel;
    private readonly Label _titleLabel;
    private readonly Panel _accentBar;

    public Panel Body { get; }

    public string Title
    {
        get => _titleLabel.Text;
        set => _titleLabel.Text = value;
    }

    public Color AccentColor
    {
        get => _accentBar.BackColor;
        set => _accentBar.BackColor = value;
    }

    public SectionCard(string title, Color? accentColor = null, bool fillBody = false)
    {
        DoubleBuffered = true;
        BackColor = ThemeColors.CardBackground;
        Padding = new Padding(1);
        Margin = new Padding(0, 0, 0, 10);
        if (!fillBody)
        {
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
        }

        _headerPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 34,
            BackColor = ThemeColors.CardHeaderBg,
            Padding = new Padding(0)
        };

        _accentBar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 4,
            BackColor = accentColor ?? ThemeColors.Primary
        };

        _titleLabel = new Label
        {
            Dock = DockStyle.Fill,
            Text = title,
            Font = new Font("Segoe UI", 9.25f, FontStyle.Bold),
            ForeColor = ThemeColors.TextPrimary,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 8, 0)
        };

        var headerDivider = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 1,
            BackColor = ThemeColors.Border
        };

        _headerPanel.Controls.Add(_titleLabel);
        _headerPanel.Controls.Add(_accentBar);
        _headerPanel.Controls.Add(headerDivider);

        Body = new Panel
        {
            Dock = fillBody ? DockStyle.Fill : DockStyle.Top,
            AutoSize = !fillBody,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = ThemeColors.CardBackground,
            Padding = new Padding(12, 10, 12, 10)
        };

        Controls.Add(Body);
        Controls.Add(_headerPanel);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(ThemeColors.Border, 1);
        e.Graphics.SmoothingMode = SmoothingMode.None;
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}

/// <summary>
/// DataGridView bật DoubleBuffered để cuộn mượt không nhấp nháy.
/// </summary>
public sealed class ModernDataGridView : DataGridView
{
    public ModernDataGridView()
    {
        DoubleBuffered = true;
        BackgroundColor = Color.White;
        BorderStyle = BorderStyle.FixedSingle;
        CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        GridColor = Color.FromArgb(226, 232, 240);
        RowHeadersVisible = false;
        AllowUserToAddRows = false;
        AllowUserToDeleteRows = false;
        AllowUserToResizeRows = false;
        MultiSelect = false;
        SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
        EnableHeadersVisualStyles = false;

        ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        ColumnHeadersHeight = 32;
        ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = ThemeColors.CardHeaderBg,
            ForeColor = ThemeColors.TextPrimary,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            SelectionBackColor = ThemeColors.CardHeaderBg,
            SelectionForeColor = ThemeColors.TextPrimary,
            Padding = new Padding(4, 0, 4, 0)
        };

        DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Color.White,
            ForeColor = ThemeColors.TextPrimary,
            SelectionBackColor = ThemeColors.GridSelect,
            SelectionForeColor = ThemeColors.TextPrimary,
            Font = new Font("Segoe UI", 9f),
            Padding = new Padding(4, 2, 4, 2)
        };

        AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = ThemeColors.GridAltRow,
            ForeColor = ThemeColors.TextPrimary,
            SelectionBackColor = ThemeColors.GridSelect,
            SelectionForeColor = ThemeColors.TextPrimary
        };

        RowTemplate.Height = 28;
    }
}

public static class ButtonStyler
{
    public static Button CreatePrimary(string text, int height = 32)
    {
        var btn = CreateBase(text, height);
        btn.BackColor = ThemeColors.Primary;
        btn.ForeColor = Color.White;
        btn.FlatAppearance.MouseOverBackColor = ThemeColors.PrimaryHover;
        return btn;
    }

    public static Button CreateSuccess(string text, int height = 32)
    {
        var btn = CreateBase(text, height);
        btn.BackColor = ThemeColors.Success;
        btn.ForeColor = Color.White;
        btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(21, 128, 61);
        return btn;
    }

    public static Button CreateWarning(string text, int height = 32)
    {
        var btn = CreateBase(text, height);
        btn.BackColor = ThemeColors.Warning;
        btn.ForeColor = Color.White;
        btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(180, 83, 9);
        return btn;
    }

    public static Button CreateDanger(string text, int height = 32)
    {
        var btn = CreateBase(text, height);
        btn.BackColor = ThemeColors.Danger;
        btn.ForeColor = Color.White;
        btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 28, 28);
        return btn;
    }

    public static Button CreateSecondary(string text, int height = 30)
    {
        var btn = CreateBase(text, height);
        btn.BackColor = ThemeColors.SecondaryBtnBg;
        btn.ForeColor = ThemeColors.TextPrimary;
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.BorderColor = ThemeColors.Border;
        btn.FlatAppearance.MouseOverBackColor = ThemeColors.SecondaryBtnHover;
        return btn;
    }

    private static Button CreateBase(string text, int height)
    {
        return new Button
        {
            Text = text,
            Height = height,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            UseVisualStyleBackColor = false,
            FlatAppearance = { BorderSize = 0 }
        };
    }
}

/// <summary>
/// Nút Header hiện đại hỗ trợ hiệu ứng quét vệt sáng trắng-xanh nhạt (shimmer) khi khởi động tính năng.
/// </summary>
public sealed class ShimmerHeaderButton : Button
{
    private readonly System.Windows.Forms.Timer _shimmerTimer = new() { Interval = 30 };
    private DateTime _shimmerEndAt;
    private float _shimmerProgress; // 0..1
    private bool _shimmerActive;

    public ShimmerHeaderButton()
    {
        DoubleBuffered = true;
        FlatStyle = FlatStyle.Flat;
        Cursor = Cursors.Hand;
        UseVisualStyleBackColor = false;
        FlatAppearance.BorderSize = 0;

        _shimmerTimer.Tick += (_, _) =>
        {
            if (DateTime.UtcNow >= _shimmerEndAt)
            {
                StopShimmer();
                return;
            }

            _shimmerProgress += 0.032f;
            if (_shimmerProgress > 1.35f)
                _shimmerProgress = -0.35f;

            Invalidate();
        };
    }

    public void StartShimmer(double durationSeconds = 5.0)
    {
        _shimmerEndAt = DateTime.UtcNow.AddSeconds(durationSeconds);
        _shimmerProgress = -0.35f;
        _shimmerActive = true;
        _shimmerTimer.Start();
        Invalidate();
    }

    public void StopShimmer()
    {
        _shimmerActive = false;
        _shimmerTimer.Stop();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        base.OnPaint(pevent);

        if (!_shimmerActive || Width <= 0 || Height <= 0)
            return;

        var g = pevent.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        float bandWidth = Math.Max(36f, Width * 0.42f);
        float centerX = _shimmerProgress * Width;
        float x0 = centerX - bandWidth / 2f;
        float x1 = centerX + bandWidth / 2f;

        var sweepRect = new RectangleF(x0 - 8f, 0, bandWidth + 16f, Height);
        using var brush = new LinearGradientBrush(
            new PointF(x0, 0),
            new PointF(x1, Height * 0.45f),
            Color.FromArgb(0, 224, 242, 254),
            Color.FromArgb(0, 224, 242, 254));

        brush.InterpolationColors = new ColorBlend
        {
            Colors =
            [
                Color.FromArgb(0, 186, 230, 253),
                Color.FromArgb(145, 224, 242, 254),
                Color.FromArgb(205, 255, 255, 255),
                Color.FromArgb(145, 224, 242, 254),
                Color.FromArgb(0, 186, 230, 253)
            ],
            Positions = [0f, 0.30f, 0.50f, 0.70f, 1f]
        };

        g.SetClip(ClientRectangle);
        g.FillRectangle(brush, sweepRect);
        g.ResetClip();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _shimmerTimer.Dispose();
        base.Dispose(disposing);
    }
}
