using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RemoteControls.Gui.Core;
using RemoteControls.Gui.Services;
using RemoteControls.Gui.UI;

namespace RemoteControls.Gui.Windows;

/// <summary>“更多”里的内置主题设置：Computer、亮度入口、音量范围、Sleep、休眠开关、五个默认状态。</summary>
public sealed class BuiltinSettingsWindow : Window
{
    private readonly MainWindow _owner;
    private readonly AppConfig _config;

    private sealed class DsRow
    {
        public string BaseKey = "";
        public ComboBox Combo = null!;
        public TextBox Param = null!;
    }

    private readonly List<DsRow> _dsRows = new();

    private static readonly (string key, string zh)[] ComputerActions =
    {
        ("none", "不执行"), ("lock", "锁屏"), ("shutdown", "关机"), ("restart", "重启"), ("logoff", "注销")
    };
    private static readonly (string key, string zh)[] SleepOnActions =
    {
        ("sleep", "睡眠"), ("hibernate", "休眠"), ("display_off", "关闭显示器"), ("none", "不执行")
    };
    private static readonly (string key, string zh)[] SleepOffActions =
    {
        ("none", "不执行"), ("display_on", "打开显示器"), ("lock", "锁屏")
    };
    private static readonly (string baseKey, string cfgKey, string zh)[] BuiltinDs =
    {
        ("Computer", "Computer_default_state", "计算机"),
        ("screen", "screen_default_state", "屏幕"),
        ("volume", "volume_default_state", "音量"),
        ("sleep", "sleep_default_state", "睡眠"),
        ("media", "media_default_state", "媒体")
    };

    private string _computerOnKey = "lock";
    private string _computerOffKey = "restart";
    private string _sleepOnKey = "sleep";
    private string _sleepOffKey = "none";

    private ComboBox _onCombo = null!;
    private ComboBox _offCombo = null!;
    private ComboBox _sOnCombo = null!;
    private ComboBox _sOffCombo = null!;
    private readonly TextBox _onDelay = new() { Width = 96 };
    private readonly TextBox _offDelay = new() { Width = 96 };
    private readonly TextBox _sOnDelay = new() { Width = 96 };
    private readonly TextBox _sOffDelay = new() { Width = 96 };
    private readonly NumericBox _volMin = new() { Minimum = 0, Maximum = 100 };
    private readonly NumericBox _volMax = new() { Minimum = 0, Maximum = 100 };

    public BuiltinSettingsWindow(MainWindow owner, AppConfig config)
    {
        _owner = owner;
        _config = config;
        Owner = owner;
        Title = I18n.T("内置主题设置");
        SizeToContent = SizeToContent.WidthAndHeight;
        MaxWidth = Math.Min(920, Math.Max(640, SystemParameters.WorkArea.Width - 24));
        MaxHeight = Math.Max(480, SystemParameters.WorkArea.Height - 24);
        MinWidth = 640;
        MinHeight = 420;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brush("WindowBrush");
        Foreground = Brush("TextBrush");

        _computerOnKey = _config.GetString("computer_on_action", "lock");
        _computerOffKey = _config.GetString("computer_off_action", "restart");
        _sleepOnKey = _config.GetString("sleep_on_action", "sleep");
        _sleepOffKey = _config.GetString("sleep_off_action", "none");
        _onDelay.Text = _config.GetInt("computer_on_delay", 0).ToString();
        _offDelay.Text = _config.GetInt("computer_off_delay", 0).ToString();
        _sOnDelay.Text = _config.GetInt("sleep_on_delay", 0).ToString();
        _sOffDelay.Text = _config.GetInt("sleep_off_delay", 0).ToString();
        _volMin.Value = Math.Clamp(_config.GetInt("volume_min", 0), 0, 100);
        _volMax.Value = Math.Clamp(_config.GetInt("volume_max", 100), 0, 100);

        BuildLayout();
        WindowAutoSize.ReleaseOnLoaded(this);
    }

    private static Brush Brush(string key) => ThemeManager.GetBrush(key);

