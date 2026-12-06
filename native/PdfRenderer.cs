using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace InterestCalculatorNative;

public static class PdfRenderer
{
    private const double Left = 38, Right = 557, PageBottom = 805;
    private static readonly XFont Normal = new("Arial", 9, XFontStyleEx.Regular);
    private static readonly XFont Small = new("Arial", 8, XFontStyleEx.Regular);
    private static readonly XFont Bold = new("Arial", 9, XFontStyleEx.Bold);
    private static readonly XFont Heading = new("Arial", 17, XFontStyleEx.Bold);
    private static readonly XFont Section = new("Arial", 11, XFontStyleEx.Bold);
    private static readonly XPen Rule = new(XColor.FromArgb(36, 55, 76), 0.8);
    private static readonly XBrush Ink = new XSolidBrush(XColor.FromArgb(23, 37, 54));

    public static void Create(string path, NoteSnapshot note, CalculationResult result, CompanyData company, bool partyOnly)
    {
        using var pdf = new PdfDocument();
        pdf.Info.Title = $"Interest Debit Note - {note.Fields.GetValueOrDefault("buyer", "")}";
        foreach (var copy in partyOnly ? new[] { "PARTY COPY" } : new[] { "PARTY COPY", "OFFICE COPY" })
            DrawCopy(pdf, note, result, company, copy);
        pdf.Save(path);
    }

