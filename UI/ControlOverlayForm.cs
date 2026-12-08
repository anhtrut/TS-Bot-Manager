using BotManager.Native;

namespace BotManager.UI;

/// <summary>
/// Nhãn nổi màu xanh "● Đang điều khiển" gắn trực tiếp lên thanh tiêu đề của cửa sổ ứng dụng bị điều khiển.
/// Không nhận focus, không chặn chuột (click-through) và tự ẩn khi cửa sổ đích bị che hoặc thu nhỏ.
/// </summary>
public sealed class ControlOverlayForm : Form
{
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
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = ThemeColors.Success;
        ForeColor = Color.White;
        Size = new Size(134, 22);
        TopMost = true;

        var lbl = new Label
        {
            Dock = DockStyle.Fill,
            Text = "● Đang điều khiển",
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = ThemeColors.Success,
            TextAlign = ContentAlignment.MiddleCenter
        };
        Controls.Add(lbl);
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

        int x = Math.Max(rc.Left + 110, rc.Right - Width - 150);
        int y = rc.Top + 4;
        var badgeRect = new Rectangle(x, y, Width, Height);

        if (IsCoveredByOtherWindow(badgeRect, ownOverlayHandles))
        {
            HideOverlay();
            return true;
        }

        if (!IsHandleCreated)
            CreateHandle();

        User32.SetWindowPos(
            Handle,
            User32.HWND_TOPMOST,
            x,
            y,
            Width,
            Height,
            User32.SWP_NOACTIVATE | User32.SWP_SHOWWINDOW);

        return true;
    }

    private void HideOverlay()
    {
        if (IsHandleCreated)
            User32.ShowWindow(Handle, User32.SW_HIDE);
    }

    private bool IsCoveredByOtherWindow(Rectangle badgeRect, HashSet<IntPtr> ownOverlayHandles)
    {
        IntPtr prev = User32.GetWindow(TargetHwnd, User32.GW_HWNDPREV);
        int guard = 0;
        while (prev != IntPtr.Zero && guard++ < 80)
        {
            if (!ownOverlayHandles.Contains(prev)
                && User32.IsWindowVisible(prev)
                && !User32.IsIconic(prev)
                && !User32.IsWindowCloaked(prev)
                && User32.GetWindowRect(prev, out var otherRc))
            {
                var otherRect = Rectangle.FromLTRB(otherRc.Left, otherRc.Top, otherRc.Right, otherRc.Bottom);
                if (otherRect.Width > 0 && otherRect.Height > 0 && otherRect.IntersectsWith(badgeRect))
                {
                    return true;
                }
            }

            prev = User32.GetWindow(prev, User32.GW_HWNDPREV);
        }

        return false;
    }
}