    private static ComboBox MakeActionCombo((string key, string zh)[] actions, string rawKey, string fallbackKey, out string[] keys)
    {
        keys = actions.Select(a => a.key).ToArray();
        var combo = new ComboBox { Width = 260 };
        foreach (var a in actions) combo.Items.Add(I18n.T(a.zh));
        var displayKey = actions.Any(a => a.key == rawKey) ? rawKey : fallbackKey;
        var idx = Array.FindIndex(actions, a => a.key == displayKey);
        combo.SelectedIndex = idx >= 0 ? idx : 0;
        return combo;
    }

    private void BuildLayout()
    {
        var outer = new StackPanel { Margin = new Thickness(26, 20, 26, 24) };

        // ---------- Computer ----------
        AddHeader(outer, I18n.T("系统 (Computer) 控制"));
        var compKeys = ComputerActions.Select(a => a.key).ToArray();
        _onCombo = MakeActionCombo(ComputerActions, _computerOnKey, "lock", out _);
        _offCombo = MakeActionCombo(ComputerActions, _computerOffKey, "restart", out _);
        _onCombo.SelectionChanged += (_, _) => { if (_onCombo.SelectedIndex >= 0) _computerOnKey = compKeys[_onCombo.SelectedIndex]; };
        _offCombo.SelectionChanged += (_, _) => { if (_offCombo.SelectedIndex >= 0) _computerOffKey = compKeys[_offCombo.SelectedIndex]; };
        AddRow(outer, I18n.T("打开(on)："), MakeActionDelayRow(_onCombo, _onDelay));
        AddRow(outer, I18n.T("关闭(off)："), MakeActionDelayRow(_offCombo, _offDelay));
        outer.Children.Add(MakeHint(I18n.T("提示：延时仅在执行关机或重启时生效，其它动作将立即执行。")));

        outer.Children.Add(new Separator { Margin = new Thickness(0, 12, 0, 14) });

        // ---------- Brightness entry ----------
        AddHeader(outer, I18n.T("显示器亮度调节方案"));
        var brightnessBtn = new Button { Content = I18n.T("打开亮度调节设置"), MinWidth = 190, HorizontalAlignment = HorizontalAlignment.Left };
        brightnessBtn.Click += (_, _) =>
        {
            var dlg = new BrightnessSettingsWindow(this, _config, _owner) { Owner = this };
            dlg.ShowDialog();
        };
        outer.Children.Add(brightnessBtn);

        outer.Children.Add(new Separator { Margin = new Thickness(0, 16, 0, 14) });

        // ---------- Volume ----------
        var volRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        volRow.Children.Add(new TextBlock { Text = I18n.T("最小:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
        volRow.Children.Add(_volMin);
        volRow.Children.Add(new TextBlock { Text = I18n.T("最大:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 4, 0) });
        volRow.Children.Add(_volMax);
        var resetVol = new Button { Content = I18n.T("重置"), MinWidth = 72, Margin = new Thickness(16, 0, 0, 0) };
        resetVol.Click += (_, _) => { _volMin.Value = 0; _volMax.Value = 100; };
        volRow.Children.Add(resetVol);
        AddRow(outer, I18n.T("系统音量范围:"), volRow);

        outer.Children.Add(new Separator { Margin = new Thickness(0, 8, 0, 14) });

        // ---------- Sleep actions ----------
        AddHeader(outer, I18n.T("睡眠/电源 (Sleep) 动作"));
        var sleepOnKeys = SleepOnActions.Select(a => a.key).ToArray();
        var sleepOffKeys = SleepOffActions.Select(a => a.key).ToArray();
        _sOnCombo = MakeActionCombo(SleepOnActions, _sleepOnKey, "sleep", out _);
        _sOffCombo = MakeActionCombo(SleepOffActions, _sleepOffKey, "none", out _);
        _sOnCombo.SelectionChanged += (_, _) => { if (_sOnCombo.SelectedIndex >= 0) _sleepOnKey = sleepOnKeys[_sOnCombo.SelectedIndex]; };
        _sOffCombo.SelectionChanged += (_, _) => { if (_sOffCombo.SelectedIndex >= 0) _sleepOffKey = sleepOffKeys[_sOffCombo.SelectedIndex]; };
        AddRow(outer, I18n.T("打开(on)："), MakeActionDelayRow(_sOnCombo, _sOnDelay));
        AddRow(outer, I18n.T("关闭(off)："), MakeActionDelayRow(_sOffCombo, _sOffDelay));
        outer.Children.Add(MakeHint(I18n.T("提示：动作将在等待指定的延时秒数后执行。")));

        outer.Children.Add(new Separator { Margin = new Thickness(0, 12, 0, 14) });

        // ---------- Hibernate switches ----------
        var opHeader = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
        opHeader.Children.Add(new TextBlock { Text = I18n.T("系统休眠/睡眠功能开关："), FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brush("TextBrush"), VerticalAlignment = VerticalAlignment.Center });
        opHeader.Children.Add(new TextBlock { Text = I18n.T("注：此操作需要管理员权限"), Margin = new Thickness(12, 0, 0, 0), Foreground = Brush("MutedBrush"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
        outer.Children.Add(opHeader);
        var opButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        var enableBtn = new Button { Content = I18n.T(" 启用 系统睡眠/休眠功能"), Margin = new Thickness(0, 0, 10, 0) };
        enableBtn.Click += (_, _) => SleepService.Enable();
        var disableBtn = new Button { Content = I18n.T(" 关闭 系统睡眠/休眠功能"), Margin = new Thickness(0, 0, 10, 0) };
        disableBtn.Click += (_, _) => SleepService.Disable();
        var checkBtn = new Button { Content = I18n.T("检查功能可用性状态") };
        checkBtn.Click += (_, _) => SleepService.CheckStatus();
        opButtons.Children.Add(enableBtn);
        opButtons.Children.Add(disableBtn);
        opButtons.Children.Add(checkBtn);
        outer.Children.Add(opButtons);

        outer.Children.Add(new Separator { Margin = new Thickness(0, 12, 0, 14) });

        // ---------- Built-in default states ----------
        AddHeader(outer, I18n.T("默认状态（订阅成功时发送，可添加参数）"));
        foreach (var (baseKey, cfgKey, zh) in BuiltinDs)
        {
            var row = new DsRow { BaseKey = baseKey };
            var raw = _config.GetString(cfgKey, "") ?? "";
            string dsBase, dsParam;
            if (raw.Contains('#'))
            {
                var parts = raw.Split('#', 2);
                dsBase = parts[0].ToLowerInvariant();
                dsParam = parts[1];
            }
            else
            {
                dsBase = raw.ToLowerInvariant();
                dsParam = "";
            }
            if (dsBase != "on" && dsBase != "off") dsBase = "";
            row.Combo = new ComboBox { Width = 96 };
            row.Combo.Items.Add("");
            row.Combo.Items.Add("on");
            row.Combo.Items.Add("off");
            row.Combo.SelectedIndex = dsBase == "on" ? 1 : dsBase == "off" ? 2 : 0;
            row.Param = new TextBox { Width = 96 };
            if (dsBase == "") { row.Param.Text = ""; row.Param.IsEnabled = false; }
            else { row.Param.Text = dsParam.Trim(); row.Param.IsEnabled = true; }
            row.Combo.SelectionChanged += (_, _) => UpdateDsRow(row);
            _dsRows.Add(row);

            var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            line.Children.Add(row.Combo);
            line.Children.Add(new TextBlock { Text = "#", Margin = new Thickness(14, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("MutedBrush"), FontSize = 14 });
            line.Children.Add(row.Param);
            AddRow(outer, I18n.T(zh + "："), line, 160);
        }

        var scroll = new ScrollViewer { Content = outer, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

        // ---------- Bottom buttons ----------
        var bottom = new Border
        {
            Background = Brush("SurfaceBrush"),
            BorderBrush = Brush("LineBrush"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(24, 14, 24, 14)
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = I18n.T("取消"), MinWidth = 100, Margin = new Thickness(0, 0, 10, 0) };
        cancel.Click += (_, _) => Close();
        var save = new Button { Content = I18n.T("保存"), MinWidth = 110, Style = (Style)Application.Current.FindResource("AccentButton") };
        save.Click += (_, _) => SaveAll();
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        bottom.Child = buttons;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(scroll, 0);
        root.Children.Add(scroll);
        Grid.SetRow(bottom, 1);
        root.Children.Add(bottom);
        Content = root;
    }

    private static StackPanel MakeActionDelayRow(ComboBox combo, TextBox delay)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(combo);
        row.Children.Add(new TextBlock { Text = I18n.T("动作延时 (秒)："), Margin = new Thickness(22, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = ThemeManager.GetBrush("TextBrush") });
        row.Children.Add(delay);
        return row;
    }

    private static TextBlock MakeHint(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Foreground = ThemeManager.GetBrush("MutedBrush"),
        FontSize = 12.5,
        Margin = new Thickness(0, 2, 0, 6)
    };

    private static void AddHeader(StackPanel parent, string text)
    {
        parent.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.GetBrush("TextBrush"),
            Margin = new Thickness(0, 2, 0, 10)
        });
    }

    private static void AddRow(StackPanel parent, string label, UIElement content, double labelWidth = 190)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 9) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var tb = new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 13.5,
            Foreground = ThemeManager.GetBrush("TextBrush"),
            TextWrapping = TextWrapping.Wrap
        };
        Grid.SetColumn(tb, 0);
        grid.Children.Add(tb);
        if (content is FrameworkElement fe) fe.HorizontalAlignment = HorizontalAlignment.Left;
        Grid.SetColumn(content, 1);
        grid.Children.Add(content);
        parent.Children.Add(grid);
    }

    private static void UpdateDsRow(DsRow row)
    {
        var b = row.Combo.SelectedItem?.ToString() ?? "";
        if (b == "on" || b == "off")
        {
            row.Param.IsEnabled = true;
        }
        else
        {
            row.Param.Text = "";
            row.Param.IsEnabled = false;
        }
    }

    private static int ParseDelay(TextBox tb)
    {
        if (!int.TryParse((tb.Text ?? "").Trim(), out var v)) return 0;
        return Math.Max(0, v);
    }

    private void SaveAll()
    {
        try
        {
            _config.Set("computer_on_action", string.IsNullOrEmpty(_computerOnKey) ? "lock" : _computerOnKey);
            _config.Set("computer_off_action", string.IsNullOrEmpty(_computerOffKey) ? "restart" : _computerOffKey);
            _config.Set("computer_on_delay", ParseDelay(_onDelay));
            _config.Set("computer_off_delay", ParseDelay(_offDelay));

            var sleepOn = string.IsNullOrEmpty(_sleepOnKey) ? "sleep" : _sleepOnKey;
            var sleepOff = string.IsNullOrEmpty(_sleepOffKey) ? "none" : _sleepOffKey;

            if (sleepOn is "display_off" or "display_on" || sleepOff is "display_off" or "display_on")
            {
                MessageBox.Show(this,
                    I18n.T("依赖于 Windows 的系统 API 来控制显示器电源状态\n未经过测试\n可能造成不可逆后果\n谨慎使用‘开/关显示器功能’"),
                    I18n.T("警告"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            if (sleepOn is "sleep" or "hibernate")
            {
                MessageBox.Show(this,
                    I18n.T("当打开动作设置为“睡眠/休眠”时：\n设备将进入低功耗或断电状态，主程序会离线，\n期间无法接收远程命令，需要人工或计划唤醒。"),
                    I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            _config.Set("sleep_on_action", sleepOn);
            _config.Set("sleep_off_action", sleepOff);
            _config.Set("sleep_on_delay", ParseDelay(_sOnDelay));
            _config.Set("sleep_off_delay", ParseDelay(_sOffDelay));
            _config.Set("volume_min", _volMin.Value);
            _config.Set("volume_max", _volMax.Value);

            foreach (var row in _dsRows)
            {
                var dsBase = (row.Combo.SelectedItem?.ToString() ?? "").Trim().ToLowerInvariant();
                var dsParam = row.Param.Text.Trim();
                if (dsBase != "" && dsBase != "on" && dsBase != "off")
                {
                    MessageBox.Show(this, $"{row.BaseKey} 默认状态开关无效，请选择 on/off", I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (dsParam != "" && dsBase == "")
                {
                    MessageBox.Show(this, $"{row.BaseKey} 填写参数时必须选择 on 或 off", I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (dsParam != "" && !dsParam.TrimStart('-').All(c => c >= '0' && c <= '9'))
                {
                    MessageBox.Show(this, $"{row.BaseKey} 默认状态参数必须是整数", I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                var cfgKey = BuiltinDs.First(b => b.baseKey == row.BaseKey).cfgKey;
                _config.Set(cfgKey, (dsBase != "" && dsParam != "") ? dsBase + "#" + dsParam : dsBase);
            }

            _owner.GenerateConfig();
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "保存失败: " + ex.Message, I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