    private static void DrawCopy(PdfDocument pdf, NoteSnapshot note, CalculationResult result, CompanyData company, string copy)
    {
        var page = pdf.AddPage(); page.Size = PdfSharp.PageSize.A4;
        using var g = XGraphics.FromPdfPage(page);
        var f = note.Fields;
        static string F(Dictionary<string, string> values, string key) => values.GetValueOrDefault(key, "").Trim();
        var y = 35d;
        g.DrawString(copy, Bold, Ink, new XRect(Left, y, Right - Left, 14), XStringFormats.TopRight);
        y += 20;
        if (company.Logo.Length > 0)
        {
            try
            {
                using var stream = new MemoryStream(Convert.FromBase64String(company.Logo[(company.Logo.IndexOf(',') + 1)..]));
                using var image = XImage.FromStream(stream);
                var ratio = Math.Min(62d / image.PixelWidth, 37d / image.PixelHeight);
                g.DrawImage(image, Left, y, image.PixelWidth * ratio, image.PixelHeight * ratio);
            }
            catch { /* A corrupt logo must not prevent printing the debit note. */ }
        }
        g.DrawString(company.Name, Heading, Ink, new XRect(110, y, 375, 24), XStringFormats.TopCenter);
        DrawCentered(g, company.Address.Replace('\n', ' '), y + 25, 8.5);
        DrawCentered(g, string.Join(" | ", new[] { company.Gst.Length > 0 ? "GSTIN: " + company.Gst : "", company.Mobile }.Where(v => v.Length > 0)), y + 38, 8.5);
        DrawCentered(g, company.Email, y + 51, 8.5);
        y += 69; g.DrawLine(Rule, Left, y, Right, y); y += 9;
        g.DrawString("INTEREST DEBIT NOTE", Section, Ink, new XRect(Left, y, Right - Left, 17), XStringFormats.TopCenter); y += 27;
        var leftWidth = 250d;
        g.DrawString("M/S : " + F(f, "buyer"), Bold, Ink, Left, y);
        g.DrawString("Debit Note No.: " + F(f, "noteNo"), Bold, Ink, 305, y); y += 15;
        y = DrawWrapped(g, "Address : " + F(f, "buyerAddress"), Left, y, leftWidth, Normal, 12);
        g.DrawString("Debit Note Date: " + F(f, "noteDate"), Normal, Ink, 305, y - 14);
        if (F(f, "buyerCityState").Length > 0) { g.DrawString("City & State : " + F(f, "buyerCityState"), Normal, Ink, Left, y); y += 15; }
        if (F(f, "buyerGST").Length > 0) { g.DrawString("GSTIN: " + F(f, "buyerGST"), Normal, Ink, Left, y); y += 15; }
        if (F(f, "mode") != "multi") g.DrawString("Invoice: " + F(f, "invoice") + " | " + F(f, "bill"), Normal, Ink, Left, y);
        g.DrawString($"Grace: {result.GraceDays} days | Rate: {result.AnnualRatePercent:0.####}% P.A.", Normal, Ink, 305, y); y += 20;
        if (F(f, "mode") != "multi")
        {
            var clearance = result.ClearedOn is null ? $"Bill not fully cleared as of {Format.Date(result.CalculatedUpTo)}." :
                $"Cleared on: {Format.Date(result.ClearedOn.Value)}   |   Total days: {result.TotalDays}   |   Interest days: {result.InterestDays}";
            g.DrawString(clearance, Bold, Ink, Left, y); y += 20;
        }
        else { g.DrawString("Calculated up to: " + Format.Date(result.CalculatedUpTo), Normal, Ink, Left, y); y += 20; }
        g.DrawLine(new XPen(XColors.LightGray, 0.7), Left, y, Right, y); y += 18;

        var payments = note.Payments.Where(p => p.Count >= 2 && p[0].Length > 0).ToList();
        g.DrawString("PAYMENTS RECEIVED", Bold, Ink, Left, y);
        g.DrawString("INTEREST SUMMARY", Bold, Ink, 305, y); y += 15;
        foreach (var payment in payments.Take(18))
        {
            g.DrawString(payment[0], Normal, Ink, Left, y);
            g.DrawString(Format.Money(decimal.Parse(payment[1], System.Globalization.CultureInfo.InvariantCulture)), Normal, Ink,
                new XRect(150, y - 9, 110, 12), XStringFormats.TopRight);
            y += 13;
        }
        if (payments.Count > 18) { g.DrawString($"Continued on the following page ({payments.Count - 18} payments)", Small, Ink, Left, y); y += 14; }
        var summaryY = y - Math.Min(payments.Count, 18) * 13 - 15;
        var summary = new (string, decimal)[] { ("Interest before GST", result.InterestBeforeGst), ("GST on interest", result.GstOnInterest),
            ("Interest including GST", result.InterestIncludingGst), ("Interest received", result.InterestReceived),
            ("Balance interest payable", result.InterestDue), ("Principal outstanding", result.PrincipalDue) };
        foreach (var (label, value) in summary)
        {
            g.DrawString(label, Normal, Ink, 305, summaryY);
            g.DrawString(Format.Money(value), Normal, Ink, new XRect(460, summaryY - 9, 97, 12), XStringFormats.TopRight);
            summaryY += 14;
        }
        y = Math.Max(y, summaryY) + 24;
        g.DrawRectangle(Rule, Left, y, Right - Left, 39);
        g.DrawString("Net amount payable: " + Format.Money(result.NetPayable), Heading, Ink, Left + 10, y + 26); y += 56;
        if (F(f, "remarks").Length > 0) y = DrawWrapped(g, "Note : " + F(f, "remarks"), Left, y, Right - Left, Normal, 13) + 8;

        var printedBills = 0;
        if (F(f, "mode") == "multi")
        {
            y += 8; g.DrawString("Bill-wise interest details", Section, Ink, Left, y); y += 19;
            var headers = new[] { "BILL", "DATE", "DUE DATE", "TOTAL DAYS", "INTEREST DAYS", "AMOUNT", "PRINCIPAL DUE", "INTEREST" };
            var xs = new[] { 38d, 93, 153, 217, 280, 350, 430, 510 };
            for (var i = 0; i < headers.Length; i++) g.DrawString(headers[i], new XFont("Arial", 7, XFontStyleEx.Bold), Ink, xs[i], y);
            y += 13; g.DrawLine(new XPen(XColors.LightGray, 0.7), Left, y, Right, y); y += 11;
            foreach (var bill in result.Bills)
            {
                if (y > 660) { g.DrawString("Bill details continued on the following page.", Small, Ink, Left, y); break; }
                var values = new[] { bill.Number, Format.Date(bill.Date), Format.Date(bill.Due), bill.TotalDays?.ToString() ?? "—", bill.InterestDays.ToString(),
                    Format.Money(bill.Amount), Format.Money(bill.PrincipalDue), Format.Money(bill.Interest) };
                for (var i = 0; i < values.Length; i++) g.DrawString(values[i], Small, Ink, xs[i], y);
                y += 13;
                printedBills++;
            }
            y += 12;
        }

        var signatureY = Math.Max(707, y + 16);
        if (signatureY > PageBottom - 64) signatureY = PageBottom - 64;
        g.DrawString("Receiver's signature", Normal, Ink, Left, signatureY + 47);
        g.DrawString("For " + company.Name, Bold, Ink, new XRect(355, signatureY, 200, 12), XStringFormats.TopRight);
        g.DrawString("Authorised Signatory", Normal, Ink, new XRect(355, signatureY + 47, 200, 12), XStringFormats.TopRight);
        g.DrawString("This is a computer-generated document.", Small, Ink, new XRect(Left, 790, Right - Left, 12), XStringFormats.TopCenter);
        if (payments.Count > 18 || printedBills < result.Bills.Count)
            DrawContinuationPages(pdf, copy, payments.Skip(18).ToList(), result.Bills.Skip(printedBills).ToList());
    }

