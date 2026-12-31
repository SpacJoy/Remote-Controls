using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;

namespace RemoteControls.Gui.UI;

/// <summary>先用 SizeToContent 得到内容需要的尺寸，之后交还给用户自由缩放/最大化；内容切换时可再次自动适配。</summary>
public static class WindowAutoSize
{
    private sealed class Slack
    {
        public double Width = 1;
        public double Height = 1;
    }

    private static readonly ConditionalWeakTable<Window, Slack> SlackByWindow = new();

    public static void ReleaseOnLoaded(Window window, double extraWidth = 1, double extraHeight = 1)
    {
        SlackByWindow.AddOrUpdate(window, new Slack { Width = extraWidth, Height = extraHeight });
        if (window.IsLoaded)
        {
            Release(window);
            return;
        }
        window.Loaded += OnLoaded;
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        var window = (Window)sender;
        window.Loaded -= OnLoaded;
        Release(window);
    }

    public static void Release(Window window)
    {
        if (window.SizeToContent == SizeToContent.Manual) return;
        var width = window.ActualWidth;
        var height = window.ActualHeight;
        if (width <= 0 || height <= 0) return;
        var slack = SlackByWindow.TryGetValue(window, out var s) ? s : new Slack();
        window.SizeToContent = SizeToContent.Manual;
        // 自动尺寸是小数，手动尺寸取整后留一点余量；否则差零点几像素也会刚好触发滚动条。
        window.Width = Math.Ceiling(width + slack.Width);
        window.Height = Math.Ceiling(height + slack.Height);
    }

    public static void Refit(Window window)
    {
        if (!window.IsLoaded || window.WindowState != WindowState.Normal) return;
        window.SizeToContent = SizeToContent.WidthAndHeight;
        window.Width = double.NaN;
        window.Height = double.NaN;
        window.InvalidateMeasure();
        window.UpdateLayout();
        // 等这一轮布局和原生窗口尺寸都落定再切回 Manual，否则会拿旧尺寸锁死窗口。
        window.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (window.IsLoaded && window.SizeToContent != SizeToContent.Manual) Release(window);
        }), DispatcherPriority.ApplicationIdle);
    }

    public static void ScheduleRefit(Window window)
    {
        if (!window.IsLoaded) return;
        window.Dispatcher.BeginInvoke(new Action(() => Refit(window)), DispatcherPriority.Loaded);
    }
}
