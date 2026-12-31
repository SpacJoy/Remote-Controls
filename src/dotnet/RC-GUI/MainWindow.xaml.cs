using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using RemoteControls.Gui.Core;
using RemoteControls.Gui.Services;
using RemoteControls.Gui.UI;
using RemoteControls.Gui.Windows;

namespace RemoteControls.Gui;

public partial class MainWindow : Window
{
    public const string AppVersion = "4.0.1";
    public static MainWindow? Current { get; private set; }

    public AppConfig Config { get; } = new();
    private readonly List<CustomTheme> _customThemes = new();
    private readonly List<BuiltinRow> _builtinRows = new();
    private readonly bool _isAdmin;
    private string _authMode = "private_key";
    private bool _sleepDisabled;
    private string _sleepStatusMessage = "";
    private bool _suppressEvents = true;

    private static readonly (string Nickname, string Key)[] BuiltinThemes =
    {
        ("计算机", "Computer"),
        ("屏幕", "screen"),
        ("音量", "volume"),
        ("睡眠", "sleep"),
        ("媒体控制", "media"),
    };

    private sealed class BuiltinRow
    {
        public string Nickname = "";
        public string Key = "";
        public CheckBox Check = null!;
        public TextBox? Entry;
        public TextBlock? Tip;
        public bool Disabled;
        public string NameValue => Disabled || Entry == null ? "" : Entry.Text;
        public bool Checked => Check.IsChecked == true;
    }

    public MainWindow()
    {
        Current = this;
        InitializeComponent();
        // 默认由内容决定大小；窗口可继续放大到屏幕工作区，缩小时由 MainScroll 接管滚动。
        MaxWidth = SystemParameters.WorkArea.Width;
        MaxHeight = SystemParameters.WorkArea.Height;
        _isAdmin = ElevationService.IsAdmin;

        LoadConfigAtStartup();
        var rawLang = Config.Has("language") ? Config.GetString("language", "zh") : "zh";
        I18n.SetLanguage(string.IsNullOrWhiteSpace(rawLang) ? "zh-CN" : rawLang, silent: true);

        // 读取配置到控件
        websiteEntry.Text = Config.GetString("broker", "");
        portEntry.Text = Config.Has("port") ? Config.GetString("port", "") : "";
        _authMode = Config.GetString("auth_mode", "private_key");
        if (string.IsNullOrEmpty(_authMode)) _authMode = "private_key";
        testCheck.IsChecked = Config.GetInt("test", 0) != 0;
        notifyCheck.IsChecked = Config.GetInt("notify", 1) != 0;
        usernameEntry.Text = Config.GetString("mqtt_username", "");
        passwordBox.Password = Config.GetString("mqtt_password", "");
        var clientId = Config.GetString("client_id", "");
        clientIdBox.Text = clientId;
        clientIdPwd.Password = clientId;
        tlsCheck.IsChecked = Config.GetInt("mqtt_tls", 0) != 0;
        tlsVerifyCheck.IsChecked = Config.GetInt("mqtt_tls_verify", 0) != 0;
        tlsCaEntry.Text = Config.GetString("mqtt_tls_ca_file", "");

        var sleepResult = SleepService.Check(Config);
        _sleepDisabled = sleepResult.Disabled;
        _sleepStatusMessage = sleepResult.StatusMessage;

        BuildBuiltinRows();
        _customThemes.Clear();
        _customThemes.AddRange(CustomThemeStore.LoadAll(Config));

        ApplyLanguage();

        // 初始化完成后再挂事件，避免初始化期间误触发
        authModeCombo.SelectionChanged += AuthModeCombo_SelectionChanged;
        languageCombo.SelectionChanged += LanguageCombo_SelectionChanged;
        tlsCheck.Checked += (_, _) => SyncTlsControls();
        tlsCheck.Unchecked += (_, _) => SyncTlsControls();
        tlsVerifyCheck.Checked += (_, _) => SyncTlsControls();
        tlsVerifyCheck.Unchecked += (_, _) => SyncTlsControls();
        _suppressEvents = false;

        ToggleAuthMode();
        SyncTlsControls();
        RebuildCustomThemeList();

        AutoStartService.AutoStartChanged += OnAutoStartChanged;
        Loaded += MainWindow_Loaded;
        Closed += (_, _) => AutoStartService.AutoStartChanged -= OnAutoStartChanged;
        WindowAutoSize.ReleaseOnLoaded(this, extraWidth: 12, extraHeight: 20);
    }

