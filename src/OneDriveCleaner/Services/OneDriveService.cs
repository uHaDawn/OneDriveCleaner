using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace OneDriveCleaner.Services;

/// <summary>OneDrive 当前状态。</summary>
public sealed record OneDriveState(
    bool Installed,
    string InstallDir,
    string Version,
    int ProcessCount,
    bool HasTask,
    bool HasService,
    bool SetupPresent,
    bool SetupDisabled,
    int? Policy,
    bool RunEntry,
    bool NamespaceEntry,
    bool ResidualDir);

/// <summary>OneDrive 卸载 / 恢复的系统操作。</summary>
public static class OneDriveService
{
    private const string OneDrive86 = @"C:\Program Files (x86)\Microsoft OneDrive";
    private const string OneDrive64 = @"C:\Program Files\Microsoft OneDrive";
    private const string Setup32 = @"C:\Windows\System32\OneDriveSetup.exe";
    private const string Setup64 = @"C:\Windows\SysWOW64\OneDriveSetup.exe";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string NamespaceKey =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace\{018D5C66-4533-4307-9B53-224DE2ED1FE6}";
    private const string PolicyKey = @"SOFTWARE\Policies\Microsoft\Windows\OneDrive";
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static string BackupDir => Path.Combine(AppContext.BaseDirectory, "onedrive-backup");

    private static string SetupPath => Setup32;

    // ------------------------------------------------------------------
    // 状态检测
    // ------------------------------------------------------------------
    public static OneDriveState GetState()
    {
        var exe86 = Path.Combine(OneDrive86, "OneDrive.exe");
        var exe64 = Path.Combine(OneDrive64, "OneDrive.exe");
        var installed = File.Exists(exe86) || File.Exists(exe64);
        var installDir = installed ? (File.Exists(exe86) ? OneDrive86 : OneDrive64) : string.Empty;

        var version = string.Empty;
        if (installed)
        {
            try
            {
                version = Directory.GetDirectories(installDir)
                    .Select(Path.GetFileName)
                    .Where(name => !string.IsNullOrEmpty(name) && char.IsDigit(name![0]))
                    .OrderByDescending(name => name)
                    .FirstOrDefault() ?? string.Empty;
            }
            catch
            {
                version = string.Empty;
            }
        }

        var processCount = Process.GetProcessesByName("OneDrive").Length;

        var hasTask = QueryExitCode("schtasks", "/Query /TN \"OneDrive Per-Machine Standalone Update Task\"") == 0;
        var hasService = QueryExitCode("sc", "query \"OneDrive Updater Service\"") == 0;

        var setupPresent = File.Exists(Setup32);
        var setupDisabled = File.Exists(Setup32 + ".disabled");

        int? policy = null;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(PolicyKey);
            policy = key?.GetValue("DisableFileSyncNGSC") as int?;
        }
        catch
        {
            policy = null;
        }

