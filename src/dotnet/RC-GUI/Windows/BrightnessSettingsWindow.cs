using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using RemoteControls.Gui.Core;
using RemoteControls.Gui.Services;
using RemoteControls.Gui.UI;

namespace RemoteControls.Gui.Windows;

/// <summary>亮度调节设置（原 GUI.py 的“高级亮度设置”）：控制模式、顺序、平滑、目标、范围、Twinkle Tray。</summary>
public sealed class BrightnessSettingsWindow : Window
{
    private readonly BuiltinSettingsWindow _parent;
    private readonly AppConfig _config;
    private readonly MainWindow _owner;

    private readonly CheckBox _wmiCheck = new() { Content = I18n.T("WMI (系统 WMI 接口)") };
    private readonly CheckBox _dxCheck = new() { Content = I18n.T("Dxva2 (物理显示器 DDC/CI)") };
    private readonly CheckBox _ttCheck = new() { Content = I18n.T("Twinkle Tray (第三方接口)") };

    private readonly ListBox _orderList = new() { Width = 430, Height = 98 };
    private readonly List<string> _orderKeys = new();
    private static readonly string[] AllKeys = { "wmi", "dxva2", "twinkle_tray" };

    private readonly ComboBox _stratCombo = new() { Width = 240 };
    private string _stratKey = "all";
    private static readonly string[] StratKeys = { "all", "fallback" };

    private readonly CheckBox _smoothCheck = new() { Content = I18n.T("启用平滑渐变") };
    private readonly NumericBox _stepBox = new() { Minimum = 1, Maximum = 20, Width = 120 };
    private readonly NumericBox _intervalBox = new() { Minimum = 1, Maximum = 500, Width = 120 };
    private readonly CheckBox _smoothWmi = new() { Content = "WMI" };
    private readonly CheckBox _smoothDx = new() { Content = "Dxva2" };
    private readonly CheckBox _smoothTt = new() { Content = "Twinkle Tray" };

    private readonly TextBox _wmiTarget = new() { Width = 220 };
    private readonly TextBox _dxTarget = new() { Width = 220 };
    private readonly NumericBox _wmiMin = new() { Minimum = 0, Maximum = 100 };
    private readonly NumericBox _wmiMax = new() { Minimum = 0, Maximum = 100 };
    private readonly NumericBox _dxMin = new() { Minimum = 0, Maximum = 100 };
    private readonly NumericBox _dxMax = new() { Minimum = 0, Maximum = 100 };

    private readonly TextBox _ttPath = new();
    private readonly ComboBox _ttModeCombo = new() { Width = 260 };
    private string _ttModeKey = "monitor_num";
    private static readonly string[] TtModeKeys = { "monitor_num", "monitor_id", "all" };
    private readonly TextBox _ttVal = new() { Width = 320 };
    private readonly CheckBox _ttOverlay = new() { Content = I18n.T("显示亮度叠加层(Overlay)") };

    public BrightnessSettingsWindow(BuiltinSettingsWindow parent, AppConfig config, MainWindow owner)
    {
        _parent = parent;
        _config = config;
        _owner = owner;
        Owner = parent;
        Title = I18n.T("亮度调节设置");
        SizeToContent = SizeToContent.WidthAndHeight;
        MaxWidth = Math.Min(960, Math.Max(700, SystemParameters.WorkArea.Width - 24));
        MaxHeight = Math.Max(520, SystemParameters.WorkArea.Height - 24);
        MinWidth = 700;
        MinHeight = 460;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brush("WindowBrush");
        Foreground = Brush("TextBrush");

        LoadInitialState();
        BuildLayout();

        _smoothCheck.Checked += (_, _) => UpdateSmoothEnabled();
        _smoothCheck.Unchecked += (_, _) => UpdateSmoothEnabled();
        _stratCombo.SelectionChanged += (_, _) =>
        {
            if (_stratCombo.SelectedIndex >= 0 && _stratCombo.SelectedIndex < StratKeys.Length)
                _stratKey = StratKeys[_stratCombo.SelectedIndex];
        };
        _ttModeCombo.SelectionChanged += (_, _) =>
        {
            if (_ttModeCombo.SelectedIndex >= 0 && _ttModeCombo.SelectedIndex < TtModeKeys.Length)
            {
                _ttModeKey = TtModeKeys[_ttModeCombo.SelectedIndex];
                UpdateTtValState();
            }
        };
        UpdateSmoothEnabled();
        UpdateTtValState();
        WindowAutoSize.ReleaseOnLoaded(this);
    }