    private void LoadConfigAtStartup()
    {
        bool loaded = Config.Load(out var err);
        if (loaded || err == null) return;
        var msg = !I18n.IsChinese
            ? $"TOML config file is invalid:\n{err}\n\nPlease fix the config file manually."
            : $"TOML 配置文件格式错误：\n{err}\n\n请手动修复配置文件。";
        var r = MessageBox.Show(this, msg, I18n.T("配置文件错误"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (r != MessageBoxResult.Yes) Environment.Exit(0);
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        RefreshAutoStartButton();
    }

    private void OnAutoStartChanged()
    {
        Dispatcher.BeginInvoke(new Action(RefreshAutoStartButton));
    }

    // ------------------------------ 语言与标题 ------------------------------

    private void ApplyLanguage()
    {
        _suppressEvents = true;
        TitleText.Text = I18n.T("远程控制");
        VersionText.Text = "V" + AppVersion;
        AdminBadgeText.Text = I18n.T("(管理员)");
        AdminBadge.Visibility = _isAdmin ? Visibility.Visible : Visibility.Collapsed;
        Title = I18n.T("远程控制") + "-" + VersionText.Text + (_isAdmin ? I18n.T("(管理员)") : "");

        SystemTitle.Text = I18n.T("系统配置");
        websiteLabel.Text = I18n.T("网站：");
        portLabel.Text = I18n.T("端口：");
        authModeLabel.Text = I18n.T("认证模式：");
        testCheck.Content = I18n.T("test模式");
        notifyCheck.Content = I18n.T("通知提示");
        languageLabel.Text = I18n.T("语言：");
        autoStartHintLabel.Text = I18n.T("需要管理员权限才能设置");
        autoStartHintLabel1.Text = I18n.T("开机自启/启用睡眠(休眠)功能");
        taskButton.Content = I18n.T("点击打开任务计划");

        AuthTitle.Text = I18n.T("MQTT认证配置");
        usernameLabel.Text = I18n.T("用户名：");
        passwordLabel.Text = I18n.T("密码：");
        clientIdLabel.Text = I18n.T("客户端ID：");
        tlsCheck.Content = I18n.T("启用TLS/SSL");
        tlsVerifyCheck.Content = I18n.T("校验证书");
        tlsCaLabel.Text = I18n.T("CA证书：");
        tlsCaButton.Content = I18n.T("选择文件");
        authInfoLabel.Text = I18n.T("私钥模式：\n        使用客户端ID作为私钥\n账密模式：\n        兼容大多数IoT平台");

        ThemeTitle.Text = I18n.T("主题配置");
        BuiltinHeader.Text = I18n.T("内置");
        detailButton.Content = I18n.T("详情");
        CustomHeader.Text = I18n.T("自定义：");
        customListHeader.Text = I18n.T("双击即可修改");
        refreshButton.Content = I18n.T("刷新");
        moreButton.Content = I18n.T("更多");
        addButton.Content = I18n.T("添加");
        modifyButton.Content = I18n.T("修改");
        openConfigButton.Content = I18n.T("打开配置文件夹");
        cancelButton.Content = I18n.T("取消");
        saveButton.Content = I18n.T("保存配置文件");

        // 认证模式下拉框
        var authItems = new List<string> { I18n.T("私钥模式"), I18n.T("账密模式") };
        authModeCombo.ItemsSource = authItems;
        authModeCombo.SelectedIndex = _authMode == "username_password" ? 1 : 0;

        // 语言下拉框
        languageCombo.ItemsSource = I18n.DisplayLanguages();
        var disp = I18n.DisplayName(I18n.CurrentLang);
        languageCombo.SelectedItem = disp;

        // 内置主题行文案
        foreach (var row in _builtinRows)
        {
            row.Check.Content = I18n.T(row.Nickname);
            if (row.Disabled && row.Tip != null) row.Tip.Text = I18n.T("休眠/睡眠不可用\n系统未启用休眠功能");
        }
        RebuildCustomThemeList();

        if (!_isAdmin) autoStartButton.Content = I18n.T("获取权限");
        else RefreshAutoStartButton();
        _suppressEvents = false;
    }

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        var sel = languageCombo.SelectedItem as string ?? "";
        if (string.IsNullOrEmpty(sel)) return;
        string newLang;
        if (sel.Contains('(') && sel.EndsWith(')')) newLang = sel[(sel.LastIndexOf('(') + 1)..^1];
        else newLang = sel;
        if (!I18n.AvailableLangs.ContainsKey(newLang))
        {
            var lower = sel.ToLowerInvariant();
            if (lower.Contains("english")) newLang = "en-US";
            else if (sel.Contains("中文")) newLang = "zh-CN";
        }
        _suppressEvents = true;
        I18n.SetLanguage(newLang);
        ApplyLanguage();
        _suppressEvents = false;
        Config.Set("language", I18n.CurrentLang);
        WindowAutoSize.ScheduleRefit(this);
    }

    // ------------------------------ 系统配置 / 认证 ------------------------------

    private void AuthModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        _authMode = authModeCombo.SelectedIndex == 1 ? "username_password" : "private_key";
        ToggleAuthMode();
    }

