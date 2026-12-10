using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace InterestCalculatorNative;

public sealed partial class RegisterPage : Page
{
    private DataStore Store => App.Store ?? throw new InvalidOperationException("DataStore is not initialized.");

    public RegisterPage()
    {
        InitializeComponent();
        UiMotion.BindInfoBars(RegisterStatusBar);
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        Refresh();
    }

    private void Refresh()
    {
        var allNotes = Store.Data.Register.Notes;
        TotalCountText.Text = allNotes.Count.ToString();
        TotalValueText.Text = Format.Money(allNotes.Sum(n => n.Total));
        RegisterSubtitle.Text = $"Active company: {Store.ActiveProfile.DisplayName} — View, edit, print, or export saved debit notes";

        var query = SearchBox.Text?.Trim() ?? "";
        var filtered = allNotes
            .OrderByDescending(n => n.Id)
            .Where(n => $"{n.Number} {n.Buyer} {n.Date}".Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();

        RegisterRows.Children.Clear();
        EmptyStateText.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        for (var i = 0; i < filtered.Count; i++)
        {
            var note = filtered[i];
            var isLast = i == filtered.Count - 1;
            var rowBorder = new Border
            {
                BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AppSeparatorBrush"],
                BorderThickness = new Thickness(0, 0, 0, isLast ? 0 : 1),
                Padding = new Thickness(18, 12, 18, 12)
            };

            var grid = new Grid { ColumnSpacing = 12 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(85) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(105) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(310) });

            var numText = new TextBlock { Text = note.Number, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var dateText = new TextBlock { Text = note.Date, Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"], VerticalAlignment = VerticalAlignment.Center };
            var buyerText = new TextBlock { Text = note.Buyer, FontWeight = Microsoft.UI.Text.FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var totalText = new TextBlock { Text = Format.Money(note.Total), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };

            var pillStyle = (Style)Application.Current.Resources["ApplePillButtonStyle"];
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var openBtn = new Button { Content = "Open", Style = (Style)Application.Current.Resources["ApplePrimaryPillButtonStyle"], MinHeight = 32, Padding = new Thickness(12, 5, 12, 5) };
            var printBtn = new Button { Content = "Print", Style = pillStyle, MinHeight = 32, Padding = new Thickness(12, 5, 12, 5) };
            var pdfBtn = new Button { Content = "Party PDF", Style = pillStyle, MinHeight = 32, Padding = new Thickness(12, 5, 12, 5) };
            var delBtn = new Button { Content = new SymbolIcon(Symbol.Delete), Style = pillStyle, MinHeight = 32, Padding = new Thickness(9, 5, 9, 5) };
            ToolTipService.SetToolTip(delBtn, "Move to Trash");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(delBtn, $"Delete {note.Number}");

            openBtn.Click += (_, _) => App.MainAppWindow.OpenCalculatorForNote(note.Id);
            printBtn.Click += async (_, _) => await ReprintNoteAsync(note, printBtn);
            pdfBtn.Click += async (_, _) => await ExportNotePdfAsync(note, pdfBtn);
            delBtn.Click += (_, _) => DeleteNote(note.Id);

            actions.Children.Add(openBtn);
            actions.Children.Add(printBtn);
            actions.Children.Add(pdfBtn);
            actions.Children.Add(delBtn);

            Grid.SetColumn(numText, 0);
            Grid.SetColumn(dateText, 1);
            Grid.SetColumn(buyerText, 2);
            Grid.SetColumn(totalText, 3);
            Grid.SetColumn(actions, 4);

            grid.Children.Add(numText);
            grid.Children.Add(dateText);
            grid.Children.Add(buyerText);
            grid.Children.Add(totalText);
            grid.Children.Add(actions);

            rowBorder.Child = grid;
            RegisterRows.Children.Add(rowBorder);
        }
    }

    private static CalculationResult ComputeResultForNote(NoteRecord note)
    {
        var f = note.Data.Fields;
        var multi = f.GetValueOrDefault("mode") == "multi";
        var payments = note.Data.Payments
            .Where(p => p.Count >= 2 && (!string.IsNullOrWhiteSpace(p[0]) || !string.IsNullOrWhiteSpace(p[1])))
            .Select(p => new PaymentInput(Format.ParseDate(p[0]), Format.ParseMoney(p[1], "payment amount")))
            .ToList();
        var bills = multi
            ? note.Data.Bills.Select(b => new BillInput(b.ElementAtOrDefault(0)?.Trim() ?? "", Format.ParseDate(b.ElementAtOrDefault(1)), Format.ParseMoney(b.ElementAtOrDefault(2), "bill amount"))).ToList()
            : [];

        var input = new CalculationInput
        {
            MultipleBills = multi,
            Gross = multi ? bills.Sum(b => b.Amount) : Format.ParseMoney(f.GetValueOrDefault("amount"), "bill amount"),
            GstPercent = Format.ParseMoney(f.GetValueOrDefault("gst", "5"), "GST rate"),
            BillDate = multi ? bills.MinBy(b => b.Date)?.Date ?? default : Format.ParseDate(f.GetValueOrDefault("bill")),
            GraceDays = int.TryParse(f.GetValueOrDefault("grace"), out var grace) ? grace : 0,
            AnnualRatePercent = Format.ParseMoney(f.GetValueOrDefault("rate"), "annual interest rate"),
            ExcludeInvoiceGst = f.GetValueOrDefault("basis") == "net",
            ApplyInterestGst = f.GetValueOrDefault("tax", "yes") != "no",
            Bills = bills,
            Payments = payments
        };

        return InterestEngine.Calculate(input);
    }

    private static NoteSnapshot EnsureNoteNo(NoteRecord note)
    {
        var fields = new Dictionary<string, string>(note.Data.Fields);
        fields["noteNo"] = note.Number;
        return new NoteSnapshot { Fields = fields, Bills = note.Data.Bills, Payments = note.Data.Payments };
    }

    private async Task ReprintNoteAsync(NoteRecord note, Button printBtn)
    {
        if (!printBtn.IsEnabled) return;
        printBtn.IsEnabled = false;
        printBtn.Content = "Opening...";
        try
        {
            var result = ComputeResultForNote(note);
            await App.PrintService.PrintAsync(App.MainAppWindow, EnsureNoteNo(note), result, Store.Data.Company);
        }
        catch (Exception ex)
        {
            RegisterStatusBar.Message = "Could not print: " + ex.Message;
            RegisterStatusBar.Severity = InfoBarSeverity.Error;
            RegisterStatusBar.IsOpen = true;
        }
        finally
        {
            printBtn.Content = "Print";
            printBtn.IsEnabled = true;
        }
    }

    private async Task ExportNotePdfAsync(NoteRecord note, Button pdfBtn)
    {
        if (!pdfBtn.IsEnabled) return;
        pdfBtn.IsEnabled = false;
        pdfBtn.Content = "Saving...";
        try
        {
            var result = ComputeResultForNote(note);
            var picker = new FileSavePicker { SuggestedFileName = $"{note.Buyer.Trim()} - PDN {note.Id}" };
            picker.FileTypeChoices.Add("PDF document", [".pdf"]);
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
            var file = await picker.PickSaveFileAsync();
            if (file is null) return;

            var snapshot = EnsureNoteNo(note);
            var company = Store.Data.Company;
            await Task.Run(() => PdfRenderer.Create(file.Path, snapshot, result, company, true));
            RegisterStatusBar.Message = $"Saved Party PDF for {note.Number}.";
            RegisterStatusBar.Severity = InfoBarSeverity.Success;
            RegisterStatusBar.IsOpen = true;
        }
        catch (Exception ex)
        {
            RegisterStatusBar.Message = "Could not save PDF: " + ex.Message;
            RegisterStatusBar.Severity = InfoBarSeverity.Error;
            RegisterStatusBar.IsOpen = true;
        }
        finally
        {
            pdfBtn.Content = "Party PDF";
            pdfBtn.IsEnabled = true;
        }
    }

    private void DeleteNote(int id)
    {
        try
        {
            Store.Delete(id);
            Refresh();
            RegisterStatusBar.Message = $"Moved PDN/{id} to Trash (recoverable in Settings).";
            RegisterStatusBar.Severity = InfoBarSeverity.Informational;
            RegisterStatusBar.IsOpen = true;
        }
        catch (Exception ex)
        {
            RegisterStatusBar.Message = ex.Message;
            RegisterStatusBar.Severity = InfoBarSeverity.Error;
            RegisterStatusBar.IsOpen = true;
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => Refresh();
    private void NewNote_Click(object sender, RoutedEventArgs e) => App.MainAppWindow.OpenCalculatorForNote(null);
}
