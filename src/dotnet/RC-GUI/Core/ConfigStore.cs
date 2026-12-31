using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace RemoteControls.Gui.Core;

/// <summary>扁平配置字典，键名与 Python 版 config.toml 完全一致。</summary>
public sealed class AppConfig
{
    public Dictionary<string, object?> Values { get; private set; } = new();
    public string AppDir { get; }
    public string ConfigPath => Path.Combine(AppDir, "config.toml");

    public AppConfig(string? appDir = null)
    {
        AppDir = appDir ?? AppContext.BaseDirectory;
    }

    public bool Load(out string? error)
    {
        error = null;
        if (!File.Exists(ConfigPath)) return false;
        try
        {
            var nested = Toml.Parse(File.ReadAllText(ConfigPath, Encoding.UTF8));
            Values = Toml.Flatten(nested);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public bool Has(string key) => Values.ContainsKey(key);
    public object? GetRaw(string key) => Values.TryGetValue(key, out var v) ? v : null;

    public string GetString(string key, string def = "")
    {
        if (!Values.TryGetValue(key, out var v) || v == null) return def;
        return Convert.ToString(v, CultureInfo.InvariantCulture) ?? def;
    }

    public int GetInt(string key, int def = 0)
    {
        if (!Values.TryGetValue(key, out var v) || v == null) return def;
        try
        {
            return v switch
            {
                long l => (int)l,
                int i => i,
                double d => (int)d,
                bool b => b ? 1 : 0,
                string s when int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var r) => r,
                string s when double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var rd) => (int)rd,
                _ => def
            };
        }
        catch { return def; }
    }

    public void Set(string key, object? value) => Values[key] = value;
    public bool Remove(string key) => Values.Remove(key);

    public static Dictionary<string, object?> Unflatten(Dictionary<string, object?> flat)
    {
        var nested = new Dictionary<string, object?>
        {
            ["mqtt"] = new Dictionary<string, object?>(),
            ["settings"] = new Dictionary<string, object?>(),
            ["built_in_themes"] = new Dictionary<string, object?>(),
            ["brightness"] = new Dictionary<string, object?>(),
            ["other"] = new Dictionary<string, object?>(),
            ["custom_themes"] = new Dictionary<string, object?>
            {
                ["applications"] = new Dictionary<string, object?>(),
                ["services"] = new Dictionary<string, object?>(),
                ["commands"] = new Dictionary<string, object?>(),
                ["hotkeys"] = new Dictionary<string, object?>()
            }
        };
        var mqttKeys = new HashSet<string> { "broker", "port", "mqtt_tls", "mqtt_tls_verify", "mqtt_tls_ca_file", "auth_mode", "mqtt_username", "mqtt_password", "client_id" };
        var settingsKeys = new HashSet<string> { "language", "test", "notify" };
        string[] builtinBaseKeys = { "Computer", "screen", "volume", "sleep", "media" };
        var ct = (Dictionary<string, object?>)nested["custom_themes"]!;

        foreach (var kv in flat)
        {
            var k = kv.Key;
            if (mqttKeys.Contains(k)) ((Dictionary<string, object?>)nested["mqtt"]!)[k] = kv.Value;
            else if (settingsKeys.Contains(k)) ((Dictionary<string, object?>)nested["settings"]!)[k] = kv.Value;
            else if (builtinBaseKeys.Contains(k) || builtinBaseKeys.Any(bk => k.StartsWith(bk + "_", StringComparison.Ordinal)))
                ((Dictionary<string, object?>)nested["built_in_themes"]!)[k] = kv.Value;
            else if (k.StartsWith("application", StringComparison.Ordinal)) ((Dictionary<string, object?>)ct["applications"]!)[k] = kv.Value;
            else if (k.StartsWith("serve", StringComparison.Ordinal)) ((Dictionary<string, object?>)ct["services"]!)[k] = kv.Value;
            else if (k.StartsWith("command", StringComparison.Ordinal)) ((Dictionary<string, object?>)ct["commands"]!)[k] = kv.Value;
            else if (k.StartsWith("hotkey", StringComparison.Ordinal)) ((Dictionary<string, object?>)ct["hotkeys"]!)[k] = kv.Value;
            else if (k.StartsWith("brightness_", StringComparison.Ordinal) || k.StartsWith("twinkle_tray_", StringComparison.Ordinal))
                ((Dictionary<string, object?>)nested["brightness"]!)[k] = kv.Value;
            else if (k is "wmi_target" or "dxva2_target") ((Dictionary<string, object?>)nested["other"]!)[k] = kv.Value;
            else if (k.StartsWith("computer_", StringComparison.Ordinal)) ((Dictionary<string, object?>)nested["other"]!)[k] = kv.Value;
            else if (k.StartsWith("sleep_", StringComparison.Ordinal)) ((Dictionary<string, object?>)nested["built_in_themes"]!)[k] = kv.Value;
            else ((Dictionary<string, object?>)nested["other"]!)[k] = kv.Value;
        }

        foreach (var mainKey in new[] { "mqtt", "settings", "built_in_themes", "brightness", "other" })
        {
            if (((Dictionary<string, object?>)nested[mainKey]!).Count == 0) nested.Remove(mainKey);
        }
        foreach (var sub in ct.Keys.ToList())
        {
            if (((Dictionary<string, object?>)ct[sub]!).Count == 0) ct.Remove(sub);
        }
        if (ct.Count == 0) nested.Remove("custom_themes");
        return nested;
    }

