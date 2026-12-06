using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace InterestCalculatorNative;

public sealed partial class MainPage : Page
{
    private sealed record PaymentEditors(TextBox Date, TextBox Amount, Grid Container);
    private sealed record BillEditors(TextBox Number, TextBox Date, TextBox Amount, Grid Container);
    private readonly List<PaymentEditors> _payments = [];
    private readonly List<BillEditors> _bills = [];
    private readonly DataStore _store;
    private CalculationResult? _calculation;
    private int? _activeId;
    private int? _lastSavedId;
    private bool _loading;
    private bool _formattingDate;
    private string _logoDraft = "";

    public MainPage()
    {
        InitializeComponent();
        _store = new DataStore();
        StorageLocation.Text = $"Saved on this PC: {_store.FilePath}";
        SettingsDataPath.Text = _store.FilePath;
        NoteDateBox.Text = Format.Date(DateOnly.FromDateTime(DateTime.Now));
        foreach (var box in new[] { AmountBox, GstBox, BillDateBox, GraceBox, RateBox, BuyerBox, BuyerAddressBox,
                     BuyerCityBox, BuyerGstBox, InvoiceNumberBox, NoteDateBox, RemarksBox })
            box.TextChanged += (_, _) => Recalculate();
        BillDateBox.TextChanged += FormatDateInput;
        NoteDateBox.TextChanged += FormatDateInput;
        BasisBox.SelectionChanged += (_, _) => Recalculate();
        TaxBox.SelectionChanged += (_, _) => Recalculate();
        AddPayment();
        RefreshRegister();
        ShowCompany();
        Recalculate();
        Loaded += (_, _) => RegisterPrinting();
        Unloaded += (_, _) => UnregisterPrinting();
    }

    private static TextBlock Label(string value, double width = 0) => new()
    {
        Text = value, Width = width == 0 ? double.NaN : width, VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };
    private static Button SmallButton(string text) => new() { Content = text, Padding = new Thickness(10, 6, 10, 6), MinWidth = 0 };

