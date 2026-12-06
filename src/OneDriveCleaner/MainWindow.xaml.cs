using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using OneDriveCleaner.Services;
using Wpf.Ui.Controls;

namespace OneDriveCleaner;

public partial class MainWindow : Wpf.Ui.Controls.FluentWindow
{
    private static readonly Dictionary<string, Color> DarkColors = new()
    {
        ["info"] = Color.FromRgb(0xCF, 0xD8, 0xE3),
        ["header"] = Color.FromRgb(0x7C, 0xC4, 0xFF),
        ["ok"] = Color.FromRgb(0x7E, 0xE7, 0x87),
        ["warning"] = Color.FromRgb(0xFF, 0xB8, 0x6B),
        ["error"] = Color.FromRgb(0xFF, 0x7B, 0x72),
    };

    private static readonly Dictionary<string, Color> LightColors = new()
    {
        ["info"] = Color.FromRgb(0x3A, 0x42, 0x50),
        ["header"] = Color.FromRgb(0x00, 0x67, 0xB8),
        ["ok"] = Color.FromRgb(0x0F, 0x7B, 0x55),
        ["warning"] = Color.FromRgb(0xB3, 0x5C, 0x00),
        ["error"] = Color.FromRgb(0xB0, 0x3A, 0x30),
    };

    private readonly DispatcherTimer _themeTimer;
    private bool _lastDark;
    private bool _busy;

    public MainWindow()
    {
        InitializeComponent();

        _lastDark = App.IsSystemDark();
        _themeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _themeTimer.Tick += (_, _) => CheckSystemTheme();
        _themeTimer.Start();

        RefreshState();
        AppendLog("就绪，点击“一键卸载并禁用”开始。", "header");
    }

    // ------------------------------------------------------------------
    // 主题跟随
    // ------------------------------------------------------------------
    private void CheckSystemTheme()
    {
        var dark = App.IsSystemDark();
        if (dark == _lastDark)
        {
            return;
        }
        _lastDark = dark;
        App.ApplySystemTheme();
    }

