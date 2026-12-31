using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using RemoteControls.Gui.Core;

namespace RemoteControls.Gui.Services;

public static class ProcessRunner
{
    public sealed record CaptureResult(int ExitCode, string Stdout, string Stderr);

    static ProcessRunner()
    {
        try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); } catch { }
    }

    /// <summary>控制台子进程按系统代码页输出（如 powercfg 的中文 GBK），用替换字符最少的编码解码。</summary>
    public static string DecodeBytesBestEffort(byte[] data)
    {
        if (data == null || data.Length == 0) return "";
        var candidates = new List<(int Bad, string Text)>();
        void Try(int codePage)
        {
            try
            {
                // 默认 ReplacementFallback 的替换串是 "?"，会让错误解码看起来“无替换字符”，这里必须用 U+FFFD。
                var enc = Encoding.GetEncoding(codePage, new EncoderReplacementFallback("\uFFFD"), new DecoderReplacementFallback("\uFFFD"));
                var s = enc.GetString(data);
                candidates.Add((s.Count(c => c == '\uFFFD'), s));
            }
            catch { }
        }
        Try(Encoding.UTF8.CodePage);
        Try(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
        Try(CultureInfo.CurrentCulture.TextInfo.ANSICodePage);
        Try(936);
        Try(1252);
        if (candidates.Count == 0) return Encoding.UTF8.GetString(data);
        return candidates.OrderBy(c => c.Bad).First().Text;
    }

    public static CaptureResult RunCapture(string fileName, IEnumerable<string> args, bool createNoWindow = true, string? workingDir = null)
    {
        var psi = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = createNoWindow,
            WorkingDirectory = workingDir ?? Environment.CurrentDirectory
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("无法启动进程");
            using var outMs = new MemoryStream();
            using var errMs = new MemoryStream();
            var outTask = p.StandardOutput.BaseStream.CopyToAsync(outMs);
            var errTask = p.StandardError.BaseStream.CopyToAsync(errMs);
            p.WaitForExit();
            Task.WaitAll(outTask, errTask);
            return new CaptureResult(p.ExitCode, DecodeBytesBestEffort(outMs.ToArray()), DecodeBytesBestEffort(errMs.ToArray()));
        }
        catch (Win32Exception ex)
        {
            return new CaptureResult(1, "", ex.Message);
        }
    }

    public static int RunInherited(string fileName, IEnumerable<string> args)
    {
        try
        {
            var psi = new ProcessStartInfo(fileName) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p == null) return 1;
            p.WaitForExit();
            return p.ExitCode;
        }
        catch (Exception)
        {
            return 1;
        }
    }

    public static bool StartDetached(string fileName, IEnumerable<string>? args = null)
    {
        try
        {
            var psi = new ProcessStartInfo(fileName) { UseShellExecute = true };
            if (args != null) foreach (var a in args) psi.ArgumentList.Add(a);
            Process.Start(psi);
            return true;
        }
        catch
        {
            return false;
        }
    }
}

public static class ElevationService
{
    [DllImport("shell32.dll")]
    private static extern bool IsUserAnAdmin();

    public static bool IsAdmin
    {
        get
        {
            try { return IsUserAnAdmin(); }
            catch { return false; }
        }
    }

    /// <summary>以 runas 重新启动当前 exe；成功返回 true（调用方随后退出当前实例）。</summary>
    public static bool RestartSelfAsAdmin()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = AppContext.BaseDirectory
            };
            if (string.Equals(Path.GetFileNameWithoutExtension(exe), "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                var entry = Environment.GetCommandLineArgs().FirstOrDefault();
                if (!string.IsNullOrEmpty(entry) && entry.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) psi.ArgumentList.Add(entry);
            }
            var p = Process.Start(psi);
            return p != null;
        }
        catch
        {
            return false;
        }
    }
}

public static class TaskSchedulerCom
{
    private const BindingFlags GetFlags = BindingFlags.GetProperty | BindingFlags.InvokeMethod | BindingFlags.Public | BindingFlags.Instance;
    private const BindingFlags SetFlags = BindingFlags.SetProperty | BindingFlags.Public | BindingFlags.Instance;