    private static Brush Brush(string key) => ThemeManager.GetBrush(key);

    private void LoadInitialState()
    {
        var curMode = _config.GetString("brightness_mode", "wmi");
        var listStr = _config.GetString("brightness_custom_list", "wmi,dxva2,twinkle_tray");
        if (string.IsNullOrEmpty(listStr)) listStr = "wmi,dxva2,twinkle_tray";
        var customItems = listStr.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        bool wmi = false, dx = false, tt = false;
        switch (curMode)
        {
            case "custom":
                wmi = customItems.Contains("wmi"); dx = customItems.Contains("dxva2"); tt = customItems.Contains("twinkle_tray");
                break;
            case "both":
                wmi = dx = tt = true; break;
            case "wmi_priority":
            case "twinkle_priority":
                wmi = true; tt = true; break;
            case "dxva2": dx = true; break;
            case "twinkle_tray": tt = true; break;
            case "wmi": wmi = true; break;
            default: wmi = true; break;
        }
        _wmiCheck.IsChecked = wmi;
        _dxCheck.IsChecked = dx;
        _ttCheck.IsChecked = tt;

        foreach (var k in customItems)
            if (AllKeys.Contains(k)) _orderKeys.Add(k);
        foreach (var k in AllKeys)
            if (!_orderKeys.Contains(k)) _orderKeys.Add(k);

        _stratKey = _config.GetString("brightness_custom_strategy", "all");
        foreach (var k in StratKeys) _stratCombo.Items.Add(I18n.T(k == "all" ? "同时执行 (all)" : "成功即止 (fallback)"));
        var si = Array.IndexOf(StratKeys, _stratKey);
        _stratCombo.SelectedIndex = si >= 0 ? si : 0;

        _smoothCheck.IsChecked = _config.GetInt("brightness_smooth_enabled", 0) != 0;
        _stepBox.Value = Math.Clamp(_config.GetInt("brightness_step", 10), 1, 20);
        _intervalBox.Value = Math.Clamp(_config.GetInt("brightness_interval_ms", 10), 1, 500);
        _smoothWmi.IsChecked = _config.GetInt("brightness_smooth_wmi", 1) != 0;
        _smoothDx.IsChecked = _config.GetInt("brightness_smooth_dxva2", 1) != 0;
        _smoothTt.IsChecked = _config.GetInt("brightness_smooth_twinkle_tray", 1) != 0;

        _wmiTarget.Text = _config.GetString("wmi_target", "all");
        _dxTarget.Text = _config.GetString("dxva2_target", "all");
        _wmiMin.Value = Math.Clamp(_config.GetInt("wmi_brightness_min", 0), 0, 100);
        _wmiMax.Value = Math.Clamp(_config.GetInt("wmi_brightness_max", 100), 0, 100);
        _dxMin.Value = Math.Clamp(_config.GetInt("dxva2_brightness_min", 0), 0, 100);
        _dxMax.Value = Math.Clamp(_config.GetInt("dxva2_brightness_max", 100), 0, 100);

        var defTt = @"%LocalAppData%\Programs\twinkle-tray\Twinkle Tray.exe";
        var savedPath = _config.GetString("twinkle_tray_path", "");
        _ttPath.Text = string.IsNullOrEmpty(savedPath) ? defTt : savedPath;
        _ttModeKey = _config.GetString("twinkle_tray_target_mode", "monitor_num");
        _ttComboFill();
        _ttVal.Text = _config.GetString("twinkle_tray_target_value", "1");
        _ttOverlay.IsChecked = _config.GetInt("twinkle_tray_overlay", 1) == 1;
        RefreshOrderList(0);
    }

    private void _ttComboFill()
    {
        var labels = new[] { "按编号 (MonitorNum)", "按 ID (MonitorID)", "全部显示器 (All)" };
        foreach (var l in labels) _ttModeCombo.Items.Add(I18n.T(l));
        var ti = Array.IndexOf(TtModeKeys, _ttModeKey);
        _ttModeCombo.SelectedIndex = ti >= 0 ? ti : 0;
    }

