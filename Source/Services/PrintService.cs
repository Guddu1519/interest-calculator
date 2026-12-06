using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Printing;
using Windows.Graphics.Printing;
using Windows.Storage.Streams;
using WinRT.Interop;

namespace InterestCalculatorNative;

public sealed class PrintService
{
    private PrintDocument? _printDocument;
    private IPrintDocumentSource? _printSource;
    private PrintManager? _printManager;
    private readonly List<UIElement> _printPages = [];

    private NoteSnapshot? _activeNote;
    private CalculationResult? _activeResult;
    private CompanyData? _activeCompany;

    public void Register(Window window)
    {
        var handle = WindowNative.GetWindowHandle(window);
        _printManager = PrintManagerInterop.GetForWindow(handle);
        _printManager.PrintTaskRequested += PrintTaskRequested;
        _printDocument = new PrintDocument();
        _printSource = _printDocument.DocumentSource;
        _printDocument.Paginate += PrintPaginate;
        _printDocument.GetPreviewPage += PrintPreviewPage;
        _printDocument.AddPages += PrintAddPages;
    }

    public void Unregister()
    {
        if (_printManager is not null)
            _printManager.PrintTaskRequested -= PrintTaskRequested;
        if (_printDocument is null)
            return;
        _printDocument.Paginate -= PrintPaginate;
        _printDocument.GetPreviewPage -= PrintPreviewPage;
        _printDocument.AddPages -= PrintAddPages;
    }

    public async Task PrintAsync(Window window, NoteSnapshot note, CalculationResult result, CompanyData company)
    {
        if (!PrintManager.IsSupported())
            throw new InvalidOperationException("Windows printing is not available on this PC.");

        _activeNote = note;
        _activeResult = result;
        _activeCompany = company;

        await PrintManagerInterop.ShowPrintUIForWindowAsync(WindowNative.GetWindowHandle(window));
    }

    private void PrintTaskRequested(PrintManager sender, PrintTaskRequestedEventArgs args)
    {
        var noteNo = _activeNote?.Fields.GetValueOrDefault("noteNo", "PDN") ?? "PDN";
        args.Request.CreatePrintTask($"Interest Debit Note {noteNo}", source => source.SetSource(_printSource));
    }

