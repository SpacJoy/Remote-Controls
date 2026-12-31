using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using RemoteControls.Gui.Core;
using RemoteControls.Gui.UI;

namespace RemoteControls.Gui.Windows;

/// <summary>添加/修改自定义主题的统一对话框（程序或脚本、服务、命令、热键四类）。</summary>
public sealed class ThemeEditorWindow : Window
{
    private readonly bool _isAdd;
    private readonly CustomTheme? _theme;
    private readonly int _index;

    public bool Saved { get; private set; }
    public bool Deleted { get; private set; }
    public CustomTheme? ResultTheme { get; private set; }

    private readonly ComboBox _typeCombo = new() { Width = 220 };
    private readonly CheckBox _checked = new();
    private readonly CheckBox _showWindow = new() { Content = I18n.T("显示窗口"), IsChecked = true };
    private readonly StackPanel _showWindowPanel = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _nickname = new();
    private readonly TextBox _name = new();
    private readonly TextBox _onText = new();
    private readonly TextBox _offText = new();
    private readonly Button _onActionButton = new() { MinWidth = 140 };
    private readonly Button _offActionButton = new() { MinWidth = 140 };
    private readonly ComboBox _presetCombo = new() { Width = 250 };
    private readonly ComboBox _defaultStateCombo = new() { Width = 90 };
    private readonly TextBox _defaultStateParam = new() { Width = 90 };
    private readonly TextBox _rangeMin = new() { Width = 76 };
    private readonly TextBox _rangeMax = new() { Width = 76 };
    private readonly StackPanel _commandRangePanel = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _normalBody = new();
    private readonly StackPanel _hotkeyPanel = new();
    private Grid? _commandRangeRow;

    private readonly ComboBox _hkOnTypeCombo = new() { Width = 160 };
    private readonly ComboBox _hkOffTypeCombo = new() { Width = 160 };
    private readonly TextBox _hkOnValue = new() { Width = 330 };
    private readonly TextBox _hkOffValue = new() { Width = 330 };
    private readonly TextBox _hkDelay = new() { Width = 110 };
    private string _hkOnTypeKey = "keyboard";
    private string _hkOffTypeKey = "none";

    private readonly List<string> _presetCodes = new();
    private string _presetKey = "none";
    private string _previousCustomOff = "";
    private bool _loading = true;
    private bool _suppressPreset;
    private bool _updatingPreview;

