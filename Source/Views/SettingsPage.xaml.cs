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
    private sealed record BankEditors(ComboBox BankBox, Microsoft.UI.Xaml.Controls.Image LogoPreview, TextBox CustomNameBox, TextBox AccountBox, TextBox IfscBox, Button RemoveButton, Border Container);
    private readonly List<BankEditors> _bankEditors = [];
    private string _logoDraft = "";
    private string _signatureDraft = "";
    private bool _loadingCompanies;
    private bool _isEditingCompany;

    private DataStore Store => App.Store ?? throw new InvalidOperationException("DataStore is not initialized.");

    public SettingsPage()
    {
        InitializeComponent();
        UiMotion.BindInfoBars(DataFolderStatusBar, CompanyStatusBar, BackupStatusBar, DeletedStatusBar, UpdateStatusBar);
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        var ver = typeof(App).Assembly.GetName().Version;
        AboutVersionText.Text = ver is not null ? $"Interest Calculator v{ver.Major}.{ver.Minor}.{ver.Build}" : "Interest Calculator";
        SettingsDataPath.Text = Store.FilePath;
        LoadThemeSelection();
        RefreshCompanyList();
        ShowCompany();
        RenderDeleted();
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
        var activeBg = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AppCellBackgroundBrush"];
        var transparent = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var activeFg = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorPrimaryBrush"];
        var inactiveFg = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];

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
        CompanyMobileBox.Text = c.Mobile;
        CompanyEmailBox.Text = c.Email;
        VoucherPrefixBox.Text = string.IsNullOrWhiteSpace(c.VoucherPrefix) ? "PDN/" : c.VoucherPrefix;
        CompanyHsnBox.Text = c.HsnCode;
        PrintBankDetailsCheckBox.IsChecked = c.PrintBankDetails;
        _logoDraft = c.Logo;
        _signatureDraft = c.SignatureImage;
        ShowDataUrlPreview(_logoDraft, CompanyLogoPreview);
        ShowDataUrlPreview(_signatureDraft, CompanySignaturePreview);

        BankAccountRows.Children.Clear();
        _bankEditors.Clear();
        foreach (var bank in c.BankAccounts.Take(3))
            AddBankRow(bank.BankName, bank.AccountNumber, bank.IfscCode);
        UiMotion.SyncNonEmptyVisibility(BankAccountRows);
        SetCompanyEditMode(false);
    }

    private void SetCompanyEditMode(bool editing)
    {
        _isEditingCompany = editing;
        CompanyNameBox.IsEnabled = editing;
        CompanyAddressBox.IsEnabled = editing;
        CompanyGstBox.IsEnabled = editing;
        CompanyMobileBox.IsEnabled = editing;
        CompanyEmailBox.IsEnabled = editing;
        VoucherPrefixBox.IsEnabled = editing;
        CompanyHsnBox.IsEnabled = editing;
        ChooseLogoButton.IsEnabled = editing;
        RemoveLogoButton.IsEnabled = editing;
        ChooseSignatureButton.IsEnabled = editing;
        RemoveSignatureButton.IsEnabled = editing;
        PrintBankDetailsCheckBox.IsEnabled = editing;

        foreach (var b in _bankEditors)
        {
            b.BankBox.IsEnabled = editing;
            b.CustomNameBox.IsEnabled = editing;
            b.AccountBox.IsEnabled = editing;
            b.IfscBox.IsEnabled = editing;
            b.RemoveButton.IsEnabled = editing;
        }

        UpdateAddBankButtonState();
        EditCompanyButton.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        SaveCompanyButton.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        CancelCompanyEditButton.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
    }

    private void EditCompanyClicked(object sender, RoutedEventArgs e)
    {
        SetCompanyEditMode(true);
        CompanyNameBox.Focus(FocusState.Programmatic);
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
        AddBankRow("State Bank of India", "", "");
        SetCompanyEditMode(true);
    }

    private void AddBankRow(string bankName, string accountNumber, string ifscCode)
    {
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
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        foreach (var b in IndianBanks.All)
        {
            var itemStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            if (IndianBanks.HasLogo(b.Name))
            {
                itemStack.Children.Add(new Microsoft.UI.Xaml.Controls.Image
                {
                    Source = IndianBanks.CreateLogoBitmapImage(b.Name, 24),
                    Width = 20,
                    Height = 20,
                    Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform
                });
            }
            itemStack.Children.Add(new TextBlock { Text = b.Name, VerticalAlignment = VerticalAlignment.Center });
            bankBox.Items.Add(new ComboBoxItem { Content = itemStack, Tag = b.Name });
        }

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

        outerStack.Children.Add(grid);
        outerStack.Children.Add(customNameBox);
        border.Child = outerStack;

        var editor = new BankEditors(bankBox, logo, customNameBox, accBox, ifscBox, removeBtn, border);
        removeBtn.Click += (_, _) =>
        {
            _bankEditors.Remove(editor);
            BankAccountRows.Children.Remove(border);
            UiMotion.SyncNonEmptyVisibility(BankAccountRows);
            UpdateAddBankButtonState();
        };

        _bankEditors.Add(editor);
        BankAccountRows.Children.Add(border);
        UiMotion.SyncNonEmptyVisibility(BankAccountRows);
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
            using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            using var writer = new Windows.Storage.Streams.DataWriter(stream);
            writer.WriteBytes(bytes);
            writer.StoreAsync().AsTask().GetAwaiter().GetResult();
            writer.DetachStream();
            stream.Seek(0);
            var image = new BitmapImage();
            image.SetSource(stream);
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
            var banks = _bankEditors
                .Select(b =>
                {
                    var selected = (b.BankBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
                    var finalName = selected == "Other Bank" ? b.CustomNameBox.Text.Trim() : selected;
                    return new BankAccountData
                    {
                        BankName = finalName,
                        AccountNumber = b.AccountBox.Text.Trim(),
                        IfscCode = b.IfscBox.Text.Trim().ToUpperInvariant()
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
                Mobile = CompanyMobileBox.Text.Trim(),
                Email = CompanyEmailBox.Text.Trim(),
                Logo = _logoDraft,
                SignatureImage = _signatureDraft,
                VoucherPrefix = string.IsNullOrWhiteSpace(VoucherPrefixBox.Text) ? "PDN/" : VoucherPrefixBox.Text.Trim(),
                HsnCode = CompanyHsnBox.Text.Trim(),
                PrintBankDetails = PrintBankDetailsCheckBox.IsChecked ?? true,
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
}