    private void BuildLayout()
    {
        var outer = new StackPanel { Margin = new Thickness(26, 20, 26, 24) };

        AddHeader(outer, I18n.T("控制模式:"));
        var modes = new StackPanel();
        modes.Children.Add(MakeTestRow(_wmiCheck, "wmi"));
        modes.Children.Add(MakeTestRow(_dxCheck, "dxva2"));
        modes.Children.Add(MakeTestRow(_ttCheck, "twinkle_tray"));
        AddRow(outer, "", modes, 150);

        outer.Children.Add(new Separator { Margin = new Thickness(0, 10, 0, 14) });
        AddHeader(outer, I18n.T("自定义调节顺序:"));
        var orderRow = new StackPanel { Orientation = Orientation.Horizontal };
        orderRow.Children.Add(_orderList);
        var moveButtons = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var upBtn = new Button { Content = "↑", Width = 44, Margin = new Thickness(0, 0, 0, 6) };
        var downBtn = new Button { Content = "↓", Width = 44 };
        upBtn.Click += (_, _) => MoveOrder(-1);
        downBtn.Click += (_, _) => MoveOrder(1);
        moveButtons.Children.Add(upBtn);
        moveButtons.Children.Add(downBtn);
        orderRow.Children.Add(moveButtons);
        AddRow(outer, "", orderRow, 150);

        AddRow(outer, I18n.T("执行策略:"), _stratCombo);

        outer.Children.Add(new Separator { Margin = new Thickness(0, 6, 0, 14) });
        AddHeader(outer, I18n.T("亮度平滑渐进:"));
        AddRow(outer, "", _smoothCheck, 150);
        AddRow(outer, I18n.T("步长:"), _stepBox, 150);
        AddRow(outer, I18n.T("间隔(ms):"), _intervalBox, 150);
        var eachSmooth = new StackPanel { Orientation = Orientation.Horizontal };
        _smoothWmi.Margin = new Thickness(0, 0, 22, 0);
        _smoothDx.Margin = new Thickness(0, 0, 22, 0);
        eachSmooth.Children.Add(_smoothWmi);
        eachSmooth.Children.Add(_smoothDx);
        eachSmooth.Children.Add(_smoothTt);
        AddRow(outer, I18n.T("分别启用渐进:"), eachSmooth, 150);

        outer.Children.Add(new Separator { Margin = new Thickness(0, 6, 0, 14) });
        AddHeader(outer, I18n.T("WMI / Dxva2 目标与范围:"));
        AddRow(outer, I18n.T("WMI 目标:"), MakeTargetRow(_wmiTarget));
        AddRow(outer, I18n.T("WMI 亮度范围:"), MakeRangeRow(_wmiMin, _wmiMax, () => { _wmiMin.Value = 0; _wmiMax.Value = 100; }));
        AddRow(outer, I18n.T("Dxva2 目标:"), MakeTargetRow(_dxTarget));
        AddRow(outer, I18n.T("Dxva2 亮度范围:"), MakeRangeRow(_dxMin, _dxMax, () => { _dxMin.Value = 0; _dxMax.Value = 100; }));

        outer.Children.Add(new Separator { Margin = new Thickness(0, 6, 0, 14) });
        var ttHeader = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        ttHeader.Children.Add(new TextBlock { Text = I18n.T("Twinkle Tray 配置:"), FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brush("TextBrush"), VerticalAlignment = VerticalAlignment.Center });
        var dlBtn = new Button { Content = I18n.T("下载 Twinkle Tray"), Margin = new Thickness(16, 0, 0, 0) };
        dlBtn.Click += (_, _) => { try { Process.Start(new ProcessStartInfo("https://twinkletray.com/") { UseShellExecute = true }); } catch { } };
        ttHeader.Children.Add(dlBtn);
        outer.Children.Add(ttHeader);

        var pathGrid = new Grid();
        pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_ttPath, 0);
        pathGrid.Children.Add(_ttPath);
        var browse = new Button { Content = I18n.T("选择"), Width = 78, Margin = new Thickness(10, 0, 0, 0) };
        browse.Click += (_, _) =>
        {
            var dlg = new OpenFileDialog { Filter = I18n.T("可执行文件") + " (*.exe)|*.exe|" + I18n.T("所有文件") + " (*.*)|*.*" };
            if (dlg.ShowDialog(this) == true) _ttPath.Text = dlg.FileName;
        };
        Grid.SetColumn(browse, 1);
        pathGrid.Children.Add(browse);
        AddRow(outer, I18n.T("路径:"), pathGrid);

        AddRow(outer, I18n.T("目标模式:"), _ttModeCombo);
        AddRow(outer, I18n.T("目标值:"), _ttVal);
        AddRow(outer, "", _ttOverlay, 150);

