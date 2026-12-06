using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace InterestCalculatorNative;

public static class PdfRenderer
{
    private const double Left = 28, Right = 567, PageBottom = 814;
    private static readonly XFont Normal = new("Arial", 8.8, XFontStyleEx.Regular);
    private static readonly XFont Small = new("Arial", 7.8, XFontStyleEx.Regular);
    private static readonly XFont Bold = new("Arial", 8.8, XFontStyleEx.Bold);
    private static readonly XFont SmallBold = new("Arial", 7.8, XFontStyleEx.Bold);
    private static readonly XFont Heading = new("Arial", 16.5, XFontStyleEx.Bold);
    private static readonly XFont Section = new("Arial", 11, XFontStyleEx.Bold);
    private static readonly XFont NetFont = new("Arial", 13.5, XFontStyleEx.Bold);
    private static readonly XPen Rule = new(XColor.FromArgb(36, 55, 76), 1.3);
    private static readonly XPen LightRule = new(XColor.FromArgb(208, 213, 219), 0.7);
    private static readonly XBrush Ink = new XSolidBrush(XColor.FromArgb(23, 37, 54));
    private static readonly XBrush Muted = new XSolidBrush(XColor.FromArgb(67, 84, 106));
    private static readonly XBrush TableHeadBg = new XSolidBrush(XColor.FromArgb(237, 240, 243));
    private static readonly XBrush NetBg = new XSolidBrush(XColor.FromArgb(245, 245, 245));

    public static void Create(string path, NoteSnapshot note, CalculationResult result, CompanyData company, bool partyOnly)
    {
        using var pdf = new PdfDocument();
        pdf.Info.Title = $"Interest Debit Note - {note.Fields.GetValueOrDefault("buyer", "")}";
        foreach (var copy in partyOnly ? new[] { "PARTY COPY" } : new[] { "PARTY COPY", "OFFICE COPY" })
            DrawCopy(pdf, note, result, company, copy);
        pdf.Save(path);
    }

    private static string F(Dictionary<string, string> values, string key) => values.GetValueOrDefault(key, "").Trim();

    private static void DrawHeader(XGraphics g, CompanyData company, string copyLabel, string title, double yTop, out double yAfter)
    {
        var y = yTop;
        g.DrawString(copyLabel, SmallBold, Muted, new XRect(Left, y, Right - Left, 12), XStringFormats.TopRight);
        y += 14;

        if (company.Logo.Length > 0)
        {
            try
            {
                using var stream = new MemoryStream(Convert.FromBase64String(company.Logo[(company.Logo.IndexOf(',') + 1)..]));
                using var image = XImage.FromStream(stream);
                var ratio = Math.Min(88d / image.PixelWidth, 54d / image.PixelHeight);
                g.DrawImage(image, Left, y, image.PixelWidth * ratio, image.PixelHeight * ratio);
            }
            catch { }
        }

        g.DrawString(company.Name, Heading, Ink, new XRect(Left + 92, y, Right - Left - 184, 22), XStringFormats.TopCenter);
        DrawCentered(g, company.Address.Replace('\n', ' '), y + 22, 8.3);
        var contactLine = string.Join(" | ", new[] { company.Gst.Length > 0 ? "GSTIN: " + company.Gst : "", company.Mobile }.Where(v => v.Length > 0));
        DrawCentered(g, contactLine, y + 34, 8.3);
        DrawCentered(g, company.Email, y + 46, 8.3);

        y += 62;
        g.DrawLine(Rule, Left, y, Right, y);
        y += 8;
        g.DrawString(title, Section, Ink, new XRect(Left, y, Right - Left, 16), XStringFormats.TopCenter);
        yAfter = y + 22;
    }

