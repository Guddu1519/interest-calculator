using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace InterestCalculatorNative;

public sealed partial class SettingsPage : Page
{
    private sealed record BankEditors(
        ComboBox BankBox,
        Microsoft.UI.Xaml.Controls.Image LogoPreview,
        TextBox CustomNameBox,
        TextBox AccountBox,
        TextBox IfscBox,
        TextBox BeneficiaryBox,
        TextBox BranchBox,
        TextBox AccountTypeBox,
        CheckBox SelectedCheckBox,
        Button RemoveButton,
        Border Container);
    private readonly List<BankEditors> _bankEditors = [];
    private string _logoDraft = "";
    private string _signatureDraft = "";
    private bool _loadingCompanies;
    private bool _isEditingCompany;
    private int _loadedVersion = -1;
    private string _loadedPath = "";

    private DataStore Store => App.Store ?? throw new InvalidOperationException("DataStore is not initialized.");

    public SettingsPage()
    {
        InitializeComponent();
        CompanyStateBox.Items.Add("Select STATE");
        foreach (var st in IndianStates.All28States)
            CompanyStateBox.Items.Add(st);
        CompanyStateBox.SelectedIndex = 0;
        CompanyStateBox.SelectionChanged += (_, _) =>
        {
            if (CompanyStateBox.SelectedItem is IndianStateInfo st)
                CompanyStateCodeBox.Text = st.Code;
        };
        UiMotion.BindInfoBars(DataFolderStatusBar, CompanyStatusBar, BackupStatusBar, DeletedStatusBar, UpdateStatusBar);
        GstinValidator.AttachLiveValidation(CompanyGstBox, allowEmpty: true);
        ActualThemeChanged += (_, _) => { LoadThemeSelection(); SelectSettingsCategory(_currentCategory); };
    }

