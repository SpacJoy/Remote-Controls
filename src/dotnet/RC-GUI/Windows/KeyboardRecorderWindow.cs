using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RemoteControls.Gui.Core;
using RemoteControls.Gui.UI;

namespace RemoteControls.Gui.Windows;

/// <summary>录制键盘组合：按 Enter 完成（不记录 Enter），Esc 取消；结果形如 ctrl+alt+f。</summary>
public sealed class KeyboardRecorderWindow : Window
{
    private readonly Action<string> _onFinish;
    private readonly List<string> _pressedOrder = new();
    private readonly TextBlock _pressedLabel = new();
    private readonly TextBlock _msgLabel = new();

    private const string MsgZh =
        "请在此窗口按下要录制的组合键，\n" +
        "按 Enter 完成，Esc 取消。\n" +
        "支持：Ctrl/Alt/Shift/Win 与普通键。\n\n" +
        "若不包含 +（加号），按字符序列逐个发送：例 f4 => f 然后 4。\n\n" +
        "包含 + 时：字母段会按顺序逐个输入（例 qste）\n功能键（F1..F24、Tab、Enter、Esc 等）按原键发送。\n\n" +
        "同时支持后缀 {down}/{up} 或 _down/_up 显式按下/抬起。\n" +
        "提示：中文输入法状态下，仅记录英文字母/数字/功能键，中文字符将被忽略。\n" +
        "示例：ctrl{down}+shift{down}+f4+shift{up}+d+ctrl{up}";

    private const string MsgEn =
        "Press the hotkey combo in this window.\n" +
        "Enter to finish, Esc to cancel.\n" +
        "Supported: Ctrl/Alt/Shift/Win and regular keys.\n\n" +
        "If there is no '+', keys are sent as a character sequence (e.g. f4 => f then 4).\n\n" +
        "With '+', letter segments are sent in order (e.g. qste).\n" +
        "Function keys (F1..F24, Tab, Enter, Esc, etc.) are sent as-is.\n\n" +
        "Suffixes {down}/{up} or _down/_up are also supported.\n" +
        "Note: under Chinese IME, only ASCII keys are recorded; Chinese characters are ignored.\n" +
        "Example: ctrl{down}+shift{down}+f4+shift{up}+d+ctrl{up}";

    public KeyboardRecorderWindow(Action<string> onFinish)
    {
        _onFinish = onFinish;
        Title = I18n.T("录制键盘组合");
        SizeToContent = SizeToContent.WidthAndHeight;
        MaxWidth = Math.Min(720, Math.Max(480, SystemParameters.WorkArea.Width - 24));
        MaxHeight = Math.Max(340, SystemParameters.WorkArea.Height - 24);
        MinWidth = 480;
        MinHeight = 260;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResize;
        ShowInTaskbar = false;
        Background = ThemeManager.GetBrush("WindowBrush");
        Foreground = ThemeManager.GetBrush("TextBrush");

        _msgLabel.Text = I18n.IsChinese ? MsgZh : MsgEn;
        _msgLabel.TextWrapping = TextWrapping.Wrap;
        _msgLabel.FontSize = 13.5;
        _msgLabel.LineHeight = 22;
        _msgLabel.Foreground = ThemeManager.GetBrush("DocForegroundBrush");

        _pressedLabel.Foreground = ThemeManager.GetBrush("RecorderSecondaryBrush");
        _pressedLabel.TextWrapping = TextWrapping.Wrap;
        _pressedLabel.FontSize = 14;
        _pressedLabel.Margin = new Thickness(0, 16, 0, 0);
        UpdatePressedLabel();

        var sp = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
        sp.Children.Add(_msgLabel);
        sp.Children.Add(_pressedLabel);
        Content = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        PreviewKeyDown += OnPreviewKeyDown;
        Loaded += (_, _) =>
        {
            Activate();
            Focus();
            Keyboard.Focus(this);
        };
        WindowAutoSize.ReleaseOnLoaded(this);
    }

    private void UpdatePressedLabel()
    {
        if (I18n.IsChinese)
            _pressedLabel.Text = "已按下：" + (_pressedOrder.Count > 0 ? string.Join(" + ", _pressedOrder) : "(空)");
        else
            _pressedLabel.Text = "Pressed: " + (_pressedOrder.Count > 0 ? string.Join(" + ", _pressedOrder) : "(empty)");
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Return || key == Key.Enter)
        {
            e.Handled = true;
            var keys = _pressedOrder.Where(k => k != "enter").ToList();
            _onFinish(string.Join("+", keys));
            Close();
            return;
        }
        if (key == Key.Escape)
        {
            e.Handled = true;
            Close();
            return;
        }
        var name = KeyToTk(key);
        if (!string.IsNullOrEmpty(name) && name.All(c => c < 128))
        {
            _pressedOrder.Add(name);
            UpdatePressedLabel();
        }
        e.Handled = true;
    }

    /// <summary>把 WPF Key 映射为 Tk keysym 小写形式（如 Return→enter 被单独处理、Prior/Next 保留 Tk 名称）。</summary>
    private static string KeyToTk(Key key)
    {
        switch (key)
        {
            case Key.LeftCtrl:
            case Key.RightCtrl: return "ctrl";
            case Key.LeftShift:
            case Key.RightShift: return "shift";
            case Key.LeftAlt:
            case Key.RightAlt: return "alt";
            case Key.LWin:
            case Key.RWin: return "win";
            case Key.Tab: return "tab";
            case Key.Space: return "space";
            case Key.Back: return "backspace";
            case Key.Delete: return "delete";
            case Key.Insert: return "insert";
            case Key.Home: return "home";
            case Key.End: return "end";
            case Key.PageUp: return "prior";
            case Key.PageDown: return "next";
            case Key.Up: return "up";
            case Key.Down: return "down";
            case Key.Left: return "left";
            case Key.Right: return "right";
            case Key.PrintScreen: return "print";
            case Key.Pause: return "pause";
            case Key.CapsLock: return "caps_lock";
            case Key.NumLock: return "num_lock";
            case Key.Scroll: return "scroll_lock";
            case Key.OemMinus: return "minus";
            case Key.OemPlus: return "equal";
            case Key.OemComma: return "comma";
            case Key.OemPeriod: return "period";
            case Key.OemQuestion: return "slash";
            case Key.Oem1: return "semicolon";
            case Key.OemQuotes: return "apostrophe";
            case Key.OemOpenBrackets: return "bracketleft";
            case Key.Oem6: return "bracketright";
            case Key.Oem5: return "backslash";
            case Key.Oem3: return "grave";
            case Key.Multiply: return "kp_multiply";
            case Key.Add: return "kp_add";
            case Key.Subtract: return "kp_subtract";
            case Key.Decimal: return "kp_decimal";
            case Key.Divide: return "kp_divide";
        }
        var s = key.ToString();
        if (s.Length == 2 && s[0] == 'D' && char.IsDigit(s[1])) return s[1].ToString();
        if (s.StartsWith("NumPad", StringComparison.Ordinal) && s.Length == 7 && char.IsDigit(s[6])) return "kp_" + s[6];
        if (s.Length >= 2 && s[0] == 'F' && int.TryParse(s[1..], out var fn) && fn >= 1 && fn <= 24) return "f" + fn;
        if (s.Length == 1 && char.IsLetter(s[0])) return s.ToLowerInvariant();
        if (s is "ImeProcessed" or "DeadCharProcessed" or "System" or "None" or "OemClear" or "OemCopy" or "OemBackslash") return "";
        // 其它 OEM/特殊键：退化为小写键名，至少保持 ASCII 可记录
        return s.ToLowerInvariant();
    }
}
