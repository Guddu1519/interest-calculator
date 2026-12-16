using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace InterestCalculatorNative;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        UiMotion.BindInfoBars(FirstRunErrorBar);

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon("Assets/AppIcon.ico");

        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
            presenter.Maximize();

        App.PrintService.Register(this);
        Closed += (_, _) => App.PrintService.Unregister();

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

    private void ShowFirstRunSetup()
    {
        NavView.Visibility = Visibility.Collapsed;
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
            NavView.Visibility = Visibility.Visible;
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
        NavView.SelectedItem = NavView.MenuItems[0];
        ContentFrame.Navigate(typeof(CalculatorPage));
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (SettingsFrame.Content is null)
                SettingsFrame.Navigate(typeof(SettingsPage), null, new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo());
        });
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (App.Store is null) return;

        if (args.IsSettingsSelected)
        {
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

        if (args.SelectedItem is NavigationViewItem item)
        {
            switch (item.Tag?.ToString())
            {
                case "calculator":
                    ContentFrame.Navigate(typeof(CalculatorPage));
                    break;
                case "register":
                    ContentFrame.Navigate(typeof(RegisterPage));
                    break;
            }
        }
    }

    public void OpenCalculatorForNote(int? noteId)
    {
        SettingsFrame.Visibility = Visibility.Collapsed;
        ContentFrame.Visibility = Visibility.Visible;
        NavView.SelectedItem = NavView.MenuItems[0];
        ContentFrame.Navigate(typeof(CalculatorPage), noteId);
    }

    public void OpenRegister()
    {
        SettingsFrame.Visibility = Visibility.Collapsed;
        ContentFrame.Visibility = Visibility.Visible;
        NavView.SelectedItem = NavView.MenuItems[1];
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

    public async Task<ContentDialogResult> ShowModalDialogAsync(ContentDialog dialog)
    {
        UiMotion.SetBackgroundStageDimmed(NavView, true);
        try
        {
            return await dialog.ShowAsync();
        }
        finally
        {
            UiMotion.SetBackgroundStageDimmed(NavView, false);
        }
    }
}