    private void AddPayment(string date = "", string amount = "")
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var dateBox = new TextBox { Header = "Payment date", PlaceholderText = "dd-mm-yyyy", Text = date };
        var amountBox = new TextBox { Header = "Amount received (₹)", Text = amount };
        var remove = SmallButton("Remove");
        Grid.SetColumn(dateBox, 0); Grid.SetColumn(amountBox, 1); Grid.SetColumn(remove, 2);
        remove.VerticalAlignment = VerticalAlignment.Bottom;
        grid.Children.Add(dateBox); grid.Children.Add(amountBox); grid.Children.Add(remove);
        var row = new PaymentEditors(dateBox, amountBox, grid);
        remove.Click += (_, _) => { _payments.Remove(row); PaymentRows.Children.Remove(grid); Recalculate(); };
        dateBox.TextChanged += FormatDateInput;
        dateBox.TextChanged += (_, _) => Recalculate(); amountBox.TextChanged += (_, _) => Recalculate();
        _payments.Add(row); PaymentRows.Children.Add(grid);
    }

    private void AddBill(string number = "", string date = "", string amount = "")
    {
        var grid = new Grid { ColumnSpacing = 12 };
        for (var i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var numberBox = new TextBox { Header = "Bill number", Text = number };
        var dateBox = new TextBox { Header = "Bill date", PlaceholderText = "dd-mm-yyyy", Text = date };
        var amountBox = new TextBox { Header = "Amount incl. GST (₹)", Text = amount };
        var remove = SmallButton("Remove"); remove.VerticalAlignment = VerticalAlignment.Bottom;
        Grid.SetColumn(numberBox, 0); Grid.SetColumn(dateBox, 1); Grid.SetColumn(amountBox, 2); Grid.SetColumn(remove, 3);
        grid.Children.Add(numberBox); grid.Children.Add(dateBox); grid.Children.Add(amountBox); grid.Children.Add(remove);
        var row = new BillEditors(numberBox, dateBox, amountBox, grid);
        remove.Click += (_, _) => { _bills.Remove(row); InvoiceRows.Children.Remove(grid); Recalculate(); };
        numberBox.TextChanged += (_, _) => Recalculate(); dateBox.TextChanged += FormatDateInput;
        dateBox.TextChanged += (_, _) => Recalculate(); amountBox.TextChanged += (_, _) => Recalculate();
        _bills.Add(row); InvoiceRows.Children.Add(grid);
    }

    private CalculationInput ReadInput()
    {
        var multi = ModeBox.SelectedIndex == 1;
        var payments = _payments.Where(p => !string.IsNullOrWhiteSpace(p.Date.Text) || !string.IsNullOrWhiteSpace(p.Amount.Text))
            .Select(p => new PaymentInput(Format.ParseDate(p.Date.Text), Format.ParseMoney(p.Amount.Text, "payment amount"))).ToList();
        var bills = multi ? _bills.Select(b => new BillInput(b.Number.Text.Trim(), Format.ParseDate(b.Date.Text), Format.ParseMoney(b.Amount.Text, "bill amount"))).ToList() : [];
        return new CalculationInput
        {
            MultipleBills = multi, Gross = multi ? bills.Sum(b => b.Amount) : Format.ParseMoney(AmountBox.Text, "bill amount"),
            GstPercent = Format.ParseMoney(GstBox.Text, "GST rate"), BillDate = multi ? bills.MinBy(b => b.Date)?.Date ?? default : Format.ParseDate(BillDateBox.Text),
            GraceDays = int.TryParse(GraceBox.Text, out var grace) ? grace : throw new ArgumentException("Enter grace days as a whole number."),
            AnnualRatePercent = Format.ParseMoney(RateBox.Text, "annual interest rate"), ExcludeInvoiceGst = BasisBox.SelectedIndex == 1,
            ApplyInterestGst = TaxBox.SelectedIndex == 0, Bills = bills, Payments = payments
        };
    }

    private void FormatDateInput(object sender, TextChangedEventArgs e)
    {
        if (_loading || _formattingDate || sender is not TextBox box) return;
        var digits = new string(box.Text.Where(char.IsDigit).Take(8).ToArray());
        var text = digits.Length <= 2 ? digits : digits[..2] + "-" + digits[2..Math.Min(4, digits.Length)];
        if (digits.Length >= 2 && digits.Length <= 4) text += "-";
        if (digits.Length > 4) text += "-" + digits[4..];
        if (box.Text == text) return;
        _formattingDate = true;
        box.Text = text;
        box.SelectionStart = text.Length;
        _formattingDate = false;
    }

    private void Recalculate()
    {
        if (_loading || PaymentRows is null || ModeBox is null) return;
        try
        {
            var input = ReadInput();
            _calculation = InterestEngine.Calculate(input);
            CalculationError.Text = "";
            AsOfBox.Text = Format.Date(_calculation.CalculatedUpTo);
            MetricAsOf.Text = Format.Date(_calculation.CalculatedUpTo);
            MetricDue.Text = input.MultipleBills ? "See each bill" : Format.Date(_calculation.DueDate);
            MetricPayments.Text = Format.Money(_calculation.TotalPayments);
            MetricPrincipal.Text = Format.Money(_calculation.PrincipalDue);
            MetricInterest.Text = Format.Money(_calculation.InterestBeforeGst);
            MetricInterestGst.Text = Format.Money(_calculation.GstOnInterest);
            MetricInterestRound.Text = Format.Money(_calculation.InterestRoundOff);
            MetricInterestTotal.Text = Format.Money(_calculation.InterestIncludingGst);
            MetricExtra.Text = Format.Money(_calculation.ExtraPayment);
            MetricReceived.Text = Format.Money(_calculation.InterestReceived);
            MetricRemaining.Text = Format.Money(_calculation.InterestDue);
            MetricCredit.Text = Format.Money(_calculation.ExcessCredit);
            MetricNetRound.Text = Format.Money(_calculation.NetRoundOff);
            MetricNet.Text = Format.Money(_calculation.NetPayable);
            BreakdownRows.Children.Clear();
            foreach (var row in _calculation.Rows)
                BreakdownRows.Children.Add(Label($"{(row.Bill.Length > 0 ? row.Bill + " · " : "")}{Format.Date(row.From)}  →  {Format.Date(row.To)}     {row.Days} days     {Format.Money(row.Opening)}  −  {Format.Money(row.Payment)}     Interest {Format.Money(row.Interest)}     Balance {Format.Money(row.Closing)}"));
        }
        catch (Exception error)
        {
            _calculation = null;
            AsOfBox.Text = "";
            CalculationError.Text = error.Message;
            MetricNet.Text = "";
            BreakdownRows.Children.Clear();
        }
    }

    private NoteSnapshot Snapshot()
    {
        var fields = new Dictionary<string, string>
        {
            ["mode"] = ModeBox.SelectedIndex == 1 ? "multi" : "single", ["amount"] = AmountBox.Text, ["gst"] = GstBox.Text,
            ["bill"] = BillDateBox.Text, ["grace"] = GraceBox.Text, ["rate"] = RateBox.Text,
            ["basis"] = BasisBox.SelectedIndex == 1 ? "net" : "gross", ["tax"] = TaxBox.SelectedIndex == 0 ? "yes" : "no",
            ["buyer"] = BuyerBox.Text, ["buyerAddress"] = BuyerAddressBox.Text, ["buyerCityState"] = BuyerCityBox.Text,
            ["buyerGST"] = BuyerGstBox.Text, ["invoice"] = InvoiceNumberBox.Text, ["noteDate"] = NoteDateBox.Text,
            ["remarks"] = RemarksBox.Text
        };
        return new NoteSnapshot { Fields = fields,
            Bills = _bills.Select(b => new List<string> { b.Number.Text, b.Date.Text, b.Amount.Text }).ToList(),
            Payments = _payments.Select(p => new List<string> { p.Date.Text, p.Amount.Text }).ToList() };
    }

    private void RestoreSnapshot(NoteSnapshot snapshot)
    {
        _loading = true;
        var f = snapshot.Fields;
        ModeBox.SelectedIndex = f.GetValueOrDefault("mode") == "multi" ? 1 : 0;
        AmountBox.Text = f.GetValueOrDefault("amount", ""); GstBox.Text = f.GetValueOrDefault("gst", "5");
        BillDateBox.Text = f.GetValueOrDefault("bill", ""); GraceBox.Text = f.GetValueOrDefault("grace", "");
        RateBox.Text = f.GetValueOrDefault("rate", ""); BasisBox.SelectedIndex = f.GetValueOrDefault("basis") == "net" ? 1 : 0;
        TaxBox.SelectedIndex = f.GetValueOrDefault("tax") == "no" ? 1 : 0;
        BuyerBox.Text = f.GetValueOrDefault("buyer", ""); BuyerAddressBox.Text = f.GetValueOrDefault("buyerAddress", "");
        BuyerCityBox.Text = f.GetValueOrDefault("buyerCityState", ""); BuyerGstBox.Text = f.GetValueOrDefault("buyerGST", "");
        InvoiceNumberBox.Text = f.GetValueOrDefault("invoice", ""); NoteDateBox.Text = f.GetValueOrDefault("noteDate", "");
        RemarksBox.Text = f.GetValueOrDefault("remarks", "");
        PaymentRows.Children.Clear(); _payments.Clear(); InvoiceRows.Children.Clear(); _bills.Clear();
        foreach (var bill in snapshot.Bills) AddBill(bill.ElementAtOrDefault(0) ?? "", bill.ElementAtOrDefault(1) ?? "", bill.ElementAtOrDefault(2) ?? "");
        foreach (var payment in snapshot.Payments) AddPayment(payment.ElementAtOrDefault(0) ?? "", payment.ElementAtOrDefault(1) ?? "");
        if (_payments.Count == 0) AddPayment();
        MultiSection.Visibility = ModeBox.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        _loading = false; Recalculate();
    }

    private void RefreshRegister()
    {
        RegisterRows.Children.Clear();
        var query = RegisterSearch.Text?.Trim() ?? "";
        foreach (var note in _store.Data.Register.Notes.OrderByDescending(n => n.Id))
        {
            if (!($"{note.Number} {note.Buyer} {note.Date}".Contains(query, StringComparison.OrdinalIgnoreCase))) continue;
            var grid = new Grid { ColumnSpacing = 10, Padding = new Thickness(10), Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 247, 249, 251)) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var values = new[] { Label(note.Number), Label(note.Date), Label(note.Buyer), Label(Format.Money(note.Total)) };
            for (var i = 0; i < values.Length; i++) { Grid.SetColumn(values[i], i); grid.Children.Add(values[i]); }
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            foreach (var (caption, action) in new (string, Action)[]
            {
                ("Edit", () => LoadNote(note.Id)), ("Reprint", () => { LoadNote(note.Id); _ = PrintNative(false); }),
                ("Save Party PDF", () => { LoadNote(note.Id); _ = PrintNative(true); }), ("Delete", () => DeleteNote(note.Id))
            })
            { var button = SmallButton(caption); button.Click += (_, _) => action(); actions.Children.Add(button); }
            Grid.SetColumn(actions, 4); grid.Children.Add(actions); RegisterRows.Children.Add(grid);
        }
        RegisterCount.Text = $"{_store.Data.Register.Notes.Count} saved debit note(s)";
        NoteNumberBox.Text = $"PDN/{_activeId ?? _store.NextAvailableNumber()}";
        RenderDeleted();
    }

    private void RenderDeleted()
    {
        DeletedRows.Children.Clear();
        foreach (var note in _store.Data.Register.Deleted.OrderByDescending(n => n.DeletedAt))
        {
            var grid = new Grid { ColumnSpacing = 10 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var number = Label(note.Number);
            var party = Label(note.Buyer);
            var restore = SmallButton("Restore");
            Grid.SetColumn(party, 1); Grid.SetColumn(restore, 2); grid.Children.Add(number); grid.Children.Add(party); grid.Children.Add(restore);
            restore.Click += (_, _) => { try { var result = _store.Restore(note.TrashId); DeletedStatus.Text = $"Restored {result.Buyer} as {result.Number}."; RefreshRegister(); } catch (Exception e) { DeletedStatus.Text = e.Message; } };
            DeletedRows.Children.Add(grid);
        }
    }

    private void LoadNote(int id)
    {
        var note = _store.Data.Register.Notes.FirstOrDefault(n => n.Id == id);
        if (note is null) return;
        _activeId = id; RestoreSnapshot(note.Data); RefreshRegister();
        SaveButton.Visibility = Visibility.Visible; PrintButton.Visibility = PdfButton.Visibility = NewButton.Visibility = Visibility.Collapsed;
        SaveStatus.Text = $"Editing {note.Number}";
    }

    private void DeleteNote(int id)
    {
        try { _store.Delete(id); if (_activeId == id) NewNote(); else RefreshRegister(); }
        catch (Exception error) { SaveStatus.Text = error.Message; }
    }

    private void NewNote()
    {
        _activeId = _lastSavedId = null;
        RestoreSnapshot(new NoteSnapshot { Fields = new Dictionary<string, string> { ["gst"] = "5", ["noteDate"] = Format.Date(DateOnly.FromDateTime(DateTime.Now)) } });
        SaveButton.Visibility = Visibility.Visible;
        PrintButton.Visibility = PdfButton.Visibility = NewButton.Visibility = Visibility.Collapsed;
        SaveStatus.Text = ""; RefreshRegister();
        CalculatorScroll.ChangeView(null, 0, null);
    }

    private void SaveClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            Recalculate(); if (_calculation is null) throw new InvalidOperationException("Complete valid bill and payment details first.");
            if (string.IsNullOrWhiteSpace(BuyerBox.Text) || string.IsNullOrWhiteSpace(NoteDateBox.Text) ||
                (ModeBox.SelectedIndex == 0 && string.IsNullOrWhiteSpace(InvoiceNumberBox.Text)))
                throw new InvalidOperationException("Complete buyer, debit note date and invoice reference.");
            Format.ParseDate(NoteDateBox.Text);
            var note = _store.SaveNote(_activeId, Snapshot(), _calculation.NetPayable);
            _activeId = _lastSavedId = note.Id; SaveStatus.Text = $"PDN {note.Id} saved.";
            SaveButton.Visibility = Visibility.Collapsed;
            PrintButton.Visibility = PdfButton.Visibility = NewButton.Visibility = Visibility.Visible;
            RefreshRegister();
        }
        catch (Exception error) { SaveStatus.Text = "Not saved: " + error.Message; }
    }

    private void OpenSettings(object sender, RoutedEventArgs e) { CalculatorView.Visibility = Visibility.Collapsed; SettingsView.Visibility = Visibility.Visible; ShowCompany(); RenderDeleted(); }
    private void BackClicked(object sender, RoutedEventArgs e) { SettingsView.Visibility = Visibility.Collapsed; CalculatorView.Visibility = Visibility.Visible; }
    private void AddPaymentClicked(object sender, RoutedEventArgs e) => AddPayment();
    private void AddInvoiceClicked(object sender, RoutedEventArgs e) => AddBill();
    private void SearchChanged(object sender, TextChangedEventArgs e) { if (_store is not null) RefreshRegister(); }
    private void ModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MultiSection is null) return;
        MultiSection.Visibility = ModeBox.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        AmountBox.Visibility = BillDateBox.Visibility = InvoiceNumberBox.Visibility = ModeBox.SelectedIndex == 1 ? Visibility.Collapsed : Visibility.Visible;
        if (ModeBox.SelectedIndex == 1 && _bills.Count == 0) AddBill();
        Recalculate();
    }
    private void NewClicked(object sender, RoutedEventArgs e) => NewNote();
    private void OpenDataFolderClicked(object sender, RoutedEventArgs e) => Process.Start(new ProcessStartInfo("explorer.exe", _store.Folder) { UseShellExecute = true });

    private void ShowCompany()
    {
        var c = _store.Data.Company;
        CompanyNameBox.Text = c.Name; CompanyAddressBox.Text = c.Address; CompanyGstBox.Text = c.Gst;
        CompanyMobileBox.Text = c.Mobile; CompanyEmailBox.Text = c.Email; _logoDraft = c.Logo;
        ShowLogo();
    }
    private void ShowLogo()
    {
        try
        {
            if (string.IsNullOrEmpty(_logoDraft)) { CompanyLogoPreview.Source = null; return; }
            var comma = _logoDraft.IndexOf(',');
            var bytes = Convert.FromBase64String(_logoDraft[(comma + 1)..]);
            using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            using var writer = new Windows.Storage.Streams.DataWriter(stream);
            writer.WriteBytes(bytes);
            writer.StoreAsync().AsTask().GetAwaiter().GetResult();
            writer.DetachStream();
            stream.Seek(0); var image = new BitmapImage(); image.SetSource(stream); CompanyLogoPreview.Source = image;
        }
        catch { CompanyLogoPreview.Source = null; }
    }
    private void SaveCompanyClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            _store.Data.Company = new CompanyData { Name = CompanyNameBox.Text.Trim(), Address = CompanyAddressBox.Text.Trim(),
                Gst = CompanyGstBox.Text.Trim(), Mobile = CompanyMobileBox.Text.Trim(), Email = CompanyEmailBox.Text.Trim(), Logo = _logoDraft };
            _store.Save(); CompanyStatus.Text = "Company settings saved on this PC.";
        }
        catch (Exception error) { CompanyStatus.Text = error.Message; }
    }
    private async void ChooseLogoClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".png"); picker.FileTypeFilter.Add(".jpg"); picker.FileTypeFilter.Add(".jpeg");
            picker.FileTypeFilter.Add(".gif");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
            var file = await picker.PickSingleFileAsync(); if (file is null) return;
            using var source = new Bitmap(file.Path);
            var scale = Math.Min(1d, Math.Min(512d / source.Width, 512d / source.Height));
            using var resized = new Bitmap(Math.Max(1, (int)Math.Round(source.Width * scale)), Math.Max(1, (int)Math.Round(source.Height * scale)));
            using (var graphics = Graphics.FromImage(resized))
            {
                graphics.Clear(System.Drawing.Color.Transparent);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(source, 0, 0, resized.Width, resized.Height);
            }
            using var output = new MemoryStream();
            resized.Save(output, ImageFormat.Png);
            _logoDraft = $"data:image/png;base64,{Convert.ToBase64String(output.ToArray())}";
            ShowLogo(); CompanyStatus.Text = "Logo ready. Save company settings to keep it.";
        }
        catch (Exception error) { CompanyStatus.Text = error.Message; }
    }
    private void RemoveLogoClicked(object sender, RoutedEventArgs e) { _logoDraft = ""; ShowLogo(); }

    private async void ExportBackupClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileSavePicker { SuggestedFileName = "interest-calculator-backup" };
            picker.FileTypeChoices.Add("JSON backup", new List<string> { ".json" });
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
            var file = await picker.PickSaveFileAsync(); if (file is null) return;
            _store.ExportBackup(file.Path); BackupStatus.Text = "Backup saved.";
        }
        catch (Exception error) { BackupStatus.Text = error.Message; }
    }
    private async void RestoreBackupClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker(); picker.FileTypeFilter.Add(".json");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
            var file = await picker.PickSingleFileAsync(); if (file is null) return;
            var dialog = new ContentDialog { Title = "Replace saved data?", Content = "The selected backup will replace the current PDNs and company settings.",
                PrimaryButtonText = "Restore", CloseButtonText = "Cancel", XamlRoot = XamlRoot };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            _store.RestoreBackup(file.Path); ShowCompany(); NewNote(); BackupStatus.Text = "Backup restored.";
        }
        catch (Exception error) { BackupStatus.Text = error.Message; }
    }

    private async void ImportLedgerClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var bills = new List<BillInput>();
            var payments = new List<PaymentInput>();
            var lines = LedgerBox.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < lines.Length; i++)
            {
                var cells = lines[i].Split('\t').Select(c => c.Trim()).ToArray();
                if (cells.Length < 5 || cells.All(string.IsNullOrEmpty) || cells[0].Equals("Date", StringComparison.OrdinalIgnoreCase)) continue;
                var dateText = cells[0].Replace('/', '-');
                var ledgerDate = Format.ParseDate(dateText);
                var type = cells[1].ToUpperInvariant();
                var tail = cells.Skip(3).ToList();
                if (tail.Count >= 4 && tail[0] == "") tail.RemoveAt(0);
                static decimal Amount(string? value) => Format.ParseMoney((value ?? "").Replace(",", "").Replace("₹", "").Trim(), "ledger amount");
                if (type == "SL")
                {
                    var number = Regex.Replace(cells[2], @"^Sales Bill\s*[-:]?\s*", "", RegexOptions.IgnoreCase).Trim();
                    var amount = Amount(tail.ElementAtOrDefault(0));
                    if (number.Length == 0 || amount <= 0) throw new ArgumentException($"Invalid bill on row {i + 1}.");
                    bills.Add(new BillInput(number, ledgerDate, amount));
                }
                else if (type == "BB")
                {
                    var amount = Amount(tail.ElementAtOrDefault(1));
                    if (amount <= 0) throw new ArgumentException($"Invalid credit on row {i + 1}.");
                    payments.Add(new PaymentInput(ledgerDate, amount));
                }
                else throw new ArgumentException($"Unsupported transaction on row {i + 1}: {type}.");
            }
            if (bills.Count == 0 || payments.Count == 0) throw new ArgumentException("Import requires sales bills and bank receipts.");
            var dialog = new ContentDialog { Title = "Replace current entries?", Content = $"Import {bills.Count} bill(s) and {payments.Count} payment(s). Review them before printing.",
                PrimaryButtonText = "Import", CloseButtonText = "Cancel", XamlRoot = XamlRoot };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            _loading = true;
            InvoiceRows.Children.Clear(); _bills.Clear(); PaymentRows.Children.Clear(); _payments.Clear();
            foreach (var bill in bills) AddBill(bill.Number, Format.Date(bill.Date), bill.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var payment in payments) AddPayment(Format.Date(payment.Date), payment.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            _loading = false; Recalculate();
            ImportStatus.Text = $"Imported {bills.Count} bills and {payments.Count} payments. Verify dates and totals.";
        }
        catch (Exception error) { _loading = false; ImportStatus.Text = error.Message; }
    }
    private void PrintClicked(object sender, RoutedEventArgs e) => _ = PrintNative(false);
    private void PdfClicked(object sender, RoutedEventArgs e) => _ = PrintNative(true);
}