    private static object? Get(object o, string name, params object?[] args) => o.GetType().InvokeMember(name, GetFlags, null, o, args);
    private static void Set(object o, string name, object? value) => o.GetType().InvokeMember(name, SetFlags, null, o, new[] { value });

    /// <summary>复刻 Python 版用 Schedule.Service COM 对已创建任务做的权限/设置修正；失败不影响已创建的任务。</summary>
    public static void TuneMainTask(string taskName, bool logonUser)
    {
        try
        {
            var type = Type.GetTypeFromProgID("Schedule.Service");
            if (type == null) return;
            var scheduler = Activator.CreateInstance(type)!;
            Get(scheduler, "Connect");
            var folder = Get(scheduler, "GetFolder", "\\")!;
            var task = Get(folder, "GetTask", taskName)!;
            var def = Get(task, "Definition")!;
            var principal = Get(def, "Principal")!;
            Set(principal, "LogonType", logonUser ? 3 : 5);
            Set(principal, "RunLevel", 1);
            var settings = Get(def, "Settings")!;
            Set(settings, "MultipleInstances", 3);
            Set(settings, "Hidden", false);
            Set(settings, "DisallowStartIfOnBatteries", false);
            Set(settings, "StopIfGoingOnBatteries", false);
            Set(settings, "ExecutionTimeLimit", "PT0S");
            Get(folder, "RegisterTaskDefinition", taskName, def, 6, "", "", 2);
        }
        catch { }
    }

    public static void TuneTrayTask(string taskName)
    {
        try
        {
            var type = Type.GetTypeFromProgID("Schedule.Service");
            if (type == null) return;
            var scheduler = Activator.CreateInstance(type)!;
            Get(scheduler, "Connect");
            var folder = Get(scheduler, "GetFolder", "\\")!;
            var task = Get(folder, "GetTask", taskName)!;
            var def = Get(task, "Definition")!;
            var settings = Get(def, "Settings")!;
            Set(settings, "MultipleInstances", 0);
            Set(settings, "Hidden", false);
            Set(settings, "DisallowStartIfOnBatteries", false);
            Set(settings, "StopIfGoingOnBatteries", false);
            Set(settings, "ExecutionTimeLimit", "PT0S");
            Get(folder, "RegisterTaskDefinition", taskName, def, 6, "", "", 0);
        }
        catch { }
    }
}

public static class AutoStartService
{
    public const string TaskNameMain = "Remote Controls Main Service";
    public const string TaskNameTray = "Remote Controls Tray";

    public static bool TaskExists(string taskName)
    {
        var r = ProcessRunner.RunCapture("schtasks", new[] { "/Query", "/TN", taskName });
        return r.ExitCode == 0;
    }

    private static void Show(string text, string title, MessageBoxImage icon, MessageBoxButton buttons = MessageBoxButton.OK)
    {
        MessageBox.Show(Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.MainWindow, text, title, buttons, icon);
    }

