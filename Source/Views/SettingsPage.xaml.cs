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
    private string _logoDraft = "";
    private bool _initializingTheme;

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
        ShowCompany();
        RenderDeleted();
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

            var choice = await dialog.ShowAsync();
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

    private void SaveCompanyClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            Store.Data.Company = new CompanyData
            {
                Name = CompanyNameBox.Text.Trim(),
                Address = CompanyAddressBox.Text.Trim(),
                Gst = CompanyGstBox.Text.Trim(),
                Mobile = CompanyMobileBox.Text.Trim(),
                Email = CompanyEmailBox.Text.Trim(),
                Logo = _logoDraft
            };
            Store.Save();
            CompanyStatusBar.Message = "Company settings saved on this PC.";
            CompanyStatusBar.Severity = InfoBarSeverity.Success;
            CompanyStatusBar.IsOpen = true;
        }
        catch (Exception error)
        {
            CompanyStatusBar.Message = error.Message;
            CompanyStatusBar.Severity = InfoBarSeverity.Error;
            CompanyStatusBar.IsOpen = true;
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
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

            Store.RestoreBackup(file.Path);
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
