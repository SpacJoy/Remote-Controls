using System.Globalization;
using System.IO;
using System.Text.Json;

namespace RemoteControls.Gui.Core;

/// <summary>与 Python 版共用 res/languages/*.json 的轻量多语言层。</summary>
public static class I18n
{
    public static readonly Dictionary<string, string> AvailableLangs = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, string> _dict = new();
    public static string CurrentLang { get; private set; } = "zh-CN";
    public static event Action? LanguageChanged;

    public static string BaseDir => AppContext.BaseDirectory;

    public static void Initialize()
    {
        AvailableLangs.Clear();
        AvailableLangs["zh-CN"] = "";
        var dir = Path.Combine(BaseDir, "res", "languages");
        if (Directory.Exists(dir))
        {
            foreach (var f in Directory.GetFiles(dir, "*.json"))
            {
                var name = Path.GetFileNameWithoutExtension(f);
                if (string.Equals(name, "template", StringComparison.OrdinalIgnoreCase)) continue;
                AvailableLangs[name] = f;
            }
        }
        var detected = DetectDefaultLang();
        SetLanguage(detected, silent: true);
    }

    public static string NormalizeLang(string? lang)
    {
        if (string.IsNullOrWhiteSpace(lang)) return "zh-CN";
        var s = lang.Trim().ToLowerInvariant().Replace('_', '-');
        if (s is "zh" or "zh-cn" or "zh-hans" or "cn" or "zh-hans-cn") return "zh-CN";
        if (s is "zh-tw" or "zh-hk" or "zh-hant") return "zh-TW";
        if (s is "en" or "en-us" or "en-gb") return "en-US";
        if (s.StartsWith("zh-tw") || s.StartsWith("zh-hk") || s.StartsWith("zh-hant")) return "zh-TW";
        if (s.StartsWith("zh")) return "zh-CN";
        if (s.StartsWith("en")) return "en-US";
        return s;
    }

    private static string DetectDefaultLang()
    {
        try
        {
            var n = NormalizeLang(CultureInfo.CurrentUICulture.Name);
            if (!string.IsNullOrEmpty(n)) return n;
        }
        catch { }
        return "zh-CN";
    }

    public static void SetLanguage(string lang, bool silent = false)
    {
        var norm = NormalizeLang(lang);
        var dict = new Dictionary<string, string>();
        if (norm != "zh-CN")
        {
            if (AvailableLangs.TryGetValue(norm, out var file) && !string.IsNullOrEmpty(file) && File.Exists(file))
            {
                try
                {
                    var json = File.ReadAllText(file, System.Text.Encoding.UTF8);
                    var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                    if (loaded != null) dict = loaded;
                }
                catch { }
            }
            if (dict.Count == 0 && norm != "en-US" && AvailableLangs.TryGetValue("en-US", out var en) && File.Exists(en))
            {
                try
                {
                    var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(en, System.Text.Encoding.UTF8));
                    if (loaded != null) { dict = loaded; norm = "en-US"; }
                }
                catch { }
            }
        }
        _dict = dict;
        CurrentLang = norm;
        if (!silent) LanguageChanged?.Invoke();
    }

    public static string T(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        if (CurrentLang == "zh-CN") return s;
        return _dict.TryGetValue(s, out var trans) && !string.IsNullOrEmpty(trans) ? trans : s;
    }

    public static bool IsChinese => CurrentLang == "zh-CN";

    public static List<string> DisplayLanguages()
    {
        var items = new List<string>();
        foreach (var l in AvailableLangs.Keys)
        {
            items.Add(l switch
            {
                "zh-CN" => "简体中文 (zh-CN)",
                "zh-TW" => "繁體中文 (zh-TW)",
                "en-US" => "English (en-US)",
                _ => l
            });
        }
        items.Sort(StringComparer.Ordinal);
        return items;
    }

    public static string DisplayName(string code) => code switch
    {
        "zh-CN" => "简体中文 (zh-CN)",
        "zh-TW" => "繁體中文 (zh-TW)",
        "en-US" => "English (en-US)",
        _ => code
    };
}