    public ThemeEditorWindow(MainWindow owner, CustomTheme? theme, int index, bool isAdd)
    {
        _isAdd = isAdd;
        _theme = theme;
        _index = index;
        Owner = owner;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Title = I18n.T(isAdd ? "添加自定义主题" : "修改自定义主题");
        // 宽高都跟随当前主题类型的内容，切换类型时自动伸缩；仅限制不超过屏幕工作区。
        SizeToContent = SizeToContent.WidthAndHeight;
        MaxWidth = Math.Min(840, SystemParameters.WorkArea.Width - 24);
        MaxHeight = Math.Min(720, SystemParameters.WorkArea.Height - 24);
        MinWidth = 640;
        ResizeMode = ResizeMode.CanResize;
        Background = Brush("WindowBrush");
        Foreground = Brush("TextBrush");

        _typeCombo.Items.Add(I18n.T(CustomTheme.AppType));
        _typeCombo.Items.Add(I18n.T(CustomTheme.ServiceType));
        _typeCombo.Items.Add(I18n.T(CustomTheme.CommandType));
        _typeCombo.Items.Add(I18n.T(CustomTheme.HotkeyType));

        _checked.IsChecked = theme?.Checked ?? false;
        _showWindow.IsChecked = theme == null || theme.Window != "hide";
        _showWindowPanel.Children.Add(_showWindow);
        _nickname.Text = theme?.Nickname ?? "";
        _name.Text = theme?.Name ?? "";
        _onText.AcceptsReturn = true;
        _onText.Padding = new Thickness(8, 6, 8, 6);
        _onText.TextWrapping = TextWrapping.Wrap;
        _onText.Height = 82;
        _onText.VerticalContentAlignment = VerticalAlignment.Top;
        _onText.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        _offText.AcceptsReturn = true;
        _offText.Padding = new Thickness(8, 6, 8, 6);
        _offText.TextWrapping = TextWrapping.Wrap;
        _offText.Height = 82;
        _offText.VerticalContentAlignment = VerticalAlignment.Top;
        _offText.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;

        var initialType = theme?.Type ?? CustomTheme.AppType;
        if (initialType == CustomTheme.ServiceType) initialType = CustomTheme.AppType;
        var onVal = theme == null ? "" : theme.OnValue;
        _onText.Text = onVal;
        _offText.Text = theme?.OffValue ?? "";
        _previousCustomOff = theme?.OffValue ?? "";
        _rangeMin.Text = (theme?.ValueMin ?? 0).ToString();
        _rangeMax.Text = (theme?.ValueMax ?? 100).ToString();

        string dsBase = "", dsParam = "";
        var rawDs = theme?.DefaultState ?? "";
        if (rawDs.Contains('#'))
        {
            var parts = rawDs.Split('#', 2);
            dsBase = parts[0].Trim().ToLowerInvariant();
            dsParam = parts[1].Trim();
        }
        else
        {
            dsBase = rawDs.Trim().ToLowerInvariant();
        }
        if (dsBase != "on" && dsBase != "off") dsBase = "";
        if (dsBase == "")
        {
            _defaultStateParam.Text = "";
            _defaultStateParam.IsEnabled = false;
        }
        else
        {
            _defaultStateParam.Text = dsParam;
            _defaultStateParam.IsEnabled = true;
        }
        _defaultStateCombo.Items.Add("");
        _defaultStateCombo.Items.Add("on");
        _defaultStateCombo.Items.Add("off");
        _defaultStateCombo.SelectedIndex = dsBase == "on" ? 1 : dsBase == "off" ? 2 : 0;

        _hkOnTypeKey = string.IsNullOrEmpty(theme?.OnType) ? "keyboard" : theme!.OnType;
        _hkOffTypeKey = string.IsNullOrEmpty(theme?.OffType) ? "none" : theme!.OffType;
        _hkOnTypeCombo.Items.Add(I18n.T("不执行"));
        _hkOnTypeCombo.Items.Add(I18n.T("键盘组合"));
        _hkOffTypeCombo.Items.Add(I18n.T("不执行"));
        _hkOffTypeCombo.Items.Add(I18n.T("键盘组合"));
        _hkOnTypeCombo.SelectedIndex = _hkOnTypeKey == "keyboard" ? 1 : 0;
        _hkOffTypeCombo.SelectedIndex = _hkOffTypeKey == "keyboard" ? 1 : 0;
        _hkOnValue.Text = theme?.OnValue ?? "";
        _hkOffValue.Text = theme?.OffValue ?? "";
        _hkDelay.Text = (theme?.CharDelayMs ?? 0).ToString();

        BuildLayout(initialType);

        _typeCombo.SelectedIndex = TypeIndex(initialType);
        PopulatePresets(initialType, theme?.OffPreset);
        UpdateTypeVisibility();
        UpdateOffUi();

        _typeCombo.SelectionChanged += (_, _) =>
        {
            if (_loading) return;
            if (_presetKey == "custom" && !_offText.IsReadOnly && !string.IsNullOrWhiteSpace(_offText.Text))
                _previousCustomOff = _offText.Text;
            var t = TypeKey;
            UpdateTypeVisibility();
            if (t != CustomTheme.HotkeyType)
            {
                PopulatePresets(t, null);
                UpdateOffUi();
            }
            WindowAutoSize.ScheduleRefit(this);
        };
        _presetCombo.SelectionChanged += (_, _) =>
        {
            if (_loading || _suppressPreset) return;
            if (_presetCombo.SelectedIndex < 0 || _presetCombo.SelectedIndex >= _presetCodes.Count) return;
            var code = _presetCodes[_presetCombo.SelectedIndex];
            if (_presetKey == "custom" && code != "custom" && !_offText.IsReadOnly && !string.IsNullOrWhiteSpace(_offText.Text))
                _previousCustomOff = _offText.Text;
            _presetKey = code;
            UpdateOffUi();
        };
        _offText.TextChanged += (_, _) => { };
        _onText.TextChanged += (_, _) =>
        {
            if (_loading || _updatingPreview) return;
            if (TypeKey == CustomTheme.ServiceType && _presetKey != "custom") UpdateOffUi();
        };
        _defaultStateCombo.SelectionChanged += (_, _) =>
        {
            if (_loading) return;
            var b = _defaultStateCombo.SelectedItem?.ToString() ?? "";
            if (b != "on" && b != "off")
            {
                _defaultStateParam.Text = "";
                _defaultStateParam.IsEnabled = false;
            }
            else _defaultStateParam.IsEnabled = true;
        };
        _onActionButton.Click += (_, _) => OnActionClicked();
        _offActionButton.Click += (_, _) => OnOffActionClicked();
        _hkOnTypeCombo.SelectionChanged += (_, _) => { if (!_loading) _hkOnTypeKey = _hkOnTypeCombo.SelectedIndex == 1 ? "keyboard" : "none"; };
        _hkOffTypeCombo.SelectionChanged += (_, _) => { if (!_loading) _hkOffTypeKey = _hkOffTypeCombo.SelectedIndex == 1 ? "keyboard" : "none"; };
        _hkOnRecord.Click += (_, _) => RecordHotkey(_hkOnValue);
        _hkOffRecord.Click += (_, _) => RecordHotkey(_hkOffValue);

        _loading = false;
        WindowAutoSize.ReleaseOnLoaded(this);
    }

