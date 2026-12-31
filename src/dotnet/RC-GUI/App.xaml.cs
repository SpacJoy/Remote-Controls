using System.Windows;
using System.Windows.Threading;
using RemoteControls.Gui.Core;
using RemoteControls.Gui.Services;
using RemoteControls.Gui.UI;

namespace RemoteControls.Gui;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // 先提权再建窗口：父实例不显示界面，避免管理员窗口出现前旧窗口闪现。
        // 用户在 UAC 中取消或提权失败时返回 false，当前实例继续以普通权限启动。
        // RC_NO_ELEVATE=1 仅供隔离冒烟测试跳过提权，正常启动不受影响。
        if (ElevationService.IsAdmin == false
            && Environment.GetEnvironmentVariable("RC_NO_ELEVATE") != "1"
            && ElevationService.RestartSelfAsAdmin())
        {
            Shutdown(0);
            return;
        }
        DispatcherUnhandledException += OnUnhandledException;
        I18n.Initialize();
        ThemeManager.Initialize();
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(I18n.T("操作失败: ") + e.Exception.Message, I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