    // ------------------------------------------------------------------
    // 状态
    // ------------------------------------------------------------------
    private void RefreshState()
    {
        try
        {
            var state = OneDriveService.GetState();

            StateInstall.Text = state.Installed
                ? $"{state.InstallDir}（版本 {state.Version}）"
                : "未安装 / 已卸载";
            StateProcess.Text = $"{state.ProcessCount} 个";
            StateTask.Text = state.HasTask ? "存在（会被自动更新 / 重装）" : "无";
            StateService.Text = state.HasService ? "存在" : "无";
            StateSetup.Text = state.SetupPresent
                ? "存在（有被系统重装的风险）"
                : state.SetupDisabled ? "已禁用（.disabled 备份）" : "不存在";
            StateAutoStart.Text = $"{(state.RunEntry ? "存在" : "无")} / {(state.NamespaceEntry ? "存在" : "无")}";
            StatePolicy.Text = state.Policy switch
            {
                null => "未设置",
                1 => "DisableFileSyncNGSC = 1（已禁用同步）",
                0 => "DisableFileSyncNGSC = 0（同步可用）",
                _ => $"DisableFileSyncNGSC = {state.Policy}",
            };
            StateResidual.Text = state.ResidualDir ? "存在" : "无";

            var issues = 0;
            if (state.Installed) issues++;
            if (state.ProcessCount > 0) issues++;
            if (state.HasTask) issues++;
            if (state.HasService) issues++;
            if (state.SetupPresent) issues++;
            if (state.RunEntry) issues++;
            if (state.NamespaceEntry) issues++;
            if (state.ResidualDir) issues++;

            if (issues == 0)
            {
                // 只保留彩色状态文字（无背景），颜色使用 Fluent 语义色并跟随主题
                BadgeText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "SystemFillColorSuccessBrush");
                BadgeText.Text = "已清理";
            }
            else
            {
                BadgeText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "SystemFillColorCriticalBrush");
                BadgeText.Text = $"发现 {issues} 项待处理";
            }
        }
        catch (Exception ex)
        {
            AppendLog($"读取状态失败：{ex.Message}", "error");
        }
    }

    // ------------------------------------------------------------------
    // 操作
    // ------------------------------------------------------------------
    private async void BtnClean_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }
        await RunJobAsync("clean");
    }

    private async void BtnRestore_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var answer = System.Windows.MessageBox.Show(
            "确定要恢复 OneDrive 吗？\n\n恢复后会重新启用自启动与文件同步。\n只有在你主动要求时才需要恢复。",
            "确认恢复",
            System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Question);
        if (answer != System.Windows.MessageBoxResult.Yes)
        {
            return;
        }

        await RunJobAsync("restore");
    }

    private async Task RunJobAsync(string mode)
    {
        SetBusy(true);
        LogBox.Document.Blocks.Clear();
        ResultBar.IsOpen = false;
        ProgressBar.Value = 0;

        try
        {
            IProgress<string> log = new System.Progress<string>(message => AppendLog(message));
            IProgress<int> progress = new System.Progress<int>(value =>
            {
                if (value is >= 0 and <= 100)
                {
                    ProgressBar.Value = value;
                }
            });

            if (mode == "clean")
            {
                await Task.Run(() => OneDriveService.Clean(message => log.Report(message), value => progress.Report(value)));
                ShowResult(InfoBarSeverity.Success, "处理完成",
                    "OneDrive 已卸载并禁用，不会再自动启动或自动重装。");
            }
            else
            {
                await Task.Run(() => OneDriveService.Restore(message => log.Report(message), value => progress.Report(value)));
                ShowResult(InfoBarSeverity.Success, "恢复完成", "OneDrive 已恢复安装（可能需要重新登录账号）。");
            }
        }
        catch (Exception ex)
        {
            AppendLog($"处理失败：{ex.Message}", "error");
            ShowResult(InfoBarSeverity.Error, "处理失败", ex.Message);
        }
        finally
        {
            SetBusy(false);
            RefreshState();
        }
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
    {
        RefreshState();
        AppendLog("状态已刷新", "info");
    }

    private void BtnBackup_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(OneDriveService.BackupDir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", OneDriveService.BackupDir)
            {
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            AppendLog($"打开备份目录失败：{ex.Message}", "error");
        }
    }

    // ------------------------------------------------------------------
    // UI 辅助
    // ------------------------------------------------------------------
    private void SetBusy(bool busy)
    {
        _busy = busy;
        BtnClean.IsEnabled = !busy;
        BtnRefresh.IsEnabled = !busy;
        BtnRestore.IsEnabled = !busy;
        BtnBackup.IsEnabled = !busy;
        ProgressBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        if (!busy)
        {
            ProgressBar.Value = 0;
        }
    }

    private void ShowResult(InfoBarSeverity severity, string title, string message)
    {
        ResultBar.Title = title;
        ResultBar.Message = message;
        ResultBar.Severity = severity;
        ResultBar.IsOpen = true;
    }

    private void AppendLog(string message, string level = "info")
    {
        var dark = App.IsSystemDark();
        var colors = dark ? DarkColors : LightColors;
        var color = colors.TryGetValue(level, out var value) ? value : colors["info"];
        var stampColor = dark ? Color.FromRgb(0x5C, 0x66, 0x73) : Color.FromRgb(0x8A, 0x94, 0xA6);

        var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 2) };
        paragraph.Inlines.Add(new Run($"[{DateTime.Now:HH:mm:ss}] ")
        {
            Foreground = new SolidColorBrush(stampColor),
        });
        paragraph.Inlines.Add(new Run(message)
        {
            Foreground = new SolidColorBrush(color),
        });
        LogBox.Document.Blocks.Add(paragraph);
        LogBox.ScrollToEnd();
    }
}
