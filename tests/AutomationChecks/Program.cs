using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using BotManager.Native;
using BotManager.Services;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--target")
        {
            RunTarget(args[1]);
            return 0;
        }

        try
        {
            RunChecksAsync().GetAwaiter().GetResult();
            Console.WriteLine("PASS all automation checks");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static void RunTarget(string statePath)
    {
        var application = new Application();
        var window = new Window { Title = "Automation test " + Path.GetFileName(statePath), Width = 480, Height = 360, ShowActivated = false };
        var panel = new StackPanel { Margin = new Thickness(12) };
        window.Content = panel;
        void Record(string value) => File.AppendAllText(statePath, value + Environment.NewLine);

        async void Execute(string kind)
        {
            Record("action:" + kind);
            switch (kind)
            {
                case "Yes rồi OK":
                    if (MessageBox.Show(window, "Xác nhận thử", "Test Yes", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                        return;
                    await Task.Delay(850);
                    MessageBox.Show(window, "Hoàn tất thử", "Test OK 1", MessageBoxButton.OK);
                    await Task.Delay(900);
                    MessageBox.Show(window, "Thông báo tiếp theo", "Test OK 2", MessageBoxButton.OK);
                    break;
                case "OK rồi OK":
                    MessageBox.Show(window, "Xác nhận bằng OK", "Test OK purchase", MessageBoxButton.OKCancel);
                    await Task.Delay(900);
                    MessageBox.Show(window, "Kết quả đến trễ", "Test OK result", MessageBoxButton.OK);
                    break;
                case "Đồng ý":
                case "Có":
                case "Xác nhận":
                    var dialog = new Window { Owner = window, Title = "Alla Ai", Width = 300, Height = 180, ShowActivated = false };
                    var agree = new Button { Content = kind, Width = 100, Height = 35 };
                    agree.Click += (_, _) =>
                    {
                        Record("confirmed:" + kind);
                        // The confirm handler itself waits on another modal dialog.
                        MessageBox.Show(dialog, "Kết quả mua thử", "Test nested OK", MessageBoxButton.OK);
                        dialog.Close();
                    };
                    dialog.Content = agree;
                    dialog.ShowDialog();
                    break;
                case "Đến trễ":
                    await Task.Delay(900);
                    MessageBox.Show(window, "Thông báo đến trễ", "Test delayed OK", MessageBoxButton.OK);
                    break;
                case "Không đóng":
                    var stuck = new Window { Owner = window, Title = "Stuck test", Width = 300, Height = 180, ShowActivated = false };
                    stuck.Closing += (_, eventArgs) => eventArgs.Cancel = true;
                    var stuckOk = new Button { Content = "OK" };
                    stuckOk.Click += (_, _) => Record("stuck-confirmed");
                    stuck.Content = stuckOk;
                    stuck.ShowDialog();
                    break;
            }
            Record("done:" + kind);
        }

        foreach (string name in new[] { "Tất cả", "Flow", "Tiện ích" })
        {
            var menu = new ContextMenu();
            foreach (string kind in new[] { "Không hộp thoại", "Yes rồi OK", "OK rồi OK", "Đồng ý", "Có", "Xác nhận", "Đến trễ", "Không đóng" })
            {
                var item = new MenuItem { Header = kind };
                item.Click += (_, _) => Execute(kind);
                menu.Items.Add(item);
            }
            menu.Items.Add(new MenuItem { Header = "Bị khóa", IsEnabled = false });
            if (name == "Tiện ích")
            {
                var bank = new MenuItem { Header = "Tiền trang" };
                var upgrade = new MenuItem { Header = "Nâng cấp thử" };
                upgrade.Click += (_, _) => Execute("Yes rồi OK");
                bank.Items.Add(upgrade);
                menu.Items.Add(bank);
            }
            var button = new Button { Content = name, Height = 30, Margin = new Thickness(3), ContextMenu = menu };
            button.Click += async (_, _) =>
            {
                // Mimic a busy target that opens its menu after a delay.
                await Task.Delay(850);
                menu.PlacementTarget = button;
                menu.IsOpen = true;
            };
            panel.Children.Add(button);
        }

        var executeButton = new Button { Content = "Chạy nút", Height = 30 };
        executeButton.Click += (_, _) => Execute("OK rồi OK");
        panel.Children.Add(executeButton);

        var inputButton = new Button { Content = "Mở nhập liệu", Height = 30 };
        inputButton.Click += (_, _) =>
        {
            var dialog = new Window { Owner = window, Title = "Input test", Width = 300, Height = 180, ShowActivated = false };
            var content = new StackPanel();
            content.Children.Add(new TextBox { Text = "Không được tự chấp nhận" });
            var ok = new Button { Content = "OK" };
            ok.Click += (_, _) => { Record("input-confirmed"); dialog.Close(); };
            content.Children.Add(ok);
            dialog.Content = content;
            dialog.ShowDialog();
        };
        panel.Children.Add(inputButton);
        var fileButton = new Button { Content = "Mở chọn tệp", Height = 30 };
        fileButton.Click += (_, _) =>
        {
            var open = new Microsoft.Win32.OpenFileDialog { Title = "File input test", InitialDirectory = Path.GetDirectoryName(statePath) };
            if (open.ShowDialog(window) == true)
                Record("file-confirmed");
        };
        panel.Children.Add(fileButton);
        var rootOk = new Button { Content = "OK" };
        rootOk.Click += (_, _) => Record("root-confirmed");
        panel.Children.Add(rootOk);
        window.Loaded += (_, _) => Record("ready");
        application.Run(window);
    }

    private sealed record Target(Process Process, IntPtr Hwnd, string StatePath);

    private static async Task RunChecksAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        CancellationToken ct = deadline.Token;
        string stateDir = Path.Combine(AppContext.BaseDirectory, "test-state", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stateDir);
        var targets = new List<Target>();
        try
        {
            for (int i = 0; i < 3; i++)
            {
                string state = Path.Combine(stateDir, i + ".txt");
                var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
                start.ArgumentList.Add("--target");
                start.ArgumentList.Add(state);
                var process = Process.Start(start)!;
                targets.Add(new Target(process, IntPtr.Zero, state));
                IntPtr hwnd = IntPtr.Zero;
                for (int attempt = 0; attempt < 100; attempt++)
                {
                    ct.ThrowIfCancellationRequested();
                    process.Refresh();
                    hwnd = process.MainWindowHandle;
                    if (hwnd != IntPtr.Zero && File.Exists(state))
                        break;
                    await Task.Delay(50, ct);
                }
                Require(hwnd != IntPtr.Zero, "Test window did not open");
                targets[^1] = new Target(process, hwnd, state);
            }

            // A closed target must fail without preventing subsequent targets from running.
            var invalid = await UiAutomationHelper.ExecuteButtonMenuItemAsync(IntPtr.Zero, 0, "Tất cả", "Không hộp thoại", ct);
            Require(!invalid.Ok, "Closed target reported success");
            foreach (var target in targets)
            {
                var result = await UiAutomationHelper.ExecuteButtonMenuItemAsync(target.Hwnd, (uint)target.Process.Id, "Tất cả", "Không hộp thoại", ct);
                Require(result.Ok, "Batch target failed: " + result.Error);
                Require(Count(target, "action:Không hộp thoại") == 1, "Batch action was missed or repeated");
            }
            Pass("three targets receive exactly one menu action after delayed menu opening");

            var first = targets[0];
            foreach (var (menu, kind) in new[] { ("Tất cả", "Yes rồi OK"), ("Flow", "OK rồi OK"), ("Tiện ích", "Đồng ý"), ("Tiện ích", "Có"), ("Tiện ích", "Xác nhận"), ("Flow", "Đến trễ") })
            {
                var result = await UiAutomationHelper.ExecuteButtonMenuItemAsync(first.Hwnd, (uint)first.Process.Id, menu, kind, ct);
                Require(result.Ok, kind + " failed: " + result.Error);
                Require(Count(first, "done:" + kind) == 1, "Dialog sequence did not finish: " + kind);
                Require(Count(first, "action:" + kind) == 1, "Action was repeated: " + kind);
                if (kind is "Đồng ý" or "Có" or "Xác nhận")
                    Require(Count(first, "confirmed:" + kind) == 1, "Confirmation was repeated: " + kind);
                Pass(kind);
            }

            var disabled = await UiAutomationHelper.ExecuteButtonMenuItemAsync(first.Hwnd, (uint)first.Process.Id, "Tất cả", "Bị khóa", ct);
            Require(!disabled.Ok, "Disabled item reported success");
            await UiAutomationHelper.DismissOpenMenuPopupAsync(first.Hwnd, (uint)first.Process.Id, null, ct);
            Pass("disabled item reports failure");

            var bankResult = await UiAutomationHelper.ExecuteTienIchActionOnWindowAsync(first.Hwnd, (uint)first.Process.Id,
                new TienIchActionSpec("Tiền trang", "Nâng cấp thử", "Tiền trang → Nâng cấp thử"), false, ct);
            Require(bankResult.Ok && Count(first, "done:Yes rồi OK") == 2, "Bank submenu failed: " + bankResult.Error);
            Pass("bank submenu action and confirmations");

            var button = UiAutomationHelper.FindBestButton(first.Hwnd, "Chạy nút", out _)!;
            var click = await UiAutomationHelper.ActivateButtonAsync(first.Hwnd, button, ControlClickMethod.UiAutomationInvoke, false, ct);
            Require(click.Ok, "Button action failed: " + click.Error);
            Require(Count(first, "done:OK rồi OK") == 2, "Button confirmation chain did not finish");
            Pass("execution button handles OK and delayed OK");

            var input = UiAutomationHelper.FindBestButton(first.Hwnd, "Mở nhập liệu", out _)!;
            await UiAutomationHelper.ActivateButtonAsync(first.Hwnd, input, ControlClickMethod.UiAutomationInvoke, true, ct);
            int cleared = await UiAutomationHelper.TryAutoConfirmDialogsAsync((uint)first.Process.Id, 500, ct);
            Require(cleared == 0 && Count(first, "input-confirmed") == 0 && Count(first, "root-confirmed") == 0,
                "Input or root window was automatically confirmed");
            foreach (IntPtr hwnd in UiAutomationHelper.FindVisibleTopLevelWindowsByPid((uint)first.Process.Id))
                if (hwnd != first.Hwnd && User32.ReadWindowText(hwnd) == "Input test")
                    User32.PostMessage(hwnd, User32.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            Pass("input dialog and root OK button remain untouched");

            await Task.Delay(100, ct);
            var fileTarget = targets[1];
            var fileButton = UiAutomationHelper.FindBestButton(fileTarget.Hwnd, "Mở chọn tệp", out _)!;
            await UiAutomationHelper.ActivateButtonAsync(fileTarget.Hwnd, fileButton, ControlClickMethod.UiAutomationInvoke, true, ct);
            cleared = await UiAutomationHelper.TryAutoConfirmDialogsAsync((uint)fileTarget.Process.Id, 800, ct);
            Require(cleared == 0 && Count(fileTarget, "file-confirmed") == 0, "File dialog was automatically confirmed");
            var blocked = await UiAutomationHelper.ExecuteButtonMenuItemAsync(fileTarget.Hwnd, (uint)fileTarget.Process.Id, "Flow", "Không hộp thoại", ct);
            Require(!blocked.Ok, "A file dialog was mistaken for the Flow menu");
            Pass("native file dialog remains untouched");

            await Task.Delay(100, ct);
            var stuckResult = await UiAutomationHelper.ExecuteButtonMenuItemAsync(first.Hwnd, (uint)first.Process.Id, "Flow", "Không đóng", ct);
            Require(!stuckResult.Ok && Count(first, "stuck-confirmed") == 1,
                $"Stuck dialog repeated or reported success (ok={stuckResult.Ok}, clicks={Count(first, "stuck-confirmed")}, error={stuckResult.Error})");
            foreach (IntPtr hwnd in UiAutomationHelper.FindVisibleTopLevelWindowsByPid((uint)first.Process.Id))
                if (hwnd != first.Hwnd && User32.ReadWindowText(hwnd) == "Stuck test")
                    User32.PostMessage(hwnd, User32.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            Pass("stuck confirmation is clicked once and reported as failure");

            using var cancel = new CancellationTokenSource(150);
            var watch = Stopwatch.StartNew();
            try
            {
                await UiAutomationHelper.TryAutoConfirmDialogsAsync((uint)targets[2].Process.Id, 5000, cancel.Token);
                throw new Exception("Cancellation was ignored");
            }
            catch (OperationCanceledException) { }
            Require(watch.ElapsedMilliseconds < 1200, "Cancellation was slow");
            Pass("cancellation stops polling promptly");

        }
        finally
        {
            // Only processes started by this check are closed.
            foreach (var target in targets)
            {
                if (!target.Process.HasExited)
                    target.Process.Kill(entireProcessTree: true);
                target.Process.Dispose();
            }
        }
    }

    private static int Count(Target target, string value) => File.ReadAllLines(target.StatePath).Count(line => line == value);
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Pass(string name) => Console.WriteLine("PASS " + name);
}
