using System.ComponentModel;
using System.Diagnostics;

namespace BotManager.Services;

/// <summary>
/// Tự động tìm AllaLauncher.exe và khởi chạy hàng loạt bất đồng bộ với CancellationToken.
/// </summary>
public sealed class LauncherService
{
    private const string TargetExeName = "AllaLauncher.exe";

    public Task<string?> AutoFindExeAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            string baseDir = AppContext.BaseDirectory;
            string? found = SearchDirectory(baseDir, cancellationToken);
            if (found is not null)
                return found;

            foreach (var drive in DriveInfo.GetDrives())
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!drive.IsReady || drive.DriveType != DriveType.Fixed)
                    continue;

                // Ưu tiên quét các ổ D..Z giống BotManager.py trước để tránh quét toàn bộ ổ C:\ chậm
                if (drive.Name.StartsWith("C", StringComparison.OrdinalIgnoreCase))
                    continue;

                found = SearchDirectory(drive.RootDirectory.FullName, cancellationToken);
                if (found is not null)
                    return found;
            }

            return null;
        }, cancellationToken);
    }

    private static string? SearchDirectory(string rootPath, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(rootPath))
            return null;

        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.System | FileAttributes.ReparsePoint
        };

        try
        {
            foreach (string file in Directory.EnumerateFiles(rootPath, TargetExeName, options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                return file;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Bỏ qua lỗi truy cập thư mục hệ thống
        }

        return null;
    }

    public async Task<(int Launched, string? ErrorMessage)> LaunchBatchAsync(
        string exePath,
        int count,
        int delaySeconds,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        string? workingDir = Path.GetDirectoryName(exePath);
        int launched = 0;

        for (int i = 1; i <= count; i++)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = exePath,
                    WorkingDirectory = workingDir ?? string.Empty,
                    UseShellExecute = true
                };

                Process.Start(startInfo);
                launched = i;
                progress?.Report(i);
            }
            catch (Win32Exception ex)
            {
                return (launched, $"Lỗi mở file (Hãy thử chạy với quyền Admin): {ex.Message}");
            }
            catch (Exception ex)
            {
                return (launched, $"Lỗi khởi chạy: {ex.Message}");
            }

            if (i < count && delaySeconds > 0)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(delaySeconds), cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        return (launched, null);
    }
}
