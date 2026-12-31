using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using RemoteControls.Gui.Core;
using RemoteControls.Gui.UI;

namespace RemoteControls.Gui.Windows;

/// <summary>详情信息窗口：五个帮助页签，内容与 Python 版一致，支持中英文实时切换。</summary>
public sealed class DetailWindow : Window
{
    private sealed class Entry
    {
        public string TitleKey = "";
        public string ResourceBase = "";
        public TabItem Tab = null!;
        public RichTextBox Box = null!;
    }

    private readonly List<Entry> _entries = new();
    private readonly TabControl _tabs = new();

    public DetailWindow()
    {
        Title = I18n.T("详情信息");
        SizeToContent = SizeToContent.WidthAndHeight;
        MinWidth = 560;
        MinHeight = 360;
        MaxWidth = Math.Min(960, Math.Max(560, SystemParameters.WorkArea.Width - 24));
        MaxHeight = Math.Max(360, SystemParameters.WorkArea.Height - 24);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = ThemeManager.GetBrush("WindowBrush");
        Foreground = ThemeManager.GetBrush("TextBrush");

        var root = new Grid { Margin = new Thickness(10) };
        _tabs.Margin = new Thickness(0);
        root.Children.Add(_tabs);
        Content = root;

        AddTab("快速入门", "quickstart");
        AddTab("内置主题", "builtin");
        AddTab("自定义主题", "custom");
        AddTab("MQTT与连接", "mqtt");
        AddTab("提示与FAQ", "tips");
        RefreshContent();

        _tabs.SelectionChanged += (_, _) => WindowAutoSize.ScheduleRefit(this);
        I18n.LanguageChanged += OnLanguageChanged;
        Closed += (_, _) => I18n.LanguageChanged -= OnLanguageChanged;
        WindowAutoSize.ReleaseOnLoaded(this);
    }

    private void AddTab(string titleKey, string resourceBase)
    {
        var box = new RichTextBox
        {
            IsReadOnly = true,
            BorderThickness = new Thickness(0),
            Background = ThemeManager.GetBrush("DocBackgroundBrush"),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(16, 14, 12, 14),
            FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI"),
            FontSize = 14,
            FontWeight = FontWeights.Normal,
            IsDocumentEnabled = false,
            IsTabStop = false
        };
        var tab = new TabItem { Content = box };
        _tabs.Items.Add(tab);
        _entries.Add(new Entry { TitleKey = titleKey, ResourceBase = resourceBase, Tab = tab, Box = box });
    }

    private void OnLanguageChanged() => Dispatcher.BeginInvoke(new Action(RefreshContent));

    private void RefreshContent()
    {
        Title = I18n.T("详情信息");
        foreach (var ent in _entries)
        {
            ent.Tab.Header = I18n.T(ent.TitleKey);
            var code = ReadResource(ent.ResourceBase + (I18n.IsChinese ? "_zh" : "_en"));
            FillDocument(ent.Box, code);
        }
        WindowAutoSize.ScheduleRefit(this);
    }

    public static string ReadResource(string name)
    {
        var asm = Assembly.GetExecutingAssembly();
        var full = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("." + name + ".txt", StringComparison.OrdinalIgnoreCase));
        if (full == null) return "";
        using var stream = asm.GetManifestResourceStream(full);
        if (stream == null) return "";
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static void FillDocument(RichTextBox box, string content)
    {
        var doc = new FlowDocument
        {
            FontFamily = box.FontFamily,
            FontSize = 14,
            PagePadding = new Thickness(0),
            Foreground = ThemeManager.GetBrush("DocForegroundBrush")
        };
        foreach (var raw in content.Trim().Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                doc.Blocks.Add(new Paragraph(new Run("")) { Margin = new Thickness(0, 0, 0, 6) });
                continue;
            }
            Paragraph p;
            if (line.StartsWith("【") && line.EndsWith("】"))
            {
                p = new Paragraph(new Run(line)) { FontSize = 17, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 6, 0, 10) };
            }
            else if ((line.EndsWith("：") || line.EndsWith(":")) && line.Length < 40)
            {
                p = new Paragraph(new Run(line)) { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 2) };
            }
            else
            {
                p = new Paragraph(new Run(line)) { Margin = new Thickness(0, 1, 0, 2), LineHeight = 21 };
            }
            doc.Blocks.Add(p);
        }
        box.Document = doc;
        box.CaretPosition = box.Document.ContentStart;
    }
}
