using System.Text.RegularExpressions;

namespace RemoteControls.Gui.Core;

/// <summary>自定义主题（程序/脚本、服务、命令、热键）在 GUI 内的可变模型。</summary>
public sealed class CustomTheme
{
    public const string AppType = "程序或脚本";
    public const string ServiceType = "服务(需管理员权限)";
    public const string CommandType = "命令";
    public const string HotkeyType = "按键(Hotkey)";

    public string Type { get; set; } = AppType;
    public bool Checked { get; set; }
    public string Nickname { get; set; } = "";
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
    public string OnValue { get; set; } = "";
    public string OffValue { get; set; } = "";
    public string OffPreset { get; set; } = "kill";
    public string DefaultState { get; set; } = "";
    public string Window { get; set; } = "show";
    public int ValueMin { get; set; }
    public int ValueMax { get; set; } = 100;
    public string OnType { get; set; } = "keyboard";
    public string OffType { get; set; } = "none";
    public int CharDelayMs { get; set; }

    public string DisplayName => string.IsNullOrEmpty(Nickname) ? Name : Nickname;
}

public static class CustomThemeStore
{
    private static readonly Regex CustomKeyRegex = new(@"^(application\d+|serve\d+|command\d+|hotkey\d+)(?:$|_)", RegexOptions.Compiled);

    public static List<CustomTheme> LoadAll(AppConfig cfg)
    {
        var list = new List<CustomTheme>();
        for (int i = 1; ; i++)
        {
            var key = $"application{i}";
            if (!cfg.Has(key)) break;
            var legacy = cfg.GetString($"{key}_directory{i}", "");
            var on = cfg.Has($"{key}_on_value") ? cfg.GetString($"{key}_on_value") : legacy;
            list.Add(new CustomTheme
            {
                Type = CustomTheme.AppType,
                Checked = cfg.GetInt($"{key}_checked", 0) != 0,
                Nickname = cfg.GetString($"{key}_name", ""),
                Name = cfg.GetString(key, ""),
                OnValue = on,
                OffValue = cfg.GetString($"{key}_off_value", ""),
                OffPreset = cfg.Has($"{key}_off_preset") ? cfg.GetString($"{key}_off_preset") : "kill",
                DefaultState = cfg.GetString($"{key}_default_state", "")
            });
        }
        for (int i = 1; ; i++)
        {
            var key = $"serve{i}";
            if (!cfg.Has(key)) break;
            var serviceName = cfg.GetString($"{key}_value", "");
            list.Add(new CustomTheme
            {
                Type = CustomTheme.ServiceType,
                Checked = cfg.GetInt($"{key}_checked", 0) != 0,
                Nickname = cfg.GetString($"{key}_name", ""),
                Name = cfg.GetString(key, ""),
                Value = serviceName,
                OnValue = cfg.Has($"{key}_on_value") ? cfg.GetString($"{key}_on_value") : serviceName,
                OffValue = cfg.GetString($"{key}_off_value", ""),
                OffPreset = cfg.Has($"{key}_off_preset") ? cfg.GetString($"{key}_off_preset") : "stop",
                DefaultState = cfg.GetString($"{key}_default_state", "")
            });
        }
        for (int i = 1; ; i++)
        {
            var key = $"command{i}";
            if (!cfg.Has(key)) break;
            var legacy = cfg.GetString($"{key}_value", "");
            int vmin = cfg.GetInt($"{key}_value_min", 0);
            int vmax = cfg.GetInt($"{key}_value_max", 100);
            if (vmin > vmax) (vmin, vmax) = (vmax, vmin);
            list.Add(new CustomTheme
            {
                Type = CustomTheme.CommandType,
                Checked = cfg.GetInt($"{key}_checked", 0) != 0,
                Nickname = cfg.GetString($"{key}_name", ""),
                Name = cfg.GetString(key, ""),
                OnValue = cfg.Has($"{key}_on_value") ? cfg.GetString($"{key}_on_value") : legacy,
                OffValue = cfg.GetString($"{key}_off_value", ""),
                OffPreset = cfg.Has($"{key}_off_preset") ? cfg.GetString($"{key}_off_preset") : "kill",
                Window = cfg.Has($"{key}_window") ? cfg.GetString($"{key}_window") : "show",
                ValueMin = vmin,
                ValueMax = vmax,
                DefaultState = cfg.GetString($"{key}_default_state", "")
            });
        }
        for (int i = 1; ; i++)
        {
            var key = $"hotkey{i}";
            if (!cfg.Has(key)) break;
            list.Add(new CustomTheme
            {
                Type = CustomTheme.HotkeyType,
                Checked = cfg.GetInt($"{key}_checked", 0) != 0,
                Nickname = cfg.GetString($"{key}_name", ""),
                Name = cfg.GetString(key, ""),
                OnType = cfg.GetString($"{key}_on_type", "keyboard"),
                OnValue = cfg.GetString($"{key}_on_value", ""),
                OffType = cfg.GetString($"{key}_off_type", "none"),
                OffValue = cfg.GetString($"{key}_off_value", ""),
                CharDelayMs = cfg.GetInt($"{key}_char_delay_ms", 0),
                DefaultState = cfg.GetString($"{key}_default_state", "")
            });
        }
        return list;
    }