    private string GetClientId() => clientIdBox.Visibility == Visibility.Visible ? clientIdBox.Text : clientIdPwd.Password;

    private void ToggleAuthMode()
    {
        if (_authMode == "username_password")
        {
            usernameEntry.IsEnabled = true;
            passwordBox.IsEnabled = true;
            var v = clientIdPwd.Password;
            clientIdBox.Text = v;
            clientIdBox.Visibility = Visibility.Visible;
            clientIdPwd.Visibility = Visibility.Collapsed;
        }
        else
        {
            usernameEntry.IsEnabled = false;
            passwordBox.IsEnabled = false;
            var v = clientIdBox.Text;
            clientIdPwd.Password = v;
            clientIdBox.Visibility = Visibility.Collapsed;
            clientIdPwd.Visibility = Visibility.Visible;
        }
    }

    private void SyncTlsControls()
    {
        if (_suppressEvents) return;
        bool tlsEnabled = tlsCheck.IsChecked == true;
        tlsVerifyCheck.IsEnabled = tlsEnabled;
        if (!tlsEnabled && tlsVerifyCheck.IsChecked == true) tlsVerifyCheck.IsChecked = false;
        bool caEnabled = tlsEnabled && tlsVerifyCheck.IsChecked == true;
        tlsCaLabel.IsEnabled = caEnabled;
        tlsCaEntry.IsEnabled = caEnabled;
        tlsCaButton.IsEnabled = caEnabled;
    }

