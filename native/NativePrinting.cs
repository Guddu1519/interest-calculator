using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Printing;
using Windows.Graphics.Printing;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace InterestCalculatorNative;

public sealed partial class MainPage
{
    private PrintDocument? _printDocument;
    private IPrintDocumentSource? _printSource;
    private PrintManager? _printManager;
    private readonly List<UIElement> _printPages = [];

    private void RegisterPrinting()
    {
        var handle = WindowNative.GetWindowHandle(App.MainAppWindow);
        _printManager = PrintManagerInterop.GetForWindow(handle);
        _printManager.PrintTaskRequested += PrintTaskRequested;
        _printDocument = new PrintDocument();
        _printSource = _printDocument.DocumentSource;
        _printDocument.Paginate += PrintPaginate;
        _printDocument.GetPreviewPage += PrintPreviewPage;
        _printDocument.AddPages += PrintAddPages;
    }

    private void UnregisterPrinting()
    {
        if (_printManager is not null) _printManager.PrintTaskRequested -= PrintTaskRequested;
        if (_printDocument is null) return;
        _printDocument.Paginate -= PrintPaginate;
        _printDocument.GetPreviewPage -= PrintPreviewPage;
        _printDocument.AddPages -= PrintAddPages;
    }

    private void PrintTaskRequested(PrintManager sender, PrintTaskRequestedEventArgs args)
    {
        args.Request.CreatePrintTask($"Interest Debit Note {NoteNumberBox.Text}", source => source.SetSource(_printSource));
    }

    private void PrintPaginate(object sender, PaginateEventArgs e)
    {
        _printPages.Clear();
        if (_calculation is null) { _printDocument?.SetPreviewPageCount(0, PreviewPageCountType.Final); return; }
        var options = (PrintTaskOptions)e.PrintTaskOptions;
        var description = options.GetPageDescription(0);
        foreach (var copy in new[] { "PARTY COPY", "OFFICE COPY" })
        {
            var bills = _calculation.Bills;
            var payments = _payments.Where(p => p.Date.Text.Length > 0 && p.Amount.Text.Length > 0).ToList();
            _printPages.Add(BuildPrintPage(copy, description.PageSize.Width, description.PageSize.Height,
                bills.Take(8).ToList(), payments.Take(8).Select(p => (p.Date.Text, p.Amount.Text)).ToList(), false));
            var remainingBills = bills.Skip(8).ToList();
            var remainingPayments = payments.Skip(8).Select(p => (p.Date.Text, p.Amount.Text)).ToList();
            while (remainingBills.Count > 0 || remainingPayments.Count > 0)
            {
                _printPages.Add(BuildPrintPage(copy, description.PageSize.Width, description.PageSize.Height,
                    remainingBills.Take(16).ToList(), remainingPayments.Take(16).ToList(), true));
                remainingBills = remainingBills.Skip(16).ToList();
                remainingPayments = remainingPayments.Skip(16).ToList();
            }
        }
        _printDocument?.SetPreviewPageCount(_printPages.Count, PreviewPageCountType.Final);
    }