    /// <summary>把 custom_themes 列表写回扁平配置；与 Python generate_config 相同，按类型重新编号。</summary>
    public static void ApplyToConfig(AppConfig cfg, IEnumerable<CustomTheme> themes)
    {
        foreach (var k in cfg.Values.Keys.Where(k => CustomKeyRegex.IsMatch(k)).ToList()) cfg.Values.Remove(k);
        int appIndex = 1, serveIndex = 1, commandIndex = 1, hotkeyIndex = 1;
        foreach (var theme in themes)
        {
            switch (theme.Type)
            {
                case CustomTheme.AppType:
                {
                    var p = $"application{appIndex++}";
                    cfg.Set(p, theme.Name);
                    cfg.Set($"{p}_name", theme.Nickname);
                    cfg.Set($"{p}_checked", theme.Checked ? 1 : 0);
                    cfg.Set($"{p}_directory{appIndex - 1}", theme.OnValue);
                    cfg.Set($"{p}_on_value", theme.OnValue);
                    cfg.Set($"{p}_off_value", theme.OffValue);
                    cfg.Set($"{p}_off_preset", string.IsNullOrEmpty(theme.OffPreset) ? "kill" : theme.OffPreset);
                    cfg.Set($"{p}_default_state", theme.DefaultState);
                    break;
                }
                case CustomTheme.ServiceType:
                {
                    var p = $"serve{serveIndex++}";
                    var serviceName = string.IsNullOrEmpty(theme.Value) ? theme.OnValue : theme.Value;
                    cfg.Set(p, theme.Name);
                    cfg.Set($"{p}_name", theme.Nickname);
                    cfg.Set($"{p}_checked", theme.Checked ? 1 : 0);
                    cfg.Set($"{p}_value", serviceName);
                    cfg.Set($"{p}_on_value", theme.OnValue);
                    cfg.Set($"{p}_off_value", theme.OffValue);
                    cfg.Set($"{p}_off_preset", string.IsNullOrEmpty(theme.OffPreset) ? "stop" : theme.OffPreset);
                    cfg.Set($"{p}_default_state", theme.DefaultState);
                    break;
                }
                case CustomTheme.CommandType:
                {
                    var p = $"command{commandIndex++}";
                    var vmin = theme.ValueMin;
                    var vmax = theme.ValueMax;
                    if (vmin > vmax) (vmin, vmax) = (vmax, vmin);
                    cfg.Set(p, theme.Name);
                    cfg.Set($"{p}_name", theme.Nickname);
                    cfg.Set($"{p}_checked", theme.Checked ? 1 : 0);
                    cfg.Set($"{p}_value", theme.OnValue);
                    cfg.Set($"{p}_on_value", theme.OnValue);
                    cfg.Set($"{p}_off_value", theme.OffValue);
                    cfg.Set($"{p}_off_preset", string.IsNullOrEmpty(theme.OffPreset) ? "interrupt" : theme.OffPreset);
                    cfg.Set($"{p}_window", string.IsNullOrEmpty(theme.Window) ? "show" : theme.Window);
                    cfg.Set($"{p}_value_min", vmin);
                    cfg.Set($"{p}_value_max", vmax);
                    cfg.Set($"{p}_default_state", theme.DefaultState);
                    break;
                }
                case CustomTheme.HotkeyType:
                {
                    var p = $"hotkey{hotkeyIndex++}";
                    cfg.Set(p, theme.Name);
                    cfg.Set($"{p}_name", theme.Nickname);
                    cfg.Set($"{p}_checked", theme.Checked ? 1 : 0);
                    cfg.Set($"{p}_on_type", string.IsNullOrEmpty(theme.OnType) ? "keyboard" : theme.OnType);
                    cfg.Set($"{p}_on_value", theme.OnValue);
                    cfg.Set($"{p}_off_type", string.IsNullOrEmpty(theme.OffType) ? "none" : theme.OffType);
                    cfg.Set($"{p}_off_value", theme.OffValue);
                    cfg.Set($"{p}_char_delay_ms", theme.CharDelayMs);
                    cfg.Set($"{p}_default_state", theme.DefaultState);
                    break;
                }
            }
        }
    }
}
