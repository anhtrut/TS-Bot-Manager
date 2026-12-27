using System.Drawing.Drawing2D;

namespace BotManager.UI;

public static class ThemeColors
{
    // Industrial dashboard: neutral surfaces, graphite controls and a restrained signal yellow.
    public static readonly Color PageBackground = Color.FromArgb(239, 239, 234);
    public static readonly Color CardBackground = Color.White;
    public static readonly Color CardHeaderBg = Color.FromArgb(230, 230, 224);
    public static readonly Color Border = Color.FromArgb(196, 198, 191);
    public static readonly Color TextPrimary = Color.FromArgb(25, 27, 27);
    public static readonly Color TextSecondary = Color.FromArgb(92, 96, 93);
    public static readonly Color Primary = Color.FromArgb(32, 34, 35);
    public static readonly Color PrimaryLight = Color.FromArgb(47, 50, 50);
    public static readonly Color PrimaryDark = Color.FromArgb(20, 22, 23);
    public static readonly Color PrimaryHover = Color.FromArgb(57, 60, 60);
    public static readonly Color Accent = Color.FromArgb(245, 210, 27);
    public static readonly Color AccentHover = Color.FromArgb(226, 190, 11);
    public static readonly Color AccentSoft = Color.FromArgb(255, 245, 190);
    public static readonly Color AccentInk = Color.FromArgb(103, 77, 0);
    public static readonly Color HeaderTextMuted = Color.FromArgb(207, 211, 207);
    public static readonly Color Success = Primary;
    public static readonly Color Warning = Color.FromArgb(111, 80, 0);
    public static readonly Color Danger = Color.FromArgb(169, 50, 43);
    public static readonly Color SecondaryBtnBg = Color.FromArgb(248, 248, 244);
    public static readonly Color SecondaryBtnHover = Color.FromArgb(231, 232, 226);
    public static readonly Color GridAltRow = Color.FromArgb(246, 246, 242);
    public static readonly Color GridSelect = AccentSoft;
}

internal static class ThemeMotion
{
    public static bool Enabled => !SystemInformation.HighContrast && System.Windows.SystemParameters.ClientAreaAnimation;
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

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var accent = new SolidBrush(ThemeColors.Accent);
        using var divider = new Pen(Color.FromArgb(86, 89, 85));
        e.Graphics.FillRectangle(accent, 0, 0, 4, Height);
        e.Graphics.DrawLine(divider, 4, Height - 1, Width, Height - 1);
    }
}

/// <summary>
/// Card with a signal strip and a brief scanning line on startup.
/// </summary>
public sealed class SectionCard : Panel
{
    private sealed class SectionHeaderBar : Panel
    {
        private readonly System.Windows.Forms.Timer _sweepTimer = new() { Interval = 16 };
        private TaskCompletionSource? _sweepTcs;
        private DateTime _sweepStartUtc;
        private int _sweepDurationMs;
        private float _sweepProgress; // -0.05 .. 1.05
        private bool _isSweeping;
        private bool _hoverToggle;