    private Button _hkOnRecord = null!;
    private Button _hkOffRecord = null!;

    private static Brush Brush(string key) => ThemeManager.GetBrush(key);

    private string TypeKey => _typeCombo.SelectedIndex switch
    {
        1 => CustomTheme.ServiceType,
        2 => CustomTheme.CommandType,
        3 => CustomTheme.HotkeyType,
        _ => CustomTheme.AppType
    };

    private static int TypeIndex(string key) => key switch
    {
        CustomTheme.ServiceType => 1,
        CustomTheme.CommandType => 2,
        CustomTheme.HotkeyType => 3,
        _ => 0
    };

    private void BuildLayout(string initialType)
    {
        var outer = new StackPanel { Margin = new Thickness(26, 22, 26, 22) };

        var typeRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        typeRow.Children.Add(_typeCombo);
        typeRow.Children.Add(new TextBlock
        {
            Text = I18n.T("服务时主程序") + "   " + I18n.T("需管理员权限"),
            Margin = new Thickness(16, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brush("MutedBrush"),
            FontSize = 12.5
        });
        AddRow(outer, "类型：", typeRow);

        _normalBody.Margin = new Thickness(0);
        outer.Children.Add(_normalBody);
        BuildNormalBody();

        _hotkeyPanel.Margin = new Thickness(0);
        BuildHotkeyPanel();
        outer.Children.Add(_hotkeyPanel);

        var scroll = new ScrollViewer
        {
            Content = outer,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        var bottom = new Border
        {
            Background = Brush("SurfaceBrush"),
            BorderBrush = Brush("LineBrush"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(24, 14, 24, 14)
        };
        var buttons = new Grid();
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var deleteBtn = new Button { Content = I18n.T("删除"), MinWidth = 96, HorizontalAlignment = HorizontalAlignment.Left };
        deleteBtn.Click += (_, _) => ConfirmDelete();
        Grid.SetColumn(deleteBtn, 0);
        buttons.Children.Add(deleteBtn);
        if (_isAdd) deleteBtn.Visibility = Visibility.Collapsed;

        var cancel = new Button { Content = I18n.T("取消"), MinWidth = 100, Margin = new Thickness(0, 0, 10, 0) };
        cancel.Click += (_, _) => Close();
        Grid.SetColumn(cancel, 2);
        buttons.Children.Add(cancel);
        var save = new Button { Content = I18n.T("保存"), MinWidth = 110, Style = (Style)Application.Current.FindResource("AccentButton") };
        save.Click += (_, _) => SaveTheme();
        Grid.SetColumn(save, 3);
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

    private void BuildNormalBody()
    {
        var statusRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        statusRow.Children.Add(_checked);
        statusRow.Children.Add(_showWindowPanel);
        AddRow(_normalBody, "状态：", statusRow);
        AddRow(_normalBody, "昵称：", _nickname);
        AddRow(_normalBody, "主题：", _name);

        var onGrid = new Grid();
        onGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        onGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_onText, 0);
        onGrid.Children.Add(_onText);
        _onActionButton.Margin = new Thickness(10, 0, 0, 0);
        _onActionButton.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(_onActionButton, 1);
        onGrid.Children.Add(_onActionButton);
        AddRow(_normalBody, "打开(on)：", onGrid);

        var offGrid = new Grid();
        offGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        offGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_offText, 0);
        offGrid.Children.Add(_offText);
        _offActionButton.Margin = new Thickness(10, 0, 0, 0);
        _offActionButton.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(_offActionButton, 1);
        offGrid.Children.Add(_offActionButton);
        AddRow(_normalBody, "关闭(off)：", offGrid);

        AddRow(_normalBody, "关闭预设：", _presetCombo);

        _commandRangePanel.Children.Add(new TextBlock { Text = I18n.T("最小："), VerticalAlignment = VerticalAlignment.Center });
        _commandRangePanel.Children.Add(_rangeMin);
        _commandRangePanel.Children.Add(new TextBlock { Text = I18n.T("最大："), Margin = new Thickness(16, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        _commandRangePanel.Children.Add(_rangeMax);
        _commandRangeRow = AddRow(_normalBody, "value 参数范围：", _commandRangePanel);

        var dsRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        dsRow.Children.Add(_defaultStateCombo);
        dsRow.Children.Add(new TextBlock
        {
            Text = I18n.T("(订阅成功时发送至服务端) 可添加参数----->   #"),
            Margin = new Thickness(10, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brush("MutedBrush"),
            FontSize = 12.5
        });
        dsRow.Children.Add(_defaultStateParam);
        AddRow(_normalBody, "默认状态：", dsRow);
    }

    private void BuildHotkeyPanel()
    {
        _hotkeyPanel.Children.Add(new TextBlock
        {
            Text = I18n.T("按键(Hotkey) 设置"),
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("TextBrush"),
            Margin = new Thickness(0, 4, 0, 14)
        });
        _hkOnRecord = new Button { Content = I18n.T("录制"), MinWidth = 96, Margin = new Thickness(10, 0, 0, 0) };
        var onRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        onRow.Children.Add(_hkOnTypeCombo);
        _hkOnValue.Margin = new Thickness(10, 0, 0, 0);
        onRow.Children.Add(_hkOnValue);
        onRow.Children.Add(_hkOnRecord);
        AddRow(_hotkeyPanel, "打开(on)：", onRow);

        _hkOffRecord = new Button { Content = I18n.T("录制"), MinWidth = 96, Margin = new Thickness(10, 0, 0, 0) };
        var offRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        offRow.Children.Add(_hkOffTypeCombo);
        _hkOffValue.Margin = new Thickness(10, 0, 0, 0);
        offRow.Children.Add(_hkOffValue);
        offRow.Children.Add(_hkOffRecord);
        AddRow(_hotkeyPanel, "关闭(off)：", offRow);

        var delayRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        delayRow.Children.Add(_hkDelay);
        delayRow.Children.Add(new TextBlock
        {
            Text = I18n.T("(未测试，不保证生效)"),
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brush("MutedBrush"),
            FontSize = 12.5
        });
        AddRow(_hotkeyPanel, "字母段间隔(ms)：", delayRow);
    }

    private static Grid AddRow(StackPanel parent, string labelKey, UIElement content)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var label = new TextBlock
        {
            Text = I18n.T(labelKey),
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = ThemeManager.GetBrush("TextBrush"),
            FontSize = 13.5
        };
        Grid.SetColumn(label, 0);
        grid.Children.Add(label);
        if (content is FrameworkElement fe)
        {
            if (fe is not Grid) fe.HorizontalAlignment = HorizontalAlignment.Left;
            if (fe is TextBox tb && !tb.AcceptsReturn) tb.Width = 320;
        }
        Grid.SetColumn(content, 1);
        grid.Children.Add(content);
        parent.Children.Add(grid);
        return grid;
    }

    private void RecordHotkey(TextBox target)
    {
        var rec = new KeyboardRecorderWindow(v => target.Text = v) { Owner = this };
        rec.ShowDialog();
    }

    private static readonly string[] AppPresets = { "none", "kill", "custom" };
    private static readonly string[] ServicePresets = { "none", "stop", "custom" };
    private static readonly string[] CommandPresets = { "none", "interrupt", "kill", "custom" };
    private static readonly string[] HotkeyPresets = { "none" };

    private static string[] PresetCodes(string type) => type switch
    {
        CustomTheme.AppType => AppPresets,
        CustomTheme.ServiceType => ServicePresets,
        CustomTheme.CommandType => CommandPresets,
        _ => HotkeyPresets
    };

    private static string DefaultPreset(string type) => type switch
    {
        CustomTheme.AppType => "kill",
        CustomTheme.ServiceType => "stop",
        CustomTheme.CommandType => "interrupt",
        _ => "none"
    };

    private static string PresetLabel(string code) => code switch
    {
        "none" => I18n.T("忽略"),
        "kill" => I18n.T("强制结束"),
        "interrupt" => I18n.T("中断"),
        "stop" => I18n.T("停止服务"),
        _ => I18n.T("自定义")
    };

    private void PopulatePresets(string type, string? preferred)
    {
        var codes = PresetCodes(type);
        _suppressPreset = true;
        _presetCodes.Clear();
        _presetCodes.AddRange(codes);
        _presetCombo.Items.Clear();
        foreach (var c in codes) _presetCombo.Items.Add(PresetLabel(c));
        var chosen = preferred != null && codes.Contains(preferred) ? preferred : DefaultPreset(type);
        _presetCombo.SelectedIndex = Math.Max(0, codes.ToList().IndexOf(chosen));
        _presetKey = chosen;
        _suppressPreset = false;
    }

    private void UpdateTypeVisibility()
    {
        var type = TypeKey;
        bool hotkey = type == CustomTheme.HotkeyType;
        _normalBody.Visibility = hotkey ? Visibility.Collapsed : Visibility.Visible;
        _hotkeyPanel.Visibility = hotkey ? Visibility.Visible : Visibility.Collapsed;
        bool cmd = type == CustomTheme.CommandType;
        _showWindowPanel.Visibility = cmd ? Visibility.Visible : Visibility.Collapsed;
        _commandRangePanel.Visibility = cmd ? Visibility.Visible : Visibility.Collapsed;
        if (_commandRangeRow != null) _commandRangeRow.Visibility = cmd ? Visibility.Visible : Visibility.Collapsed;

        if (type == CustomTheme.AppType)
        {
            _onActionButton.Content = I18n.T("选择文件");
            _onActionButton.Visibility = Visibility.Visible;
        }
        else if (type == CustomTheme.ServiceType)
        {
            _onActionButton.Content = I18n.T("打开服务");
            _onActionButton.Visibility = Visibility.Visible;
        }
        else if (type == CustomTheme.CommandType)
        {
            _onActionButton.Content = I18n.T("PowerShell测试");
            _onActionButton.Visibility = Visibility.Visible;
        }
        else
        {
            _onActionButton.Visibility = Visibility.Collapsed;
        }

        if (type == CustomTheme.AppType)
        {
            _offActionButton.Content = I18n.T("选择文件");
            _offActionButton.Visibility = Visibility.Visible;
        }
        else if (type == CustomTheme.CommandType)
        {
            _offActionButton.Content = I18n.T("PowerShell测试(关闭)");
            _offActionButton.Visibility = Visibility.Visible;
        }
        else
        {
            _offActionButton.Visibility = Visibility.Collapsed;
        }
    }

    private string PreviewText(string code, string type, string serviceName)
    {
        if (!I18n.IsChinese)
        {
            if (type == CustomTheme.CommandType)
            {
                if (code == "interrupt") return "Preset: Interrupt — Sends CTRL+BREAK to the last recorded command process and tries to exit gracefully.";
                if (code == "kill") return "Preset: Force kill — Kills all recorded command processes (kill/taskkill).";
                return "Preset: Ignore — No off action will be performed.";
            }
            if (type == CustomTheme.AppType)
            {
                if (code == "kill") return "Preset: Force kill — Tries to terminate the process/script derived from the On target (cmd/bat enhanced, ps1 dedicated, otherwise taskkill /IM).";
                return "Preset: Ignore — No off action will be performed.";
            }
            if (type == CustomTheme.ServiceType)
            {
                if (code == "stop") return $"Preset: Stop service — Runs: sc stop {(string.IsNullOrEmpty(serviceName) ? "the specified service" : serviceName)}.";
                return "Preset: Ignore — No off action will be performed.";
            }
            return "Preset: Ignore — No off action will be performed.";
        }
        if (type == CustomTheme.CommandType)
        {
            if (code == "interrupt") return I18n.T("预设：中断 — 向最新记录的命令进程发送 CTRL+BREAK，并尝试优雅结束。");
            if (code == "kill") return I18n.T("预设：强制结束 — 结束所有记录的命令进程（kill/taskkill）。");
            return I18n.T("预设：忽略 — 不执行任何关闭动作。");
        }
        if (type == CustomTheme.AppType)
        {
            if (code == "kill") return I18n.T("预设：强制结束 — 将尝试结束由“打开(on)”目标派生的脚本/进程（cmd/bat 优先增强终止，ps1 专用终止，其它 taskkill /IM）。");
            return I18n.T("预设：忽略 — 不执行任何关闭动作。");
        }
        if (type == CustomTheme.ServiceType)
        {
            if (code == "stop")
            {
                var svc = string.IsNullOrEmpty(serviceName) ? I18n.T("指定服务") : serviceName;
                return I18n.T("预设：停止服务 — 使用 sc stop {svc} 停止服务。").Replace("{svc}", svc);
            }
            return I18n.T("预设：忽略 — 不执行任何关闭动作。");
        }
        return I18n.T("预设：忽略 — 不执行任何关闭动作。");
    }

    private void UpdateOffUi()
    {
        var type = TypeKey;
        var code = string.IsNullOrEmpty(_presetKey) ? "none" : _presetKey;
        _updatingPreview = true;
        try
        {
            if (code == "custom")
            {
                _offText.IsReadOnly = false;
                _offText.Foreground = Brush("TextBrush");
                if (_offText.Text != _previousCustomOff) _offText.Text = _previousCustomOff;
            }
            else
            {
                _offText.IsReadOnly = true;
                _offText.Foreground = Brush("MutedBrush");
                _offText.Text = PreviewText(code, type, _onText.Text.Trim());
            }
        }
        finally
        {
            _updatingPreview = false;
        }
        bool canCustom = type == CustomTheme.AppType || type == CustomTheme.CommandType;
        _offActionButton.IsEnabled = canCustom && code == "custom";
        UpdateTypeVisibility();
    }

    private void OnActionClicked()
    {
        var type = TypeKey;
        if (type == CustomTheme.AppType) SelectOnFile();
        else if (type == CustomTheme.ServiceType) OpenServices();
        else if (type == CustomTheme.CommandType) RunPowerShellTest(false);
    }

    private void OnOffActionClicked()
    {
        var type = TypeKey;
        if (type == CustomTheme.AppType) SelectOffFile();
        else if (type == CustomTheme.CommandType) RunPowerShellTest(true);
    }

    private void SelectOnFile()
    {
        var dlg = new OpenFileDialog { CheckFileExists = true, Multiselect = false };
        if (dlg.ShowDialog(this) == true) _onText.Text = dlg.FileName;
    }

    private void OpenServices()
    {
        try
        {
            Process.Start(new ProcessStartInfo("services.msc") { UseShellExecute = true });
        }
        catch (Exception)
        {
            try { Process.Start(new ProcessStartInfo("services.msc") { UseShellExecute = false }); }
            catch (Exception e2)
            {
                MessageBox.Show(this, I18n.T("无法打开服务管理器: {err}").Replace("{err}", e2.Message), I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void SelectOffFile()
    {
        var dlg = new OpenFileDialog { CheckFileExists = true, Multiselect = false };
        if (dlg.ShowDialog(this) != true) return;
        var path = dlg.FileName;
        if (_presetKey != "custom")
        {
            var idx = _presetCodes.IndexOf("custom");
            if (idx >= 0) _presetCombo.SelectedIndex = idx;
        }
        _previousCustomOff = path;
        _updatingPreview = true;
        _offText.IsReadOnly = false;
        _offText.Text = path;
        _updatingPreview = false;
        UpdateOffUi();
    }

    private (int lo, int hi) GetCmdValueRange()
    {
        bool okMin = int.TryParse(_rangeMin.Text.Trim(), out var lo);
        bool okMax = int.TryParse(_rangeMax.Text.Trim(), out var hi);
        if (!okMin || !okMax)
        {
            MessageBox.Show(this, I18n.T("请输入整数"), I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return (0, 100);
        }
        if (lo > hi) (lo, hi) = (hi, lo);
        return (lo, hi);
    }

    private string? AskValue()
    {
        var (lo, hi) = GetCmdValueRange();
        int ex = 50;
        if (ex < lo || ex > hi) ex = lo;
        var msg = I18n.T("请输入 {value} 的值（范围 {lo}-{hi}），例如 {ex}：")
            .Replace("{value}", "{value}").Replace("{lo}", lo.ToString()).Replace("{hi}", hi.ToString()).Replace("{ex}", ex.ToString());
        var text = Dialogs.Prompt(this, I18n.T("输入参数"), msg, ex.ToString());
        if (text == null) return null;
        if (!int.TryParse(text.Trim(), out var v))
        {
            MessageBox.Show(this, I18n.T("请输入整数"), I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        if (v < lo || v > hi)
        {
            MessageBox.Show(this, I18n.T("参数超出范围：{lo}-{hi}").Replace("{lo}", lo.ToString()).Replace("{hi}", hi.ToString()), I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        return v.ToString();
    }

    private static string NormalizeCommandForPowerShell(string cmd)
    {
        try
        {
            var txt = cmd ?? "";
            txt = Regex.Replace(txt, @"^(\s*)curl(\s+)", "$1curl.exe$2", RegexOptions.IgnoreCase);
            txt = Regex.Replace(txt, @"([;&|]\s*)curl(\s+)", "$1curl.exe$2", RegexOptions.IgnoreCase);
            txt = Regex.Replace(txt, @"(\s+)curl(\s*)$", "$1curl.exe$2", RegexOptions.IgnoreCase);
            txt = Regex.Replace(txt, @"(?<![A-Za-z0-9_-])-s(?![A-Za-z0-9_-])(?=\s|$)", "--silent");
            return txt;
        }
        catch
        {
            return cmd;
        }
    }

    private void RunPowerShellTest(bool off)
    {
        if (off && _presetKey != "custom")
        {
            MessageBox.Show(this, I18n.T("请先将关闭预设切换为“自定义”并填写命令"), I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var cmd = (off ? _offText.Text : _onText.Text).Trim();
        if (string.IsNullOrEmpty(cmd))
        {
            MessageBox.Show(this, I18n.T(off ? "请先在“关闭(off)”中输入要测试的命令" : "请先在“值”中输入要测试的命令"), I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (cmd.Contains("{value}"))
        {
            var val = AskValue();
            if (val == null) return;
            cmd = cmd.Replace("{value}", val);
        }
        cmd = NormalizeCommandForPowerShell(cmd);
        string psScript;
        if (!I18n.IsChinese)
        {
            psScript = "Write-Host 'Ready to test command:' -ForegroundColor Cyan;" +
                "\n$cmd = @'\n" + cmd.Replace("'@", "'@@") + "\n'@;" +
                "\nWrite-Host $cmd -ForegroundColor Yellow;" +
                "\nRead-Host 'Press Enter to run';" +
                "\nWrite-Host 'Running...' -ForegroundColor Green;" +
                "\ntry { iex $cmd } catch { Write-Host ('Error: ' + $_.Exception.Message) -ForegroundColor Red }";
        }
        else
        {
            psScript = "Write-Host '已准备好要测试的命令：' -ForegroundColor Cyan;" +
                "\n$cmd = @'\n" + cmd.Replace("'@", "'@@") + "\n'@;" +
                "\nWrite-Host $cmd -ForegroundColor Yellow;" +
                "\nRead-Host '按回车后执行';" +
                "\nWrite-Host '正在执行...' -ForegroundColor Green;" +
                "\ntry { iex $cmd } catch { Write-Host ('发生错误: ' + $_.Exception.Message) -ForegroundColor Red }";
        }
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoExit -NoProfile -ExecutionPolicy Bypass -Command \"" + psScript.Replace("\"", "\\\"") + "\"",
                UseShellExecute = true
            };
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, I18n.T("无法启动 PowerShell: {err}").Replace("{err}", ex.Message), I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SaveTheme()
    {
        var type = TypeKey;
        var baseState = (_defaultStateCombo.SelectedItem?.ToString() ?? "").Trim().ToLowerInvariant();
        var param = _defaultStateParam.Text.Trim();
        if (baseState != "" && baseState != "on" && baseState != "off")
        {
            MessageBox.Show(this, I18n.T("默认状态开关无效，请选择 on/off"), I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (param != "" && baseState == "")
        {
            MessageBox.Show(this, I18n.T("填写参数时必须选择 on 或 off"), I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (param != "" && !param.TrimStart('-').All(c => c >= '0' && c <= '9'))
        {
            MessageBox.Show(this, I18n.T("默认状态参数必须是整数"), I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var result = new CustomTheme
        {
            Type = type,
            Checked = _checked.IsChecked == true,
            Nickname = _nickname.Text,
            Name = _name.Text,
            OnValue = _onText.Text.Trim(),
            OffPreset = string.IsNullOrEmpty(_presetKey) ? "none" : _presetKey,
            OffValue = _presetKey == "custom" ? _offText.Text.Trim() : "",
            DefaultState = (!string.IsNullOrEmpty(baseState) && !string.IsNullOrEmpty(param)) ? baseState + "#" + param : baseState
        };
        if (type == CustomTheme.ServiceType) result.Value = result.OnValue;
        if (type == CustomTheme.CommandType)
        {
            result.Window = _showWindow.IsChecked == true ? "show" : "hide";
            var (lo, hi) = GetCmdValueRange();
            result.ValueMin = lo;
            result.ValueMax = hi;
        }
        if (type == CustomTheme.HotkeyType)
        {
            var onValue = _hkOnValue.Text.Trim();
            var offValue = _hkOffValue.Text.Trim();
            int delay = 0;
            if (int.TryParse((_hkDelay.Text ?? "").Trim(), out var d) && d > 0) delay = d;
            bool NonAscii(string s) => s.Any(ch => ch > 127);
            var fields = new List<string>();
            if (_hkOnTypeKey == "keyboard" && onValue != "" && NonAscii(onValue)) fields.Add("- 打开(on)");
            if (_hkOffTypeKey == "keyboard" && offValue != "" && NonAscii(offValue)) fields.Add("- 关闭(off)");
            if (fields.Count > 0)
            {
                var msg = I18n.T("检测到以下热键包含中文或全角字符：\n") + string.Join("\n", fields) +
                    I18n.T("\n\n这些字符可能无法被正确解析，导致按键不生效或行为异常。\n是否仍然要保存？");
                var ok = MessageBox.Show(this, msg, I18n.T("确认包含中文字符"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (ok != MessageBoxResult.Yes) return;
            }
            result.OnType = _hkOnTypeKey;
            result.OnValue = onValue;
            result.OffType = _hkOffTypeKey;
            result.OffValue = offValue;
            result.CharDelayMs = delay;
            result.Value = "";
        }
        ResultTheme = result;
        Saved = true;
        Close();
    }

    private void ConfirmDelete()
    {
        var r = MessageBox.Show(this, I18n.T("确定要删除这个自定义主题吗？"), I18n.T("确认删除"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (r != MessageBoxResult.Yes) return;
        Deleted = true;
        Close();
    }
}
