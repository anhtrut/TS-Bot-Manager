using BotManager.Native;

namespace BotManager.UI;

/// <summary>
/// Nhãn nổi "Đang điều khiển..." gắn trực tiếp lên thanh tiêu đề của cửa sổ ứng dụng bị điều khiển.
/// KHÔNG dùng TopMost để không bao giờ gây nhiễu Z-Order hay đè lên ứng dụng khác / Bot Manager;
/// tự động ẩn ngay khi vùng gắn nhãn bị bất kỳ cửa sổ nào khác che khuất.
/// </summary>
public sealed class ControlOverlayForm : Form
{
    private readonly System.Windows.Forms.Timer _flashTimer = new() { Interval = 180 };
    private bool _flashStarted;
    private bool _flashLit;
    private int _flashStep;

    public IntPtr TargetHwnd { get; }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= User32.WS_EX_NOACTIVATE | User32.WS_EX_TOOLWINDOW | User32.WS_EX_TRANSPARENT;
            return cp;
        }
    }

    public ControlOverlayForm(IntPtr targetHwnd)
    {
        TargetHwnd = targetHwnd;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Text = "Đang điều khiển...";
        BackColor = ThemeColors.PrimaryDark;
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        Size = new Size(150, 22);
        TopMost = false;

        _flashTimer.Tick += (_, _) =>
        {
            _flashStep++;
            _flashLit = _flashStep == 2;
            if (_flashStep >= 3)
                _flashTimer.Stop();
            Invalidate();
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Color background = _flashLit ? ThemeColors.Accent : ThemeColors.PrimaryDark;
        e.Graphics.Clear(background);

        if (!_flashLit)
        {
            using var rail = new SolidBrush(ThemeColors.Accent);
            e.Graphics.FillRectangle(rail, 0, 0, 4, Height);
        }

        using (var signal = new SolidBrush(_flashLit ? ThemeColors.TextPrimary : ThemeColors.Accent))
            e.Graphics.FillRectangle(signal, 8, 8, 6, 6);

        TextRenderer.DrawText(e.Graphics, Text, Font,
            new Rectangle(20, 0, Width - 24, Height),
            _flashLit ? ThemeColors.TextPrimary : Color.White,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    public bool SyncWithTarget(HashSet<IntPtr> ownOverlayHandles)
    {
        if (!User32.IsWindow(TargetHwnd))
            return false;

        if (!User32.IsWindowVisible(TargetHwnd) || User32.IsIconic(TargetHwnd))
        {
            HideOverlay();
            return true;
        }

        if (!User32.GetWindowRect(TargetHwnd, out var rc) || rc.Width <= 0 || rc.Height <= 0)
        {
            HideOverlay();
            return true;
        }

        if (rc.Width < Width + 8)
        {
            HideOverlay();
            return true;
        }

        int x = Math.Clamp(Math.Max(rc.Left + 110, rc.Right - Width - 150), rc.Left + 4, rc.Right - Width - 4);
        int y = rc.Top + 4;
        var badgeRect = new Rectangle(x, y, Width, Height);

        if (IsCoveredByOtherWindow(badgeRect, ownOverlayHandles))
        {
            HideOverlay();
            return true;
        }

        if (!IsHandleCreated)
            CreateHandle();

        // Đặt nhãn ngay phía trên TargetHwnd nhưng vẫn nằm trong tầng Z-Order thường (KHÔNG dùng HWND_TOPMOST).
        // Nếu TargetHwnd đang là cửa sổ trên cùng (do người dùng click xem trực tiếp), đặt nhãn ở đầu tầng thường (HWND_NOTOPMOST).
        IntPtr prevAboveTarget = FindNonTopMostPrevWindow(TargetHwnd, Handle);
        IntPtr insertAfter = prevAboveTarget != IntPtr.Zero ? prevAboveTarget : User32.HWND_NOTOPMOST;
        if (insertAfter != User32.HWND_NOTOPMOST && (!User32.IsWindow(insertAfter) || User32.HasTopMostStyle(insertAfter)))
            insertAfter = User32.HWND_NOTOPMOST;

        User32.SetWindowPos(
            Handle,
            insertAfter,
            x,
            y,
            Width,
            Height,
            User32.SWP_NOACTIVATE | User32.SWP_SHOWWINDOW);

        if (!_flashStarted)
        {
            _flashStarted = true;
            if (ThemeMotion.Enabled)
            {
                _flashLit = true;
                _flashTimer.Start();
            }
            Invalidate();
            Update();
        }

        return true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _flashTimer.Dispose();
        base.Dispose(disposing);
    }

    private static IntPtr FindNonTopMostPrevWindow(IntPtr targetHwnd, IntPtr selfHwnd)
    {
        IntPtr prev = User32.GetWindow(targetHwnd, User32.GW_HWNDPREV);
        int guard = 0;
        while (prev != IntPtr.Zero && guard++ < 60)
        {
            if (prev != selfHwnd && User32.IsWindow(prev))
            {
                if (User32.HasTopMostStyle(prev))
                    return IntPtr.Zero;
                return prev;
            }
            prev = User32.GetWindow(prev, User32.GW_HWNDPREV);
        }
        return IntPtr.Zero;
    }

    private void HideOverlay()
    {
        if (IsHandleCreated)
            User32.ShowWindow(Handle, User32.SW_HIDE);
    }

    private bool IsCoveredByOtherWindow(Rectangle badgeRect, HashSet<IntPtr> ownOverlayHandles)
    {
        // Kiểm tra siêu nhanh bằng WindowFromPoint tại 3 điểm của nhãn (do nhãn có WS_EX_TRANSPARENT nên WindowFromPoint xuyên thẳng qua nhãn!)
        int midY = badgeRect.Top + badgeRect.Height / 2;
        int[] sampleXs = [badgeRect.Left + 6, badgeRect.Left + badgeRect.Width / 2, badgeRect.Right - 6];
        foreach (int sx in sampleXs)
        {
            IntPtr hit = User32.WindowFromPoint(new User32.POINT { X = sx, Y = midY });
            if (hit == IntPtr.Zero)
                continue;

            IntPtr rootHit = User32.GetAncestor(hit, User32.GA_ROOT);
            if (rootHit == IntPtr.Zero)
                rootHit = hit;

            if (rootHit != TargetHwnd && !ownOverlayHandles.Contains(rootHit))
                return true;
        }

        return false;
    }
}
