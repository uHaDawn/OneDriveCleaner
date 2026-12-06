using System.IO;
using System.Windows;
using Microsoft.Win32;
using OneDriveCleaner.Services;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace OneDriveCleaner;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ApplySystemTheme();

        // 首次打开软件时自动创建备份目录
        try
        {
            Directory.CreateDirectory(OneDriveService.BackupDir);
        }
        catch
        {
            // 目录创建失败不影响启动，后续操作会再次尝试
        }
    }

    /// <summary>读取 Windows 应用主题，True 表示深色。</summary>
    public static bool IsSystemDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>让 WPF-UI 跟随系统深浅色与系统强调色（含 Mica 背景）。</summary>
    public static void ApplySystemTheme()
    {
        try
        {
            var theme = IsSystemDark() ? ApplicationTheme.Dark : ApplicationTheme.Light;
            ApplicationThemeManager.Apply(theme, WindowBackdropType.Mica, true);

            // 强调色跟随 Windows 系统主题色
            ApplicationAccentColorManager.ApplySystemAccent();
        }
        catch
        {
            // 主题应用失败时保持当前样式，不影响功能
        }
    }
}
