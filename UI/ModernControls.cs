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
/// Khung Card hiện đại có tiêu đề phân khu, viền mảnh, tùy chọn nút mũi tên xanh thu nhỏ/mở rộng ở mép phải
/// và hiệu ứng vệt sáng xanh quét ngang tiêu đề.
/// </summary>
public sealed class SectionCard : Panel
{
    private sealed class SectionHeaderBar : Panel
    {
        private readonly System.Windows.Forms.Timer _sweepTimer = new() { Interval = 24 };
        private TaskCompletionSource? _sweepTcs;
        private DateTime _sweepStartUtc;
        private int _sweepDurationMs;
        private float _sweepProgress; // -0.25 .. 1.25
        private bool _isSweeping;
        private bool _hoverToggle;

        public string TitleText { get; set; } = string.Empty;
        public Color AccentBarColor { get; set; } = ThemeColors.Primary;
        public bool Collapsible { get; set; }
        public bool IsCollapsed { get; set; }
        public bool ShowBottomDivider { get; set; } = true;

        public event EventHandler? ToggleRequested;

        public SectionHeaderBar()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 34;
            BackColor = ThemeColors.CardHeaderBg;

            _sweepTimer.Tick += (_, _) =>
            {
                double elapsed = (DateTime.UtcNow - _sweepStartUtc).TotalMilliseconds;
                if (elapsed >= _sweepDurationMs)
                {
                    StopSweep();
                    return;
                }

                float t = (float)(elapsed / Math.Max(1, _sweepDurationMs));
                // Ease-in-out mượt mà từ mép trái sang mép phải
                _sweepProgress = -0.25f + t * 1.50f;
                Invalidate();
            };
        }

        private Rectangle GetToggleButtonRect()
        {
            const int size = 22;
            return new Rectangle(Math.Max(0, Width - size - 8), (Height - size) / 2, size, size);
        }

        public Task PlaySweepAsync(int durationMs = 1050)
        {
            StopSweep();
            _sweepDurationMs = Math.Max(250, durationMs);
            _sweepStartUtc = DateTime.UtcNow;
            _sweepProgress = -0.25f;
            _isSweeping = true;
            _sweepTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _sweepTimer.Start();
            Invalidate();
            return _sweepTcs.Task;
        }

        public void StopSweep()
        {
            _isSweeping = false;
            _sweepTimer.Stop();
            var tcs = _sweepTcs;
            _sweepTcs = null;
            tcs?.TrySetResult();
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!Collapsible)
                return;

