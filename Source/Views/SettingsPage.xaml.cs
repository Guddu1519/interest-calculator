using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace InterestCalculatorNative;

public sealed partial class SettingsPage : Page
{
    private sealed record BankEditors(ComboBox BankBox, Microsoft.UI.Xaml.Controls.Image LogoPreview, TextBox CustomNameBox, TextBox AccountBox, TextBox IfscBox, Border Container);
    private readonly List<BankEditors> _bankEditors = [];
    private string _logoDraft = "";
    private bool _initializingTheme;
    private bool _loadingCompanies;

    private DataStore Store => App.Store ?? throw new InvalidOperationException("DataStore is not initialized.");

    public SettingsPage()
    {
        InitializeComponent();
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
        _initializingTheme = true;
        ThemeBox.SelectedIndex = App.Config.Theme switch
        {
            "Light" => 1,
            "Dark" => 2,
            _ => 0
        };
        _initializingTheme = false;
    }

    private void ThemeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializingTheme || ThemeBox.SelectedItem is not ComboBoxItem item) return;
        var theme = item.Tag?.ToString() ?? "System";
        App.Config.Theme = theme;
        App.Config.Save();
        App.ApplyTheme(theme);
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
        _logoDraft = c.Logo;
        ShowLogo();

        BankAccountRows.Children.Clear();
        _bankEditors.Clear();
        foreach (var bank in c.BankAccounts.Take(3))
            AddBankRow(bank.BankName, bank.AccountNumber, bank.IfscCode);
        UpdateAddBankButtonState();
    }

    private void UpdateAddBankButtonState()
    {
        AddBankButton.IsEnabled = _bankEditors.Count < 3;
    }

    private void AddBankAccountClicked(object sender, RoutedEventArgs e)
    {
        if (_bankEditors.Count >= 3) return;
        AddBankRow("State Bank of India", "", "");
        UpdateAddBankButtonState();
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
            Header = "Indian Bank",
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
            Padding = new Thickness(8, 7, 8, 7)
        };
        ToolTipService.SetToolTip(removeBtn, "Remove bank account");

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

        var editor = new BankEditors(bankBox, logo, customNameBox, accBox, ifscBox, border);
        removeBtn.Click += (_, _) =>
        {
            _bankEditors.Remove(editor);
            BankAccountRows.Children.Remove(border);
            UpdateAddBankButtonState();
        };

        _bankEditors.Add(editor);
        BankAccountRows.Children.Add(border);
    }

    private void ShowLogo()
    {
        try
        {
            if (string.IsNullOrEmpty(_logoDraft))
            {
                CompanyLogoPreview.Source = null;
                return;
            }
            var comma = _logoDraft.IndexOf(',');
            var bytes = Convert.FromBase64String(_logoDraft[(comma + 1)..]);
            using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            using var writer = new Windows.Storage.Streams.DataWriter(stream);
            writer.WriteBytes(bytes);
            writer.StoreAsync().AsTask().GetAwaiter().GetResult();
            writer.DetachStream();
            stream.Seek(0);
            var image = new BitmapImage();
            image.SetSource(stream);
            CompanyLogoPreview.Source = image;
        }
        catch
        {
            CompanyLogoPreview.Source = null;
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
                BankAccounts = banks
            });
            RefreshCompanyList();
            CompanyStatusBar.Message = "Company settings saved on this PC.";
            CompanyStatusBar.Severity = InfoBarSeverity.Success;
            CompanyStatusBar.IsOpen = true;
            UiMotion.RevealWithMask(CompanyStatusBar);
            await UiMotion.PulseConfirmAsync(SaveCompanyButton, "Saved");
        }
        catch (Exception error)
        {
            CompanyStatusBar.Message = error.Message;
            CompanyStatusBar.Severity = InfoBarSeverity.Error;
            CompanyStatusBar.IsOpen = true;
            UiMotion.RevealWithMask(CompanyStatusBar);
        }
    }

    private async void ChooseLogoClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".png");
            picker.FileTypeFilter.Add(".jpg");
            picker.FileTypeFilter.Add(".jpeg");
            picker.FileTypeFilter.Add(".gif");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
            var file = await picker.PickSingleFileAsync();
            if (file is null) return;

            using var source = new Bitmap(file.Path);
            var scale = Math.Min(1d, Math.Min(512d / source.Width, 512d / source.Height));
            using var resized = new Bitmap(Math.Max(1, (int)Math.Round(source.Width * scale)), Math.Max(1, (int)Math.Round(source.Height * scale)));
            using (var graphics = Graphics.FromImage(resized))
            {
                graphics.Clear(Color.Transparent);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(source, 0, 0, resized.Width, resized.Height);
            }

            using var output = new MemoryStream();
            resized.Save(output, ImageFormat.Png);
            _logoDraft = $"data:image/png;base64,{Convert.ToBase64String(output.ToArray())}";
            ShowLogo();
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
        ShowLogo();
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
            var restore = new Button { Content = "Restore", Padding = new Thickness(12, 5, 12, 5) };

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
    }
}
