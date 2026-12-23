using Microsoft.UI.Xaml;

namespace InterestCalculatorNative;

public partial class App : Application
{
    private Window? _window;

    public static MainWindow MainAppWindow =>
        (MainWindow)(((App)Current)._window ?? throw new InvalidOperationException("Main window is not ready."));

    public static AppConfig Config { get; private set; } = new();
    public static DataStore? Store { get; private set; }
    public static PrintService PrintService { get; } = new();

    public App()
    {
        InitializeComponent();
        Config = AppConfig.Load();
    }

    public static void InitializeStore(string? folder = null)
    {
        Store = new DataStore(folder);
    }

    public static Microsoft.UI.Xaml.Media.Brush ThemeBrush(FrameworkElement host, string key)
    {
        var themeKey = host.ActualTheme == ElementTheme.Dark ? "Dark" : "Light";
        if (Current.Resources.ThemeDictionaries.TryGetValue(themeKey, out var dictObj)
            && dictObj is ResourceDictionary dict
            && dict.TryGetValue(key, out var val)
            && val is Microsoft.UI.Xaml.Media.Brush brush)
            return brush;
        return (Microsoft.UI.Xaml.Media.Brush)Current.Resources[key];
    }

    public static void ApplyTheme(string theme)
    {
        if (((App)Current)._window?.Content is FrameworkElement root)
        {
            root.RequestedTheme = theme switch
            {
                "Light" => ElementTheme.Light,
                "Dark" => ElementTheme.Dark,
                _ => ElementTheme.Default
            };
            if (((App)Current)._window is MainWindow mw)
                mw.ApplyTitleBarTheme();
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var window = new MainWindow();
        _window = window;
        ApplyTheme(Config.Theme);
        window.Activate();
    }
}