        var scroll = new ScrollViewer { Content = outer, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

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
        if (label.Length > 0)
        {
            var tb = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, FontSize = 13.5, Foreground = ThemeManager.GetBrush("TextBrush"), TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(tb, 0);
            grid.Children.Add(tb);
        }
        if (content is FrameworkElement fe && content is not Grid) fe.HorizontalAlignment = HorizontalAlignment.Left;
        Grid.SetColumn(content, 1);
        grid.Children.Add(content);
        parent.Children.Add(grid);
    }

    private StackPanel MakeTestRow(CheckBox cb, string method)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        cb.MinWidth = 270;
        row.Children.Add(cb);
        var btn = new Button { Content = I18n.T("测试"), MinWidth = 74 };
        btn.Click += (_, _) => TestBrightness(method);
        row.Children.Add(btn);
        return row;
    }

    private StackPanel MakeTargetRow(TextBox target)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(target);
        var all = new Button { Content = I18n.T("所有"), MinWidth = 70, Margin = new Thickness(10, 0, 0, 0) };
        all.Click += (_, _) => target.Text = "all";
        row.Children.Add(all);
        row.Children.Add(new TextBlock { Text = I18n.T("('all' 或 索引 0, 1...)"), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5, Foreground = Brush("MutedBrush") });
        return row;
    }

    private StackPanel MakeRangeRow(NumericBox min, NumericBox max, Action reset)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(min);
        row.Children.Add(new TextBlock { Text = I18n.T("最大:"), Margin = new Thickness(14, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(max);
        var rb = new Button { Content = I18n.T("重置"), MinWidth = 70, Margin = new Thickness(14, 0, 0, 0) };
        rb.Click += (_, _) => reset();
        row.Children.Add(rb);
        return row;
    }

    private void UpdateSmoothEnabled()
    {
        bool en = _smoothCheck.IsChecked == true;
        _stepBox.SetEnabled(en);
        _intervalBox.SetEnabled(en);
    }

    private void UpdateTtValState()
    {
        _ttVal.IsEnabled = _ttModeKey != "all";
    }

    private string DisplayName(string key) => I18n.T(key switch
    {
        "wmi" => "wmi（系统 WMI 接口）",
        "dxva2" => "dxva2（物理显示器 DDC/CI）",
        _ => "twinkle_tray（第三方接口）"
    });

    private void RefreshOrderList(int selectIndex)
    {
        _orderList.Items.Clear();
        foreach (var k in _orderKeys) _orderList.Items.Add(DisplayName(k));
        if (_orderList.Items.Count > 0)
            _orderList.SelectedIndex = Math.Clamp(selectIndex, 0, _orderList.Items.Count - 1);
    }

    private void MoveOrder(int delta)
    {
        int i = _orderList.SelectedIndex;
        int j = i + delta;
        if (i < 0 || j < 0 || j >= _orderKeys.Count) return;
        (_orderKeys[i], _orderKeys[j]) = (_orderKeys[j], _orderKeys[i]);
        RefreshOrderList(j);
    }

    private void TestBrightness(string method)
    {
        var input = Dialogs.Prompt(this, I18n.T("测试亮度"), I18n.T("请输入亮度值 (0-100):"), "");
        if (input == null) return;
        if (!int.TryParse(input.Trim(), out var val) || val < 0 || val > 100)
        {
            MessageBox.Show(this, I18n.IsChinese ? "请输入 0-100 之间的整数。" : "Please enter an integer between 0 and 100.", I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            if (method == "wmi")
            {
                var targetStr = _wmiTarget.Text.Trim();
                int targetIdx = targetStr.Length > 0 && targetStr.All(char.IsDigit) ? int.Parse(targetStr) : -1;
                var psCmd = WmiScript.Replace("__TARGET__", targetIdx.ToString()).Replace("__VAL__", val.ToString());
                var r = ProcessRunner.RunCapture("powershell", new[] { "-Command", psCmd });
                if (r.ExitCode != 0) throw new Exception(string.IsNullOrWhiteSpace(r.Stderr) ? r.Stdout.Trim() : r.Stderr.Trim());
                MessageBox.Show(this, $"WMI 亮度已设置为 {val}%", I18n.T("测试成功"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else if (method == "dxva2")
            {
                var targetStr = _dxTarget.Text.Trim();
                int targetIdx = targetStr.Length > 0 && targetStr.All(char.IsDigit) ? int.Parse(targetStr) : -1;
                var psCmd = Dxva2Script.Replace("__TARGET__", targetIdx.ToString()).Replace("__VAL__", val.ToString());
                var r = ProcessRunner.RunCapture("powershell", new[] { "-Command", psCmd });
                if (r.ExitCode != 0) throw new Exception(string.IsNullOrWhiteSpace(r.Stderr) ? r.Stdout.Trim() : r.Stderr.Trim());
                MessageBox.Show(this, $"Dxva2 亮度已设置为 {val}%", I18n.T("测试成功"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                var confirm = MessageBox.Show(this, I18n.T("请先确保 Twinkle Tray 正在运行后再测试，否则将未响应，可退出Twinkle Tray解决"), I18n.T("确认测试"), MessageBoxButton.OKCancel, MessageBoxImage.Question);
                if (confirm != MessageBoxResult.OK) return;
                var exePath = _ttPath.Text.Trim();
                if (exePath.Length == 0) exePath = ResolveTwinkleTrayPath() ?? "Twinkle-Tray.exe";
                var args = new List<string>();
                if (_ttModeKey == "all")
                {
                    args.Add("--All"); args.Add($"--Set={val}");
                }
                else if (_ttModeKey == "monitor_id")
                {
                    args.Add($"--MonitorID={_ttVal.Text.Trim()}"); args.Add($"--Set={val}");
                }
                else
                {
                    args.Add($"--MonitorNum={_ttVal.Text.Trim()}"); args.Add($"--Set={val}");
                }
                if (_ttOverlay.IsChecked == true) args.Add("--Overlay");
                var psi = new ProcessStartInfo { FileName = exePath, UseShellExecute = false, CreateNoWindow = true };
                foreach (var a in args) psi.ArgumentList.Add(a);
                int code;
                try
                {
                    using var p = Process.Start(psi) ?? throw new InvalidOperationException("无法启动 Twinkle Tray");
                    p.WaitForExit();
                    code = p.ExitCode;
                }
                catch (Win32Exception ex) { throw new Exception(ex.Message); }
                if (code != 0) throw new Exception($"Twinkle Tray 退出码: {code}");
                MessageBox.Show(this, $"Twinkle Tray 亮度已设置为 {val}%", I18n.T("测试成功"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "执行测试时出错:\n" + ex.Message, I18n.T("测试失败"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private string? ResolveTwinkleTrayPath()
    {
        var candidates = new List<string>();
        try
        {
            var custom = _config.GetString("twinkle_tray_path", "").Trim();
            if (custom.Length > 0)
            {
                if (custom.StartsWith("~")) custom = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + custom[1..];
                candidates.Add(Environment.ExpandEnvironmentVariables(custom));
            }
        }
        catch { }
        var localApp = Environment.GetEnvironmentVariable("LocalAppData") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        candidates.Add(Path.Combine(localApp, "Programs", "twinkle-tray", "Twinkle Tray.exe"));
        candidates.Add(Path.Combine(localApp, "Microsoft", "WindowsApps", "Twinkle-Tray.exe"));
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var alias in new[] { "Twinkle-Tray.exe", "Twinkle Tray.exe", "twinkle-tray.exe" })
        {
            foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                try
                {
                    var cand = Path.Combine(dir.Trim('"'), alias);
                    if (File.Exists(cand)) candidates.Add(cand);
                }
                catch { }
            }
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in candidates)
        {
            if (string.IsNullOrEmpty(p)) continue;
            string norm;
            try { norm = Path.GetFullPath(p); } catch { continue; }
            if (!seen.Add(norm)) continue;
            if (File.Exists(norm)) return norm;
        }
        return null;
    }

    private void SaveAll()
    {
        var selected = new List<string>();
        if (_wmiCheck.IsChecked == true) selected.Add("wmi");
        if (_dxCheck.IsChecked == true) selected.Add("dxva2");
        if (_ttCheck.IsChecked == true) selected.Add("twinkle_tray");
        if (selected.Count == 0)
        {
            MessageBox.Show(this, I18n.T("请至少选择一种控制模式"), I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        var finalOrder = _orderKeys.Where(k => selected.Contains(k)).ToList();
        foreach (var s in selected) if (!finalOrder.Contains(s)) finalOrder.Add(s);
        var newMode = selected.Count == 1 ? selected[0] : "custom";

        _config.Set("brightness_mode", newMode);
        _config.Set("brightness_custom_list", string.Join(",", finalOrder));
        _config.Set("brightness_custom_strategy", _stratKey);
        _config.Set("brightness_smooth_enabled", _smoothCheck.IsChecked == true ? 1 : 0);
        _config.Set("brightness_step", _stepBox.Value);
        _config.Set("brightness_interval_ms", _intervalBox.Value);
        _config.Set("brightness_smooth_wmi", _smoothWmi.IsChecked == true ? 1 : 0);
        _config.Set("brightness_smooth_dxva2", _smoothDx.IsChecked == true ? 1 : 0);
        _config.Set("brightness_smooth_twinkle_tray", _smoothTt.IsChecked == true ? 1 : 0);
        _config.Set("wmi_target", _wmiTarget.Text);
        _config.Set("wmi_brightness_min", _wmiMin.Value);
        _config.Set("wmi_brightness_max", _wmiMax.Value);
        _config.Set("dxva2_target", _dxTarget.Text);
        _config.Set("dxva2_brightness_min", _dxMin.Value);
        _config.Set("dxva2_brightness_max", _dxMax.Value);
        _config.Set("twinkle_tray_path", _ttPath.Text);
        _config.Set("twinkle_tray_target_mode", _ttModeKey);
        _config.Set("twinkle_tray_target_value", _ttVal.Text);
        _config.Set("twinkle_tray_overlay", _ttOverlay.IsChecked == true ? 1 : 0);
        try
        {
            _owner.GenerateConfig();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "保存配置失败: " + ex.Message, I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        Close();
    }

    private const string WmiScript = """
$ErrorActionPreference = 'Stop';
try {
    $methods = @(Get-WmiObject -Namespace root/WMI -Class WmiMonitorBrightnessMethods);
    if ($null -eq $methods -or $methods.Count -eq 0) { throw 'No WMI brightness methods found' }
    $target = __TARGET__;
    if ($target -eq -1) {
        foreach ($m in $methods) { $m.WmiSetBrightness(0, __VAL__) }
    } else {
        if ($target -lt $methods.Count) {
            $methods[$target].WmiSetBrightness(0, __VAL__)
        } else {
            throw "Target index $target out of range (Count: $($methods.Count))"
        }
    }
    Write-Host 'Success'
} catch {
    [Console]::Error.WriteLine("WMI Failed: $($_.Exception.Message)");
    exit 1;
}
""";

    private const string Dxva2Script = """
$ErrorActionPreference = 'Stop';
$code = @'
using System;
using System.Runtime.InteropServices;
public class MonitorControl {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct PHYSICAL_MONITOR {
        public IntPtr hPhysicalMonitor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szPhysicalMonitorDescription;
    }
    [DllImport("user32.dll")]
    public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);
    public delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, IntPtr lprcMonitor, IntPtr dwData);
    [DllImport("dxva2.dll", SetLastError = true)]
    public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint pdwNumberOfPhysicalMonitors);
    [DllImport("dxva2.dll", SetLastError = true)]
    public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint dwNumberOfPhysicalMonitors, [Out] PHYSICAL_MONITOR[] pPhysicalMonitorArray);
    [DllImport("dxva2.dll", SetLastError = true)]
    public static extern bool SetMonitorBrightness(IntPtr hMonitor, uint dwNewBrightness);
    [DllImport("dxva2.dll", SetLastError = true)]
    public static extern bool DestroyPhysicalMonitors(uint dwNumberOfPhysicalMonitors, PHYSICAL_MONITOR[] pPhysicalMonitorArray);
    public static void SetBrightness(int brightness, int targetIdx) {
        int currentIdx = 0;
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate (IntPtr hMonitor, IntPtr hdcMonitor, IntPtr lprcMonitor, IntPtr dwData) {
            uint count = 0;
            if (GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out count)) {
                PHYSICAL_MONITOR[] monitors = new PHYSICAL_MONITOR[count];
                if (GetPhysicalMonitorsFromHMONITOR(hMonitor, count, monitors)) {
                    foreach (var m in monitors) {
                        if (targetIdx == -1 || currentIdx == targetIdx) {
                            SetMonitorBrightness(m.hPhysicalMonitor, (uint)brightness);
                        }
                        currentIdx++;
                    }
                    DestroyPhysicalMonitors(count, monitors);
                }
            }
            return true;
        }, IntPtr.Zero);
    }
}
'@
if (-not ([System.Management.Automation.PSTypeName]'MonitorControl').Type) {
    Add-Type -TypeDefinition $code
}
[MonitorControl]::SetBrightness(__VAL__, __TARGET__)
""";
}