            bool over = GetToggleButtonRect().Contains(e.Location);
            Cursor = Cursors.Hand;
            if (over != _hoverToggle)
            {
                _hoverToggle = over;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverToggle)
            {
                _hoverToggle = false;
                Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (Collapsible && e.Button == MouseButtons.Left)
            {
                ToggleRequested?.Invoke(this, EventArgs.Empty);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width <= 0 || Height <= 0)
                return;

            var g = e.Graphics;

            // 1. Nền tiêu đề
            using (var bgBrush = new SolidBrush(ThemeColors.CardHeaderBg))
            {
                g.FillRectangle(bgBrush, ClientRectangle);
            }

            // 2. Thanh nhấn màu xanh bên trái
            using (var accentBrush = new SolidBrush(AccentBarColor))
            {
                g.FillRectangle(accentBrush, 0, 0, 4, Height);
            }

            // 3. Chữ tiêu đề sắc nét ClearType
            int rightReserve = Collapsible ? 36 : 10;
            var textRect = new Rectangle(14, 0, Math.Max(10, Width - 14 - rightReserve), Height);
            using (var titleFont = new Font("Segoe UI", 9.25f, FontStyle.Bold))
            {
                TextRenderer.DrawText(
                    g,
                    TitleText,
                    titleFont,
                    textRect,
                    ThemeColors.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }

            // 4. Hiệu ứng vệt xanh quét ngang tiêu đề khi mở app lần đầu
            if (_isSweeping)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float bandW = Math.Max(75f, Width * 0.34f);
                float centerX = _sweepProgress * Width;
                float x0 = centerX - bandW / 2f;
                float x1 = centerX + bandW / 2f;
                var sweepRect = new RectangleF(x0 - 4f, 0, bandW + 8f, Height);

                using var sweepBrush = new LinearGradientBrush(
                    new PointF(x0, 0),
                    new PointF(x1, Height * 0.25f),
                    Color.FromArgb(0, 59, 130, 246),
                    Color.FromArgb(0, 59, 130, 246));

                sweepBrush.InterpolationColors = new ColorBlend
                {
                    Colors =
                    [
                        Color.FromArgb(0, 59, 130, 246),
                        Color.FromArgb(95, 59, 130, 246),
                        Color.FromArgb(165, 96, 165, 250),
                        Color.FromArgb(95, 59, 130, 246),
                        Color.FromArgb(0, 59, 130, 246)
                    ],
                    Positions = [0f, 0.28f, 0.50f, 0.72f, 1f]
                };

                g.SetClip(ClientRectangle);
                g.FillRectangle(sweepBrush, sweepRect);
                g.ResetClip();
            }

            // 5. Nút mũi tên màu xanh nhỏ ở mép phải để thu nhỏ / mở rộng
            if (Collapsible)
            {
                var btnRect = GetToggleButtonRect();
                g.SmoothingMode = SmoothingMode.AntiAlias;

                Color pillBg = _hoverToggle
                    ? Color.FromArgb(219, 234, 254)
                    : Color.FromArgb(239, 246, 255);
                using (var pillBrush = new SolidBrush(pillBg))
                using (var pillPen = new Pen(Color.FromArgb(191, 219, 254), 1f))
                using (var path = CreateRoundedRect(btnRect, 5))
                {
                    g.FillPath(pillBrush, path);
                    g.DrawPath(pillPen, path);
                }

                // Mũi tên chevron màu xanh (sổ xuống khi đang thu gọn, hướng lên khi đang mở rộng)
                float cx = btnRect.Left + btnRect.Width / 2f;
                float cy = btnRect.Top + btnRect.Height / 2f;
                PointF[] chevron = IsCollapsed
                    ? [new PointF(cx - 4.2f, cy - 1.8f), new PointF(cx, cy + 2.4f), new PointF(cx + 4.2f, cy - 1.8f)]
                    : [new PointF(cx - 4.2f, cy + 2.0f), new PointF(cx, cy - 2.2f), new PointF(cx + 4.2f, cy + 2.0f)];

                using var chevPen = new Pen(ThemeColors.Primary, 1.9f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };
                g.DrawLines(chevPen, chevron);
            }

            // 6. Đường kẻ phân cách bên dưới header (ẩn khi thu gọn cho gọn viền)
            if (ShowBottomDivider)
            {
                using var divPen = new Pen(ThemeColors.Border, 1);
                g.SmoothingMode = SmoothingMode.None;
                g.DrawLine(divPen, 0, Height - 1, Width, Height - 1);
            }
        }