    private static readonly Dictionary<string, string> SectionComments = new()
    {
        ["[mqtt]"] = "# MQTT 服务器配置 (MQTT Broker Settings)\n[mqtt]",
        ["[settings]"] = "\n# 常规设置 (General Settings)\n[settings]",
        ["[built_in_themes]"] = "\n# 内置主题 (Built-in Themes: Topic & Toggle)\n[built_in_themes]",
        ["[brightness]"] = "\n# 亮度控制 (Brightness Control)\n[brightness]",
        ["[other]"] = "\n# 其他杂项 (Miscellaneous)\n[other]",
        ["[custom_themes]"] = "\n# 自定义主题 (Custom Themes)\n[custom_themes]",
        ["[custom_themes.applications]"] = "\n# 自定义主题：程序或脚本 (Applications / Scripts)\n[custom_themes.applications]",
        ["[custom_themes.services]"] = "\n# 自定义主题：服务 (Windows Services)\n[custom_themes.services]",
        ["[custom_themes.commands]"] = "\n# 自定义主题：命令 (Shell Commands)\n[custom_themes.commands]",
        ["[custom_themes.hotkeys]"] = "\n# 自定义主题：热键 (Global Hotkeys)\n[custom_themes.hotkeys]",
    };

    private static readonly (string Key, string CommentBlock)[] ItemComments =
    {
        ("broker =", "# MQTT 服务器地址 (Broker Address)\nbroker"),
        ("port =", "# 端口号 (Port: 9501 for bemfa)\nport"),
        ("auth_mode =", "# 认证模式: private_key / username\nauth_mode"),
        ("mqtt_username =", "# 用户名 (MQTT Username)\nmqtt_username"),
        ("mqtt_password =", "# 密码 (MQTT Password)\nmqtt_password"),
        ("client_id =", "# 客户端 ID (Client ID)\nclient_id"),
        ("mqtt_tls =", "# 是否启用 TLS 加密 (Enable TLS: 0/1)\nmqtt_tls"),
        ("mqtt_tls_verify =", "# 是否验证证书 (Verify Certificate: 0/1)\nmqtt_tls_verify"),
        ("mqtt_tls_ca_file =", "# CA 证书路径 (CA File Path)\nmqtt_tls_ca_file"),
        ("test =", "# 测试模式 (Test Mode: 0/1)\ntest"),
        ("notify =", "# 消息通知开关 (Notifications: 0/1)\nnotify"),
        ("language =", "# 界面语言 (Language: zh/en)\nlanguage"),
        ("brightness_mode =", "# 亮度控制模式: wmi / dxva2 / twinkle_tray / custom\nbrightness_mode"),
        ("twinkle_tray_path =", "# Twinkle Tray 安装路径 (Twinkle Tray Path)\ntwinkle_tray_path"),
        ("twinkle_tray_target_mode =", "# 目标模式 (Target Mode: all/id/number)\ntwinkle_tray_target_mode"),
        ("twinkle_tray_target_value =", "# 目标值 (Target Value)\ntwinkle_tray_target_value"),
        ("twinkle_tray_overlay =", "# 是否显示亮度浮层 (Show Overlay: 0/1)\ntwinkle_tray_overlay"),
        ("brightness_custom_list =", "# 自定义控制顺序 (Custom Strategy List: e.g. wmi,dxva2)\nbrightness_custom_list"),
        ("brightness_custom_strategy =", "# 自定义策略: all (全部执行) / success (成功即止)\nbrightness_custom_strategy"),
        ("brightness_smooth_enabled =", "# 是否启用平滑亮度渐变 (Smooth Brightness: 0/1)\nbrightness_smooth_enabled"),
        ("brightness_step =", "# 平滑渐变步长 (Step per interval: 1-20)\nbrightness_step"),
        ("brightness_interval_ms =", "# 平滑渐变间隔毫秒 (Interval in ms: 1-500)\nbrightness_interval_ms"),
        ("brightness_smooth_wmi =", "# WMI平滑开关 (WMI Smooth: 0/1)\nbrightness_smooth_wmi"),
        ("brightness_smooth_dxva2 =", "# Dxva2平滑开关 (Dxva2 Smooth: 0/1)\nbrightness_smooth_dxva2"),
        ("brightness_smooth_twinkle_tray =", "# Twinkle Tray平滑开关 (TT Smooth: 0/1)\nbrightness_smooth_twinkle_tray"),
        ("computer_on_action =", "# 电脑开启时的动作 (On Action: lock/shutdown/restart/none)\ncomputer_on_action"),
        ("computer_off_action =", "# 电脑关闭时的动作 (Off Action: shutdown/lock/restart/none)\ncomputer_off_action"),
        ("computer_on_delay =", "# 开启延时秒数 (On Delay Seconds)\ncomputer_on_delay"),
        ("computer_off_delay =", "# 关闭延时秒数 (Off Delay Seconds)\ncomputer_off_delay"),
        ("wmi_target =", "# WMI 目标显示器 (WMI Target: all/number)\nwmi_target"),
        ("wmi_brightness_min =", "# WMI 亮度下限 (WMI Brightness Min: 0-100)\nwmi_brightness_min"),
        ("wmi_brightness_max =", "# WMI 亮度上限 (WMI Brightness Max: 0-100)\nwmi_brightness_max"),
        ("dxva2_target =", "# Dxva2 目标显示器 (Dxva2 Target: all/number)\ndxva2_target"),
        ("dxva2_brightness_min =", "# Dxva2 亮度下限 (Dxva2 Brightness Min: 0-100)\ndxva2_brightness_min"),
        ("dxva2_brightness_max =", "# Dxva2 亮度上限 (Dxva2 Brightness Max: 0-100)\ndxva2_brightness_max"),
        ("Computer =", "# 电脑控制主题 (Computer Control Topic)\nComputer"),
        ("Computer_checked =", "# 是否启用电脑控制 (Enable Computer Control: 0/1)\nComputer_checked"),
        ("screen =", "# 屏幕控制主题 (Screen Control Topic)\nscreen"),
        ("screen_checked =", "# 是否启用屏幕控制 (Enable Screen Control: 0/1)\nscreen_checked"),
        ("volume =", "# 音量控制主题 (Volume Control Topic)\nvolume"),
        ("volume_checked =", "# 是否启用音量控制 (Enable Volume Control: 0/1)\nvolume_checked"),
        ("volume_min =", "# 音量下限 (Volume Min: 0-100)\nvolume_min"),
        ("volume_max =", "# 音量上限 (Volume Max: 0-100)\nvolume_max"),
        ("sleep =", "# 睡眠控制主题 (Sleep Control Topic)\nsleep"),
        ("sleep_checked =", "# 是否启用睡眠控制 (Enable Sleep Control: 0/1)\nsleep_checked"),
        ("media =", "# 媒体控制主题 (Media Control Topic)\nmedia"),
        ("media_checked =", "# 是否启用媒体控制 (Enable Media Control: 0/1)\nmedia_checked"),
        ("sleep_on_action =", "# 睡眠开启时的动作 (Sleep On Action)\nsleep_on_action"),
        ("sleep_off_action =", "# 睡眠关闭时的动作 (Sleep Off Action)\nsleep_off_action"),
        ("sleep_on_delay =", "# 睡眠开启延时 (Sleep On Delay)\nsleep_on_delay"),
        ("sleep_off_delay =", "# 睡眠关闭延时 (Sleep Off Delay)\nsleep_off_delay"),
        ("Computer_default_state =", "# 电脑默认状态 (Computer Default State: on/off/on#n/off#n/empty)\nComputer_default_state"),
        ("screen_default_state =", "# 屏幕默认状态 (Screen Default State: on/off/on#n/off#n/empty)\nscreen_default_state"),
        ("volume_default_state =", "# 音量默认状态 (Volume Default State: on/off/on#n/off#n/empty)\nvolume_default_state"),
        ("sleep_default_state =", "# 睡眠默认状态 (Sleep Default State: on/off/on#n/off#n/empty)\nsleep_default_state"),
        ("media_default_state =", "# 媒体默认状态 (Media Default State: on/off/on#n/off#n/empty)\nmedia_default_state"),
    };