    private static void DrawContinuationPages(PdfDocument pdf, string copy, List<List<string>> payments, List<BillResult> bills)
    {
        var paymentIndex = 0;
        var billIndex = 0;
        var pageNumber = 2;
        while (paymentIndex < payments.Count || billIndex < bills.Count)
        {
            var page = pdf.AddPage(); page.Size = PdfSharp.PageSize.A4;
            using var g = XGraphics.FromPdfPage(page);
            var y = 45d;
            g.DrawString($"{copy} - CONTINUED (PAGE {pageNumber++})", Bold, Ink, Left, y);
            y += 22;
            if (paymentIndex < payments.Count)
            {
                g.DrawString("PAYMENTS RECEIVED", Bold, Ink, Left, y); y += 18;
                while (paymentIndex < payments.Count && y < 730)
                {
                    var payment = payments[paymentIndex++];
                    g.DrawString(payment[0], Normal, Ink, Left, y);
                    if (decimal.TryParse(payment[1], System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.InvariantCulture, out var amount))
                        g.DrawString(Format.Money(amount), Normal, Ink,
                            new XRect(150, y - 9, 110, 12), XStringFormats.TopRight);
                    y += 14;
                }
                y += 15;
            }
            if (billIndex < bills.Count && y < 690)
            {
                g.DrawString("BILL-WISE INTEREST DETAILS", Bold, Ink, Left, y); y += 18;
                var headers = new[] { "BILL", "DATE", "DUE DATE", "TOTAL DAYS", "INT. DAYS", "AMOUNT", "PRINCIPAL", "INTEREST" };
                var xs = new[] { 38d, 93, 153, 217, 280, 350, 430, 510 };
                for (var i = 0; i < headers.Length; i++)
                    g.DrawString(headers[i], new XFont("Arial", 7, XFontStyleEx.Bold), Ink, xs[i], y);
                y += 17;
                while (billIndex < bills.Count && y < 730)
                {
                    var bill = bills[billIndex++];
                    var values = new[] { bill.Number, Format.Date(bill.Date), Format.Date(bill.Due),
                        bill.TotalDays?.ToString() ?? "—", bill.InterestDays.ToString(),
                        Format.Money(bill.Amount), Format.Money(bill.PrincipalDue), Format.Money(bill.Interest) };
                    for (var i = 0; i < values.Length; i++) g.DrawString(values[i], Small, Ink, xs[i], y);
                    y += 14;
                }
            }
            g.DrawString("This is a computer-generated document.", Small, Ink,
                new XRect(Left, 790, Right - Left, 12), XStringFormats.TopCenter);
        }
    }

    private static void DrawCentered(XGraphics graphics, string text, double y, double size)
    {
        graphics.DrawString(text, new XFont("Arial", size), Ink, new XRect(110, y, 375, 12), XStringFormats.TopCenter);
    }

    private static double DrawWrapped(XGraphics graphics, string text, double x, double y, double width, XFont font, double lineHeight)
    {
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var next = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && graphics.MeasureString(next, font).Width > width)
            {
                graphics.DrawString(line, font, Ink, x, y); y += lineHeight; line = word;
            }
            else line = next;
        }
        if (line.Length > 0) { graphics.DrawString(line, font, Ink, x, y); y += lineHeight; }
        return y;
    }
}