        private static GraphicsPath CreateRoundedRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _sweepTimer.Stop();
                _sweepTimer.Dispose();
                _sweepTcs?.TrySetResult();
            }
            base.Dispose(disposing);
        }
    }

    private readonly SectionHeaderBar _headerBar;
    private readonly bool _fillBody;
    private bool _isCollapsed;
    private Size _savedExpandedMinSize;
    private DockStyle _savedExpandedDock;
    private bool _hasSavedExpandedLayout;

    public Panel Body { get; }

    public int HeaderHeight => _headerBar.Height;

    public bool IsCollapsed => _isCollapsed;

    public event EventHandler? CollapsedChanged;

    public string Title
    {
        get => _headerBar.TitleText;
        set
        {
            _headerBar.TitleText = value;
            _headerBar.Invalidate();
        }
    }

    public Color AccentColor
    {
        get => _headerBar.AccentBarColor;
        set
        {
            _headerBar.AccentBarColor = value;
            _headerBar.Invalidate();
        }
    }

    public SectionCard(
        string title,
        Color? accentColor = null,
        bool fillBody = false,
        bool collapsible = false,
        bool startCollapsed = false)
    {
        _fillBody = fillBody;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = ThemeColors.CardBackground;
        Padding = new Padding(1);
        Margin = new Padding(0, 0, 0, 10);
        if (!fillBody)
        {
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
        }

        _headerBar = new SectionHeaderBar
        {
            Dock = DockStyle.Top,
            TitleText = title,
            AccentBarColor = accentColor ?? ThemeColors.Primary,
            Collapsible = collapsible
        };
        _headerBar.ToggleRequested += (_, _) => SetCollapsed(!_isCollapsed);

        Body = new Panel
        {
            Dock = fillBody ? DockStyle.Fill : DockStyle.Top,
            AutoSize = !fillBody,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = ThemeColors.CardBackground,
            Padding = new Padding(10, 6, 10, 8)
        };

        Controls.Add(Body);
        Controls.Add(_headerBar);

        if (collapsible && startCollapsed)
            SetCollapsed(true);
    }

    public void SetCollapsed(bool collapsed)
    {
        if (_isCollapsed == collapsed)
            return;

        _isCollapsed = collapsed;
        _headerBar.IsCollapsed = collapsed;
        _headerBar.ShowBottomDivider = !collapsed;

        if (_fillBody)
        {
            if (collapsed)
            {
                if (!_hasSavedExpandedLayout)
                {
                    _savedExpandedMinSize = MinimumSize;
                    _savedExpandedDock = Dock;
                    _hasSavedExpandedLayout = true;
                }

                Body.Visible = false;
                MinimumSize = new Size(0, _headerBar.Height + 2);
                if (Dock == DockStyle.Fill)
                    Dock = DockStyle.Top;
                Height = _headerBar.Height + 2;
            }
            else
            {
                Body.Visible = true;
                if (_hasSavedExpandedLayout)
                {
                    MinimumSize = _savedExpandedMinSize;
                    if (_savedExpandedDock == DockStyle.Fill)
                        Dock = DockStyle.Fill;
                }
            }
        }
        else
        {
            Body.Visible = !collapsed;
        }

        _headerBar.Invalidate();
        Invalidate();
        PerformLayout();
        Parent?.PerformLayout();
        Parent?.Parent?.PerformLayout();
        CollapsedChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task PlayHeaderSweepAsync(int durationMs = 1050) => _headerBar.PlaySweepAsync(durationMs);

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

    /// <summary>Màu vệt sáng lướt qua (mặc định xanh dương nhạt / trắng).</summary>
    public Color ShimmerTintColor { get; set; } = Color.FromArgb(186, 230, 253);

    /// <summary>Màu lõi vệt sáng ở giữa (mặc định trắng pha xanh).</summary>
    public Color ShimmerCoreColor { get; set; } = Color.White;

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

        var tint = ShimmerTintColor;
        var core = ShimmerCoreColor;

        var sweepRect = new RectangleF(x0 - 8f, 0, bandWidth + 16f, Height);
        using var brush = new LinearGradientBrush(
            new PointF(x0, 0),
            new PointF(x1, Height * 0.45f),
            Color.FromArgb(0, tint.R, tint.G, tint.B),
            Color.FromArgb(0, tint.R, tint.G, tint.B));

        brush.InterpolationColors = new ColorBlend
        {
            Colors =
            [
                Color.FromArgb(0, tint.R, tint.G, tint.B),
                Color.FromArgb(165, tint.R, tint.G, tint.B),
                Color.FromArgb(220, core.R, core.G, core.B),
                Color.FromArgb(165, tint.R, tint.G, tint.B),
                Color.FromArgb(0, tint.R, tint.G, tint.B)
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