    private void PrintPaginate(object sender, PaginateEventArgs e)
    {
        _printPages.Clear();
        if (_activeResult is null || _activeNote is null || _activeCompany is null)
        {
            _printDocument?.SetPreviewPageCount(0, PreviewPageCountType.Final);
            return;
        }

        var options = (PrintTaskOptions)e.PrintTaskOptions;
        var description = options.GetPageDescription(0);
        var payments = _activeNote.Payments
            .Where(p => p.Count >= 2 && !string.IsNullOrWhiteSpace(p[0]) && !string.IsNullOrWhiteSpace(p[1]))
            .Select(p => (p[0], p[1]))
            .ToList();

        foreach (var copy in new[] { "PARTY COPY", "OFFICE COPY" })
        {
            var bills = _activeResult.Bills;
            _printPages.Add(BuildPrintPage(copy, description.PageSize.Width, description.PageSize.Height,
                bills.Take(8).ToList(), payments.Take(8).ToList(), false));

            var remainingBills = bills.Skip(8).ToList();
            var remainingPayments = payments.Skip(8).ToList();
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
        Text = text,
        FontSize = size,
        FontWeight = new Windows.UI.Text.FontWeight { Weight = (ushort)(bold ? 700 : 400) },
        Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 23, 37, 54)),
        TextWrapping = TextWrapping.Wrap
    };

    private static BitmapImage? LoadLogoBitmap(string logoDataUrl)
    {
        try
        {
            if (string.IsNullOrEmpty(logoDataUrl)) return null;
            var comma = logoDataUrl.IndexOf(',');
            var bytes = Convert.FromBase64String(logoDataUrl[(comma + 1)..]);
            using var stream = new InMemoryRandomAccessStream();
            using var writer = new DataWriter(stream);
            writer.WriteBytes(bytes);
            writer.StoreAsync().AsTask().GetAwaiter().GetResult();
            writer.DetachStream();
            stream.Seek(0);
            var image = new BitmapImage();
            image.SetSource(stream);
            return image;
        }
        catch
        {
            return null;
        }
    }

    private UIElement BuildPrintPage(string copy, double width, double height, List<BillResult> bills, List<(string Date, string Amount)> payments, bool continuation)
    {
        var note = _activeNote!;
        var result = _activeResult!;
        var company = _activeCompany!;
        var f = note.Fields;
        string F(string key) => f.GetValueOrDefault(key, "").Trim();

        var outer = new Grid
        {
            Width = width,
            Height = height,
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 255, 255)),
            Padding = new Thickness(45)
        };
        var body = new StackPanel { Spacing = 9 };
        outer.Children.Add(body);
        body.Children.Add(PrintText(copy + (continuation ? " — CONTINUATION" : ""), 11, true));

        if (!continuation)
        {
            var logo = LoadLogoBitmap(company.Logo);
            if (logo is not null)
                body.Children.Add(new Image { Source = logo, Width = 83, Height = 49, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left });

            body.Children.Add(new TextBlock
            {
                Text = company.Name,
                FontSize = 25,
                HorizontalAlignment = HorizontalAlignment.Center,
                FontWeight = new Windows.UI.Text.FontWeight { Weight = 700 }
            });
            body.Children.Add(new TextBlock
            {
                Text = company.Address.Replace('\n', ' '),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            });
            body.Children.Add(new TextBlock
            {
                Text = string.Join(" | ", new[] { company.Gst.Length > 0 ? "GSTIN: " + company.Gst : "", company.Mobile, company.Email }.Where(v => v.Length > 0)),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            });
            body.Children.Add(new Border
            {
                Height = 1,
                Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 36, 55, 76)),
                Margin = new Thickness(0, 4, 0, 4)
            });
            body.Children.Add(new TextBlock
            {
                Text = "INTEREST DEBIT NOTE",
                FontSize = 17,
                HorizontalAlignment = HorizontalAlignment.Center,
                FontWeight = new Windows.UI.Text.FontWeight { Weight = 700 }
            });

            body.Children.Add(PrintText("M/S : " + F("buyer"), 12, true));
            body.Children.Add(PrintText("Address : " + F("buyerAddress")));
            if (F("buyerCityState").Length > 0) body.Children.Add(PrintText("City & State : " + F("buyerCityState")));
            if (F("buyerGST").Length > 0) body.Children.Add(PrintText("GSTIN: " + F("buyerGST")));
            body.Children.Add(PrintText("Debit Note No.: " + F("noteNo"), 11, true));
            body.Children.Add(PrintText($"Debit Note Date: {F("noteDate")}     Grace: {F("grace")} days     Rate: {F("rate")}% P.A."));

            if (F("mode") != "multi")
            {
                body.Children.Add(PrintText($"Invoice: {F("invoice")} | Bill date: {F("bill")}"));
                body.Children.Add(PrintText(result.ClearedOn is null
                    ? "Bill not fully cleared as of " + Format.Date(result.CalculatedUpTo)
                    : $"Cleared on: {Format.Date(result.ClearedOn.Value)}     Total days: {result.TotalDays}     Interest days: {result.InterestDays}", 11, true));
            }

            body.Children.Add(PrintText(
                $"Interest before GST: {Format.Money(result.InterestBeforeGst)}     GST on interest: {Format.Money(result.GstOnInterest)}     Interest due: {Format.Money(result.InterestDue)}"));
            body.Children.Add(new Border
            {
                Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 239, 243, 248)),
                Padding = new Thickness(12),
                Child = PrintText("Net amount payable: " + Format.Money(result.NetPayable), 18, true)
            });

            if (F("remarks").Length > 0) body.Children.Add(PrintText("Note : " + F("remarks")));
        }

        if (bills.Count > 0)
        {
            body.Children.Add(PrintText("BILL-WISE INTEREST DETAILS", 12, true));
            body.Children.Add(PrintText("Bill        Date              Due date        Total days    Interest days       Amount         Principal due       Interest", 8, true));
            foreach (var bill in bills)
            {
                body.Children.Add(PrintText(
                    $"{bill.Number}     {Format.Date(bill.Date)}     {Format.Date(bill.Due)}     {bill.TotalDays?.ToString() ?? "—"}     {bill.InterestDays}     {Format.Money(bill.Amount)}     {Format.Money(bill.PrincipalDue)}     {Format.Money(bill.Interest)}", 8));
            }
        }

        if (payments.Count > 0)
        {
            body.Children.Add(PrintText("PAYMENTS RECEIVED", 12, true));
            foreach (var payment in payments)
                body.Children.Add(PrintText(payment.Date + "       " + payment.Amount));
        }

        if (!continuation)
        {
            var signature = new StackPanel { Margin = new Thickness(0, 22, 0, 0), Spacing = 46, HorizontalAlignment = HorizontalAlignment.Right };
            signature.Children.Add(PrintText("For " + company.Name, 10, true));
            signature.Children.Add(PrintText("Authorised Signatory", 10));
            body.Children.Add(signature);
        }

        return outer;
    }

    private void PrintPreviewPage(object sender, GetPreviewPageEventArgs e) =>
        _printDocument?.SetPreviewPage(e.PageNumber, _printPages[e.PageNumber - 1]);

    private void PrintAddPages(object sender, AddPagesEventArgs e)
    {
        if (_printDocument is null) return;
        foreach (var page in _printPages) _printDocument.AddPage(page);
        _printDocument.AddPagesComplete();
    }
}