    private static void DrawCopy(PdfDocument pdf, NoteSnapshot note, CalculationResult result, CompanyData company, string copy)
    {
        var payments = note.Payments.Where(p => p.Count >= 2 && p[0].Length > 0).ToList();
        var isMulti = F(note.Fields, "mode") == "multi";

        var page = pdf.AddPage();
        page.Size = PdfSharp.PageSize.A4;
        using var g = XGraphics.FromPdfPage(page);

        var totalPages = 1;
        DrawHeader(g, company, $"{copy} — 1/{totalPages}", "INTEREST DEBIT NOTE", 24, out var y);

        var f = note.Fields;
        var leftY = y;
        var rightY = y;
        var leftW = 248d;
        var rightX = 304d;

        leftY = DrawWrapped(g, "M/S : " + F(f, "buyer"), Left, leftY, leftW, Bold, 12);
        leftY = DrawWrapped(g, "Address : " + F(f, "buyerAddress"), Left, leftY, leftW, Normal, 12);
        if (F(f, "buyerCityState").Length > 0) leftY = DrawWrapped(g, "City & State : " + F(f, "buyerCityState"), Left, leftY, leftW, Normal, 12);
        if (F(f, "buyerGST").Length > 0) leftY = DrawWrapped(g, "GSTIN: " + F(f, "buyerGST"), Left, leftY, leftW, Normal, 12);
        if (!isMulti) leftY = DrawWrapped(g, $"Invoice: {F(f, "invoice")} | {F(f, "bill")}", Left, leftY, leftW, Normal, 12);

        g.DrawString("Debit Note No.: " + F(f, "noteNo"), Bold, Ink, rightX, rightY); rightY += 12;
        g.DrawString("Debit Note Date: " + F(f, "noteDate"), Normal, Ink, rightX, rightY); rightY += 12;
        if (!isMulti)
        {
            g.DrawString($"Due: {Format.Date(result.DueDate)} | Grace: {result.GraceDays} days | Rate: {result.AnnualRatePercent:0.####}% P.A.", Normal, Ink, rightX, rightY);
            rightY += 12;
            g.DrawString($"Calculated up to: {Format.Date(result.CalculatedUpTo)} | Basis: {(F(f, "basis") == "net" ? "Excl. GST" : "Incl. GST")}", Normal, Ink, rightX, rightY);
            rightY += 12;
        }
        else
        {
            g.DrawString($"Calculated up to: {Format.Date(result.CalculatedUpTo)}", Normal, Ink, rightX, rightY); rightY += 12;
            g.DrawString($"Grace: {result.GraceDays} days | Rate: {result.AnnualRatePercent:0.####}% P.A.", Normal, Ink, rightX, rightY); rightY += 12;
        }

        var colBottom = Math.Max(leftY, rightY);
        g.DrawLine(LightRule, rightX - 10, y - 2, rightX - 10, colBottom);
        y = colBottom + 6;

        if (!isMulti)
        {
            var clearance = result.ClearedOn is null
                ? $"Bill not fully cleared as of {Format.Date(result.CalculatedUpTo)}."
                : $"Cleared on: {Format.Date(result.ClearedOn.Value)} | Total days: {result.TotalDays} | Interest days: {result.InterestDays}";
            g.DrawString(clearance, Bold, Ink, Left, y);
            y += 14;
        }

        g.DrawLine(LightRule, Left, y, Right, y);
        y += 8;

        // Two-column financial tables matching v1.3.7
        var leftTableY = y;
        var rightTableY = y;

        if (!isMulti)
        {
            g.DrawRectangle(TableHeadBg, Left, leftTableY, 248, 15);
            g.DrawString("PAYMENT DATE", SmallBold, Ink, Left + 4, leftTableY + 11);
            g.DrawString("AMOUNT RECEIVED", SmallBold, Ink, new XRect(Left, leftTableY + 3, 244, 12), XStringFormats.TopRight);
            leftTableY += 16;

            foreach (var p in payments.Take(16))
            {
                g.DrawString(p[0], Normal, Ink, Left + 4, leftTableY + 10);
                if (decimal.TryParse(p[1], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var amt))
                    g.DrawString(Format.Money(amt), Normal, Ink, new XRect(Left, leftTableY + 2, 244, 12), XStringFormats.TopRight);
                leftTableY += 14;
                g.DrawLine(LightRule, Left, leftTableY, Left + 248, leftTableY);
            }
            if (payments.Count > 16)
            {
                g.DrawString($"(+{payments.Count - 16} more on continuation page)", Small, Muted, Left + 4, leftTableY + 10);
                leftTableY += 14;
            }

            DrawTableRow(g, Left, 248, ref leftTableY, "Total payments (all)", result.TotalPayments, false);
            DrawTableRow(g, Left, 248, ref leftTableY, "Invoice amount", result.Gross, false);
            if (result.PrincipalDue > 0)
                DrawTableRow(g, Left, 248, ref leftTableY, "Principal outstanding", result.PrincipalDue, true);
        }
        else
        {
            DrawTableRow(g, Left, 248, ref leftTableY, "Total invoices", result.Gross, false);
            DrawTableRow(g, Left, 248, ref leftTableY, "Total payments", result.TotalPayments, false);
            if (result.PrincipalDue > 0) DrawTableRow(g, Left, 248, ref leftTableY, "Principal due", result.PrincipalDue, false);
            if (result.ExcessCredit > 0) DrawTableRow(g, Left, 248, ref leftTableY, "Excess credit", result.ExcessCredit, false);
        }

        var rightW = Right - rightX;
        var gstRateLabel = F(f, "tax") == "no" ? "0" : result.GstPercent.ToString("0.####");
        DrawTableRow(g, rightX, rightW, ref rightTableY, "Interest before GST", result.InterestBeforeGst, false);
        DrawTableRow(g, rightX, rightW, ref rightTableY, $"GST ({gstRateLabel}%)", result.GstOnInterest, false);
        DrawTableRow(g, rightX, rightW, ref rightTableY, "Round off (interest)", result.InterestRoundOff, false);
        DrawTableRow(g, rightX, rightW, ref rightTableY, "Interest including GST", result.InterestIncludingGst, false);
        if (result.InterestReceived > 0)
            DrawTableRow(g, rightX, rightW, ref rightTableY, "Less: Interest received", result.InterestReceived, false);
        DrawTableRow(g, rightX, rightW, ref rightTableY, "Balance interest payable", result.InterestDue, false);
        if (!isMulti && result.ExcessCredit > 0)
            DrawTableRow(g, rightX, rightW, ref rightTableY, "Excess credit", result.ExcessCredit, false);
        if (result.NetRoundOff != 0)
            DrawTableRow(g, rightX, rightW, ref rightTableY, "Net payable round off", result.NetRoundOff, false);

        y = Math.Max(leftTableY, rightTableY) + 10;

        var printedBills = 0;
        if (isMulti && result.Bills.Count > 0)
        {
            g.DrawString("Bill-wise interest details", Bold, Ink, Left, y);
            y += 13;
            var headers = new[] { "BILL", "DATE", "DUE DATE", "TOTAL DAYS", "INT. DAYS", "AMOUNT", "PRINCIPAL DUE", "INTEREST" };
            var xs = new[] { Left, 88d, 148, 210, 268, 328, 412, 502 };
            g.DrawRectangle(TableHeadBg, Left, y, Right - Left, 14);
            for (var i = 0; i < headers.Length; i++)
                g.DrawString(headers[i], new XFont("Arial", 6.8, XFontStyleEx.Bold), Ink, xs[i] + 2, y + 10);
            y += 15;

            foreach (var bill in result.Bills)
            {
                if (y > 600) break;
                var values = new[]
                {
                    bill.Number, Format.Date(bill.Date), Format.Date(bill.Due),
                    bill.TotalDays?.ToString() ?? "—", bill.InterestDays.ToString(),
                    Format.Money(bill.Amount), Format.Money(bill.PrincipalDue), Format.Money(bill.Interest)
                };
                for (var i = 0; i < values.Length; i++)
                    g.DrawString(values[i], Small, Ink, xs[i] + 2, y + 10);
                y += 13;
                g.DrawLine(LightRule, Left, y, Right, y);
                printedBills++;
            }

            if (printedBills == result.Bills.Count)
            {
                g.DrawString("Total", SmallBold, Ink, xs[0] + 2, y + 10);
                g.DrawString(Format.Money(result.Gross), SmallBold, Ink, xs[5] + 2, y + 10);
                g.DrawString(Format.Money(result.PrincipalDue), SmallBold, Ink, xs[6] + 2, y + 10);
                g.DrawString(Format.Money(result.InterestBeforeGst), SmallBold, Ink, xs[7] + 2, y + 10);
                y += 16;
            }
        }

        // Net Payable Box with Rupees in Words (after tables, matching v1.3.7)
        g.DrawRectangle(Rule, NetBg, Left, y, Right - Left, 36);
        g.DrawString("Net amount payable: " + Format.Money(result.NetPayable), NetFont, Ink, Left + 8, y + 17);
        g.DrawString(NumberToWords.Rupees(result.NetPayable), Small, Ink, Left + 8, y + 30);
        y += 46;

        if (F(f, "remarks").Length > 0)
            y = DrawWrapped(g, "Note : " + F(f, "remarks"), Left, y, Right - Left, Normal, 12) + 4;

        if (isMulti)
        {
            y = DrawWrapped(g,
                "Being interest charged on delayed payment of the above-mentioned sales invoices after allowing the agreed credit period. Kindly remit the outstanding amount and update your books of accounts accordingly.",
                Left, y, Right - Left, Small, 11) + 6;
        }

        var signatureY = Math.Max(720, y + 14);
        if (signatureY > PageBottom - 62) signatureY = PageBottom - 62;
        g.DrawString("Receiver's signature", Normal, Ink, Left, signatureY + 42);
        g.DrawString("For " + company.Name, Bold, Ink, new XRect(355, signatureY, Right - 355, 12), XStringFormats.TopRight);
        g.DrawString("Authorised Signatory", Normal, Ink, new XRect(355, signatureY + 42, Right - 355, 12), XStringFormats.TopRight);
        g.DrawLine(LightRule, Left, 792, Right, 792);
        g.DrawString("This is a computer-generated document.", Small, Muted, new XRect(Left, 796, Right - Left, 12), XStringFormats.TopCenter);

        if ((!isMulti && payments.Count > 16) || printedBills < result.Bills.Count || (isMulti && payments.Count > 0))
            DrawContinuationPages(pdf, company, copy, isMulti ? payments : payments.Skip(16).ToList(), result.Bills.Skip(printedBills).ToList(), result);
    }

