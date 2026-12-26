using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace InterestCalculatorNative;

public sealed partial class MainWindow : Window
{
    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    private const int GWL_WNDPROC = -4;
    private const uint WM_SYSCOMMAND = 0x0112;
    private const uint WM_NCLBUTTONDBLCLK = 0x00A3;
    private const uint WM_DISPLAYCHANGE = 0x007E;
    private const uint WM_DPICHANGED = 0x02E0;
    private const int SC_SIZE = 0xF000;
    private const int SC_MOVE = 0xF010;
    private const int SC_RESTORE = 0xF120;
    private const int HTCAPTION = 2;
    private const int SW_MAXIMIZE = 3;

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, WndProcDelegate newProc);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtrRaw64(IntPtr hWnd, int nIndex, IntPtr newProc);
    [DllImport("user32.dll")]
    private static extern IntPtr CallWindowProc(IntPtr lpPrevWndFunc, IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint dwFlags);
    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    private IntPtr _hwnd;
    private IntPtr _oldWndProc;
    private WndProcDelegate? _wndProcDelegate;
    private bool _enforcingMaximize;
    private const int MaxVisibleToasts = 3;
    private readonly Queue<(string Message, InfoBarSeverity Severity)> _toastQueue = new();
    private int _toastEpoch;

    public MainWindow()
    {
        InitializeComponent();
        UiMotion.BindInfoBars(FirstRunErrorBar);

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon("Assets/AppIcon.ico");
        RootGrid.ActualThemeChanged += (_, _) => ApplyTitleBarTheme();
        RootGrid.SizeChanged += (_, _) => UpdateToastMargins();
        ApplyTitleBarTheme();

        OtaBannerBar.Closed += (_, _) => OtaBannerBar.Visibility = Visibility.Collapsed;
        var cachedOta = RemoteConfigService.LoadCached();
        ApplyRemoteConfig(cachedOta.Config, cachedOta.IconPath);
        _ = RefreshRemoteConfigAsync();

        // Permanent maximized-only mode on the main application window only
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
        {
            presenter.Maximize();
            presenter.IsMaximizable = false;
            presenter.IsResizable = false;
            presenter.IsMinimizable = true;
        }
        InstallMaximizedOnlyHook();

        App.PrintService.Register(this);
        Closed += (_, _) =>
        {
            RemoveMaximizedOnlyHook();
            App.PrintService.Unregister();
        };

        var envOverride = Environment.GetEnvironmentVariable("INTEREST_CALCULATOR_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(envOverride) || App.Config.SetupCompleted)
        {
            StartWorkspace();
        }
        else
        {
            ShowFirstRunSetup();
        }
    }

    private void InstallMaximizedOnlyHook()
    {
        try
        {
            _hwnd = WindowNative.GetWindowHandle(this);
            if (_hwnd == IntPtr.Zero) return;
            _wndProcDelegate = MainWindowProc;
            _oldWndProc = SetWindowLongPtr64(_hwnd, GWL_WNDPROC, _wndProcDelegate);
        }
        catch { }
    }

    private void RemoveMaximizedOnlyHook()
    {
        try
        {
            if (_hwnd != IntPtr.Zero && _oldWndProc != IntPtr.Zero)
            {
                SetWindowLongPtrRaw64(_hwnd, GWL_WNDPROC, _oldWndProc);
                _oldWndProc = IntPtr.Zero;
            }
        }
        catch { }
    }

    private IntPtr MainWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_NCLBUTTONDBLCLK && wParam.ToInt32() == HTCAPTION)
        {
            // Prevent title-bar double-click from restoring to a smaller window
            return IntPtr.Zero;
        }
        if (msg == WM_SYSCOMMAND)
        {
            var cmd = wParam.ToInt32() & 0xFFF0;
            if (cmd == SC_SIZE || cmd == SC_MOVE)
            {
                // Block manual resize / drag-restore / snap dragging on main window
                return IntPtr.Zero;
            }
            if (cmd == SC_RESTORE)
            {
                if (IsIconic(hWnd))
                {
                    // Restoring from taskbar: always return directly to maximized state
                    ShowWindow(hWnd, SW_MAXIMIZE);
                }
                return IntPtr.Zero;
            }
        }
        if ((msg == WM_DISPLAYCHANGE || msg == WM_DPICHANGED) && !_enforcingMaximize && !IsIconic(hWnd))
        {
            _enforcingMaximize = true;
            try
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    try
                    {
                        if (!IsIconic(hWnd))
                            ShowWindow(hWnd, SW_MAXIMIZE);
                    }
                    finally { _enforcingMaximize = false; }
                });
            }
            catch { _enforcingMaximize = false; }
        }
        return CallWindowProc(_oldWndProc, hWnd, msg, wParam, lParam);
    }

    private void ShowFirstRunSetup()
    {
        WorkspaceHost.Visibility = Visibility.Collapsed;
        FirstRunOverlay.Visibility = Visibility.Visible;
        SetFirstRunFolder(App.Config.DataFolder ?? AppConfig.DefaultDataFolder);
    }

    private void SetFirstRunFolder(string folder)
    {
        FirstRunFolderBox.Text = folder;
        FirstRunFilePreview.Text = $"Data file: {Path.Combine(folder, "interest-calculator-data.json")}";
    }

    private async void BrowseFirstRunFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var folder = await picker.PickSingleFolderAsync();
            if (folder is not null)
            {
                SetFirstRunFolder(folder.Path);
                FirstRunErrorBar.IsOpen = false;
            }
        }
        catch (Exception ex)
        {
            FirstRunErrorBar.Message = ex.Message;
            FirstRunErrorBar.IsOpen = true;
        }
    }

    private void UseDefaultFolder_Click(object sender, RoutedEventArgs e)
    {
        SetFirstRunFolder(AppConfig.DefaultDataFolder);
        FirstRunErrorBar.IsOpen = false;
    }

    private void ConfirmFirstRun_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var chosen = FirstRunFolderBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(chosen))
                throw new InvalidOperationException("Please select a valid folder.");

            Directory.CreateDirectory(chosen);
            App.Config.DataFolder = chosen;
            App.Config.SetupCompleted = true;
            App.Config.Save();

            FirstRunOverlay.Visibility = Visibility.Collapsed;
            WorkspaceHost.Visibility = Visibility.Visible;
            StartWorkspace();
        }
        catch (Exception ex)
        {
            FirstRunErrorBar.Message = "Could not use this folder: " + ex.Message;
            FirstRunErrorBar.IsOpen = true;
        }
    }

    private void StartWorkspace()
    {
        App.InitializeStore();
        UpdateActiveCompanyDisplay();
        NavigateToSection("calculator");
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (SettingsFrame.Content is null)
                SettingsFrame.Navigate(typeof(SettingsPage), null, new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo());
        });
    }

    public async Task RefreshRemoteConfigAsync()
    {
        var updated = await RemoteConfigService.FetchAndCacheAsync();
        if (updated is null) return;
        DispatcherQueue.TryEnqueue(() => ApplyRemoteConfig(updated.Config, updated.IconPath));
    }

    private void ApplyRemoteConfig(RemoteAppConfig cfg, string? iconPath)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(cfg.AppTitle))
            {
                AppTitleBar.Title = cfg.AppTitle.Trim();
                Title = cfg.AppTitle.Trim();
            }
            if (!string.IsNullOrWhiteSpace(cfg.AppSubtitle))
                AppTitleBar.Subtitle = cfg.AppSubtitle.Trim();

            if (RemoteConfigService.TryParseHexColor(cfg.NavBarColorHex, out var navColor))
                TopNavBar.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(navColor);

            if (!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath))
            {
                AppWindow.SetIcon(iconPath);
                AppTitleBar.IconSource = new ImageIconSource
                {
                    ImageSource = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(iconPath))
                };
            }

            if (cfg.BannerEnabled && !string.IsNullOrWhiteSpace(cfg.BannerText))
            {
                OtaBannerBar.Message = cfg.BannerText.Trim();
                OtaBannerBar.Severity = (cfg.BannerSeverity ?? "info").Trim().ToLowerInvariant() switch
                {
                    "success" => InfoBarSeverity.Success,
                    "warning" => InfoBarSeverity.Warning,
                    "error" => InfoBarSeverity.Error,
                    _ => InfoBarSeverity.Informational
                };
                if (!string.IsNullOrWhiteSpace(cfg.BannerLinkUrl)
                    && Uri.TryCreate(cfg.BannerLinkUrl.Trim(), UriKind.Absolute, out var linkUri)
                    && linkUri.Scheme == Uri.UriSchemeHttps)
                {
                    OtaBannerBar.ActionButton = new HyperlinkButton
                    {
                        Content = "Open Link",
                        NavigateUri = linkUri,
                        Padding = new Thickness(6, 2, 6, 2)
                    };
                }
                else
                {
                    OtaBannerBar.ActionButton = null;
                }
                OtaBannerBar.Visibility = Visibility.Visible;
                OtaBannerBar.IsOpen = true;
            }
            else
            {
                OtaBannerBar.IsOpen = false;
                OtaBannerBar.Visibility = Visibility.Collapsed;
            }
        }
        catch { }
    }

    public void ClearToasts()
    {
        _toastEpoch++;
        _toastQueue.Clear();
        ToastHost.Children.Clear();
    }

    public void UpdateActiveCompanyDisplay()
    {
        if (App.Store is null) return;
        NavCompanyNameText.Text = App.Store.ActiveProfile.DisplayName;
    }

    public void ApplyTitleBarTheme()
    {
        try
        {
            var isDark = RootGrid.ActualTheme == ElementTheme.Dark;
            var tb = AppWindow.TitleBar;
            tb.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
            tb.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
            tb.ButtonForegroundColor = isDark
                ? Windows.UI.Color.FromArgb(255, 226, 234, 242)
                : Windows.UI.Color.FromArgb(255, 24, 44, 69);
            tb.ButtonInactiveForegroundColor = isDark
                ? Windows.UI.Color.FromArgb(255, 148, 163, 184)
                : Windows.UI.Color.FromArgb(255, 101, 113, 127);
            tb.ButtonHoverBackgroundColor = isDark
                ? Windows.UI.Color.FromArgb(255, 38, 51, 65)
                : Windows.UI.Color.FromArgb(255, 231, 237, 244);
            tb.ButtonHoverForegroundColor = isDark
                ? Microsoft.UI.Colors.White
                : Windows.UI.Color.FromArgb(255, 24, 44, 69);
            tb.ButtonPressedBackgroundColor = isDark
                ? Windows.UI.Color.FromArgb(255, 48, 78, 109)
                : Windows.UI.Color.FromArgb(255, 214, 221, 229);
        }
        catch { }
    }

    private void UpdateNavVisuals(string activeTag)
    {
        var activeBg = App.ThemeBrush(RootGrid, "AppNavActiveBackgroundBrush");
        var transparent = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);

        NavCalcButton.Background = activeTag == "calculator" ? activeBg : transparent;
        NavRegButton.Background = activeTag == "register" ? activeBg : transparent;
        NavSettingsButton.Background = activeTag == "settings" ? activeBg : transparent;

        NavCalcUnderline.Visibility = activeTag == "calculator" ? Visibility.Visible : Visibility.Collapsed;
        NavRegUnderline.Visibility = activeTag == "register" ? Visibility.Visible : Visibility.Collapsed;
        NavSettingsUnderline.Visibility = activeTag == "settings" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void NavigateToSection(string tag)
    {
        if (App.Store is null) return;
        UpdateNavVisuals(tag);
        UpdateActiveCompanyDisplay();

        if (tag == "settings")
        {
            ClearToasts();
            if (SettingsFrame.Content is null)
                SettingsFrame.Navigate(typeof(SettingsPage), null, new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo());
            else if (SettingsFrame.Content is SettingsPage sp)
                sp.RefreshIfNeeded();
            ContentFrame.Visibility = Visibility.Collapsed;
            SettingsFrame.Visibility = Visibility.Visible;
            return;
        }

        SettingsFrame.Visibility = Visibility.Collapsed;
        ContentFrame.Visibility = Visibility.Visible;
        ClearToasts();

        if (tag == "calculator")
            ContentFrame.Navigate(typeof(CalculatorPage));
        else if (tag == "register")
            ContentFrame.Navigate(typeof(RegisterPage));
    }

    private void NavCalc_Click(object sender, RoutedEventArgs e) => NavigateToSection("calculator");
    private void NavReg_Click(object sender, RoutedEventArgs e) => NavigateToSection("register");
    private void NavSettings_Click(object sender, RoutedEventArgs e) => NavigateToSection("settings");
    private async void SwitchCompanyNav_Click(object sender, RoutedEventArgs e) => await ShowCompanySwitchDialogAsync();

    public void OpenCalculatorForNote(int? noteId)
    {
        SettingsFrame.Visibility = Visibility.Collapsed;
        ContentFrame.Visibility = Visibility.Visible;
        UpdateNavVisuals("calculator");
        UpdateActiveCompanyDisplay();
        ContentFrame.Navigate(typeof(CalculatorPage), noteId);
    }

    public void OpenRegister()
    {
        SettingsFrame.Visibility = Visibility.Collapsed;
        ContentFrame.Visibility = Visibility.Visible;
        UpdateNavVisuals("register");
        UpdateActiveCompanyDisplay();
        ContentFrame.Navigate(typeof(RegisterPage));
    }

    private bool _isSwitchDialogOpen;

    private async void SwitchCompanyAccelerator_Invoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await ShowCompanySwitchDialogAsync();
    }

    public async Task ShowCompanySwitchDialogAsync()
    {
        if (App.Store is null || FirstRunOverlay.Visibility == Visibility.Visible || _isSwitchDialogOpen)
            return;

        _isSwitchDialogOpen = true;
        try
        {
            var companies = App.Store.Data.Companies;
            if (companies.Count == 0) return;

            var list = new ListView
            {
                SelectionMode = ListViewSelectionMode.Single,
                MaxHeight = 300,
                MinWidth = 380
            };
            var selectedIdx = 0;
            for (var i = 0; i < companies.Count; i++)
            {
                var comp = companies[i];
                var isActive = comp.Id == App.Store.ActiveProfile.Id;
                if (isActive) selectedIdx = i;

                var panel = new StackPanel { Spacing = 2, Padding = new Thickness(4, 6, 4, 6) };
                panel.Children.Add(new TextBlock
                {
                    Text = isActive ? $"{comp.DisplayName} (Active)" : comp.DisplayName,
                    FontWeight = isActive ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.SemiBold,
                    FontSize = 14
                });
                var gstPart = string.IsNullOrWhiteSpace(comp.Company.Gst) ? "" : $"GSTIN: {comp.Company.Gst} · ";
                panel.Children.Add(new TextBlock
                {
                    Text = $"{gstPart}{comp.Register.Notes.Count} debit note(s)",
                    FontSize = 12,
                    Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
                });
                list.Items.Add(new ListViewItem { Content = panel, Tag = comp });
            }
            list.SelectedIndex = selectedIdx;

            var dialog = new ContentDialog
            {
                Title = "Switch Company",
                Content = list,
                PrimaryButtonText = "Switch",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = RootGrid.XamlRoot
            };
            var confirmedByKeyOrTap = false;
            list.DoubleTapped += (_, _) => { confirmedByKeyOrTap = true; dialog.Hide(); };
            list.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Windows.System.VirtualKey.Enter && list.SelectedItem is ListViewItem)
                {
                    e.Handled = true;
                    confirmedByKeyOrTap = true;
                    dialog.Hide();
                }
            };
            dialog.Opened += (_, _) => list.Focus(FocusState.Keyboard);

            var result = await dialog.ShowAsync();
            if (result != ContentDialogResult.Primary && !confirmedByKeyOrTap)
                return;
            if (list.SelectedItem is not ListViewItem { Tag: CompanyProfile chosen })
                return;

            if (chosen.Id != App.Store.ActiveProfile.Id)
            {
                App.Store.SwitchCompany(chosen.Id);
                UpdateActiveCompanyDisplay();
                if (SettingsFrame.Visibility == Visibility.Visible && SettingsFrame.Content is SettingsPage sp)
                    sp.RefreshIfNeeded();
                else if (ContentFrame.Content is RegisterPage rp)
                    rp.Refresh();
                else if (ContentFrame.Content is CalculatorPage)
                    ContentFrame.Navigate(typeof(CalculatorPage));
            }
        }
        finally
        {
            _isSwitchDialogOpen = false;
        }
    }

    private void UpdateToastMargins()
    {
        try
        {
            const double baseMarginDip = 20.0;
            if (_hwnd == IntPtr.Zero)
            {
                ToastHost.Margin = new Thickness(baseMarginDip, 0, baseMarginDip, baseMarginDip);
                return;
            }
            var scale = RootGrid.XamlRoot?.RasterizationScale ?? 1.0;
            if (scale <= 0) scale = 1.0;

            if (!GetClientRect(_hwnd, out var clientRect)) return;
            var origin = new POINT { X = 0, Y = 0 };
            if (!ClientToScreen(_hwnd, ref origin)) return;
            var mon = MonitorFromWindow(_hwnd, MONITOR_DEFAULTTONEAREST);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(mon, ref mi)) return;

            // Keep a fixed 20 DIP margin from the client area edges, and compensate only if the
            // client area itself ever extends past the monitor work area (taskbar boundary).
            var clientBottom = origin.Y + clientRect.Bottom;
            var clientRight = origin.X + clientRect.Right;
            var extraBottomDip = Math.Max(0.0, (clientBottom - mi.rcWork.Bottom) / scale);
            var extraRightDip = Math.Max(0.0, (clientRight - mi.rcWork.Right) / scale);
            ToastHost.Margin = new Thickness(baseMarginDip, 0, baseMarginDip + extraRightDip, baseMarginDip + extraBottomDip);
        }
        catch { }
    }

    public void ShowToast(string message, InfoBarSeverity severity = InfoBarSeverity.Informational)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        UpdateToastMargins();

        if (ToastHost.Children.Count >= MaxVisibleToasts)
        {
            _toastQueue.Enqueue((message, severity));
            return;
        }

        PresentToast(message, severity);
    }

    private void PresentToast(string message, InfoBarSeverity severity)
    {
        var epoch = _toastEpoch;

        var isDark = RootGrid.ActualTheme == ElementTheme.Dark;
        var (bgColor, borderColor) = severity switch
        {
            InfoBarSeverity.Success => isDark
                ? (Windows.UI.Color.FromArgb(255, 24, 41, 30), Windows.UI.Color.FromArgb(255, 46, 92, 62))
                : (Windows.UI.Color.FromArgb(255, 232, 245, 233), Windows.UI.Color.FromArgb(255, 165, 214, 167)),
            InfoBarSeverity.Warning => isDark
                ? (Windows.UI.Color.FromArgb(255, 43, 36, 20), Windows.UI.Color.FromArgb(255, 94, 75, 30))
                : (Windows.UI.Color.FromArgb(255, 255, 248, 225), Windows.UI.Color.FromArgb(255, 255, 224, 130)),
            InfoBarSeverity.Error => isDark
                ? (Windows.UI.Color.FromArgb(255, 46, 25, 27), Windows.UI.Color.FromArgb(255, 110, 44, 50))
                : (Windows.UI.Color.FromArgb(255, 255, 235, 238), Windows.UI.Color.FromArgb(255, 239, 154, 154)),
            _ => isDark
                ? (Windows.UI.Color.FromArgb(255, 39, 39, 42), Windows.UI.Color.FromArgb(255, 63, 63, 70))
                : (Windows.UI.Color.FromArgb(255, 255, 255, 255), Windows.UI.Color.FromArgb(255, 208, 213, 219))
        };

        var transform = new Microsoft.UI.Xaml.Media.TranslateTransform { X = 460 };
        var toast = new InfoBar
        {
            Message = message,
            Severity = severity,
            IsOpen = true,
            IsClosable = false,
            IsTabStop = false,
            IsHitTestVisible = false,
            CornerRadius = new CornerRadius(12),
            MinWidth = 280,
            MaxWidth = 440,
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(bgColor),
            BorderBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(borderColor),
            BorderThickness = new Thickness(1),
            RenderTransform = transform,
            Opacity = 0,
            Shadow = new Microsoft.UI.Xaml.Media.ThemeShadow(),
            Translation = new System.Numerics.Vector3(0, 0, 16)
        };

        ToastHost.Children.Add(toast);

        var easeIn = new Microsoft.UI.Xaml.Media.Animation.CubicEase { EasingMode = Microsoft.UI.Xaml.Media.Animation.EasingMode.EaseOut };
        var slideIn = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
        {
            From = 460,
            To = 0,
            Duration = TimeSpan.FromMilliseconds(240),
            EasingFunction = easeIn
        };
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(slideIn, transform);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(slideIn, "X");

        var fadeIn = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
        {
            From = 0,
            To = 1,
            Duration = TimeSpan.FromMilliseconds(180)
        };
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(fadeIn, toast);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(fadeIn, "Opacity");

        var inSb = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
        inSb.Children.Add(slideIn);
        inSb.Children.Add(fadeIn);
        inSb.Begin();

        var isDismissing = false;
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(3);
        timer.IsRepeating = false;

        void DismissToast()
        {
            if (isDismissing) return;
            isDismissing = true;
            timer.Stop();

            var easeOut = new Microsoft.UI.Xaml.Media.Animation.CubicEase { EasingMode = Microsoft.UI.Xaml.Media.Animation.EasingMode.EaseIn };
            var slideOut = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
            {
                To = 460,
                Duration = TimeSpan.FromMilliseconds(220),
                EasingFunction = easeOut
            };
            Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(slideOut, transform);
            Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(slideOut, "X");

            var fadeOut = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
            {
                To = 0,
                Duration = TimeSpan.FromMilliseconds(180)
            };
            Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(fadeOut, toast);
            Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(fadeOut, "Opacity");

            var outSb = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
            outSb.Children.Add(slideOut);
            outSb.Children.Add(fadeOut);
            outSb.Completed += (_, _) =>
            {
                ToastHost.Children.Remove(toast);
                if (epoch == _toastEpoch && _toastQueue.Count > 0 && ToastHost.Children.Count < MaxVisibleToasts)
                {
                    var next = _toastQueue.Dequeue();
                    PresentToast(next.Message, next.Severity);
                }
            };
            outSb.Begin();
        }

        timer.Tick += (_, _) =>
        {
            if (epoch != _toastEpoch) { timer.Stop(); return; }
            DismissToast();
        };
        toast.Closing += (_, args) =>
        {
            if (!isDismissing)
            {
                args.Cancel = true;
                DismissToast();
            }
        };
        timer.Start();
    }

    public async Task<ContentDialogResult> ShowModalDialogAsync(ContentDialog dialog)
    {
        UiMotion.SetBackgroundStageDimmed(WorkspaceHost, true);
        try
        {
            return await dialog.ShowAsync();
        }
        finally
        {
            UiMotion.SetBackgroundStageDimmed(WorkspaceHost, false);
        }
    }
}
