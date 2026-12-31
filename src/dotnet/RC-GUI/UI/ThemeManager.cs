using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace RemoteControls.Gui.UI;

/// <summary>跟随 Windows 的“应用模式”（设置 → 个性化 → 颜色 → 选择默认应用模式）自动切换浅色/深色。</summary>
public static class ThemeManager
{
    private static readonly (string Key, uint Light, uint Dark)[] Palette =
    {
        ("WindowBrush", 0xF3F5FA, 0x0F172A),
        ("SurfaceBrush", 0xFFFFFF, 0x1E293B),
        ("LineBrush", 0xDCE3EE, 0x334155),
        ("TextBrush", 0x1E293B, 0xF1F5F9),
        ("TextSecondaryBrush", 0x334155, 0xE2E8F0),
        ("MutedBrush", 0x64748B, 0x94A3B8),
        ("PrimaryBrush", 0x2563EB, 0x3B82F6),
        ("PrimaryHoverBrush", 0x1D4ED8, 0x60A5FA),
        ("PrimaryPressedBrush", 0x1E40AF, 0x2563EB),
        ("OnAccentBrush", 0xFFFFFF, 0xFFFFFF),
        ("LinkBrush", 0x2563EB, 0x60A5FA),
        ("FieldBrush", 0xFFFFFF, 0x0F172A),
        ("FieldBorderBrush", 0xCBD5E1, 0x475569),
        ("FieldHoverBorderBrush", 0x94A3B8, 0x64748B),
        ("FieldDisabledBrush", 0xF1F5F9, 0x172033),
        ("FieldDisabledTextBrush", 0x94A3B8, 0x64748B),
        ("SelectionBrush", 0x93C5FD, 0x2563EB),
        ("SoftBrush", 0xF8FAFC, 0x172033),
        ("ButtonBrush", 0xEEF2F8, 0x273449),
        ("ButtonHoverBrush", 0xE2E8F2, 0x334155),
        ("ButtonPressedBrush", 0xD5DDEA, 0x475569),
        ("ButtonBorderBrush", 0xD5DDEA, 0x475569),
        ("ButtonHoverBorderBrush", 0xC3CEDF, 0x64748B),
        ("ItemHoverBrush", 0xEFF6FF, 0x263449),
        ("ItemSelectedBrush", 0xDBEAFE, 0x1E3A5F),
        ("ItemSelectedForegroundBrush", 0x1E40AF, 0xBFDBFE),
        ("ListBackgroundBrush", 0xFFFFFF, 0x0F172A),
        ("TabHoverBrush", 0xE8EDF6, 0x293548),
        ("BadgeBackgroundBrush", 0xE8F0FE, 0x1E3A5F),
        ("BadgeForegroundBrush", 0x2563EB, 0x93C5FD),
        ("AdminBadgeBackgroundBrush", 0xFEF3C7, 0x422006),
        ("AdminBadgeForegroundBrush", 0x92400E, 0xFDE68A),
        ("CustomListHeaderBrush", 0xF1F5F9, 0x172033),
        ("CustomListHeaderForegroundBrush", 0x475569, 0x94A3B8),
        ("ScrollThumbBrush", 0xCBD5E1, 0x475569),
        ("ScrollThumbHoverBrush", 0x94A3B8, 0x64748B),
        ("ScrollThumbPressedBrush", 0x64748B, 0x94A3B8),
        ("DocBackgroundBrush", 0xFFFFFF, 0x111827),
        ("DocForegroundBrush", 0x1E293B, 0xE2E8F0),
        ("RecorderSecondaryBrush", 0x555555, 0x94A3B8),
    };

    private const int WM_SETTINGCHANGE = 0x001A;
    private const int WM_SYSCOLORCHANGE = 0x0015;
    private const int WM_THEMECHANGED = 0x031A;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private static readonly Dictionary<string, SolidColorBrush> CodeBrushes = new();
    private static HwndSource? _watcher;
    private static bool _initialized;

    public static bool IsDark { get; private set; }
    public static event Action<bool>? ThemeChanged;

    public static bool SystemPrefersDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("AppsUseLightTheme");
            if (value is int i) return i == 0;
            if (value is uint u) return u == 0;
        }
        catch { }
        return false;
    }

    public static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        IsDark = SystemPrefersDark();

        foreach (var (key, light, dark) in Palette)
        {
            var color = FromRgb(IsDark ? dark : light);
            // 代码里直接赋给控件的画刷保持可变，换主题时原地改色；XAML 的 DynamicResource 用可替换的资源画刷。
            CodeBrushes[key] = new SolidColorBrush(color);
            Application.Current.Resources[key] = new SolidColorBrush(color);
        }

        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnWindowLoaded));
        Application.Current.Activated += OnAppActivated;
        SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
        Application.Current.Exit += OnAppExit;
        HookSystemMessages();
    }

    public static SolidColorBrush GetBrush(string key)
    {
        if (!_initialized) Initialize();
        return CodeBrushes.TryGetValue(key, out var brush) ? brush : throw new KeyNotFoundException("Unknown theme brush: " + key);
    }

    /// <summary>立即切换到指定外观；正常运行时只由系统设置或消息通知触发。</summary>
    public static void ApplyTheme(bool dark)
    {
        if (!_initialized) Initialize();
        IsDark = dark;
        var resources = Application.Current.Resources;
        foreach (var (key, light, d) in Palette)
        {
            var color = FromRgb(dark ? d : light);
            if (CodeBrushes.TryGetValue(key, out var codeBrush)) codeBrush.Color = color;
            resources[key] = new SolidColorBrush(color);
        }
        foreach (Window window in Application.Current.Windows) ApplyWindowChrome(window);
        ThemeChanged?.Invoke(dark);
    }

    public static bool RefreshFromSystem()
    {
        if (!_initialized) Initialize();
        var dark = SystemPrefersDark();
        if (dark == IsDark) return false;
        ApplyTheme(dark);
        return true;
    }

    private static Color FromRgb(uint rgb)
    {
        return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }

    private static void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is Window window) ApplyWindowChrome(window);
    }

    private static void OnAppActivated(object? sender, EventArgs e) => RefreshFromSystem();

    private static void OnSystemParametersChanged(object? sender, PropertyChangedEventArgs e) => RefreshFromSystem();

    private static void OnAppExit(object sender, ExitEventArgs e)
    {
        if (_watcher != null)
        {
            _watcher.Dispose();
            _watcher = null;
        }
    }

    private static void HookSystemMessages()
    {
        try
        {
            // 必须是隐藏的顶层窗口：message-only 窗口收不到 HWND_BROADCAST 的 WM_SETTINGCHANGE。
            var parameters = new HwndSourceParameters("RC-GUI-ThemeWatcher")
            {
                ParentWindow = IntPtr.Zero,
                WindowStyle = WS_POPUP,
                ExtendedWindowStyle = WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE,
                Width = 0,
                Height = 0
            };
            _watcher = new HwndSource(parameters);
            _watcher.AddHook(WndProc);
        }
        catch { }
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_SETTINGCHANGE || msg == WM_SYSCOLORCHANGE || msg == WM_THEMECHANGED)
        {
            Application.Current?.Dispatcher.BeginInvoke(new Action(() => RefreshFromSystem()), DispatcherPriority.Background);
        }
        return IntPtr.Zero;
    }

    private static void ApplyWindowChrome(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        var value = IsDark ? 1 : 0;
        if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int)) != 0)
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref value, sizeof(int));
    }
}