    private static TextBlock PrintText(string text, double size = 11, bool bold = false) => new()
    {
        Text = text, FontSize = size, FontWeight = new Windows.UI.Text.FontWeight { Weight = (ushort)(bold ? 700 : 400) },
        Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 23, 37, 54)), TextWrapping = TextWrapping.Wrap
    };

    private UIElement BuildPrintPage(string copy, double width, double height, List<BillResult> bills, List<(string Date, string Amount)> payments, bool continuation)
    {
        var outer = new Grid { Width = width, Height = height, Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 255, 255)), Padding = new Thickness(45) };
        var body = new StackPanel { Spacing = 9 };
        outer.Children.Add(body);
        body.Children.Add(PrintText(copy + (continuation ? " — CONTINUATION" : ""), 11, true));
        if (!continuation)
        {
            var company = _store.Data.Company;
            if (CompanyLogoPreview.Source is not null)
                body.Children.Add(new Image { Source = CompanyLogoPreview.Source, Width = 83, Height = 49, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left });
            body.Children.Add(new TextBlock { Text = company.Name, FontSize = 25, HorizontalAlignment = HorizontalAlignment.Center,
                FontWeight = new Windows.UI.Text.FontWeight { Weight = 700 } });
            body.Children.Add(new TextBlock { Text = company.Address.Replace('\n', ' '), HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            body.Children.Add(new TextBlock { Text = string.Join(" | ", new[] { company.Gst.Length > 0 ? "GSTIN: " + company.Gst : "", company.Mobile, company.Email }.Where(v => v.Length > 0)),
                HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            body.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 36, 55, 76)), Margin = new Thickness(0, 4, 0, 4) });
            body.Children.Add(new TextBlock { Text = "INTEREST DEBIT NOTE", FontSize = 17, HorizontalAlignment = HorizontalAlignment.Center,
                FontWeight = new Windows.UI.Text.FontWeight { Weight = 700 } });
            body.Children.Add(PrintText("M/S : " + BuyerBox.Text, 12, true));
            body.Children.Add(PrintText("Address : " + BuyerAddressBox.Text));
            if (BuyerCityBox.Text.Length > 0) body.Children.Add(PrintText("City & State : " + BuyerCityBox.Text));
            if (BuyerGstBox.Text.Length > 0) body.Children.Add(PrintText("GSTIN: " + BuyerGstBox.Text));
            body.Children.Add(PrintText("Debit Note No.: " + NoteNumberBox.Text, 11, true));
            body.Children.Add(PrintText("Debit Note Date: " + NoteDateBox.Text + "     Grace: " + GraceBox.Text + " days     Rate: " + RateBox.Text + "% P.A."));
            if (ModeBox.SelectedIndex == 0 && _calculation is not null)
            {
                body.Children.Add(PrintText("Invoice: " + InvoiceNumberBox.Text + " | Bill date: " + BillDateBox.Text));
                body.Children.Add(PrintText(_calculation.ClearedOn is null ? "Bill not fully cleared as of " + Format.Date(_calculation.CalculatedUpTo) :
                    $"Cleared on: {Format.Date(_calculation.ClearedOn.Value)}     Total days: {_calculation.TotalDays}     Interest days: {_calculation.InterestDays}", 11, true));
            }
            if (_calculation is not null)
            {
                body.Children.Add(PrintText("Interest before GST: " + Format.Money(_calculation.InterestBeforeGst) +
                    "     GST on interest: " + Format.Money(_calculation.GstOnInterest) +
                    "     Interest due: " + Format.Money(_calculation.InterestDue)));
                body.Children.Add(new Border { Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 239, 243, 248)), Padding = new Thickness(12),
                    Child = PrintText("Net amount payable: " + Format.Money(_calculation.NetPayable), 18, true) });
            }
            if (RemarksBox.Text.Length > 0) body.Children.Add(PrintText("Note : " + RemarksBox.Text));
        }
        if (bills.Count > 0)
        {
            body.Children.Add(PrintText("BILL-WISE INTEREST DETAILS", 12, true));
            body.Children.Add(PrintText("Bill        Date              Due date        Total days    Interest days       Amount         Principal due       Interest", 8, true));
            foreach (var bill in bills)
                body.Children.Add(PrintText($"{bill.Number}     {Format.Date(bill.Date)}     {Format.Date(bill.Due)}     {bill.TotalDays?.ToString() ?? "—"}     {bill.InterestDays}     {Format.Money(bill.Amount)}     {Format.Money(bill.PrincipalDue)}     {Format.Money(bill.Interest)}", 8));
        }
        if (payments.Count > 0)
        {
            body.Children.Add(PrintText("PAYMENTS RECEIVED", 12, true));
            foreach (var payment in payments) body.Children.Add(PrintText(payment.Date + "       " + payment.Amount));
        }
        if (!continuation)
        {
            var signature = new StackPanel { Margin = new Thickness(0, 22, 0, 0), Spacing = 46, HorizontalAlignment = HorizontalAlignment.Right };
            signature.Children.Add(PrintText("For " + _store.Data.Company.Name, 10, true));
            signature.Children.Add(PrintText("Authorised Signatory", 10));
            body.Children.Add(signature);
        }
        return outer;
    }

    private void PrintPreviewPage(object sender, GetPreviewPageEventArgs e) => _printDocument?.SetPreviewPage(e.PageNumber, _printPages[e.PageNumber - 1]);
    private void PrintAddPages(object sender, AddPagesEventArgs e)
    {
        if (_printDocument is null) return;
        foreach (var page in _printPages) _printDocument.AddPage(page);
        _printDocument.AddPagesComplete();
    }

    private async Task PrintNative(bool partyOnly)
    {
        try
        {
            Recalculate();
            if (_calculation is null || _activeId is null) throw new InvalidOperationException("Save a valid PDN before printing.");
            if (partyOnly)
            {
                var picker = new FileSavePicker { SuggestedFileName = $"{BuyerBox.Text.Trim()} - PDN {_activeId}" };
                picker.FileTypeChoices.Add("PDF document", new List<string> { ".pdf" });
                InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
                var file = await picker.PickSaveFileAsync(); if (file is null) return;
                PdfRenderer.Create(file.Path, Snapshot(), _calculation, _store.Data.Company, true);
                SaveStatus.Text = "Party PDF saved.";
            }
            else
            {
                if (!PrintManager.IsSupported()) throw new InvalidOperationException("Windows printing is not available on this PC.");
                await PrintManagerInterop.ShowPrintUIForWindowAsync(WindowNative.GetWindowHandle(App.MainAppWindow));
            }
        }
        catch (Exception error) { SaveStatus.Text = "Could not print: " + error.Message; }
    }
}