    private static void DrawTableRow(XGraphics g, double x, double width, ref double y, string label, decimal value, bool bold)
    {
        var font = bold ? Bold : Normal;
        g.DrawString(label, font, Ink, x + 4, y + 10);
        g.DrawString(Format.Money(value), font, Ink, new XRect(x, y + 2, width - 4, 12), XStringFormats.TopRight);
        y += 14;
        g.DrawLine(LightRule, x, y, x + width, y);
    }

    private static void DrawContinuationPages(PdfDocument pdf, CompanyData company, string copy, List<List<string>> payments, List<BillResult> bills, CalculationResult result)
    {
        var paymentIndex = 0;
        var billIndex = 0;
        var pageNumber = 2;
        while (paymentIndex < payments.Count || billIndex < bills.Count)
        {
            var page = pdf.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            using var g = XGraphics.FromPdfPage(page);
            DrawHeader(g, company, $"{copy} — Page {pageNumber++}", "INTEREST DEBIT NOTE — CONTINUATION", 24, out var y);

            if (billIndex < bills.Count)
            {
                g.DrawString("Bill-wise interest details (continued)", Bold, Ink, Left, y);
                y += 14;
                var headers = new[] { "BILL", "DATE", "DUE DATE", "TOTAL DAYS", "INT. DAYS", "AMOUNT", "PRINCIPAL DUE", "INTEREST" };
                var xs = new[] { Left, 88d, 148, 210, 268, 328, 412, 502 };
                g.DrawRectangle(TableHeadBg, Left, y, Right - Left, 14);
                for (var i = 0; i < headers.Length; i++)
                    g.DrawString(headers[i], new XFont("Arial", 6.8, XFontStyleEx.Bold), Ink, xs[i] + 2, y + 10);
                y += 15;
                while (billIndex < bills.Count && y < 740)
                {
                    var bill = bills[billIndex++];
                    var values = new[]
                    {
                        bill.Number, Format.Date(bill.Date), Format.Date(bill.Due),
                        bill.TotalDays?.ToString() ?? "—", bill.InterestDays.ToString(),
                        Format.Money(bill.Amount), Format.Money(bill.PrincipalDue), Format.Money(bill.Interest)
                    };
                    for (var i = 0; i < values.Length; i++)
                        g.DrawString(values[i], Small, Ink, xs[i] + 2, y + 10);
                    y += 13;
                    g.DrawLine(LightRule, Left, y, Right, y);
                }
                y += 14;
            }

            if (paymentIndex < payments.Count && y < 710)
            {
                g.DrawString("Payment history", Bold, Ink, Left, y);
                y += 14;
                g.DrawRectangle(TableHeadBg, Left, y, 260, 14);
                g.DrawString("PAYMENT DATE", SmallBold, Ink, Left + 4, y + 10);
                g.DrawString("AMOUNT RECEIVED", SmallBold, Ink, new XRect(Left, y + 2, 256, 12), XStringFormats.TopRight);
                y += 15;
                while (paymentIndex < payments.Count && y < 740)
                {
                    var p = payments[paymentIndex++];
                    g.DrawString(p[0], Normal, Ink, Left + 4, y + 10);
                    if (decimal.TryParse(p[1], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var amt))
                        g.DrawString(Format.Money(amt), Normal, Ink, new XRect(Left, y + 2, 256, 12), XStringFormats.TopRight);
                    y += 14;
                    g.DrawLine(LightRule, Left, y, Left + 260, y);
                }
                if (paymentIndex == payments.Count)
                    DrawTableRow(g, Left, 260, ref y, "Total received", result.TotalPayments, true);
            }

            g.DrawLine(LightRule, Left, 792, Right, 792);
            g.DrawString("This is a computer-generated document.", Small, Muted, new XRect(Left, 796, Right - Left, 12), XStringFormats.TopCenter);
        }
    }

    private static void DrawCentered(XGraphics graphics, string text, double y, double size)
    {
        graphics.DrawString(text, new XFont("Arial", size), Ink, new XRect(Left + 92, y, Right - Left - 184, 12), XStringFormats.TopCenter);
    }

    private static double DrawWrapped(XGraphics graphics, string text, double x, double y, double width, XFont font, double lineHeight)
    {
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var next = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && graphics.MeasureString(next, font).Width > width)
            {
                graphics.DrawString(line, font, Ink, x, y + lineHeight - 2);
                y += lineHeight;
                line = word;
            }
            else line = next;
        }
        if (line.Length > 0)
        {
            graphics.DrawString(line, font, Ink, x, y + lineHeight - 2);
            y += lineHeight;
        }
        return y;
    }
}