        public string TitleText { get; set; } = string.Empty;
        public Color AccentBarColor { get; set; } = ThemeColors.Accent;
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
                _sweepProgress = -0.05f + (1f - MathF.Pow(1f - t, 2f)) * 1.10f;
                Invalidate();
            };
        }

        private Rectangle GetToggleButtonRect()
        {
            const int size = 22;
            return new Rectangle(Math.Max(0, Width - size - 8), (Height - size) / 2, size, size);
        }

        public Task PlaySweepAsync(int durationMs = 620)
        {
            StopSweep();
            if (!ThemeMotion.Enabled)
                return Task.CompletedTask;

            _sweepDurationMs = Math.Max(220, durationMs);
            _sweepStartUtc = DateTime.UtcNow;
            _sweepProgress = -0.05f;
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

            // Yellow signal strip and an angled end cap.
            using (var accentBrush = new SolidBrush(AccentBarColor))
            {
                g.FillRectangle(accentBrush, 0, 0, 4, Height);
                g.FillPolygon(accentBrush, new Point[] { new(4, 0), new(12, 0), new(4, 8) });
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

            // Compact square toggle.
            if (Collapsible)
            {
                var btnRect = GetToggleButtonRect();
                g.SmoothingMode = SmoothingMode.AntiAlias;

                Color pillBg = _hoverToggle ? ThemeColors.AccentSoft : ThemeColors.SecondaryBtnBg;
                using (var pillBrush = new SolidBrush(pillBg))
                using (var pillPen = new Pen(ThemeColors.Border, 1f))
                {
                    g.FillRectangle(pillBrush, btnRect);
                    g.DrawRectangle(pillPen, btnRect);
                }

                // Mũi tên chevron màu than (sổ xuống khi đang thu gọn, hướng lên khi đang mở rộng)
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

            // Startup signal passes across the whole numbered section, including its toggle.
            if (_isSweeping)
            {
                float bandWidth = Math.Max(72f, Math.Min(110f, Width * 0.18f));
                float centerX = _sweepProgress * Width;
                float left = centerX - bandWidth / 2f;
                using var sweep = new LinearGradientBrush(
                    new PointF(left, 0), new PointF(left + bandWidth, 0),
                    Color.FromArgb(0, ThemeColors.Accent), Color.FromArgb(0, ThemeColors.Accent));
                sweep.InterpolationColors = new ColorBlend
                {
                    Colors =
                    [
                        Color.FromArgb(0, ThemeColors.Accent),
                        Color.FromArgb(45, ThemeColors.Accent),
                        Color.FromArgb(125, ThemeColors.Accent),
                        Color.FromArgb(45, ThemeColors.Accent),
                        Color.FromArgb(0, ThemeColors.Accent)
                    ],
                    Positions = [0f, 0.25f, 0.5f, 0.75f, 1f]
                };
                g.FillRectangle(sweep, left, 0, bandWidth, Height - 1);
                using var scanLine = new Pen(Color.FromArgb(190, ThemeColors.Accent), 2f);
                g.DrawLine(scanLine, centerX, 0, centerX, Height - 2);
            }

            // 6. Đường kẻ phân cách bên dưới header (ẩn khi thu gọn cho gọn viền)
            if (ShowBottomDivider)
            {
                using var divPen = new Pen(ThemeColors.Border, 1);
                g.SmoothingMode = SmoothingMode.None;
                g.DrawLine(divPen, 0, Height - 1, Width, Height - 1);
            }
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
            AccentBarColor = !accentColor.HasValue || accentColor.Value == ThemeColors.Primary
                ? ThemeColors.Accent : accentColor.Value,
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

    public Task PlayHeaderSweepAsync(int durationMs = 620) => _headerBar.PlaySweepAsync(durationMs);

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
        GridColor = ThemeColors.Border;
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

public sealed class SignalCheckBox : CheckBox
{
    public SignalCheckBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        ForeColor = ThemeColors.TextPrimary;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        Size text = TextRenderer.MeasureText(Text, Font, new Size(10000, 10000),
            TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        return new Size(text.Width + 28, Math.Max(20, text.Height + 5));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaintBackground(e);

        int boxSize = 15;
        var box = new Rectangle(1, (Height - boxSize) / 2, boxSize, boxSize);
        using var fill = new SolidBrush(!Enabled ? ThemeColors.CardHeaderBg : Checked ? ThemeColors.Accent : ThemeColors.CardBackground);
        using var border = new Pen(ThemeColors.Border);
        e.Graphics.FillRectangle(fill, box);
        e.Graphics.DrawRectangle(border, box);
        if (Checked)
        {
            using var check = new Pen(ThemeColors.TextPrimary, 1.8f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.DrawLines(check, new Point[]
            {
                new(box.Left + 3, box.Top + 8), new(box.Left + 6, box.Top + 11), new(box.Left + 12, box.Top + 4)
            });
        }

        var textBox = new Rectangle(box.Right + 5, 0, Math.Max(0, Width - box.Right - 5), Height);
        TextRenderer.DrawText(e.Graphics, Text, Font, textBox,
            Enabled ? ForeColor : ThemeColors.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics, textBox);
    }
}

public sealed class SignalGridCheckBoxColumn : DataGridViewCheckBoxColumn
{
    public SignalGridCheckBoxColumn() => CellTemplate = new SignalGridCheckBoxCell();
}

public sealed class SignalGridCheckBoxCell : DataGridViewCheckBoxCell
{
    protected override void Paint(Graphics graphics, Rectangle clipBounds, Rectangle cellBounds, int rowIndex,
        DataGridViewElementStates cellState, object? value, object? formattedValue, string? errorText,
        DataGridViewCellStyle cellStyle, DataGridViewAdvancedBorderStyle advancedBorderStyle,
        DataGridViewPaintParts paintParts)
    {
        base.Paint(graphics, clipBounds, cellBounds, rowIndex, cellState, value, formattedValue, errorText,
            cellStyle, advancedBorderStyle, paintParts & ~DataGridViewPaintParts.ContentForeground);

        bool isChecked = formattedValue is true || formattedValue is CheckState.Checked;
        int size = 14;
        var box = new Rectangle(cellBounds.Left + (cellBounds.Width - size) / 2,
            cellBounds.Top + (cellBounds.Height - size) / 2, size, size);
        using var fill = new SolidBrush(isChecked ? ThemeColors.Accent : ThemeColors.CardBackground);
        using var border = new Pen(ThemeColors.Border);
        graphics.FillRectangle(fill, box);
        graphics.DrawRectangle(border, box);
        if (isChecked)
        {
            using var check = new Pen(ThemeColors.TextPrimary, 1.7f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.DrawLines(check, new Point[]
            {
                new(box.Left + 3, box.Top + 7), new(box.Left + 6, box.Top + 10), new(box.Left + 11, box.Top + 4)
            });
        }
    }
}

public static class ButtonStyler
{
    public static Button CreatePrimary(string text, int height = 32)
    {
        var btn = CreateBase(text, height);
        btn.BackColor = ThemeColors.Accent;
        btn.ForeColor = ThemeColors.TextPrimary;
        btn.FlatAppearance.MouseOverBackColor = ThemeColors.AccentHover;
        return btn;
    }

    public static Button CreateSuccess(string text, int height = 32)
    {
        var btn = CreateBase(text, height);
        btn.BackColor = ThemeColors.Success;
        btn.ForeColor = Color.White;
        btn.FlatAppearance.MouseOverBackColor = ThemeColors.PrimaryHover;
        return btn;
    }

    public static Button CreateWarning(string text, int height = 32)
    {
        var btn = CreateBase(text, height);
        btn.BackColor = ThemeColors.Warning;
        btn.ForeColor = Color.White;
        btn.FlatAppearance.MouseOverBackColor = ThemeColors.AccentInk;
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
/// Header action with one brief signal sweep when enabled.
/// </summary>
public sealed class ShimmerHeaderButton : Button
{
    private readonly System.Windows.Forms.Timer _shimmerTimer = new() { Interval = 30 };
    private DateTime _shimmerStartAt;
    private double _shimmerDurationSeconds;
    private float _shimmerProgress; // -0.25 .. 1.25
    private bool _shimmerActive;

    /// <summary>Signal color for the brief activation sweep.</summary>
    public Color ShimmerTintColor { get; set; } = ThemeColors.AccentSoft;

    public Color ShimmerCoreColor { get; set; } = ThemeColors.Accent;

    public ShimmerHeaderButton()
    {
        DoubleBuffered = true;
        FlatStyle = FlatStyle.Flat;
        Cursor = Cursors.Hand;
        UseVisualStyleBackColor = false;
        FlatAppearance.BorderSize = 0;

        _shimmerTimer.Tick += (_, _) =>
        {
            double t = (DateTime.UtcNow - _shimmerStartAt).TotalSeconds / _shimmerDurationSeconds;
            if (t >= 1)
            {
                StopShimmer();
                return;
            }

            _shimmerProgress = -0.25f + (1f - MathF.Pow(1f - (float)t, 2f)) * 1.5f;

            Invalidate();
        };
    }

    public void StartShimmer(double durationSeconds = 0.65)
    {
        if (!ThemeMotion.Enabled)
            return;

        _shimmerStartAt = DateTime.UtcNow;
        _shimmerDurationSeconds = Math.Max(0.22, durationSeconds);
        _shimmerProgress = -0.25f;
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

        float bandWidth = Math.Max(20f, Width * 0.25f);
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
                Color.FromArgb(95, tint.R, tint.G, tint.B),
                Color.FromArgb(145, core.R, core.G, core.B),
                Color.FromArgb(95, tint.R, tint.G, tint.B),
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
