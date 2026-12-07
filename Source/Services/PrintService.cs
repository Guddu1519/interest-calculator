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

    private static readonly SolidColorBrush InkBrush = new(Windows.UI.Color.FromArgb(255, 23, 37, 54));
    private static readonly SolidColorBrush MutedBrush = new(Windows.UI.Color.FromArgb(255, 67, 84, 106));
    private static readonly SolidColorBrush RuleBrush = new(Windows.UI.Color.FromArgb(255, 36, 55, 76));
    private static readonly SolidColorBrush LightRuleBrush = new(Windows.UI.Color.FromArgb(255, 208, 213, 219));
    private static readonly SolidColorBrush TableHeadBrush = new(Windows.UI.Color.FromArgb(255, 237, 240, 243));
    private static readonly SolidColorBrush NetBgBrush = new(Windows.UI.Color.FromArgb(255, 245, 245, 245));
    private static readonly SolidColorBrush WhiteBrush = new(Windows.UI.Color.FromArgb(255, 255, 255, 255));
    private static readonly SolidColorBrush CutLineBrush = new(Windows.UI.Color.FromArgb(255, 85, 85, 85));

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
        var task = args.Request.CreatePrintTask($"Interest Debit Note {noteNo}", source => source.SetSource(_printSource));
        task.Options.Orientation = PrintOrientation.Portrait;
        task.Options.MediaSize = PrintMediaSize.IsoA4;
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
        var desc = options.GetPageDescription(0);
        var pageW = desc.PageSize.Width;
        var pageH = desc.PageSize.Height;

        var payments = _activeNote.Payments
            .Where(p => p.Count >= 2 && !string.IsNullOrWhiteSpace(p[0]) && !string.IsNullOrWhiteSpace(p[1]))
            .Select(p => (p[0], p[1]))
            .ToList();

        var isMulti = _activeNote.Fields.GetValueOrDefault("mode") == "multi";
        var fitsHalfPage = !isMulti && payments.Count <= 4;

        if (fitsHalfPage)
        {
            // v1.3.7 .adaptive-pair: PARTY COPY (top half) + OFFICE COPY (bottom half) on ONE A4 page
            var sheet = new Grid { Width = pageW, Height = pageH, Background = WhiteBrush };
            sheet.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            sheet.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var topHalf = new Border
            {
                BorderBrush = CutLineBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(26, 16, 26, 14),
                Child = BuildCopyContent("PARTY COPY — 1/1", payments, compact: true)
            };
            var bottomHalf = new Border
            {
                Padding = new Thickness(26, 16, 26, 14),
                Child = BuildCopyContent("OFFICE COPY — 1/1", payments, compact: true)
            };

            Grid.SetRow(topHalf, 0);
            Grid.SetRow(bottomHalf, 1);
            sheet.Children.Add(topHalf);
            sheet.Children.Add(bottomHalf);
            _printPages.Add(sheet);
        }
        else
        {
            // Full-page adaptive pagination: keep each copy on 1 page (= 2 pages total) whenever it fits
            foreach (var copy in new[] { "PARTY COPY", "OFFICE COPY" })
            {
                var bills = _activeResult.Bills;
                var multiFitsOnePage = isMulti && (bills.Count + payments.Count <= 16);

                var firstBills = isMulti ? (multiFitsOnePage ? bills : bills.Take(10).ToList()) : new List<BillResult>();
                var firstPayments = isMulti ? (multiFitsOnePage ? payments : new List<(string, string)>()) : payments.Take(16).ToList();

                var remBills = isMulti ? bills.Skip(firstBills.Count).ToList() : new List<BillResult>();
                var remPayments = isMulti ? payments.Skip(firstPayments.Count).ToList() : payments.Skip(firstPayments.Count).ToList();

                var totalPages = 1;
                if (remBills.Count > 0 || remPayments.Count > 0)
                {
                    var bPages = (int)Math.Ceiling(remBills.Count / 18.0);
                    var pPages = (int)Math.Ceiling(remPayments.Count / 22.0);
                    totalPages += bPages + pPages;
                }

                var page1 = new Border
                {
                    Width = pageW,
                    Height = pageH,
                    Background = WhiteBrush,
                    Padding = new Thickness(38, 30, 38, 30),
                    Child = BuildCopyContent($"{copy} — 1/{totalPages}", firstPayments, compact: false, bills: firstBills, isTotalBills: remBills.Count == 0, showMultiPaymentsOnPage1: multiFitsOnePage)
                };
                _printPages.Add(page1);

                var pageIdx = 2;
                while (remBills.Count > 0 || remPayments.Count > 0)
                {
                    var chunkBills = remBills.Take(18).ToList();
                    var chunkPayments = chunkBills.Count == 0 ? remPayments.Take(22).ToList() : [];
                    remBills = remBills.Skip(chunkBills.Count).ToList();
                    remPayments = remPayments.Skip(chunkPayments.Count).ToList();

                    _printPages.Add(BuildContinuationPage(
                        $"{copy} — {pageIdx++}/{totalPages}",
                        pageW, pageH, chunkBills, chunkPayments,
                        isLastPayments: remPayments.Count == 0 && remBills.Count == 0));
                }
            }
        }

        _printDocument?.SetPreviewPageCount(_printPages.Count, PreviewPageCountType.Final);
    }

    private static TextBlock PrintText(string text, double size = 9.5, bool bold = false, Brush? brush = null, TextAlignment align = TextAlignment.Left) => new()
    {
        Text = text,
        FontSize = size,
        FontFamily = new FontFamily("Arial"),
        FontWeight = new Windows.UI.Text.FontWeight { Weight = (ushort)(bold ? 700 : 400) },
        Foreground = brush ?? InkBrush,
        TextWrapping = TextWrapping.Wrap,
        TextAlignment = align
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
        catch { return null; }
    }

    private FrameworkElement BuildHeader(string copyLabel, string title, bool compact)
    {
        var company = _activeCompany!;
        var stack = new StackPanel { Spacing = compact ? 2 : 5 };
        stack.Children.Add(PrintText(copyLabel, compact ? 8 : 11, true, MutedBrush, TextAlignment.Right));

        var headerGrid = new Grid();
        var logo = LoadLogoBitmap(company.Logo);
        if (logo is not null)
        {
            headerGrid.Children.Add(new Image
            {
                Source = logo,
                MaxWidth = compact ? 80 : 113,
                MaxHeight = compact ? 46 : 72,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            });
        }

        var center = new StackPanel
        {
            Spacing = compact ? 1 : 2,
            Margin = logo is not null ? new Thickness(compact ? 88 : 122, 0, compact ? 88 : 122, 0) : new Thickness(0)
        };
        center.Children.Add(PrintText(company.Name, compact ? 15 : 26.5, true, InkBrush, TextAlignment.Center));
        if (!string.IsNullOrWhiteSpace(company.Address))
            center.Children.Add(PrintText(company.Address.Replace('\n', ' '), compact ? 8 : 12, false, InkBrush, TextAlignment.Center));
        var contacts = string.Join(" | ", new[] { company.Gst.Length > 0 ? "GSTIN: " + company.Gst : "", company.Mobile }.Where(v => v.Length > 0));
        if (contacts.Length > 0)
            center.Children.Add(PrintText(contacts, compact ? 8 : 12, false, InkBrush, TextAlignment.Center));
        if (!string.IsNullOrWhiteSpace(company.Email))
            center.Children.Add(PrintText(company.Email, compact ? 8 : 12, false, InkBrush, TextAlignment.Center));

        headerGrid.Children.Add(center);
        stack.Children.Add(headerGrid);
        stack.Children.Add(new Border { Height = 2, Background = RuleBrush, Margin = new Thickness(0, 3, 0, 3) });
        var titleBlock = PrintText(title, compact ? 11 : 16, true, InkBrush, TextAlignment.Center);
        titleBlock.CharacterSpacing = 110;
        stack.Children.Add(titleBlock);
        return stack;
    }

    private UIElement BuildCopyContent(string copyLabel, List<(string Date, string Amount)> payments, bool compact, List<BillResult>? bills = null, bool isTotalBills = true, bool showMultiPaymentsOnPage1 = false)
    {
        var note = _activeNote!;
        var result = _activeResult!;
        var company = _activeCompany!;
        var f = note.Fields;
        string F(string key) => f.GetValueOrDefault(key, "").Trim();
        var isMulti = F("mode") == "multi";
        var fs = compact ? 8.5 : 13.5;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = BuildHeader(copyLabel, "INTEREST DEBIT NOTE", compact);
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        var body = new StackPanel { Spacing = compact ? 4 : 10, Margin = new Thickness(0, compact ? 4 : 10, 0, 0) };

        // Two-column party + note details
        var infoGrid = new Grid { ColumnSpacing = 12 };
        infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var leftInfo = new StackPanel { Spacing = 1 };
        leftInfo.Children.Add(PrintText("M/S : " + F("buyer"), fs, true));
        leftInfo.Children.Add(PrintText("Address : " + F("buyerAddress"), fs));
        if (F("buyerCityState").Length > 0) leftInfo.Children.Add(PrintText("City & State : " + F("buyerCityState"), fs));
        if (F("buyerGST").Length > 0) leftInfo.Children.Add(PrintText("GSTIN: " + F("buyerGST"), fs));
        if (!isMulti) leftInfo.Children.Add(PrintText($"Invoice: {F("invoice")} | {F("bill")}", fs));

        var rightInfo = new Border
        {
            BorderBrush = LightRuleBrush,
            BorderThickness = new Thickness(1, 0, 0, 0),
            Padding = new Thickness(10, 0, 0, 0)
        };
        var rightStack = new StackPanel { Spacing = 1 };
        rightStack.Children.Add(PrintText("Debit Note No.: " + F("noteNo"), fs, true));
        rightStack.Children.Add(PrintText("Debit Note Date: " + F("noteDate"), fs));
        if (!isMulti)
        {
            var graceRateTb = PrintText("", fs);
            graceRateTb.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = $"Due: {Format.Date(result.DueDate)} | " });
            graceRateTb.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "Grace Days:", FontWeight = new Windows.UI.Text.FontWeight { Weight = 700 } });
            graceRateTb.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = $" {result.GraceDays} days | " });
            graceRateTb.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "Rate:", FontWeight = new Windows.UI.Text.FontWeight { Weight = 700 } });
            graceRateTb.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = $" {result.AnnualRatePercent:0.####}% P.A." });
            rightStack.Children.Add(graceRateTb);
            rightStack.Children.Add(PrintText($"Calculated up to: {Format.Date(result.CalculatedUpTo)} | Basis: {(F("basis") == "net" ? "Excl. GST" : "Incl. GST")}", fs));
        }
        else
        {
            rightStack.Children.Add(PrintText($"Calculated up to: {Format.Date(result.CalculatedUpTo)}", fs));
            var graceRateTb = PrintText("", fs);
            graceRateTb.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "Grace Days:", FontWeight = new Windows.UI.Text.FontWeight { Weight = 700 } });
            graceRateTb.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = $" {result.GraceDays} days | " });
            graceRateTb.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "Rate:", FontWeight = new Windows.UI.Text.FontWeight { Weight = 700 } });
            graceRateTb.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = $" {result.AnnualRatePercent:0.####}% P.A." });
            rightStack.Children.Add(graceRateTb);
        }
        rightInfo.Child = rightStack;

        Grid.SetColumn(leftInfo, 0);
        Grid.SetColumn(rightInfo, 1);
        infoGrid.Children.Add(leftInfo);
        infoGrid.Children.Add(rightInfo);
        body.Children.Add(infoGrid);

        if (!isMulti)
        {
            var clearance = result.ClearedOn is null
                ? $"Bill not fully cleared as of {Format.Date(result.CalculatedUpTo)}."
                : $"Cleared on: {Format.Date(result.ClearedOn.Value)} | Total days: {result.TotalDays} | Interest days: {result.InterestDays}";
            body.Children.Add(PrintText(clearance, fs, true));
        }

        // Two-column tables
        var tablesGrid = new Grid
        {
            ColumnSpacing = 12,
            BorderBrush = LightRuleBrush,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, compact ? 3 : 5, 0, 0)
        };
        tablesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tablesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var leftTable = new StackPanel { Spacing = 0 };
        var rowPad = compact ? 1.5 : 4.5;
        var tableFs = compact ? 8.5 : 13.0;
        if (!isMulti)
        {
            leftTable.Children.Add(TableHeader("PAYMENT DATE", "AMOUNT RECEIVED", tableFs, rowPad));
            foreach (var p in payments)
            {
                var amtText = decimal.TryParse(p.Amount, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var amt)
                    ? Format.Money(amt) : p.Amount;
                leftTable.Children.Add(TableRow(p.Date, amtText, tableFs, pad: rowPad));
            }
            leftTable.Children.Add(TableRow("Total payments (all)", Format.Money(result.TotalPayments), tableFs, bold: result.PrincipalDue == 0, pad: rowPad, thickBottom: result.PrincipalDue == 0));
            leftTable.Children.Add(TableRow("Invoice amount", Format.Money(result.Gross), tableFs, pad: rowPad));
            if (result.PrincipalDue > 0)
                leftTable.Children.Add(TableRow("Principal outstanding", Format.Money(result.PrincipalDue), tableFs, bold: true, pad: rowPad, thickBottom: true));
        }
        else
        {
            leftTable.Children.Add(TableRow("Total invoices", Format.Money(result.Gross), tableFs, pad: rowPad));
            leftTable.Children.Add(TableRow("Total payments", Format.Money(result.TotalPayments), tableFs, bold: result.PrincipalDue == 0 && result.ExcessCredit == 0, pad: rowPad, thickBottom: result.PrincipalDue == 0 && result.ExcessCredit == 0));
            if (result.PrincipalDue > 0) leftTable.Children.Add(TableRow("Principal due", Format.Money(result.PrincipalDue), tableFs, pad: rowPad));
            if (result.ExcessCredit > 0) leftTable.Children.Add(TableRow("Excess credit", Format.Money(result.ExcessCredit), tableFs, pad: rowPad));
        }

        var rightTable = new StackPanel { Spacing = 0 };
        var gstRateLabel = F("tax") == "no" ? "0" : result.GstPercent.ToString("0.####");
        rightTable.Children.Add(TableRow("Interest before GST", Format.Money(result.InterestBeforeGst), tableFs, pad: rowPad));
        rightTable.Children.Add(TableRow($"GST @ {gstRateLabel}%", Format.Money(result.GstOnInterest), tableFs, pad: rowPad));
        rightTable.Children.Add(TableRow("Interest round off", Format.Money(result.InterestRoundOff), tableFs, pad: rowPad));
        rightTable.Children.Add(TableRow("Interest including GST", Format.Money(result.InterestIncludingGst), tableFs, pad: rowPad));
        if (result.InterestReceived > 0)
            rightTable.Children.Add(TableRow("Less interest received", Format.Money(result.InterestReceived), tableFs, pad: rowPad));
        rightTable.Children.Add(TableRow("Interest due", Format.Money(result.InterestDue), tableFs, bold: true, pad: rowPad, thickBottom: result.NetRoundOff == 0));
        if (!isMulti && result.ExcessCredit > 0)
            rightTable.Children.Add(TableRow("Excess credit", Format.Money(result.ExcessCredit), tableFs, pad: rowPad));
        if (result.NetRoundOff != 0)
            rightTable.Children.Add(TableRow("Net round off", Format.Money(result.NetRoundOff), tableFs, bold: true, pad: rowPad, thickBottom: true));

        Grid.SetColumn(leftTable, 0);
        Grid.SetColumn(rightTable, 1);
        tablesGrid.Children.Add(leftTable);
        tablesGrid.Children.Add(rightTable);
        body.Children.Add(tablesGrid);

        if (bills is { Count: > 0 })
        {
            var bt = PrintText("Bill-wise interest details", 15.5, true);
            bt.Margin = new Thickness(0, 4, 0, 0);
            body.Children.Add(bt);
            body.Children.Add(BuildBillsTable(bills, isTotalBills ? result : null));
        }

        if (isMulti && showMultiPaymentsOnPage1 && payments.Count > 0)
        {
            var pt = PrintText("Payment history", 15.5, true);
            pt.Margin = new Thickness(0, 4, 0, 0);
            body.Children.Add(pt);
            var pTable = new StackPanel { Spacing = 0 };
            pTable.Children.Add(TableHeader("PAYMENT DATE", "AMOUNT RECEIVED", 12.5, 4.5));
            foreach (var p in payments)
            {
                var amtText = decimal.TryParse(p.Amount, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var amt)
                    ? Format.Money(amt) : p.Amount;
                pTable.Children.Add(TableRow(p.Date, amtText, 12.5, pad: 4.5));
            }
            pTable.Children.Add(TableRow("Total received", Format.Money(result.TotalPayments), 12.5, bold: true, pad: 4.5, thickTop: true));
            body.Children.Add(pTable);
        }

        // Net amount payable box + Rupees in words
        var netBox = new Border
        {
            BorderBrush = RuleBrush,
            BorderThickness = new Thickness(1.6),
            Background = NetBgBrush,
            Padding = new Thickness(12, compact ? 5 : 9, 12, compact ? 5 : 9)
        };
        var netStack = new StackPanel { Spacing = 2 };
        netStack.Children.Add(PrintText("Net amount payable: " + Format.Money(result.NetPayable), compact ? 12 : 22, true));
        netStack.Children.Add(PrintText(NumberToWords.Rupees(result.NetPayable), compact ? 8 : 12, true));
        netBox.Child = netStack;
        body.Children.Add(netBox);

        if (F("remarks").Length > 0)
            body.Children.Add(PrintText("Note : " + F("remarks"), compact ? 8.5 : 13));

        if (isMulti)
        {
            body.Children.Add(PrintText(
                "Being interest charged on delayed payment of the above-mentioned sales invoices after allowing the agreed credit period. Kindly remit the outstanding amount and update your books of accounts accordingly.",
                13));
        }

        if (company.BankAccounts is { Count: > 0 })
        {
            var bankSection = new Border
            {
                BorderBrush = LightRuleBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, compact ? 3 : 5, 8, compact ? 3 : 5)
            };
            var bankStack = new StackPanel { Spacing = compact ? 2 : 3 };
            bankStack.Children.Add(PrintText("BANK DETAILS FOR PAYMENT", compact ? 7.5 : 10, true, MutedBrush));
            foreach (var b in company.BankAccounts.Take(3))
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                if (IndianBanks.HasLogo(b.BankName))
                {
                    row.Children.Add(new Image
                    {
                        Source = IndianBanks.CreateLogoBitmapImage(b.BankName, 24),
                        Width = compact ? 13 : 16,
                        Height = compact ? 13 : 16,
                        Stretch = Stretch.Uniform,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }
                row.Children.Add(PrintText($"{b.BankName}  |  A/C: {b.AccountNumber}  |  IFSC: {b.IfscCode}", compact ? 7.8 : 11.5, true));
                bankStack.Children.Add(row);
            }
            bankSection.Child = bankStack;
            body.Children.Add(bankSection);
        }

        Grid.SetRow(body, 1);
        root.Children.Add(body);

        // Footer: signature + computer-generated line
        var footer = new StackPanel { Spacing = 4, Margin = new Thickness(0, compact ? 4 : 12, 0, 0) };
        var sigGrid = new Grid();
        sigGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        sigGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var recv = PrintText("Receiver's signature", compact ? 8 : 12);
        recv.VerticalAlignment = VerticalAlignment.Bottom;

        var auth = new StackPanel { Spacing = compact ? 18 : 34, HorizontalAlignment = HorizontalAlignment.Right };
        auth.Children.Add(PrintText("For " + company.Name, compact ? 8 : 12, true, align: TextAlignment.Right));
        auth.Children.Add(PrintText("Authorised Signatory", compact ? 8 : 12, align: TextAlignment.Right));

        Grid.SetColumn(recv, 0);
        Grid.SetColumn(auth, 1);
        sigGrid.Children.Add(recv);
        sigGrid.Children.Add(auth);
        footer.Children.Add(sigGrid);

        footer.Children.Add(new Border
        {
            BorderBrush = LightRuleBrush,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 4, 0, 0),
            Child = PrintText("This is a computer-generated document.", compact ? 7.5 : 10.5, false, MutedBrush, TextAlignment.Center)
        });

        Grid.SetRow(footer, 2);
        root.Children.Add(footer);
        return root;
    }

    private static UIElement BuildBillsTable(List<BillResult> bills, CalculationResult? totals)
    {
        var table = new StackPanel { Spacing = 0 };

        Grid MakeRow(string[] cells, bool header, bool bold)
        {
            var g = new Grid { ColumnSpacing = 4 };
            double[] widths = [1.0, 1.1, 1.1, 0.85, 0.85, 1.25, 1.25, 1.15];
            for (var i = 0; i < 8; i++)
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[i], GridUnitType.Star) });

            for (var i = 0; i < 8; i++)
            {
                var align = i >= 3 ? TextAlignment.Right : TextAlignment.Left;
                var tb = PrintText(cells[i], header ? 11.5 : 12.5, header || bold, align: align);
                Grid.SetColumn(tb, i);
                g.Children.Add(tb);
            }
            return g;
        }

        table.Children.Add(new Border
        {
            Background = TableHeadBrush,
            Padding = new Thickness(5, 4, 5, 4),
            Child = MakeRow(["BILL", "DATE", "DUE DATE", "TOTAL DAYS", "INT. DAYS", "AMOUNT", "PRINCIPAL DUE", "INTEREST"], true, true)
        });

        foreach (var b in bills)
        {
            table.Children.Add(new Border
            {
                BorderBrush = LightRuleBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(5, 4.5, 5, 4.5),
                Child = MakeRow([
                    b.Number, Format.Date(b.Date), Format.Date(b.Due),
                    b.TotalDays?.ToString() ?? "—", b.InterestDays.ToString(),
                    Format.Money(b.Amount), Format.Money(b.PrincipalDue), Format.Money(b.Interest)
                ], false, false)
            });
        }

        if (totals is not null)
        {
            table.Children.Add(new Border
            {
                BorderBrush = RuleBrush,
                BorderThickness = new Thickness(0, 1.2, 0, 1.2),
                Padding = new Thickness(5, 5, 5, 5),
                Child = MakeRow([
                    "Total", "", "", "", "",
                    Format.Money(totals.Gross), Format.Money(totals.PrincipalDue), Format.Money(totals.InterestBeforeGst)
                ], false, true)
            });
        }

        return table;
    }

    private UIElement BuildContinuationPage(string copyLabel, double width, double height, List<BillResult> bills, List<(string Date, string Amount)> payments, bool isLastPayments)
    {
        var outer = new Grid { Width = width, Height = height, Background = WhiteBrush, Padding = new Thickness(28, 22, 28, 22) };
        outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = BuildHeader(copyLabel, "INTEREST DEBIT NOTE — CONTINUATION", false);
        Grid.SetRow(header, 0);
        outer.Children.Add(header);

        var body = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8, 0, 0) };
        if (bills.Count > 0)
        {
            body.Children.Add(PrintText("Bill-wise interest details (continued)", 10, true));
            foreach (var b in bills)
            {
                body.Children.Add(PrintText(
                    $"{b.Number}  |  {Format.Date(b.Date)}  |  Due {Format.Date(b.Due)}  |  {b.InterestDays}d  |  Amt {Format.Money(b.Amount)}  |  Due {Format.Money(b.PrincipalDue)}  |  Int {Format.Money(b.Interest)}",
                    8.5));
            }
        }
        if (payments.Count > 0)
        {
            body.Children.Add(PrintText("Payment history", 10, true));
            body.Children.Add(TableHeader("PAYMENT DATE", "AMOUNT RECEIVED", 9));
            foreach (var p in payments)
            {
                var amtText = decimal.TryParse(p.Amount, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var amt)
                    ? Format.Money(amt) : p.Amount;
                body.Children.Add(TableRow(p.Date, amtText, 9));
            }
            if (isLastPayments && _activeResult is not null)
                body.Children.Add(TableRow("Total received", Format.Money(_activeResult.TotalPayments), 9, bold: true));
        }

        Grid.SetRow(body, 1);
        outer.Children.Add(body);

        var foot = new Border
        {
            BorderBrush = LightRuleBrush,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 2, 0, 0),
            Child = PrintText("This is a computer-generated document.", 7.5, false, MutedBrush, TextAlignment.Center)
        };
        Grid.SetRow(foot, 2);
        outer.Children.Add(foot);
        return outer;
    }

    private static UIElement TableHeader(string left, string right, double fontSize, double pad = 3)
    {
        var border = new Border { Background = TableHeadBrush, Padding = new Thickness(5, pad, 5, pad) };
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var l = PrintText(left, fontSize - 1, true);
        var r = PrintText(right, fontSize - 1, true, align: TextAlignment.Right);
        Grid.SetColumn(l, 0);
        Grid.SetColumn(r, 1);
        g.Children.Add(l);
        g.Children.Add(r);
        border.Child = g;
        return border;
    }

    private static UIElement TableRow(string left, string right, double fontSize, bool bold = false, double pad = 3, bool thickBottom = false, bool thickTop = false)
    {
        var border = new Border
        {
            BorderBrush = (thickBottom || thickTop) ? RuleBrush : LightRuleBrush,
            BorderThickness = new Thickness(0, thickTop ? 1.2 : 0, 0, thickBottom ? 1.2 : 1),
            Padding = new Thickness(5, pad, 5, pad)
        };
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var l = PrintText(left, fontSize, bold);
        var r = PrintText(right, fontSize, bold, align: TextAlignment.Right);
        Grid.SetColumn(l, 0);
        Grid.SetColumn(r, 1);
        g.Children.Add(l);
        g.Children.Add(r);
        border.Child = g;
        return border;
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