        var runEntry = false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            runEntry = key?.GetValue("OneDrive") is not null;
        }
        catch
        {
            runEntry = false;
        }

        var namespaceEntry = false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(NamespaceKey);
            namespaceEntry = key is not null;
        }
        catch
        {
            namespaceEntry = false;
        }

        var residual = Directory.Exists(OneDrive86) || Directory.Exists(OneDrive64);

        return new OneDriveState(
            installed, installDir, version, processCount,
            hasTask, hasService, setupPresent, setupDisabled,
            policy, runEntry, namespaceEntry, residual);
    }

    // ------------------------------------------------------------------
    // 清理
    // ------------------------------------------------------------------
    public static void Clean(Action<string> log, Action<int> progress)
    {
        log("==================== 开始清理 ====================");

        // 1) 备份
        progress(5);
        log("【1/10】备份关键文件");
        Directory.CreateDirectory(BackupDir);
        var backupFile = Path.Combine(BackupDir, "OneDriveSetup.exe.bak");
        if (File.Exists(Setup32) && !File.Exists(backupFile))
        {
            try
            {
                File.Copy(Setup32, backupFile, true);
                log($"已备份系统安装器 -> {backupFile}");
            }
            catch (Exception ex)
            {
                log($"备份失败（可忽略）：{ex.Message}");
            }
        }
        else
        {
            log("无需备份（已存在备份或系统安装器不在）");
        }

        // 2) 停止进程
        progress(10);
        log("【2/10】停止 OneDrive 相关进程");
        var stopped = 0;
        foreach (var name in new[] { "OneDrive", "OneDriveStandaloneUpdater" })
        {
            foreach (var process in Process.GetProcessesByName(name))
            {
                try
                {
                    process.Kill(true);
                    stopped++;
                    log($"已停止进程：{name}（PID {process.Id}）");
                }
                catch
                {
                    // 忽略单个进程失败
                }
            }
        }
        if (stopped == 0)
        {
            log("没有正在运行的 OneDrive 进程");
        }

        // 3) 卸载
        progress(20);
        log("【3/10】卸载 Microsoft OneDrive");
        foreach (var setup in FindUninstallers())
        {
            if (!IsInstalled())
            {
                break;
            }
            log($"运行卸载器：{setup}");
            var result = Run(setup, "/uninstall /allusers", 600000);
            if (result.HasValue)
            {
                log($"卸载器退出码：{result.Value}");
            }
            Thread.Sleep(3000);
        }
        if (IsInstalled())
        {
            log("警告：OneDrive.exe 仍然存在，可能需要在“设置 > 应用”中手动卸载");
        }
        else
        {
            log("OneDrive 程序已卸载");
        }

        // 4) 计划任务
        progress(45);
        log("【4/10】删除自动更新计划任务");
        if (QueryExitCode("schtasks", "/Query /TN \"OneDrive Per-Machine Standalone Update Task\"") == 0)
        {
            Run("schtasks", "/Delete /TN \"OneDrive Per-Machine Standalone Update Task\" /F");
            log("已删除计划任务：OneDrive Per-Machine Standalone Update Task");
        }
        else
        {
            log("没有 OneDrive 计划任务");
        }

        // 5) 更新服务
        progress(50);
        log("【5/10】停止并删除 OneDrive 更新服务");
        if (QueryExitCode("sc", "query \"OneDrive Updater Service\"") == 0)
        {
            Run("sc", "stop \"OneDrive Updater Service\"");
            Thread.Sleep(1000);
            Run("sc", "delete \"OneDrive Updater Service\"");
            log("已删除 OneDrive Updater Service");
        }
        else
        {
            log("没有 OneDrive Updater Service");
        }

        // 6) 重启资源管理器
        progress(60);
        log("【6/10】释放 OneDrive 外壳扩展（屏幕会短暂闪烁）");
        Run("taskkill", "/F /IM UserOOBEBroker.exe");
        Run("taskkill", "/F /IM explorer.exe");
        Thread.Sleep(2000);
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
        }
        catch
        {
            // 忽略
        }
        Thread.Sleep(2000);
        log("资源管理器已重启，外壳扩展已释放");

        // 7) 删除残留目录
        progress(70);
        log("【7/10】删除残留安装目录");
        foreach (var folder in new[] { OneDrive86, OneDrive64, @"C:\ProgramData\Microsoft\OneDrive" })
        {
            if (!Directory.Exists(folder))
            {
                continue;
            }
            try
            {
                Directory.Delete(folder, true);
                log($"已删除目录：{folder}");
            }
            catch (Exception ex)
            {
                log($"删除失败，可能仍被占用：{folder}（{ex.Message}）");
            }
        }

        // 8) 注册表与自启动
        progress(80);
        log("【8/10】清理自启动项、资源管理器侧栏与残留注册表");
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key?.GetValue("OneDrive") is not null)
            {
                key.DeleteValue("OneDrive", false);
                log("已移除开机自启动项 OneDrive");
            }
        }
        catch (Exception ex)
        {
            log($"清理自启动项失败：{ex.Message}");
        }

        DeleteRegistryTree(Registry.CurrentUser, NamespaceKey);
        log("已移除资源管理器侧栏 OneDrive 入口");
        DeleteRegistryTree(Registry.CurrentUser, @"Software\Microsoft\OneDrive");

        var userFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "OneDrive");
        if (Directory.Exists(userFolder))
        {
            try
            {
                var leftovers = Directory.GetFileSystemEntries(userFolder)
                    .Where(p => !string.Equals(Path.GetFileName(p), "desktop.ini", StringComparison.OrdinalIgnoreCase))
                    .Count();
                if (leftovers == 0)
                {
                    Directory.Delete(userFolder, true);
                    log("已删除空的用户 OneDrive 文件夹");
                }
                else
                {
                    log($"用户 OneDrive 文件夹非空（{leftovers} 项），已保留");
                }
            }
            catch
            {
                // 忽略
            }
        }

        // 9) 禁用系统安装器
        progress(90);
        log("【9/10】禁用系统内置 OneDriveSetup.exe");
        foreach (var setup in new[] { Setup32, Setup64 })
        {
            if (!File.Exists(setup))
            {
                continue;
            }
            var disabled = setup + ".disabled";
            if (File.Exists(disabled))
            {
                try
                {
                    File.Delete(disabled);
                }
                catch
                {
                    // 忽略
                }
            }
            try
            {
                File.Move(setup, disabled);
                log($"已禁用：{setup}");
            }
            catch
            {
                Run("takeown", $"/f \"{setup}\" /a");
                Run("icacls", $"\"{setup}\" /grant \"Administrators:F\"");
                try
                {
                    File.Move(setup, disabled);
                    log($"已禁用（取得所有权后）：{setup}");
                }
                catch (Exception ex)
                {
                    log($"无法禁用：{setup}（{ex.Message}）");
                }
            }
        }

        // 10) 组策略
        progress(97);
        log("【10/10】设置组策略：禁止使用 OneDrive 进行文件存储");
        try
        {
            using var key = Registry.LocalMachine.CreateSubKey(PolicyKey);
            key?.SetValue("DisableFileSyncNGSC", 1, RegistryValueKind.DWord);
            log("DisableFileSyncNGSC = 1");
        }
        catch (Exception ex)
        {
            log($"设置组策略失败：{ex.Message}");
        }

        progress(100);
        log("");
        log("==================== 清理完成 ====================");
    }

    // ------------------------------------------------------------------
    // 恢复
    // ------------------------------------------------------------------
    public static void Restore(Action<string> log, Action<int> progress)
    {
        log("==================== 开始恢复 OneDrive ====================");

        progress(20);
        log("【1/4】恢复系统 OneDriveSetup.exe");
        var disabled = Setup32 + ".disabled";
        if (File.Exists(disabled) && !File.Exists(Setup32))
        {
            try
            {
                File.Move(disabled, Setup32);
                log("已恢复系统安装器 OneDriveSetup.exe");
            }
            catch (Exception ex)
            {
                log($"恢复安装器失败：{ex.Message}");
            }
        }

        progress(40);
        log("【2/4】解除组策略禁用");
        try
        {
            using var key = Registry.LocalMachine.CreateSubKey(PolicyKey);
            key?.SetValue("DisableFileSyncNGSC", 0, RegistryValueKind.DWord);
            log("DisableFileSyncNGSC = 0");
        }
        catch (Exception ex)
        {
            log($"修改组策略失败：{ex.Message}");
        }

        progress(60);
        log("【3/4】安装 OneDrive");
        if (File.Exists(Setup32))
        {
            log("正在静默安装 OneDrive，请稍候……");
            var result = Run(Setup32, "/silent", 900000);
            if (result.HasValue)
            {
                log($"安装进程退出码：{result.Value}");
            }
        }
        else
        {
            log("未找到本机安装器，正在打开微软官网下载页");
            try
            {
                Process.Start(new ProcessStartInfo("https://www.microsoft.com/microsoft-365/onedrive/download")
                {
                    UseShellExecute = true
                });
            }
            catch
            {
                // 忽略
            }
        }

        progress(100);
        log("【4/4】完成");
        log("==================== 恢复完成 ====================");
    }

    // ------------------------------------------------------------------
    // 辅助
    // ------------------------------------------------------------------
    private static bool IsInstalled() =>
        File.Exists(Path.Combine(OneDrive86, "OneDrive.exe")) ||
        File.Exists(Path.Combine(OneDrive64, "OneDrive.exe"));

    private static IEnumerable<string> FindUninstallers()
    {
        if (Directory.Exists(OneDrive86))
        {
            foreach (var dir in Directory.GetDirectories(OneDrive86))
            {
                var candidate = Path.Combine(dir, "OneDriveSetup.exe");
                if (File.Exists(candidate))
                {
                    yield return candidate;
                }
            }
            var rootSetup = Path.Combine(OneDrive86, "OneDriveSetup.exe");
            if (File.Exists(rootSetup))
            {
                yield return rootSetup;
            }
        }
        if (File.Exists(Setup32))
        {
            yield return Setup32;
        }
    }

    private static int QueryExitCode(string fileName, string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(fileName, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (process is null)
            {
                return -1;
            }
            process.StandardOutput.ReadToEnd();
            process.WaitForExit(30000);
            return process.HasExited ? process.ExitCode : -1;
        }
        catch
        {
            return -1;
        }
    }

    private static int? Run(string fileName, string arguments, int timeoutMs = 120000)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(fileName, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (process is null)
            {
                return null;
            }
            process.StandardOutput.ReadToEnd();
            process.WaitForExit(timeoutMs);
            return process.HasExited ? process.ExitCode : null;
        }
        catch
        {
            return null;
        }
    }

    private static void DeleteRegistryTree(RegistryKey root, string path)
    {
        try
        {
            root.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
        }
        catch
        {
            // 忽略
        }
    }
}