    private void ChooseTlsCa_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = I18n.T("选择CA证书文件"),
            Filter = $"{I18n.T("证书文件")}|*.pem;*.crt;*.cer|{I18n.T("所有文件")}|*.*"
        };
        if (dlg.ShowDialog(this) == true) tlsCaEntry.Text = dlg.FileName;
    }

    private void TaskButton_Click(object sender, RoutedEventArgs e)
    {
        ProcessRunner.StartDetached("taskschd.msc");
    }

    private void RefreshAutoStartButton()
    {
        if (!_isAdmin)
        {
            autoStartButton.Content = I18n.T("获取权限");
            return;
        }
        try
        {
            var srcText = AutoStartService.TaskExists(AutoStartService.TaskNameMain) ? "关闭开机自启" : "设置开机自启";
            autoStartButton.Content = I18n.T(srcText);
        }
        catch
        {
            autoStartButton.Content = I18n.T("设置开机自启");
        }
    }

    private void AutoStartButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_isAdmin)
        {
            GetAdministratorPrivileges();
            return;
        }
        try
        {
            if (AutoStartService.TaskExists(AutoStartService.TaskNameMain)) AutoStartService.RemoveAutoStart();
            else AutoStartService.SetAutoStart();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, I18n.T("操作失败: ") + ex.Message, I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        RefreshAutoStartButton();
    }

    private void GetAdministratorPrivileges()
    {
        try
        {
            var result = MessageBox.Show(this,
                I18n.T("程序将以管理员权限重新启动。\n\n这将关闭当前程序并请求管理员权限。\n\n是否继续？"),
                I18n.T("管理员权限确认"), MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result == MessageBoxResult.Yes)
            {
                if (ElevationService.RestartSelfAsAdmin())
                {
                    Application.Current.Shutdown(0);
                }
                else
                {
                    MessageBox.Show(this,
                        I18n.T("授权被取消或失败。\n\n程序将以当前权限继续运行。\n请注意：部分功能可能无法正常工作。"),
                        I18n.T("权限提醒"), MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            else
            {
                MessageBox.Show(this,
                    I18n.T("您选择了不使用管理员权限运行。\n\n请注意：部分功能可能无法正常工作。"),
                    I18n.T("权限提醒"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, I18n.T("请求管理员权限时出错: ") + ex.Message, I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ------------------------------ 内置主题 ------------------------------

    private void BuildBuiltinRows()
    {
        builtinPanel.Children.Clear();
        _builtinRows.Clear();
        foreach (var (nickname, key) in BuiltinThemes)
        {
            var row = new BuiltinRow { Nickname = nickname, Key = key };
            var name = Config.GetString(key, "");
            bool isChecked = Config.GetInt($"{key}_checked", 0) != 0;
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(124) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var cb = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 8, 2) };
            Grid.SetColumn(cb, 0);
            grid.Children.Add(cb);
            row.Check = cb;
            if (key == "sleep" && _sleepDisabled)
            {
                row.Disabled = true;
                cb.IsChecked = false;
                cb.IsEnabled = false;
                var tip = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0), Foreground = ThemeManager.GetBrush("MutedBrush"), TextWrapping = TextWrapping.Wrap, FontSize = 12.5 };
                Grid.SetColumn(tip, 1);
                grid.Children.Add(tip);
                row.Tip = tip;
            }
            else
            {
                var tb = new TextBox { Height = 32, Text = name };
                Grid.SetColumn(tb, 1);
                grid.Children.Add(tb);
                row.Entry = tb;
                cb.IsChecked = isChecked;
            }
            _builtinRows.Add(row);
            builtinPanel.Children.Add(grid);
        }
    }

    // ------------------------------ 自定义主题列表 ------------------------------

    public IReadOnlyList<CustomTheme> CustomThemes => _customThemes;

    public void RebuildCustomThemeList(int? selectIndex = null)
    {
        int? keep = selectIndex ?? customListBox.SelectedIndex;
        var items = new List<string>();
        foreach (var theme in _customThemes)
        {
            var status = I18n.T(theme.Checked ? "开" : "关");
            items.Add($"[{status}] {theme.DisplayName}");
        }
        customListBox.ItemsSource = items;
        if (keep.HasValue && keep.Value >= 0 && keep.Value < items.Count) customListBox.SelectedIndex = keep.Value;
    }

    private void CustomListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (customListBox.SelectedIndex >= 0) ModifySelectedTheme();
    }

    private void CustomListBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ModifySelectedTheme();
    }

    private void ModifyButton_Click(object sender, RoutedEventArgs e) => ModifySelectedTheme();

    private void ModifySelectedTheme()
    {
        int index = customListBox.SelectedIndex;
        if (index < 0 || index >= _customThemes.Count)
        {
            MessageBox.Show(this, I18n.T("请先选择一个自定义主题"), I18n.T("警告"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var editor = new ThemeEditorWindow(this, _customThemes[index], index, isAdd: false);
        editor.ShowDialog();
        if (editor.Deleted && index >= 0 && index < _customThemes.Count)
        {
            _customThemes.RemoveAt(index);
            RebuildCustomThemeList(-1);
        }
        else if (editor.Saved && editor.ResultTheme != null)
        {
            _customThemes[index] = editor.ResultTheme;
            RebuildCustomThemeList(index);
        }
    }

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        var editor = new ThemeEditorWindow(this, null, -1, isAdd: true);
        editor.ShowDialog();
        if (editor.Saved && editor.ResultTheme != null)
        {
            _customThemes.Add(editor.ResultTheme);
            RebuildCustomThemeList(_customThemes.Count - 1);
        }
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        var r = MessageBox.Show(this, I18n.T("刷新将加载配置文件中的设置，\n您未保存的更改将会丢失！\n确定要继续吗？"), I18n.T("确认刷新"), MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        if (!File.Exists(Config.ConfigPath))
        {
            MessageBox.Show(this, I18n.T("配置文件不存在，无法刷新"), I18n.T("警告"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (Config.Load(out var err))
        {
            _suppressEvents = true;
            testCheck.IsChecked = Config.GetInt("test", 0) != 0;
            notifyCheck.IsChecked = Config.GetInt("notify", 1) != 0;
            _suppressEvents = false;
            _customThemes.Clear();
            _customThemes.AddRange(CustomThemeStore.LoadAll(Config));
            RebuildCustomThemeList(-1);
            MessageBox.Show(this, I18n.T("已从配置文件刷新自定义主题列表"), I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else if (err != null)
        {
            var msg = !I18n.IsChinese
                ? $"TOML config file is invalid:\n{err}\n\nPlease fix the config file manually."
                : $"TOML 配置文件格式错误：\n{err}\n\n请手动修复配置文件。";
            var retry = MessageBox.Show(this, msg, I18n.T("配置文件错误"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (retry != MessageBoxResult.Yes) Application.Current.Shutdown(0);
        }
        else
        {
            MessageBox.Show(this, I18n.T("配置文件不存在，无法刷新"), I18n.T("警告"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void DetailButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new DetailWindow { Owner = this };
        win.Show();
    }

    private void MoreButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new BuiltinSettingsWindow(this, Config) { Owner = this };
        win.ShowDialog();
    }

    // ------------------------------ 保存配置 ------------------------------

    /// <summary>校验端口 → 把界面与自定义主题写回扁平配置 → 生成带注释的 config.toml → 重新载入并刷新界面。</summary>
    public bool GenerateConfig()
    {
        var broker = websiteEntry.Text.Trim();
        if (broker.Length == 0) broker = "bemfa.com";
        var portRaw = portEntry.Text.Trim();
        int port;
        if (portRaw.Length == 0) port = 9501;
        else if (!int.TryParse(portRaw, out port))
        {
            MessageBox.Show(this, I18n.T("端口必须是数字"), I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
        if (port <= 0 || port > 65535)
        {
            MessageBox.Show(this, I18n.T("端口范围应为 1-65535"), I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }

        Config.Set("broker", broker);
        Config.Set("port", port);
        Config.Set("mqtt_tls", tlsCheck.IsChecked == true ? 1 : 0);
        Config.Set("mqtt_tls_verify", tlsVerifyCheck.IsChecked == true ? 1 : 0);
        Config.Set("mqtt_tls_ca_file", (tlsCaEntry.Text ?? "").Trim());
        Config.Set("test", testCheck.IsChecked == true ? 1 : 0);
        Config.Set("notify", notifyCheck.IsChecked == true ? 1 : 0);
        Config.Set("auth_mode", _authMode);
        Config.Set("mqtt_username", usernameEntry.Text);
        Config.Set("mqtt_password", passwordBox.Password);
        Config.Set("client_id", GetClientId());
        Config.Set("language", I18n.CurrentLang);

        foreach (var row in _builtinRows)
        {
            Config.Set(row.Key, row.NameValue);
            Config.Set($"{row.Key}_checked", row.Checked ? 1 : 0);
        }
        CustomThemeStore.ApplyToConfig(Config, _customThemes);

        try
        {
            var nested = AppConfig.Unflatten(Config.Values);
            AppConfig.WriteConfigToml(nested, Config.ConfigPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "保存 TOML 配置文件失败：\n" + Config.ConfigPath + "\n\n" + ex.Message, I18n.T("错误"), MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }

        MessageBox.Show(this, I18n.T("配置文件已保存\n请重新打开主程序以应用更改\n刷新test模式需重启本程序"), I18n.T("提示"), MessageBoxButton.OK, MessageBoxImage.Information);

        // 重新读取配置并刷新界面（与 Python 版保存后的行为一致）
        Config.Load(out _);
        _suppressEvents = true;
        testCheck.IsChecked = Config.GetInt("test", 0) != 0;
        notifyCheck.IsChecked = Config.GetInt("notify", 1) != 0;
        _suppressEvents = false;
        foreach (var row in _builtinRows)
        {
            row.Check.IsChecked = Config.GetInt($"{row.Key}_checked", 0) != 0;
            if (!row.Disabled && row.Entry != null) row.Entry.Text = Config.GetString(row.Key, "");
        }
        _customThemes.Clear();
        _customThemes.AddRange(CustomThemeStore.LoadAll(Config));
        RebuildCustomThemeList(-1);
        return true;
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e) => GenerateConfig();

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown(0);

    private void OpenConfigFolder_Click(object sender, RoutedEventArgs e)
    {
        try { ProcessRunner.StartDetached("explorer.exe", new[] { Config.AppDir.TrimEnd(Path.DirectorySeparatorChar) }); }
        catch { }
    }
}