    private static readonly Regex DynamicKeyRegex = new(@"^((application|serve|command|hotkey)\d+)(_\w+)?\s*=", RegexOptions.Compiled);

    public static string RenderCommentedToml(Dictionary<string, object?> nested)
    {
        var body = Toml.Dump(nested);
        var lines = body.Replace("\r\n", "\n").Split('\n');
        if (lines.Length > 0 && lines[^1].Length == 0) lines = lines[..^1];
        var outp = new List<string>();
        var processedSections = new HashSet<string>();
        foreach (var line in lines)
        {
            var stripped = line.Trim();
            if (SectionComments.TryGetValue(stripped, out var sec))
            {
                if (processedSections.Add(stripped)) outp.Add(sec);
                else outp.Add(line);
                continue;
            }
            bool found = false;
            if (!line.StartsWith(" ") && !line.StartsWith("\t") && line.Contains('='))
            {
                foreach (var (key, block) in ItemComments)
                {
                    if (stripped.StartsWith(key, StringComparison.Ordinal))
                    {
                        var valuePart = line[(line.IndexOf('=') + 1)..];
                        outp.Add(block + " =" + valuePart);
                        found = true;
                        break;
                    }
                }
            }
            if (found) continue;

            var m = DynamicKeyRegex.Match(stripped);
            if (m.Success)
            {
                var id = m.Groups[1].Value;
                bool isFirst = id.EndsWith("1", StringComparison.Ordinal);
                var suffix = m.Groups[3].Success ? m.Groups[3].Value : "";
                string comment = "";
                if (isFirst)
                {
                    if (suffix == "") comment = "# 主题 ID (Theme ID)";
                    else if (suffix == "_name") comment = "# 显示名称 (Display Name)";
                    else if (suffix == "_checked") comment = "# 开关状态 (Status: 0/1)";
                    else if (suffix.StartsWith("_directory") || suffix.StartsWith("_service") || suffix.StartsWith("_command") || suffix.StartsWith("_hotkey"))
                        comment = "# 目标路径/服务名/命令/热键 (Path/Service/Command/Hotkey)";
                    else if (suffix == "_on_value") comment = "# 开启时执行的内容 (On Action Value)";
                    else if (suffix == "_off_value") comment = "# 关闭时执行的内容 (Off Action Value)";
                    else if (suffix == "_off_preset") comment = "# 关闭预设 (Off Preset: kill/none/etc.)";
                    else if (suffix == "_value")
                    {
                        if (stripped.StartsWith("serve", StringComparison.Ordinal)) comment = "# 服务名 (Service Name)";
                        else if (stripped.StartsWith("command", StringComparison.Ordinal)) comment = "# 命令内容 (Command Content)";
                        else if (stripped.StartsWith("hotkey", StringComparison.Ordinal)) comment = "# 热键组合 (Hotkey Combination)";
                    }
                    else if (suffix == "_window") comment = "# 窗口模式 (Window Mode: show/hide)";
                    else if (suffix == "_value_min") comment = "# 最小值 (Min Value)";
                    else if (suffix == "_value_max") comment = "# 最大值 (Max Value)";
                    else if (suffix is "_on_type" or "_off_type") comment = "# 触发类型 (Trigger Type: keyboard/mouse/etc.)";
                    else if (suffix == "_char_delay_ms") comment = "# 字符输入延迟 (Char Delay MS)";
                    else if (suffix == "_default_state") comment = "# 默认状态 (Default State: on/off/on#n/off#n, 订阅成功时发送)";
                }
                if (comment.Length > 0) outp.Add(comment);
            }
            outp.Add(line);
        }
        const string header = "# Remote-Controls Configuration File (TOML Format)\n# This file is automatically generated. Manual editing is supported.\n# 配置文件（TOML 格式）。支持手动编辑，程序保存时会自动更新。\n\n";
        return header + string.Join("\n", outp);
    }

    public static void WriteConfigToml(Dictionary<string, object?> nested, string path)
    {
        var content = RenderCommentedToml(nested);
        File.WriteAllText(path, content, new UTF8Encoding(false));
    }
}