    private string _currentCategory = "company";

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        RefreshAll();
    }

    public void RefreshIfNeeded()
    {
        if (_loadedVersion == Store.Version && _loadedPath == Store.FilePath)
            return;
        RefreshAll();
    }

    private void SettingsCat_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        SelectSettingsCategory(tag);
    }

    private void SelectSettingsCategory(string tag)
    {
        _currentCategory = tag;
        PanelCompany.Visibility = tag == "company" ? Visibility.Visible : Visibility.Collapsed;
        PanelBanks.Visibility = tag == "banks" ? Visibility.Visible : Visibility.Collapsed;
        PanelCustomers.Visibility = tag == "customers" ? Visibility.Visible : Visibility.Collapsed;
        PanelPrint.Visibility = tag == "print" ? Visibility.Visible : Visibility.Collapsed;
        PanelAppearance.Visibility = tag == "appearance" ? Visibility.Visible : Visibility.Collapsed;
        PanelStorage.Visibility = tag == "storage" ? Visibility.Visible : Visibility.Collapsed;
        PanelTrash.Visibility = tag == "trash" ? Visibility.Visible : Visibility.Collapsed;
        PanelAbout.Visibility = tag == "about" ? Visibility.Visible : Visibility.Collapsed;

        var activeBg = App.ThemeBrush(this, "AppTableHeaderBrush");
        var activeFg = App.ThemeBrush(this, "AppleAccentTextBrush");
        var primaryFg = App.ThemeBrush(this, "AppPrimaryTextBrush");
        var mutedFg = App.ThemeBrush(this, "AppSecondaryTextBrush");
        var transparent = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);

        var buttons = new (Button Btn, string Key)[]
        {
            (CatCompanyBtn, "company"),
            (CatBanksBtn, "banks"),
            (CatCustomersBtn, "customers"),
            (CatPrintBtn, "print"),
            (CatAppearanceBtn, "appearance"),
            (CatStorageBtn, "storage"),
            (CatTrashBtn, "trash"),
            (CatAboutBtn, "about")
        };

        foreach (var (b, key) in buttons)
        {
            var isSelected = key == tag;
            b.Background = isSelected ? activeBg : transparent;
            if (b.Content is StackPanel sp && sp.Children.Count >= 2)
            {
                if (sp.Children[0] is FontIcon icon) icon.Foreground = isSelected ? activeFg : mutedFg;
                if (sp.Children[1] is TextBlock tb)
                {
                    tb.Foreground = isSelected ? activeFg : primaryFg;
                    tb.FontWeight = isSelected ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Medium;
                }
            }
        }
    }

    private void RefreshAll()
    {
        var ver = typeof(App).Assembly.GetName().Version;
        AboutVersionText.Text = ver is not null ? $"Interest Calculator v{ver.Major}.{ver.Minor}.{ver.Build}" : "Interest Calculator";
        SettingsDataPath.Text = Store.FilePath;
        LoadThemeSelection();
        RefreshCompanyList();
        ShowCompany();
        RenderCustomers();
        RenderDeleted();
        _loadedVersion = Store.Version;
        _loadedPath = Store.FilePath;
    }

    private void RefreshCompanyList()
    {
        _loadingCompanies = true;
        ActiveCompanyBox.ItemsSource = null;
        ActiveCompanyBox.DisplayMemberPath = "DisplayName";
        ActiveCompanyBox.ItemsSource = Store.Data.Companies;
        ActiveCompanyBox.SelectedItem = Store.ActiveProfile;
        DeleteCompanyButton.IsEnabled = Store.Data.Companies.Count > 1;
        _loadingCompanies = false;
    }

    private void ActiveCompanyBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingCompanies || ActiveCompanyBox.SelectedItem is not CompanyProfile profile) return;
        if (profile.Id == Store.ActiveProfile.Id) return;

        Store.SwitchCompany(profile.Id);
        ShowCompany();
        RenderCustomers();
        RenderDeleted();
        DeleteCompanyButton.IsEnabled = Store.Data.Companies.Count > 1;
        CompanyStatusBar.Message = $"Switched active company to {profile.DisplayName}.";
        CompanyStatusBar.Severity = InfoBarSeverity.Informational;
        CompanyStatusBar.IsOpen = true;
    }

    private async void AddCompanyClicked(object sender, RoutedEventArgs e)
    {
        var nameBox = new TextBox { Header = "New company name", PlaceholderText = "e.g. ABC Enterprises" };
        var dialog = new ContentDialog
        {
            Title = "Add New Company",
            Content = nameBox,
            PrimaryButtonText = "Create",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await App.MainAppWindow.ShowModalDialogAsync(dialog) != ContentDialogResult.Primary) return;

        var name = string.IsNullOrWhiteSpace(nameBox.Text) ? "New Company" : nameBox.Text.Trim();
        var created = Store.AddCompany(name);
        RefreshCompanyList();
        ShowCompany();
        SetCompanyEditMode(true);
        RenderDeleted();
        CompanyStatusBar.Message = $"Created and switched to {created.DisplayName}. Fill in its details and click Save Company Settings.";
        CompanyStatusBar.Severity = InfoBarSeverity.Success;
        CompanyStatusBar.IsOpen = true;
    }

    private async void DeleteCompanyClicked(object sender, RoutedEventArgs e)
    {
        if (Store.Data.Companies.Count <= 1) return;
        var current = Store.ActiveProfile;
        var dialog = new ContentDialog
        {
            Title = "Delete company profile?",
            Content = $"Remove \"{current.DisplayName}\" and its {current.Register.Notes.Count} saved debit note(s)? This cannot be undone.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await App.MainAppWindow.ShowModalDialogAsync(dialog) != ContentDialogResult.Primary) return;

        try
        {
            Store.DeleteCompany(current.Id);
            RefreshCompanyList();
            ShowCompany();
            RenderDeleted();
            CompanyStatusBar.Message = $"Deleted {current.DisplayName}. Switched to {Store.ActiveProfile.DisplayName}.";
            CompanyStatusBar.Severity = InfoBarSeverity.Informational;
            CompanyStatusBar.IsOpen = true;
        }
        catch (Exception ex)
        {
            CompanyStatusBar.Message = ex.Message;
            CompanyStatusBar.Severity = InfoBarSeverity.Error;
            CompanyStatusBar.IsOpen = true;
        }
    }

    private void LoadThemeSelection()
    {
        var activeBg = App.ThemeBrush(this, "AppSegSelectedBgBrush");
        var transparent = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var activeFg = App.ThemeBrush(this, "AppSegSelectedFgBrush");
        var inactiveFg = App.ThemeBrush(this, "AppSegUnselectedFgBrush");

        foreach (var btn in new[] { ThemeSystemBtn, ThemeLightBtn, ThemeDarkBtn })
        {
            var isSelected = (btn.Tag?.ToString() ?? "System") == App.Config.Theme;
            btn.Background = isSelected ? activeBg : transparent;
            btn.Foreground = isSelected ? activeFg : inactiveFg;
        }
    }

    private void ThemeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var theme = btn.Tag?.ToString() ?? "System";
        App.Config.Theme = theme;
        App.Config.Save();
        App.ApplyTheme(theme);
        LoadThemeSelection();
    }

    private void OpenDataFolderClicked(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("explorer.exe", Store.Folder) { UseShellExecute = true });
    }

    private async void ChangeDataFolderClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
            var folder = await picker.PickSingleFolderAsync();
            if (folder is null) return;

            var dialog = new ContentDialog
            {
                Title = "Move existing data?",
                Content = $"Switch data folder to:\n{folder.Path}\n\nDo you want to copy your existing debit notes and company settings to the new folder?",
                PrimaryButtonText = "Copy & Switch",
                SecondaryButtonText = "Switch Without Copying",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = XamlRoot
            };

            var choice = await App.MainAppWindow.ShowModalDialogAsync(dialog);
            if (choice == ContentDialogResult.None) return;

            Store.ChangeFolder(folder.Path, copyExistingData: choice == ContentDialogResult.Primary);
            SettingsDataPath.Text = Store.FilePath;
            ShowCompany();
            RenderDeleted();

            DataFolderStatusBar.Message = $"Data folder updated to {Store.Folder}";
            DataFolderStatusBar.Severity = InfoBarSeverity.Success;
            DataFolderStatusBar.IsOpen = true;
        }
        catch (Exception ex)
        {
            DataFolderStatusBar.Message = ex.Message;
            DataFolderStatusBar.Severity = InfoBarSeverity.Error;
            DataFolderStatusBar.IsOpen = true;
        }
    }

    private void ShowCompany()
    {
        var c = Store.Data.Company;
        CompanyNameBox.Text = c.Name;
        CompanyAddressBox.Text = c.Address;
        CompanyGstBox.Text = c.Gst;
        var matchedCoState = IndianStates.FindByNameOrCode(!string.IsNullOrWhiteSpace(c.StateName) ? c.StateName : c.StateCode);
        if (matchedCoState is not null)
            CompanyStateBox.SelectedItem = matchedCoState;
        else
            CompanyStateBox.SelectedIndex = 0;
        CompanyStateCodeBox.Text = !string.IsNullOrWhiteSpace(c.StateCode) ? c.StateCode : (matchedCoState?.Code ?? "");
        CompanyMobileBox.Text = c.Mobile;
        CompanyEmailBox.Text = c.Email;
        VoucherPrefixBox.Text = string.IsNullOrWhiteSpace(c.VoucherPrefix) ? "PDN/" : c.VoucherPrefix;
        CompanyHsnBox.Text = c.HsnCode;
        SignatoryNameBox.Text = c.SignatoryName;
        SignatoryDesignationBox.Text = string.IsNullOrWhiteSpace(c.SignatoryDesignation) ? "Authorised Signatory" : c.SignatoryDesignation;
        PrintBankDetailsCheckBox.IsChecked = c.PrintBankDetails;
        PrintSignatureCheckBox.IsChecked = c.PrintSignatureImage;
        IncludeAckCheckBox.IsChecked = c.IncludeCustomerAcknowledgement;
        UseFyResetCheckBox.IsChecked = c.UseFinancialYearReset;
        LetterheadModeCheckBox.IsChecked = c.LetterheadMode;
        LetterheadTopBox.Text = c.LetterheadTopMm.ToString(System.Globalization.CultureInfo.InvariantCulture);
        LetterheadBottomBox.Text = c.LetterheadBottomMm.ToString(System.Globalization.CultureInfo.InvariantCulture);
        LetterheadLeftBox.Text = c.LetterheadLeftMm.ToString(System.Globalization.CultureInfo.InvariantCulture);
        LetterheadRightBox.Text = c.LetterheadRightMm.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _logoDraft = c.Logo;
        _signatureDraft = c.SignatureImage;
        ShowDataUrlPreview(_logoDraft, CompanyLogoPreview);
        ShowDataUrlPreview(_signatureDraft, CompanySignaturePreview);

        BankAccountRows.Children.Clear();
        _bankEditors.Clear();
        foreach (var bank in c.BankAccounts.Take(3))
            AddBankRow(bank);
        UiMotion.SyncNonEmptyVisibility(BankAccountRows);
        EmptyBanksText.Visibility = BankAccountRows.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SetCompanyEditMode(false);
    }

    private void SetCompanyEditMode(bool editing)
    {
        _isEditingCompany = editing;

        // Read-only TextBoxes preserve full crisp text contrast (no disabled opacity fade!) while blocking edits
        foreach (var box in new[]
        {
            CompanyNameBox, CompanyAddressBox, CompanyGstBox, CompanyStateCodeBox,
            CompanyMobileBox, CompanyEmailBox, VoucherPrefixBox, CompanyHsnBox,
            SignatoryNameBox, SignatoryDesignationBox,
            LetterheadTopBox, LetterheadBottomBox, LetterheadLeftBox, LetterheadRightBox
        })
        {
            box.IsEnabled = true;
            box.IsReadOnly = !editing;
        }

        // Preserve readable contrast on State ComboBox and saved Print/Document CheckBoxes without allowing edits
        CompanyStateBox.IsEnabled = true;
        CompanyStateBox.IsHitTestVisible = editing;
        CompanyStateBox.IsTabStop = editing;

        foreach (var chk in new[]
        {
            PrintBankDetailsCheckBox, PrintSignatureCheckBox, IncludeAckCheckBox,
            UseFyResetCheckBox, LetterheadModeCheckBox
        })
        {
            chk.IsEnabled = true;
            chk.IsHitTestVisible = editing;
            chk.IsTabStop = editing;
        }

        // Genuinely unavailable action buttons stay disabled when not editing
        ChooseLogoButton.IsEnabled = editing;
        RemoveLogoButton.IsEnabled = editing;
        ChooseSignatureButton.IsEnabled = editing;
        RemoveSignatureButton.IsEnabled = editing;

        foreach (var b in _bankEditors)
        {
            b.BankBox.IsEnabled = true;
            b.BankBox.IsHitTestVisible = editing;
            b.BankBox.IsTabStop = editing;
            foreach (var box in new[] { b.CustomNameBox, b.AccountBox, b.IfscBox, b.BeneficiaryBox, b.BranchBox, b.AccountTypeBox })
            {
                box.IsEnabled = true;
                box.IsReadOnly = !editing;
            }
            b.SelectedCheckBox.IsEnabled = true;
            b.SelectedCheckBox.IsHitTestVisible = editing;
            b.SelectedCheckBox.IsTabStop = editing;
            b.RemoveButton.IsEnabled = editing;
        }

        UpdateAddBankButtonState();
        EditCompanyButton.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        SaveCompanyButton.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        CancelCompanyEditButton.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        EditBanksButton.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        SaveBanksButton.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
    }

    private void EditCompanyClicked(object sender, RoutedEventArgs e)
    {
        SetCompanyEditMode(true);
        CompanyNameBox.Focus(FocusState.Programmatic);
    }

    private void OpenLayoutDesignerClicked(object sender, RoutedEventArgs e)
    {
        var win = new PrintLayoutDesignerWindow(Store);
        win.Activate();
    }

    private void CancelCompanyEditClicked(object sender, RoutedEventArgs e)
    {
        CompanyStatusBar.IsOpen = false;
        ShowCompany();
    }

    private void UpdateAddBankButtonState()
    {
        AddBankButton.IsEnabled = _isEditingCompany && _bankEditors.Count < 3;
    }

    private void AddBankAccountClicked(object sender, RoutedEventArgs e)
    {
        if (!_isEditingCompany || _bankEditors.Count >= 3) return;
        AddBankRow(new BankAccountData { BankName = "State Bank of India", BeneficiaryName = CompanyNameBox.Text.Trim(), IsSelected = true });
        SetCompanyEditMode(true);
    }

    private void AddBankRow(BankAccountData bank)
    {
        var bankName = bank.BankName;
        var accountNumber = bank.AccountNumber;
        var ifscCode = bank.IfscCode;
        var border = new Border
        {
            Style = (Style)Application.Current.Resources["SubtleCardStyle"],
            Padding = new Thickness(12)
        };

        var outerStack = new StackPanel { Spacing = 8 };
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var logo = new Microsoft.UI.Xaml.Controls.Image
        {
            Width = 36,
            Height = 36,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 2, 0),
            Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform
        };

        var bankBox = new ComboBox
        {
            Header = "Select Bank",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            IsTextSearchEnabled = true
        };
        var bankItems = new List<ComboBoxItem>(IndianBanks.All.Count);

        // Enable reliable keyboard type-to-search both when closed AND when popup is open
        var searchBuf = "";
        var searchLastKey = DateTime.MinValue;
        void SelectBankByQuery(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return;
            var q = query.Trim();
            var matchIdx = -1;
            for (var i = 0; i < IndianBanks.All.Count; i++)
            {
                if (IndianBanks.All[i].Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                {
                    matchIdx = i;
                    break;
                }
            }
            if (matchIdx < 0)
            {
                for (var i = 0; i < IndianBanks.All.Count; i++)
                {
                    if (IndianBanks.All[i].Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        IndianBanks.All[i].Code.Equals(q, StringComparison.OrdinalIgnoreCase))
                    {
                        matchIdx = i;
                        break;
                    }
                }
            }
            if (matchIdx >= 0)
            {
                bankBox.SelectedIndex = matchIdx;
                var target = bankItems[matchIdx];
                target.StartBringIntoView();
                if (bankBox.IsDropDownOpen)
                    target.Focus(FocusState.Keyboard);
            }
        }

        void HandleBankTypeKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args)
        {
            var k = args.Key;
            if (k == Windows.System.VirtualKey.Back && searchBuf.Length > 0)
            {
                searchBuf = searchBuf[..^1];
                searchLastKey = DateTime.UtcNow;
                if (searchBuf.Length > 0) SelectBankByQuery(searchBuf);
                args.Handled = true;
                return;
            }
            if (k is Windows.System.VirtualKey.Up or Windows.System.VirtualKey.Down
                or Windows.System.VirtualKey.Home or Windows.System.VirtualKey.End
                or Windows.System.VirtualKey.PageUp or Windows.System.VirtualKey.PageDown)
            {
                searchBuf = "";
                return;
            }
            if (k == Windows.System.VirtualKey.Escape)
            {
                searchBuf = "";
                return;
            }
            if (k == Windows.System.VirtualKey.Enter)
            {
                searchBuf = "";
                return;
            }
            char? ch = k switch
            {
                >= Windows.System.VirtualKey.A and <= Windows.System.VirtualKey.Z => (char)('A' + (k - Windows.System.VirtualKey.A)),
                >= Windows.System.VirtualKey.Number0 and <= Windows.System.VirtualKey.Number9 => (char)('0' + (k - Windows.System.VirtualKey.Number0)),
                Windows.System.VirtualKey.Space when searchBuf.Length > 0 => ' ',
                _ => null
            };
            if (ch is null) return;
            if ((DateTime.UtcNow - searchLastKey).TotalMilliseconds > 700)
                searchBuf = "";
            searchLastKey = DateTime.UtcNow;

            var typed = ch.Value;
            // Standard Windows ComboBox cycling: pressing the same letter repeatedly (e.g. A, A, A)
            // cycles through every bank starting with that letter instead of searching "AAA".
            if (searchBuf.Length == 1 && char.ToUpperInvariant(searchBuf[0]) == char.ToUpperInvariant(typed))
            {
                var letter = typed.ToString();
                var start = bankBox.SelectedIndex;
                var nextIdx = -1;
                for (var offset = 1; offset <= IndianBanks.All.Count; offset++)
                {
                    var idx = (start + offset) % IndianBanks.All.Count;
                    if (IndianBanks.All[idx].Name.StartsWith(letter, StringComparison.OrdinalIgnoreCase))
                    {
                        nextIdx = idx;
                        break;
                    }
                }
                if (nextIdx >= 0)
                {
                    bankBox.SelectedIndex = nextIdx;
                    var target = bankItems[nextIdx];
                    target.StartBringIntoView();
                    if (bankBox.IsDropDownOpen)
                        target.Focus(FocusState.Keyboard);
                }
                args.Handled = true;
                return;
            }

            searchBuf += typed;
            SelectBankByQuery(searchBuf);
            args.Handled = true;
        }

        bankBox.PreviewKeyDown += HandleBankTypeKey;
        bankBox.DropDownOpened += (_, _) => searchBuf = "";

        foreach (var b in IndianBanks.All)
        {
            var item = new ComboBoxItem { Content = b.Name, Tag = b.Name };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(item, b.Name);
            item.PreviewKeyDown += HandleBankTypeKey;
            bankItems.Add(item);
            bankBox.Items.Add(item);
        }

        var iconsPopulated = false;
        bankBox.DropDownOpened += (_, _) =>
        {
            if (iconsPopulated) return;
            iconsPopulated = true;
            for (var idx = 0; idx < bankBox.Items.Count; idx++)
            {
                if (bankBox.Items[idx] is ComboBoxItem item && item.Tag is string bName && IndianBanks.HasLogo(bName))
                {
                    var itemStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                    itemStack.Children.Add(new Microsoft.UI.Xaml.Controls.Image
                    {
                        Source = IndianBanks.CreateLogoBitmapImage(bName, 24),
                        Width = 20,
                        Height = 20,
                        Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform
                    });
                    itemStack.Children.Add(new TextBlock { Text = bName, VerticalAlignment = VerticalAlignment.Center });
                    item.Content = itemStack;
                }
            }
        };

        var selectedIdx = IndianBanks.All.Count - 1;
        var isCustomInitial = !string.IsNullOrWhiteSpace(bankName);
        for (var i = 0; i < IndianBanks.All.Count - 1; i++)
        {
            if (IndianBanks.All[i].Name.Equals(bankName, StringComparison.OrdinalIgnoreCase))
            {
                selectedIdx = i;
                isCustomInitial = false;
                break;
            }
        }
        if (string.IsNullOrWhiteSpace(bankName))
        {
            selectedIdx = 0;
            isCustomInitial = false;
        }
        bankBox.SelectedIndex = selectedIdx;

        var customNameBox = new TextBox
        {
            Header = "Custom Bank Name",
            PlaceholderText = "Enter bank name (e.g. XYZ Co-op Bank)",
            Text = isCustomInitial ? bankName : "",
            Visibility = isCustomInitial || selectedIdx == IndianBanks.All.Count - 1 ? Visibility.Visible : Visibility.Collapsed
        };

        void SyncLogoAndCustom()
        {
            var selectedName = (bankBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
            var isOther = selectedName == "Other Bank";
            customNameBox.Visibility = isOther ? Visibility.Visible : Visibility.Collapsed;
            if (!isOther && IndianBanks.HasLogo(selectedName))
            {
                logo.Source = IndianBanks.CreateLogoBitmapImage(selectedName, 48);
                logo.Visibility = Visibility.Visible;
            }
            else
            {
                logo.Source = null;
                logo.Visibility = Visibility.Collapsed;
            }
        }

        SyncLogoAndCustom();
        bankBox.SelectionChanged += (_, _) => SyncLogoAndCustom();

        var accBox = new TextBox { Header = "Account Number", Text = accountNumber, PlaceholderText = "Enter account number" };
        accBox.BeforeTextChanging += (_, args) =>
        {
            args.Cancel = args.NewText.Any(ch => !char.IsLetterOrDigit(ch));
        };

        var ifscBox = new TextBox { Header = "IFSC Code", Text = ifscCode, PlaceholderText = "e.g. SBIN0001234", MaxLength = 11 };
        ifscBox.CharacterCasing = CharacterCasing.Upper;

        var removeBtn = new Button
        {
            Content = new SymbolIcon(Symbol.Delete),
            VerticalAlignment = VerticalAlignment.Bottom,
            CornerRadius = UiMotion.ConcentricRadius(7, 0, 12, 4),
            Padding = new Thickness(8, 7, 8, 7)
        };
        ToolTipService.SetToolTip(removeBtn, "Remove bank account");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(removeBtn, "Remove bank account");

        Grid.SetColumn(logo, 0);
        Grid.SetColumn(bankBox, 1);
        Grid.SetColumn(accBox, 2);
        Grid.SetColumn(ifscBox, 3);
        Grid.SetColumn(removeBtn, 4);

        grid.Children.Add(logo);
        grid.Children.Add(bankBox);
        grid.Children.Add(accBox);
        grid.Children.Add(ifscBox);
        grid.Children.Add(removeBtn);

        var beneficiaryBox = new TextBox { Header = "Account Holder / Beneficiary", Text = bank.BeneficiaryName, PlaceholderText = "Beneficiary name" };
        var branchBox = new TextBox { Header = "Branch (optional)", Text = bank.Branch, PlaceholderText = "Branch name" };
        var typeBox = new TextBox { Header = "Account Type (optional)", Text = bank.AccountType, PlaceholderText = "Current / CC / OD" };
        var selectedCheck = new CheckBox { Content = "Include on documents", IsChecked = bank.IsSelected, VerticalAlignment = VerticalAlignment.Bottom };

        var metaGrid = new Grid { ColumnSpacing = 10 };
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(beneficiaryBox, 0);
        Grid.SetColumn(branchBox, 1);
        Grid.SetColumn(typeBox, 2);
        Grid.SetColumn(selectedCheck, 3);
        metaGrid.Children.Add(beneficiaryBox);
        metaGrid.Children.Add(branchBox);
        metaGrid.Children.Add(typeBox);
        metaGrid.Children.Add(selectedCheck);

        outerStack.Children.Add(grid);
        outerStack.Children.Add(metaGrid);
        outerStack.Children.Add(customNameBox);
        border.Child = outerStack;

        var editor = new BankEditors(bankBox, logo, customNameBox, accBox, ifscBox, beneficiaryBox, branchBox, typeBox, selectedCheck, removeBtn, border);
        removeBtn.Click += (_, _) =>
        {
            _bankEditors.Remove(editor);
            BankAccountRows.Children.Remove(border);
            UiMotion.SyncNonEmptyVisibility(BankAccountRows);
            EmptyBanksText.Visibility = BankAccountRows.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateAddBankButtonState();
        };

        _bankEditors.Add(editor);
        BankAccountRows.Children.Add(border);
        UiMotion.SyncNonEmptyVisibility(BankAccountRows);
        EmptyBanksText.Visibility = BankAccountRows.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void ShowDataUrlPreview(string dataUrl, Microsoft.UI.Xaml.Controls.Image target)
    {
        try
        {
            if (string.IsNullOrEmpty(dataUrl))
            {
                target.Source = null;
                target.Visibility = Visibility.Collapsed;
                return;
            }
            var comma = dataUrl.IndexOf(',');
            var bytes = Convert.FromBase64String(dataUrl[(comma + 1)..]);
            using var ms = new MemoryStream(bytes);
            var image = new BitmapImage();
            image.SetSource(ms.AsRandomAccessStream());
            target.Source = image;
            target.Visibility = Visibility.Visible;
        }
        catch
        {
            target.Source = null;
            target.Visibility = Visibility.Collapsed;
        }
    }

    private async void SaveCompanyClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var gstText = CompanyGstBox.Text.Trim();
            if (!string.IsNullOrWhiteSpace(gstText))
            {
                var gstCheck = GstinValidator.ValidateForSave(gstText, allowEmpty: true);
                if (gstCheck.State == GstinValidationState.Invalid)
                {
                    FieldValidation.MarkInvalid(CompanyGstBox, () => GstinValidator.ValidateForSave(CompanyGstBox.Text, allowEmpty: true).State != GstinValidationState.Invalid);
                    FieldValidation.FocusFirst(CompanyGstBox);
                    throw new InvalidOperationException($"Invalid: GSTIN ({gstCheck.ErrorMessage})");
                }
                CompanyGstBox.Text = gstCheck.Normalized;
            }
            else
            {
                FieldValidation.Clear(CompanyGstBox);
            }

            var banks = _bankEditors
                .Select(b =>
                {
                    var selected = (b.BankBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
                    var finalName = selected == "Other Bank" ? b.CustomNameBox.Text.Trim() : selected;
                    return new BankAccountData
                    {
                        BankName = finalName,
                        AccountNumber = b.AccountBox.Text.Trim(),
                        IfscCode = b.IfscBox.Text.Trim().ToUpperInvariant(),
                        BeneficiaryName = b.BeneficiaryBox.Text.Trim(),
                        Branch = b.BranchBox.Text.Trim(),
                        AccountType = b.AccountTypeBox.Text.Trim(),
                        IsSelected = b.SelectedCheckBox.IsChecked ?? true
                    };
                })
                .Where(b => !string.IsNullOrWhiteSpace(b.BankName) || !string.IsNullOrWhiteSpace(b.AccountNumber) || !string.IsNullOrWhiteSpace(b.IfscCode))
                .Take(3)
                .ToList();

            Store.UpdateActiveCompany(new CompanyData
            {
                Name = CompanyNameBox.Text.Trim(),
                Address = CompanyAddressBox.Text.Trim(),
                Gst = CompanyGstBox.Text.Trim(),
                StateName = (CompanyStateBox.SelectedItem as IndianStateInfo)?.Name ?? "",
                StateCode = CompanyStateCodeBox.Text.Trim(),
                Mobile = CompanyMobileBox.Text.Trim(),
                Email = CompanyEmailBox.Text.Trim(),
                Logo = _logoDraft,
                SignatureImage = _signatureDraft,
                SignatoryName = SignatoryNameBox.Text.Trim(),
                SignatoryDesignation = string.IsNullOrWhiteSpace(SignatoryDesignationBox.Text) ? "Authorised Signatory" : SignatoryDesignationBox.Text.Trim(),
                VoucherPrefix = string.IsNullOrWhiteSpace(VoucherPrefixBox.Text) ? "PDN/" : VoucherPrefixBox.Text.Trim(),
                UseFinancialYearReset = UseFyResetCheckBox.IsChecked ?? false,
                HsnCode = CompanyHsnBox.Text.Trim(),
                PrintBankDetails = PrintBankDetailsCheckBox.IsChecked ?? true,
                PrintSignatureImage = PrintSignatureCheckBox.IsChecked ?? true,
                IncludeCustomerAcknowledgement = IncludeAckCheckBox.IsChecked ?? true,
                LetterheadMode = LetterheadModeCheckBox.IsChecked ?? false,
                LetterheadTopMm = double.TryParse(LetterheadTopBox.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lmTop) ? Math.Clamp(lmTop, 0, 100) : 32,
                LetterheadBottomMm = double.TryParse(LetterheadBottomBox.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lmBot) ? Math.Clamp(lmBot, 0, 60) : 16,
                LetterheadLeftMm = double.TryParse(LetterheadLeftBox.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lmLeft) ? Math.Clamp(lmLeft, 0, 50) : 10,
                LetterheadRightMm = double.TryParse(LetterheadRightBox.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lmRight) ? Math.Clamp(lmRight, 0, 50) : 10,
                BankAccounts = banks
            });
            RefreshCompanyList();
            CompanyStatusBar.Message = "Company settings saved on this PC.";
            CompanyStatusBar.Severity = InfoBarSeverity.Success;
            CompanyStatusBar.IsOpen = true;
            UiMotion.RevealWithMask(CompanyStatusBar);
            await UiMotion.PulseConfirmAsync(SaveCompanyButton, "Saved");
            SetCompanyEditMode(false);
        }
        catch (Exception error)
        {
            CompanyStatusBar.Message = error.Message;
            CompanyStatusBar.Severity = InfoBarSeverity.Error;
            CompanyStatusBar.IsOpen = true;
            UiMotion.RevealWithMask(CompanyStatusBar);
        }
    }

    private static async Task<string?> PickAndResizeImageAsync(int maxPx)
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".png");
        picker.FileTypeFilter.Add(".jpg");
        picker.FileTypeFilter.Add(".jpeg");
        picker.FileTypeFilter.Add(".gif");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
        var file = await picker.PickSingleFileAsync();
        if (file is null) return null;

        using var source = new Bitmap(file.Path);
        var scale = Math.Min(1d, Math.Min((double)maxPx / source.Width, (double)maxPx / source.Height));
        using var resized = new Bitmap(Math.Max(1, (int)Math.Round(source.Width * scale)), Math.Max(1, (int)Math.Round(source.Height * scale)));
        using (var graphics = Graphics.FromImage(resized))
        {
            graphics.Clear(Color.Transparent);
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(source, 0, 0, resized.Width, resized.Height);
        }

        using var output = new MemoryStream();
        resized.Save(output, ImageFormat.Png);
        return $"data:image/png;base64,{Convert.ToBase64String(output.ToArray())}";
    }

    private async void ChooseLogoClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var dataUrl = await PickAndResizeImageAsync(512);
            if (dataUrl is null) return;
            _logoDraft = dataUrl;
            ShowDataUrlPreview(_logoDraft, CompanyLogoPreview);
            CompanyStatusBar.Message = "Logo ready. Click Save Company Settings to keep it.";
            CompanyStatusBar.Severity = InfoBarSeverity.Informational;
            CompanyStatusBar.IsOpen = true;
        }
        catch (Exception error)
        {
            CompanyStatusBar.Message = error.Message;
            CompanyStatusBar.Severity = InfoBarSeverity.Error;
            CompanyStatusBar.IsOpen = true;
        }
    }

    private void RemoveLogoClicked(object sender, RoutedEventArgs e)
    {
        _logoDraft = "";
        ShowDataUrlPreview(_logoDraft, CompanyLogoPreview);
    }

    private async void ChooseSignatureClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var dataUrl = await PickAndResizeImageAsync(400);
            if (dataUrl is null) return;
            _signatureDraft = dataUrl;
            ShowDataUrlPreview(_signatureDraft, CompanySignaturePreview);
            CompanyStatusBar.Message = "Signature ready. Click Save Company Settings to keep it.";
            CompanyStatusBar.Severity = InfoBarSeverity.Informational;
            CompanyStatusBar.IsOpen = true;
        }
        catch (Exception error)
        {
            CompanyStatusBar.Message = error.Message;
            CompanyStatusBar.Severity = InfoBarSeverity.Error;
            CompanyStatusBar.IsOpen = true;
        }
    }

    private void RemoveSignatureClicked(object sender, RoutedEventArgs e)
    {
        _signatureDraft = "";
        ShowDataUrlPreview(_signatureDraft, CompanySignaturePreview);
    }

    private async void ExportBackupClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileSavePicker { SuggestedFileName = "interest-calculator-backup" };
            picker.FileTypeChoices.Add("JSON backup", [".json"]);
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
            var file = await picker.PickSaveFileAsync();
            if (file is null) return;

            Store.ExportBackup(file.Path);
            BackupStatusBar.Message = "Backup saved.";
            BackupStatusBar.Severity = InfoBarSeverity.Success;
            BackupStatusBar.IsOpen = true;
        }
        catch (Exception error)
        {
            BackupStatusBar.Message = error.Message;
            BackupStatusBar.Severity = InfoBarSeverity.Error;
            BackupStatusBar.IsOpen = true;
        }
    }

    private async void RestoreBackupClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".json");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
            var file = await picker.PickSingleFileAsync();
            if (file is null) return;

            var dialog = new ContentDialog
            {
                Title = "Replace saved data?",
                Content = "The selected backup will replace the current PDNs and company settings.",
                PrimaryButtonText = "Restore",
                CloseButtonText = "Cancel",
                XamlRoot = XamlRoot
            };
            if (await App.MainAppWindow.ShowModalDialogAsync(dialog) != ContentDialogResult.Primary) return;

            Store.RestoreBackup(file.Path);
            RefreshCompanyList();
            ShowCompany();
            RenderDeleted();
            BackupStatusBar.Message = "Backup restored.";
            BackupStatusBar.Severity = InfoBarSeverity.Success;
            BackupStatusBar.IsOpen = true;
        }
        catch (Exception error)
        {
            BackupStatusBar.Message = error.Message;
            BackupStatusBar.Severity = InfoBarSeverity.Error;
            BackupStatusBar.IsOpen = true;
        }
    }

    private void RenderDeleted()
    {
        DeletedRows.Children.Clear();
        var deleted = Store.Data.Register.Deleted.OrderByDescending(n => n.DeletedAt).ToList();
        EmptyTrashText.Visibility = deleted.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (var note in deleted)
        {
            var border = new Border
            {
                Style = (Style)Application.Current.Resources["SubtleCardStyle"],
                Padding = new Thickness(12, 8, 12, 8)
            };
            var grid = new Grid { ColumnSpacing = 12 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var number = new TextBlock { Text = note.Number, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var party = new TextBlock { Text = note.Buyer, VerticalAlignment = VerticalAlignment.Center };
            var restore = new Button
            {
                Content = "Restore",
                CornerRadius = UiMotion.ConcentricRadius(7, 0, 8, 4),
                Padding = new Thickness(12, 5, 12, 5)
            };

            Grid.SetColumn(number, 0);
            Grid.SetColumn(party, 1);
            Grid.SetColumn(restore, 2);
            grid.Children.Add(number);
            grid.Children.Add(party);
            grid.Children.Add(restore);

            restore.Click += (_, _) =>
            {
                try
                {
                    var result = Store.Restore(note.TrashId);
                    DeletedStatusBar.Message = $"Restored {result.Buyer} as {result.Number}.";
                    DeletedStatusBar.Severity = InfoBarSeverity.Success;
                    DeletedStatusBar.IsOpen = true;
                    RenderDeleted();
                }
                catch (Exception ex)
                {
                    DeletedStatusBar.Message = ex.Message;
                    DeletedStatusBar.Severity = InfoBarSeverity.Error;
                    DeletedStatusBar.IsOpen = true;
                }
            };

            border.Child = grid;
            DeletedRows.Children.Add(border);
        }
        UiMotion.SyncNonEmptyVisibility(DeletedRows);
    }

    private static readonly HttpClient UpdateHttp = CreateUpdateClient();
    private string? _pendingAssetUrl;
    private string? _pendingAssetName;
    private string? _pendingTag;

    private static HttpClient CreateUpdateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("InterestCalculatorNative/1.0");
        return client;
    }

    private static bool TryParseVersion(string? text, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(text)) return false;
        var clean = text.Trim().TrimStart('v', 'V');
        var dash = clean.IndexOf('-');
        if (dash >= 0) clean = clean[..dash];
        return Version.TryParse(clean, out var parsed) && parsed is not null && (version = new Version(parsed.Major, Math.Max(0, parsed.Minor), Math.Max(0, parsed.Build))) is not null;
    }

    private async void CheckUpdatesClicked(object sender, RoutedEventArgs e)
    {
        if (AppConfig.IsPackaged)
        {
            InstallUpdateButton.Visibility = Visibility.Collapsed;
            UpdateStatusBar.Message = "This Microsoft Store edition receives updates automatically through Microsoft Store.";
            UpdateStatusBar.Severity = InfoBarSeverity.Informational;
            UpdateStatusBar.IsOpen = true;
            return;
        }

        CheckUpdatesButton.IsEnabled = false;
        CheckUpdatesButton.Content = "Checking GitHub...";
        InstallUpdateButton.Visibility = Visibility.Collapsed;
        UpdateStatusBar.IsOpen = false;
        _pendingAssetUrl = null;
        _pendingAssetName = null;
        _pendingTag = null;

        try
        {
            using var json = await JsonDocument.ParseAsync(
                await UpdateHttp.GetStreamAsync("https://api.github.com/repos/Guddu1519/interest-calculator/releases/latest"));

            var root = json.RootElement;
            var tag = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? "latest" : "latest";
            var releaseName = root.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
            var displayName = string.IsNullOrWhiteSpace(releaseName) ? tag : releaseName;

            string? exeUrl = null;
            string? exeName = null;
            string? zipUrl = null;
            string? zipName = null;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
                    if (string.IsNullOrWhiteSpace(url)) continue;

                    if (exeUrl is null && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        exeUrl = url;
                        exeName = name;
                    }
                    else if (zipUrl is null && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        zipUrl = url;
                        zipName = name;
                    }
                }
            }

            var currentAsmVer = typeof(App).Assembly.GetName().Version;
            var currentVer = currentAsmVer is not null
                ? new Version(currentAsmVer.Major, Math.Max(0, currentAsmVer.Minor), Math.Max(0, currentAsmVer.Build))
                : new Version(0, 0, 0);

            var hasNewer = TryParseVersion(tag, out var latestVer)
                ? latestVer > currentVer
                : !string.Equals(tag.TrimStart('v', 'V'), $"{currentVer.Major}.{currentVer.Minor}.{currentVer.Build}", StringComparison.OrdinalIgnoreCase);

            if (!hasNewer)
            {
                UpdateStatusBar.Message = $"No update available. You are already on the latest version (v{currentVer.Major}.{currentVer.Minor}.{currentVer.Build}).";
                UpdateStatusBar.Severity = InfoBarSeverity.Success;
                UpdateStatusBar.IsOpen = true;
                return;
            }

            var assetUrl = exeUrl ?? zipUrl;
            var assetName = exeName ?? zipName;
            _pendingAssetUrl = assetUrl;
            _pendingAssetName = assetName ?? $"InterestCalculator-{tag}.zip";
            _pendingTag = tag;

            if (!string.IsNullOrWhiteSpace(assetUrl))
            {
                InstallUpdateButton.Content = $"Download & Install {tag}";
                InstallUpdateButton.Visibility = Visibility.Visible;
                UpdateStatusBar.Message = $"Update available: {displayName} ({tag}). Click 'Download & Install' to update automatically.";
                UpdateStatusBar.Severity = InfoBarSeverity.Informational;
            }
            else
            {
                UpdateStatusBar.Message = $"Update {displayName} ({tag}) found, but no installer package was attached to the release.";
                UpdateStatusBar.Severity = InfoBarSeverity.Warning;
            }
            UpdateStatusBar.IsOpen = true;
        }
        catch
        {
            UpdateStatusBar.Message = "Could not check GitHub updates right now. Please check your internet connection.";
            UpdateStatusBar.Severity = InfoBarSeverity.Warning;
            UpdateStatusBar.IsOpen = true;
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
            CheckUpdatesButton.Content = "Check for Updates";
        }
    }

    private async void InstallUpdateClicked(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_pendingAssetUrl)) return;

        CheckUpdatesButton.IsEnabled = false;
        InstallUpdateButton.IsEnabled = false;
        InstallUpdateButton.Content = "Downloading...";
        UpdateStatusBar.Message = $"Downloading {_pendingAssetName} ({_pendingTag})...";
        UpdateStatusBar.Severity = InfoBarSeverity.Informational;
        UpdateStatusBar.IsOpen = true;

        try
        {
            var isZip = _pendingAssetName?.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) == true;
            var downloadPath = Path.Combine(Path.GetTempPath(), $"InterestCalculator_Update_{Guid.NewGuid():N}" + (isZip ? ".zip" : ".exe"));
            await using (var remote = await UpdateHttp.GetStreamAsync(_pendingAssetUrl))
            await using (var local = File.Create(downloadPath))
            {
                await remote.CopyToAsync(local);
            }

            string installerExePath;
            string? extractDir = null;
            if (isZip)
            {
                InstallUpdateButton.Content = "Extracting...";
                extractDir = Path.Combine(Path.GetTempPath(), $"InterestCalculator_Extract_{Guid.NewGuid():N}");
                ZipFile.ExtractToDirectory(downloadPath, extractDir, overwriteFiles: true);
                File.Delete(downloadPath);
                installerExePath = Directory.GetFiles(extractDir, "*.exe", SearchOption.AllDirectories).FirstOrDefault()
                    ?? throw new InvalidOperationException("No installer .exe found inside update archive.");
            }
            else
            {
                installerExePath = downloadPath;
            }

            InstallUpdateButton.Content = "Installing...";
            var currentPid = Environment.ProcessId;
            var escapedExe = installerExePath.Replace("'", "''");
            var cleanupTarget = (extractDir ?? installerExePath).Replace("'", "''");
            var script = string.Join("\n", new[]
            {
                $"$pidToWait = {currentPid}",
                "while (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue) { Start-Sleep -Milliseconds 300 }",
                "try {",
                $"    Start-Process -FilePath '{escapedExe}' -ArgumentList '/SP-','/SILENT','/CLOSEAPPLICATIONS','/RESTARTAPPLICATIONS' -Wait",
                "} finally {",
                $"    Remove-Item -LiteralPath '{cleanupTarget}' -Recurse -Force -ErrorAction SilentlyContinue",
                "}"
            });
            var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
            Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand {encoded}")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            });

            Application.Current.Exit();
        }
        catch (Exception ex)
        {
            UpdateStatusBar.Message = $"Download failed: {ex.Message}";
            UpdateStatusBar.Severity = InfoBarSeverity.Error;
            UpdateStatusBar.IsOpen = true;
            CheckUpdatesButton.IsEnabled = true;
            InstallUpdateButton.IsEnabled = true;
            InstallUpdateButton.Content = $"Download & Install {_pendingTag}";
        }
    }

    private void RenderCustomers()
    {
        CustomerRows.Children.Clear();
        var customers = Store.ActiveProfile.Customers.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
        EmptyCustomersText.Visibility = customers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CustomerRows.Visibility = customers.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        foreach (var customer in customers)
        {
            var card = new Border
            {
                Style = (Style)Application.Current.Resources["SubtleCardStyle"],
                Padding = new Thickness(12, 8, 12, 8)
            };
            var grid = new Grid { ColumnSpacing = 12 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var metaParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(customer.City)) metaParts.Add(customer.City);
            if (!string.IsNullOrWhiteSpace(customer.State)) metaParts.Add(string.IsNullOrWhiteSpace(customer.StateCode) ? customer.State : $"{customer.State} ({customer.StateCode})");
            if (!string.IsNullOrWhiteSpace(customer.Gst)) metaParts.Add($"GSTIN: {customer.Gst}");
            if (!string.IsNullOrWhiteSpace(customer.Phone)) metaParts.Add(customer.Phone);

            var info = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock { Text = customer.Name, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
            if (metaParts.Count > 0)
                info.Children.Add(new TextBlock { Text = string.Join("  |  ", metaParts), Style = (Style)Application.Current.Resources["CaptionLabelStyle"] });

            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            var editBtn = new Button { Content = "Edit", Style = (Style)Application.Current.Resources["ApplePillButtonStyle"] };
            editBtn.Click += async (_, _) => await EditCustomerDialogAsync(customer);
            var delBtn = new Button { Content = "Delete", Style = (Style)Application.Current.Resources["ApplePillButtonStyle"] };
            delBtn.Click += (_, _) =>
            {
                Store.ActiveProfile.Customers.Remove(customer);
                Store.Save();
                RenderCustomers();
            };
            actions.Children.Add(editBtn);
            actions.Children.Add(delBtn);

            Grid.SetColumn(info, 0);
            Grid.SetColumn(actions, 1);
            grid.Children.Add(info);
            grid.Children.Add(actions);
            card.Child = grid;
            CustomerRows.Children.Add(card);
        }
    }

    private async void AddCustomerClicked(object sender, RoutedEventArgs e) => await EditCustomerDialogAsync(null);

    private async Task EditCustomerDialogAsync(CustomerData? existing)
    {
        var c = existing ?? new CustomerData();
        var primaryBrush = App.ThemeBrush(this, "AppPrimaryTextBrush");
        var secondaryBrush = App.ThemeBrush(this, "AppSecondaryTextBrush");
        var separatorBrush = App.ThemeBrush(this, "AppSeparatorBrush");

        // All inputs standardized to 32 DIP height, 3 DIP corners, 1 DIP four-edge borders (via App.xaml implicit styles)
        var nameBox = new TextBox { Header = "Customer / Firm Name *", Text = c.Name, MinHeight = 32, VerticalAlignment = VerticalAlignment.Bottom, TabIndex = 0 };
        var ledgerBox = new TextBox { Header = "Ledger / Reference Code", Text = c.LedgerCode, MinHeight = 32, VerticalAlignment = VerticalAlignment.Bottom, TabIndex = 1 };
        var addrBox = new TextBox { Header = "Billing Address", Text = c.Address, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 56, MaxHeight = 96, VerticalContentAlignment = VerticalAlignment.Top, TabIndex = 2 };

        var cityBox = new TextBox { Header = "City", Text = c.City, MinHeight = 32, VerticalAlignment = VerticalAlignment.Bottom, TabIndex = 3 };
        var stateBox = new ComboBox { Header = "State", HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = 32, VerticalAlignment = VerticalAlignment.Bottom, TabIndex = 4 };
        stateBox.Items.Add("Select State");
        foreach (var st in IndianStates.All28States)
            stateBox.Items.Add(st);
        var matchedCustState = IndianStates.FindByNameOrCode(!string.IsNullOrWhiteSpace(c.State) ? c.State : c.StateCode);
        stateBox.SelectedItem = matchedCustState ?? (object)"Select State";
        var stateCodeBox = new TextBox { Header = "State Code", Text = !string.IsNullOrWhiteSpace(c.StateCode) ? c.StateCode : (matchedCustState?.Code ?? ""), PlaceholderText = "e.g. 08", MinHeight = 32, VerticalAlignment = VerticalAlignment.Bottom, TabIndex = 5 };
        stateBox.SelectionChanged += (_, _) =>
        {
            if (stateBox.SelectedItem is IndianStateInfo st)
                stateCodeBox.Text = st.Code;
        };
        var pinBox = new TextBox { Header = "PIN Code", Text = c.PinCode, MinHeight = 32, VerticalAlignment = VerticalAlignment.Bottom, TabIndex = 6 };

        var gstBox = new TextBox { Header = "GSTIN", Text = c.Gst, CharacterCasing = CharacterCasing.Upper, MinHeight = 32, VerticalAlignment = VerticalAlignment.Bottom, TabIndex = 7 };
        var gstErrText = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        GstinValidator.AttachLiveValidation(gstBox, gstErrText, allowEmpty: true);
        var regStatusBox = new ComboBox { Header = "Registration Status", HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = 32, VerticalAlignment = VerticalAlignment.Bottom, TabIndex = 8 };
        regStatusBox.Items.Add("Registered");
        regStatusBox.Items.Add("Unregistered");
        regStatusBox.SelectedItem = string.IsNullOrWhiteSpace(c.RegistrationStatus) ? "Registered" : c.RegistrationStatus;

        var phoneBox = new TextBox { Header = "Contact Number", Text = c.Phone, MinHeight = 32, VerticalAlignment = VerticalAlignment.Bottom, TabIndex = 9 };
        var emailBox = new TextBox { Header = "Email Address", Text = c.Email, MinHeight = 32, VerticalAlignment = VerticalAlignment.Bottom, TabIndex = 10 };

        var creditBox = new TextBox
        {
            Header = "Credit Period (days)",
            Text = c.DefaultCreditDays > 0 ? c.DefaultCreditDays.ToString() : "",
            MinHeight = 32,
            VerticalAlignment = VerticalAlignment.Bottom,
            TabIndex = 11,
            InputScope = new Microsoft.UI.Xaml.Input.InputScope { Names = { new Microsoft.UI.Xaml.Input.InputScopeName(Microsoft.UI.Xaml.Input.InputScopeNameValue.Number) } }
        };
        var rateBox = new TextBox
        {
            Header = "Interest Rate (% p.a.)",
            Text = c.DefaultInterestRate > 0 ? c.DefaultInterestRate.ToString(System.Globalization.CultureInfo.InvariantCulture) : "",
            MinHeight = 32,
            VerticalAlignment = VerticalAlignment.Bottom,
            TabIndex = 12
        };
        var taxTreatmentBox = new ComboBox { Header = "Tax Treatment", HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = 32, VerticalAlignment = VerticalAlignment.Bottom, TabIndex = 13 };
        taxTreatmentBox.Items.Add(TaxTreatments.Auto);
        taxTreatmentBox.Items.Add(TaxTreatments.CgstSgst);
        taxTreatmentBox.Items.Add(TaxTreatments.Igst);
        taxTreatmentBox.Items.Add(TaxTreatments.Exempt);
        taxTreatmentBox.SelectedItem = string.IsNullOrWhiteSpace(c.TaxTreatment) ? TaxTreatments.Auto : c.TaxTreatment;

        var validationBar = new InfoBar
        {
            Severity = InfoBarSeverity.Error,
            IsClosable = true,
            IsOpen = false,
            Visibility = Visibility.Collapsed
        };

        var form = new StackPanel { Spacing = 8 };

        // Row 1: Customer / Firm Name (2/3) | Ledger / Reference Code (1/3)
        var row1 = new Grid { ColumnSpacing = 10 };
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(nameBox, 0); Grid.SetColumn(ledgerBox, 1);
        row1.Children.Add(nameBox); row1.Children.Add(ledgerBox);
        form.Children.Add(row1);

        // Row 2: Billing Address (full width, multiline)
        form.Children.Add(addrBox);

        // Row 3: City | State | State Code | PIN Code
        var row3 = new Grid { ColumnSpacing = 10 };
        row3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        row3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.5, GridUnitType.Star) });
        row3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.75, GridUnitType.Star) });
        row3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.85, GridUnitType.Star) });
        Grid.SetColumn(cityBox, 0); Grid.SetColumn(stateBox, 1); Grid.SetColumn(stateCodeBox, 2); Grid.SetColumn(pinBox, 3);
        row3.Children.Add(cityBox); row3.Children.Add(stateBox); row3.Children.Add(stateCodeBox); row3.Children.Add(pinBox);
        form.Children.Add(row3);

        // Row 4: GSTIN | Registration Status
        var row4 = new Grid { ColumnSpacing = 10 };
        row4.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
        row4.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var gstWrap = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Bottom };
        gstWrap.Children.Add(gstBox);
        gstWrap.Children.Add(gstErrText);
        Grid.SetColumn(gstWrap, 0); Grid.SetColumn(regStatusBox, 1);
        row4.Children.Add(gstWrap); row4.Children.Add(regStatusBox);
        form.Children.Add(row4);

        // Row 5: Contact Number | Email Address
        var row5 = new Grid { ColumnSpacing = 10 };
        row5.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row5.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
        Grid.SetColumn(phoneBox, 0); Grid.SetColumn(emailBox, 1);
        row5.Children.Add(phoneBox); row5.Children.Add(emailBox);
        form.Children.Add(row5);

        // Row 6: Default Payment Terms section
        var termsPanel = new StackPanel { Spacing = 8, Padding = new Thickness(0, 4, 0, 0) };
        termsPanel.Children.Add(new Border { Height = 1, Background = separatorBrush });
        termsPanel.Children.Add(new TextBlock
        {
            Text = "Default Payment Terms",
            FontSize = 13,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = primaryBrush
        });
        var row6 = new Grid { ColumnSpacing = 10 };
        row6.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row6.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row6.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        Grid.SetColumn(creditBox, 0); Grid.SetColumn(rateBox, 1); Grid.SetColumn(taxTreatmentBox, 2);
        row6.Children.Add(creditBox); row6.Children.Add(rateBox); row6.Children.Add(taxTreatmentBox);
        termsPanel.Children.Add(row6);
        form.Children.Add(termsPanel);

        // Responsive width targeting 700-760 DIP when space allows
        var dialogWidth = Math.Clamp((XamlRoot?.Size.Width ?? 900) - 80, 520, 720);

        var bodyScroll = new ScrollViewer
        {
            Content = form,
            MaxHeight = Math.Max(300, (XamlRoot?.Size.Height ?? 760) - 230),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(0, 0, 4, 0)
        };

        // Compact right-aligned footer: Cancel | ✓ Save Customer
        var cancelBtn = new Button
        {
            Content = "Cancel",
            Style = (Style)Application.Current.Resources["ApplePillButtonStyle"],
            MinWidth = 86,
            MinHeight = 32,
            TabIndex = 14
        };
        var saveContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        var whiteBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.White);
        saveContent.Children.Add(new FontIcon { Glyph = "\uE73E", FontSize = 12, Foreground = whiteBrush });
        saveContent.Children.Add(new TextBlock { Text = "Save Customer", VerticalAlignment = VerticalAlignment.Center, Foreground = whiteBrush });
        var saveBtn = new Button
        {
            Content = saveContent,
            Style = (Style)Application.Current.Resources["ApplePrimaryPillButtonStyle"],
            MinWidth = 132,
            MinHeight = 32,
            TabIndex = 15
        };

        var footerBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Padding = new Thickness(0, 10, 0, 0)
        };
        footerBar.Children.Add(cancelBtn);
        footerBar.Children.Add(saveBtn);

        var rootLayout = new Grid { Width = dialogWidth, RowSpacing = 6 };
        rootLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Validation bar
        rootLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Scrollable body
        rootLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Separator
        rootLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Compact footer

        Grid.SetRow(validationBar, 0);
        Grid.SetRow(bodyScroll, 1);
        var footerSep = new Border { Height = 1, Background = separatorBrush, Margin = new Thickness(0, 2, 0, 0) };
        Grid.SetRow(footerSep, 2);
        Grid.SetRow(footerBar, 3);
        rootLayout.Children.Add(validationBar);
        rootLayout.Children.Add(bodyScroll);
        rootLayout.Children.Add(footerSep);
        rootLayout.Children.Add(footerBar);

        var dialog = new ContentDialog
        {
            Title = existing is null ? "Add Customer" : $"Edit Customer — {existing.Name}",
            Content = rootLayout,
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Background = App.ThemeBrush(this, "AppCellBackgroundBrush"),
            CornerRadius = new CornerRadius(6)
        };
        dialog.Resources["ContentDialogMaxWidth"] = 780.0;

        var saved = false;
        cancelBtn.Click += (_, _) => dialog.Hide();
        saveBtn.Click += (_, _) =>
        {
            FieldValidation.ClearAll(nameBox, creditBox, rateBox);
            var missing = new List<string>();
            var invalid = new List<string>();
            Control? firstBad = null;

            if (string.IsNullOrWhiteSpace(nameBox.Text))
            {
                FieldValidation.MarkInvalid(nameBox, () => !string.IsNullOrWhiteSpace(nameBox.Text));
                missing.Add("Customer / Firm Name");
                firstBad ??= nameBox;
            }
            if (!string.IsNullOrWhiteSpace(creditBox.Text) && (!int.TryParse(creditBox.Text.Trim(), out var cdCheck) || cdCheck < 0))
            {
                FieldValidation.MarkInvalid(creditBox, () => string.IsNullOrWhiteSpace(creditBox.Text) || (int.TryParse(creditBox.Text.Trim(), out var cd) && cd >= 0));
                invalid.Add("Credit Period (days)");
                firstBad ??= creditBox;
            }
            if (!string.IsNullOrWhiteSpace(rateBox.Text) && (!decimal.TryParse(rateBox.Text.Trim(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var irCheck) || irCheck < 0m))
            {
                FieldValidation.MarkInvalid(rateBox, () => string.IsNullOrWhiteSpace(rateBox.Text) || (decimal.TryParse(rateBox.Text.Trim(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var ir) && ir >= 0m));
                invalid.Add("Interest Rate (% p.a.)");
                firstBad ??= rateBox;
            }
            if (!string.IsNullOrWhiteSpace(gstBox.Text))
            {
                var gr = GstinValidator.ValidateForSave(gstBox.Text, allowEmpty: true);
                if (gr.State == GstinValidationState.Invalid)
                {
                    FieldValidation.MarkInvalid(gstBox, () => GstinValidator.ValidateForSave(gstBox.Text, allowEmpty: true).State != GstinValidationState.Invalid);
                    invalid.Add($"GSTIN ({gr.ErrorMessage})");
                    firstBad ??= gstBox;
                }
            }

            if (missing.Count > 0 || invalid.Count > 0)
            {
                validationBar.Message = FieldValidation.BuildMessage(missing, invalid);
                validationBar.Visibility = Visibility.Visible;
                validationBar.IsOpen = true;
                FieldValidation.FocusFirst(firstBad);
                return;
            }
            saved = true;
            dialog.Hide();
        };

        dialog.Opened += (_, _) =>
        {
            if (existing is null)
                nameBox.Focus(FocusState.Programmatic);
        };

        // Allow Escape to close cleanly
        dialog.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Escape)
            {
                e.Handled = true;
                dialog.Hide();
            }
        };

        await dialog.ShowAsync();
        if (!saved) return;

        Store.UpsertCustomer(new CustomerData
        {
            Id = existing?.Id ?? Guid.NewGuid().ToString("N"),
            Name = nameBox.Text.Trim(),
            Address = addrBox.Text.Trim(),
            City = cityBox.Text.Trim(),
            State = (stateBox.SelectedItem as IndianStateInfo)?.Name ?? "",
            StateCode = stateCodeBox.Text.Trim(),
            PinCode = pinBox.Text.Trim(),
            Gst = gstBox.Text.Trim().ToUpperInvariant(),
            RegistrationStatus = regStatusBox.SelectedItem?.ToString() ?? "Registered",
            Phone = phoneBox.Text.Trim(),
            Email = emailBox.Text.Trim(),
            LedgerCode = ledgerBox.Text.Trim(),
            DefaultCreditDays = int.TryParse(creditBox.Text, out var cd) ? cd : 0,
            DefaultInterestRate = decimal.TryParse(rateBox.Text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var ir) ? ir : 0m,
            TaxTreatment = taxTreatmentBox.SelectedItem?.ToString() ?? TaxTreatments.Auto
        });
        RenderCustomers();
    }
}