    public static void SetAutoStart()
    {
        var dir = AppConfigAppDir();
        var exePath = Path.Combine(dir, "RC-main.exe");
        if (!File.Exists(exePath))
        {
            Show(I18n.T("未找到 RC-main.exe 文件\n请检查文件是否存在"), I18n.T("错误"), MessageBoxImage.Error);
            return;
        }
        var choice = MessageBox.Show(
            I18n.T("请选择以下两种启动方案之一：\n\n" +
                   "【方案一】用户登录时运行\n注：无托盘时推荐!!\n" +
                   "优点：只有用户登录时才运行\n" +
                   "缺点：需要用户登录后才能启动\n\n" +
                   "【方案二】系统启动时运行\n注：有托盘时推荐!!\n" +
                   "优点：系统启动即可运行，无需用户登录\n" +
                   "缺点：需要登录后托盘自动重启主程序才能使用媒体控制\n\n" +
                   "选择 是：【方案一】\n\n选择 否：【方案二】"),
            I18n.T("选择启动方案"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (choice == MessageBoxResult.Cancel)
        {
            Show(I18n.T("已取消设置开机自启动"), I18n.T("已取消"), MessageBoxImage.Information);
            return;
        }
        bool planOne = choice == MessageBoxResult.Yes;
        var exeCmd = "\"" + exePath + "\"";
        int result;
        if (planOne)
        {
            result = ProcessRunner.RunInherited("schtasks", new[]
            {
                "/Create", "/SC", "ONLOGON", "/TN", TaskNameMain, "/TR", exeCmd,
                "/RU", @"BUILTIN\Administrators", "/RL", "HIGHEST", "/F"
            });
        }
        else
        {
            result = ProcessRunner.RunInherited("schtasks", new[]
            {
                "/Create", "/SC", "ONSTART", "/TN", TaskNameMain, "/TR", exeCmd,
                "/RU", "SYSTEM", "/RL", "HIGHEST", "/F"
            });
        }
        ProcessRunner.RunInherited("schtasks", new[] { "/Delete", "/TN", "A远程控制", "/F" });
        ProcessRunner.RunInherited("schtasks", new[] { "/Delete", "/TN", "A远程托盘", "/F" });
        TaskSchedulerCom.TuneMainTask(TaskNameMain, planOne);

        var trayPath = Path.Combine(dir, "RC-tray.exe");
        int trayResult = 0;
        if (File.Exists(trayPath))
        {
            var trayCmd = "\"" + trayPath + "\"";
            trayResult = ProcessRunner.RunInherited("schtasks", new[]
            {
                "/Create", "/SC", "ONLOGON", "/TN", TaskNameTray, "/TR", trayCmd, "/RL", "HIGHEST", "/F"
            });
            TaskSchedulerCom.TuneTrayTask(TaskNameTray);
        }
        else
        {
            Show(I18n.T("未找到 RC-tray.exe 文件，跳过托盘启动设置"), I18n.T("警告"), MessageBoxImage.Warning);
        }

        if (TaskExists(TaskNameMain))
        {
            if (planOne)
                Show(I18n.T("创建任务成功\n已配置为任何用户登录时以管理员组权限运行"), I18n.T("提示"), MessageBoxImage.Information);
            else
            {
                Show(I18n.T("创建任务成功\n已配置为系统启动时以SYSTEM用户权限运行"), I18n.T("提示"), MessageBoxImage.Information);
                if (trayResult != 0)
                    Show(I18n.T("创建托盘自启动失败\n{code}").Replace("{code}", trayResult.ToString()), I18n.T("警告"), MessageBoxImage.Warning);
            }
            Show(I18n.T("移动文件位置后需重新设置任务哦！"), I18n.T("提示"), MessageBoxImage.Information);
        }
        else
        {
            Show(I18n.T("创建开机自启动失败\n{code}").Replace("{code}", result.ToString()), I18n.T("错误"), MessageBoxImage.Error);
        }
        AutoStartChanged?.Invoke();
    }

    public static event Action? AutoStartChanged;

    public static void RemoveAutoStart()
    {
        if (MessageBox.Show(I18n.T("你确定要删除开机自启动任务吗？"), I18n.T("确定？"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var deleteResult = ProcessRunner.RunInherited("schtasks", new[] { "/Delete", "/TN", TaskNameMain, "/F" });
        var trayDelete = ProcessRunner.RunInherited("schtasks", new[] { "/Delete", "/TN", TaskNameTray, "/F" });
        ProcessRunner.RunInherited("schtasks", new[] { "/Delete", "/TN", "A远程控制", "/F" });
        ProcessRunner.RunInherited("schtasks", new[] { "/Delete", "/TN", "A远程托盘", "/F" });
        if (deleteResult == 0 && trayDelete == 0)
            Show(I18n.T("关闭所有自启动任务成功"), I18n.T("提示"), MessageBoxImage.Information);
        else if (deleteResult == 0)
            Show(I18n.T("关闭主程序自启动成功，托盘任务不存在"), I18n.T("提示"), MessageBoxImage.Information);
        else if (trayDelete == 0)
            Show(I18n.T("关闭托盘自启动成功，主程序任务不存在"), I18n.T("提示"), MessageBoxImage.Information);
        else
            Show(I18n.T("关闭开机自启动失败"), I18n.T("错误"), MessageBoxImage.Error);
        AutoStartChanged?.Invoke();
    }

    private static string AppConfigAppDir() => AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
}

public static class SleepService
{
    public sealed record SleepCheck(bool Disabled, string StatusMessage);

    public static bool IsHibernateEnabledFromPowercfgOutput(string output)
    {
        var o = output ?? "";
        var lower = o.ToLowerInvariant();
        if (o.Contains("尚未启用休眠") || o.Contains("休眠不可用")) return false;
        if (lower.Contains("hibernation has not been enabled") || lower.Contains("hibernate has not been enabled")) return false;
        var hibernateLine = o.Replace("\r\n", "\n").Split('\n')
            .FirstOrDefault(l =>
            {
                var s = l.Trim();
                return s.StartsWith("休眠") || s.ToLowerInvariant().StartsWith("hibernate");
            });
        if (hibernateLine == null) return false;
        var hl = hibernateLine.ToLowerInvariant();
        if (hibernateLine.Contains("不可用") || hl.Contains("not available") || hl.Contains("not enabled")) return false;
        return true;
    }

    public static SleepCheck Check(AppConfig cfg)
    {
        if (cfg.GetInt("test", 0) == 1)
            return new SleepCheck(false, "test模式已开启，未检测系统休眠/睡眠支持。");
        try
        {
            var r = ProcessRunner.RunCapture("powercfg", new[] { "-a" });
            var output = (r.Stdout ?? "") + (r.Stderr ?? "");
            bool disabled = r.ExitCode != 0 || !IsHibernateEnabledFromPowercfgOutput(output);
            return new SleepCheck(disabled, string.IsNullOrWhiteSpace(output) ? "(no output)" : output.Trim());
        }
        catch (Exception ex)
        {
            return new SleepCheck(true, $"检测失败: {ex.Message}");
        }
    }

    public static void Enable()
    {
        if (MessageBox.Show(I18n.T("将启用系统的休眠/睡眠功能。\n\n此操作会更改系统电源配置，需管理员权限。\n\n是否继续？"), I18n.T("确认启用？"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        if (!ElevationService.IsAdmin)
        {
            MessageBox.Show(I18n.T("需要管理员权限才能启用休眠/睡眠功能"), I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        try
        {
            var r = ProcessRunner.RunCapture("powercfg", new[] { "/hibernate", "on" });
            if (r.ExitCode == 0) MessageBox.Show(I18n.T("休眠/睡眠功能已启用"), I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Information);
            else
            {
                var detail = string.IsNullOrWhiteSpace(r.Stderr) ? r.Stdout.Trim() : r.Stderr.Trim();
                MessageBox.Show(I18n.T("启用失败: \n") + detail, I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(I18n.T("启用失败: ") + ex.Message, I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    public static void Disable()
    {
        if (MessageBox.Show(I18n.T("将关闭系统的休眠/睡眠功能。\n\n此操作会更改系统电源配置，需管理员权限。\n\n是否继续？"), I18n.T("确认关闭"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        if (!ElevationService.IsAdmin)
        {
            MessageBox.Show(I18n.T("需要管理员权限才能关闭休眠/睡眠功能"), I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        try
        {
            var r = ProcessRunner.RunCapture("powercfg", new[] { "/hibernate", "off" });
            if (r.ExitCode == 0) MessageBox.Show(I18n.T("休眠/睡眠功能已关闭"), I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Information);
            else
            {
                var detail = string.IsNullOrWhiteSpace(r.Stderr) ? r.Stdout.Trim() : r.Stderr.Trim();
                MessageBox.Show(I18n.T("关闭失败: \n") + detail, I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(I18n.T("关闭失败: ") + ex.Message, I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    public static void CheckStatus()
    {
        try
        {
            var r = ProcessRunner.RunCapture("powercfg", new[] { "-a" });
            var output = ((r.Stdout ?? "") + (r.Stderr ?? "")).Trim();
            if (r.ExitCode != 0)
            {
                MessageBox.Show("命令执行失败：\n" + output, I18n.T("检查失败"), MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            bool enabled = IsHibernateEnabledFromPowercfgOutput(output);
            string status = I18n.IsChinese ? (enabled ? "已启用（可用）" : "未启用或不可用") : (enabled ? "Enabled" : "Disabled/Unavailable");
            MessageBox.Show($"休眠/睡眠状态：{status}\n\n详细信息：\n{output}", I18n.T("睡眠功能状态"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("检查时出错：" + ex.Message, I18n.T("检查失败"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
