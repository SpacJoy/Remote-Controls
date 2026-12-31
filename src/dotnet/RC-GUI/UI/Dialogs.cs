using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RemoteControls.Gui.Core;

namespace RemoteControls.Gui.UI;

/// <summary>轻量输入弹窗，替代 Tk simpledialog.askstring。</summary>
public static class Dialogs
{
    public static string? Prompt(Window owner, string title, string message, string defaultValue = "")
    {
        var win = new Window
        {
            Title = title,
            Owner = owner,
            Width = 480,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Background = ThemeManager.GetBrush("WindowBrush"),
            Foreground = ThemeManager.GetBrush("TextBrush")
        };
        bool accepted = false;
        var root = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
        root.Children.Add(new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 10),
            Foreground = ThemeManager.GetBrush("TextBrush")
        });
        var box = new TextBox { Text = defaultValue, Height = 34, FontSize = 14 };
        root.Children.Add(box);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var ok = new Button
        {
            Content = I18n.IsChinese ? "确定" : "OK",
            MinWidth = 88,
            Margin = new Thickness(0, 0, 10, 0),
            IsDefault = true,
            Style = (Style)Application.Current.FindResource("AccentButton")
        };
        var cancel = new Button { Content = I18n.T("取消"), MinWidth = 88, IsCancel = true };
        ok.Click += (_, _) => { accepted = true; win.Close(); };
        cancel.Click += (_, _) => win.Close();
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        root.Children.Add(buttons);
        win.Content = root;
        win.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        win.ShowDialog();
        return accepted ? box.Text : null;
    }
}
