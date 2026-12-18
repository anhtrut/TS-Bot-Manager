using System.Reflection;

namespace BotManager.UI;

/// <summary>
/// Cung cấp biểu tượng ứng dụng (app.ico) thống nhất cho cửa sổ chính và mọi hộp thoại con.
/// </summary>
public static class AppIconHelper
{
    private static readonly Lazy<Icon> CachedIcon = new(LoadIcon);

    public static Icon AppIcon => CachedIcon.Value;

    private static Icon LoadIcon()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            using Stream? stream = asm.GetManifestResourceStream("BotManager.app.ico");
            if (stream is not null)
                return new Icon(stream);
        }
        catch { }

        try
        {
            string exePath = Application.ExecutablePath;
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                Icon? extracted = Icon.ExtractAssociatedIcon(exePath);
                if (extracted is not null)
                    return extracted;
            }
        }
        catch { }

        return SystemIcons.Application;
    }
}
