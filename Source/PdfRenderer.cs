using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace InterestCalculatorNative;

public static class PdfRenderer
{
    private const double Left = 28, Right = 567, PageBottom = 814;
    private static readonly XFont Normal = new("Arial", 9.8, XFontStyleEx.Regular);
    private static readonly XFont Small = new("Arial", 8.5, XFontStyleEx.Regular);
    private static readonly XFont Bold = new("Arial", 9.8, XFontStyleEx.Bold);
    private static readonly XFont SmallBold = new("Arial", 8.5, XFontStyleEx.Bold);
    private static readonly XFont Heading = new("Arial", 19, XFontStyleEx.Bold);
    private static readonly XFont Section = new("Arial", 12, XFontStyleEx.Bold);
    private static readonly XFont SubHeading = new("Arial", 11.5, XFontStyleEx.Bold);
    private static readonly XFont NetFont = new("Arial", 16, XFontStyleEx.Bold);
    private static readonly XPen Rule = new(XColor.FromArgb(36, 55, 76), 1.4);
    private static readonly XPen LightRule = new(XColor.FromArgb(208, 213, 219), 0.75);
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

    public static void CreateBatch(string path, List<(NoteSnapshot Note, CalculationResult Result)> items, CompanyData company)
    {
        using var pdf = new PdfDocument();
        pdf.Info.Title = $"Interest Debit Notes ({items.Count})";
        foreach (var (note, result) in items)
        {
            foreach (var copy in new[] { "PARTY COPY", "OFFICE COPY" })
                DrawCopy(pdf, note, result, company, copy);
        }
        pdf.Save(path);
    }

    public static void CreatePartyStatement(string path, string buyerName, List<NoteRecord> notes, CompanyData company)
    {
        using var pdf = new PdfDocument();
        pdf.Info.Title = $"Party Statement - {buyerName}";
        var ordered = notes.OrderBy(n => n.Id).ToList();
        var totalBilled = ordered.Sum(n => n.Total);
        var settledTotal = ordered.Where(n => n.IsSettled).Sum(n => n.Total);
        var pendingTotal = totalBilled - settledTotal;

        var page = pdf.AddPage();
        page.Size = PdfSharp.PageSize.A4;
        var g = XGraphics.FromPdfPage(page);
        DrawPunchMark(g, page);
        DrawHeader(g, company, "PARTY STATEMENT", "INTEREST DEBIT NOTE STATEMENT", 22, out var y);

        var latestGst = ordered.Select(n => F(n.Data.Fields, "buyerGST")).FirstOrDefault(s => s.Length > 0) ?? "";
        var latestCity = ordered.Select(n => F(n.Data.Fields, "buyerCityState")).FirstOrDefault(s => s.Length > 0) ?? "";

        g.DrawString("M/S : " + buyerName, Bold, Ink, Left, y + 10);
        g.DrawString($"Statement Date: {Format.Date(DateOnly.FromDateTime(DateTime.Now))}", Normal, Ink, new XRect(355, y, Right - 355, 13), XStringFormats.TopRight);
        y += 14;
        if (latestCity.Length > 0) { g.DrawString("City & State : " + latestCity, Normal, Ink, Left, y + 10); y += 13; }
        if (latestGst.Length > 0) { g.DrawString("GSTIN : " + latestGst, Normal, Ink, Left, y + 10); y += 13; }
        y += 6;

        // Summary strip
        g.DrawRectangle(TableHeadBg, Left, y, Right - Left, 26);
        g.DrawString($"Total Notes: {ordered.Count}", Bold, Ink, Left + 8, y + 16);
        g.DrawString($"Total Billed: {Format.Money(totalBilled)}", Bold, Ink, Left + 135, y + 16);
        g.DrawString($"Settled: {Format.Money(settledTotal)}", Bold, Ink, Left + 295, y + 16);
        g.DrawString($"Pending: {Format.Money(pendingTotal)}", Bold, Ink, new XRect(Left, y + 6, Right - Left - 8, 14), XStringFormats.TopRight);
        y += 34;

        // Table Header
        var xs = new[] { Left, 118d, 195, 365, 470 };
        void DrawStatementHead(XGraphics gx, ref double cy)
        {
            gx.DrawRectangle(TableHeadBg, Left, cy, Right - Left, 17);
            gx.DrawString("VOUCHER NO.", SmallBold, Ink, xs[0] + 4, cy + 12);
            gx.DrawString("DATE", SmallBold, Ink, xs[1] + 4, cy + 12);
            gx.DrawString("INVOICE / MODE", SmallBold, Ink, xs[2] + 4, cy + 12);
            gx.DrawString("NET PAYABLE", SmallBold, Ink, new XRect(xs[3], cy + 4, 98, 12), XStringFormats.TopRight);
            gx.DrawString("STATUS", SmallBold, Ink, new XRect(xs[4], cy + 4, Right - xs[4] - 4, 12), XStringFormats.TopRight);
            cy += 18;
        }

        DrawStatementHead(g, ref y);
        foreach (var note in ordered)
        {
            if (y > 740)
            {
                g.DrawLine(LightRule, Left, 792, Right, 792);
                g.DrawString("This is a computer-generated document.", Small, Muted, new XRect(Left, 796, Right - Left, 12), XStringFormats.TopCenter);
                g.Dispose();
                page = pdf.AddPage();
                page.Size = PdfSharp.PageSize.A4;
                g = XGraphics.FromPdfPage(page);
                DrawPunchMark(g, page);
                DrawHeader(g, company, "PARTY STATEMENT (CONT.)", "INTEREST DEBIT NOTE STATEMENT", 22, out y);
                DrawStatementHead(g, ref y);
            }

            var invLabel = note.Data.Fields.GetValueOrDefault("mode") == "multi"
                ? $"Multiple ({note.Data.Bills.Count} bills)"
                : $"Inv: {F(note.Data.Fields, "invoice")}";
            var statusLabel = note.IsSettled
                ? (string.IsNullOrWhiteSpace(note.SettledDate) ? "Settled" : $"Settled ({note.SettledDate})")
                : "Pending";

            g.DrawString(note.Number, Bold, Ink, xs[0] + 4, y + 11);
            g.DrawString(note.Date, Normal, Ink, xs[1] + 4, y + 11);
            g.DrawString(invLabel, Normal, Ink, xs[2] + 4, y + 11);
            g.DrawString(Format.Money(note.Total), Bold, Ink, new XRect(xs[3], y + 3, 98, 12), XStringFormats.TopRight);
            g.DrawString(statusLabel, SmallBold, note.IsSettled ? Muted : Ink, new XRect(xs[4], y + 3, Right - xs[4] - 4, 12), XStringFormats.TopRight);
            y += 16;
            g.DrawLine(LightRule, Left, y, Right, y);
        }

        y += 10;
        g.DrawRectangle(Rule, NetBg, Left, y, Right - Left, 34);
        g.DrawString("Total Pending Balance: " + Format.Money(pendingTotal), NetFont, Ink, Left + 8, y + 22);
        y += 44;

        DrawBankDetails(g, company, ref y);

        g.DrawString("For " + company.Name, SmallBold, Ink, new XRect(355, 724, Right - 355, 12), XStringFormats.TopRight);
        DrawSignature(g, company, 724);
        g.DrawString("Authorised Signatory", Small, Ink, new XRect(355, 770, Right - 355, 12), XStringFormats.TopRight);
        g.DrawLine(LightRule, Left, 792, Right, 792);
        g.DrawString("This is a computer-generated document.", Small, Muted, new XRect(Left, 796, Right - Left, 12), XStringFormats.TopCenter);
        g.Dispose();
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

        g.DrawString(company.Name, Heading, Ink, new XRect(Left + 92, y, Right - Left - 184, 24), XStringFormats.TopCenter);
        DrawCentered(g, company.Address.Replace('\n', ' '), y + 23, 8.8);
        var contactLine = string.Join(" | ", new[] { company.Gst.Length > 0 ? "GSTIN: " + company.Gst : "", company.Mobile }.Where(v => v.Length > 0));
        DrawCentered(g, contactLine, y + 35, 8.8);
        DrawCentered(g, company.Email, y + 47, 8.8);

        y += 63;
        g.DrawLine(Rule, Left, y, Right, y);
        y += 8;
        g.DrawString(title, Section, Ink, new XRect(Left, y, Right - Left, 16), XStringFormats.TopCenter);
        yAfter = y + 22;
    }

    private static void DrawCopy(PdfDocument pdf, NoteSnapshot note, CalculationResult result, CompanyData company, string copy)
    {
        var payments = note.Payments.Where(p => p.Count >= 2 && p[0].Length > 0).ToList();
        var isMulti = F(note.Fields, "mode") == "multi";
        var bankPenalty = (company.PrintBankDetails && company.BankAccounts is { Count: > 0 })
            ? Math.Min(3, company.BankAccounts.Count) + 1
            : 0;
        var multiFitsOnePage = isMulti && (result.Bills.Count + payments.Count + bankPenalty <= 15);
        var totalPages = 1;
        if ((!isMulti && payments.Count > 16) || (isMulti && !multiFitsOnePage))
        {
            var remB = isMulti ? Math.Max(0, result.Bills.Count - 10) : 0;
            var remP = isMulti ? payments.Count : Math.Max(0, payments.Count - 16);
            totalPages += (int)Math.Ceiling(remB / 18.0) + (int)Math.Ceiling(remP / 22.0);
            if (isMulti && remB == 0 && remP > 0) totalPages = Math.Max(2, totalPages);
        }

        var page = pdf.AddPage();
        page.Size = PdfSharp.PageSize.A4;
        using var g = XGraphics.FromPdfPage(page);
        DrawPunchMark(g, page);

        DrawHeader(g, company, $"{copy} — 1/{totalPages}", "INTEREST DEBIT NOTE", 22, out var y);

        var f = note.Fields;
        var leftY = y;
        var rightY = y;
        var leftW = 250d;
        var rightX = 304d;

        leftY = DrawWrapped(g, "M/S : " + F(f, "buyer"), Left, leftY, leftW, Bold, 13);
        leftY = DrawWrapped(g, "Address : " + F(f, "buyerAddress"), Left, leftY, leftW, Normal, 13);
        if (F(f, "buyerCityState").Length > 0) leftY = DrawWrapped(g, "City & State : " + F(f, "buyerCityState"), Left, leftY, leftW, Normal, 13);
        if (F(f, "buyerGST").Length > 0) leftY = DrawWrapped(g, "GSTIN: " + F(f, "buyerGST"), Left, leftY, leftW, Normal, 13);
        if (!isMulti) leftY = DrawWrapped(g, $"Invoice: {F(f, "invoice")} | {F(f, "bill")}", Left, leftY, leftW, Normal, 13);

        g.DrawString("Debit Note No.: " + F(f, "noteNo"), Bold, Ink, rightX, rightY + 10); rightY += 13;
        g.DrawString("Debit Note Date: " + F(f, "noteDate"), Normal, Ink, rightX, rightY + 10); rightY += 13;
        if (!isMulti)
        {
            DrawGraceRateLine(g, rightX, rightY + 10, $"Due: {Format.Date(result.DueDate)} | ", result.GraceDays, result.AnnualRatePercent);
            rightY += 13;
            g.DrawString($"Calculated up to: {Format.Date(result.CalculatedUpTo)} | Basis: {(F(f, "basis") == "net" ? "Excl. GST" : "Incl. GST")}", Normal, Ink, rightX, rightY + 10);
            rightY += 13;
        }
        else
        {
            g.DrawString($"Calculated up to: {Format.Date(result.CalculatedUpTo)}", Normal, Ink, rightX, rightY + 10); rightY += 13;
            DrawGraceRateLine(g, rightX, rightY + 10, "", result.GraceDays, result.AnnualRatePercent); rightY += 13;
        }
        if (!string.IsNullOrWhiteSpace(company.HsnCode))
        {
            g.DrawString("HSN / SAC: " + company.HsnCode.Trim(), Normal, Ink, rightX, rightY + 10);
            rightY += 13;
        }

        var colBottom = Math.Max(leftY, rightY);
        g.DrawLine(LightRule, rightX - 10, y, rightX - 10, colBottom);
        y = colBottom + 6;

        if (!isMulti)
        {
            var clearance = result.ClearedOn is null
                ? $"Bill not fully cleared as of {Format.Date(result.CalculatedUpTo)}."
                : $"Cleared on: {Format.Date(result.ClearedOn.Value)} | Total days: {result.TotalDays} | Interest days: {result.InterestDays}";
            g.DrawString(clearance, Bold, Ink, Left, y + 10);
            y += 16;
        }

        g.DrawLine(LightRule, Left, y, Right, y);
        y += 8;

        // Two-column financial tables matching v1.3.7
        var leftTableY = y;
        var rightTableY = y;

        if (!isMulti)
        {
            g.DrawRectangle(TableHeadBg, Left, leftTableY, 248, 16);
            g.DrawString("PAYMENT DATE", SmallBold, Ink, Left + 4, leftTableY + 12);
            g.DrawString("AMOUNT RECEIVED", SmallBold, Ink, new XRect(Left, leftTableY + 4, 244, 12), XStringFormats.TopRight);
            leftTableY += 17;

            foreach (var p in payments.Take(16))
            {
                g.DrawString(p[0], Normal, Ink, Left + 4, leftTableY + 11);
                if (decimal.TryParse(p[1], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var amt))
                    g.DrawString(Format.Money(amt), Normal, Ink, new XRect(Left, leftTableY + 3, 244, 12), XStringFormats.TopRight);
                leftTableY += 15;
                g.DrawLine(LightRule, Left, leftTableY, Left + 248, leftTableY);
            }

            DrawTableRow(g, Left, 248, ref leftTableY, "Total payments (all)", result.TotalPayments, result.PrincipalDue == 0, result.PrincipalDue == 0);
            DrawTableRow(g, Left, 248, ref leftTableY, "Invoice amount", result.Gross, false);
            if (result.PrincipalDue > 0)
                DrawTableRow(g, Left, 248, ref leftTableY, "Principal outstanding", result.PrincipalDue, true, true);
        }
        else
        {
            DrawTableRow(g, Left, 248, ref leftTableY, "Total invoices", result.Gross, false);
            DrawTableRow(g, Left, 248, ref leftTableY, "Total payments", result.TotalPayments, result.PrincipalDue == 0 && result.ExcessCredit == 0, result.PrincipalDue == 0 && result.ExcessCredit == 0);
            if (result.PrincipalDue > 0) DrawTableRow(g, Left, 248, ref leftTableY, "Principal due", result.PrincipalDue, false);
            if (result.ExcessCredit > 0) DrawTableRow(g, Left, 248, ref leftTableY, "Excess credit", result.ExcessCredit, false);
        }

        var rightW = Right - rightX;
        var gstRateLabel = F(f, "tax") == "no" ? "0" : result.GstPercent.ToString("0.####");
        DrawTableRow(g, rightX, rightW, ref rightTableY, "Interest before GST", result.InterestBeforeGst, false);
        DrawTableRow(g, rightX, rightW, ref rightTableY, $"GST @ {gstRateLabel}%", result.GstOnInterest, false);
        DrawTableRow(g, rightX, rightW, ref rightTableY, "Interest round off", result.InterestRoundOff, false);
        if (result.InterestReceived > 0)
        {
            DrawTableRow(g, rightX, rightW, ref rightTableY, "Interest including GST", result.InterestIncludingGst, false);
            DrawTableRow(g, rightX, rightW, ref rightTableY, "Less interest received", result.InterestReceived, false);
        }
        DrawTableRow(g, rightX, rightW, ref rightTableY, "Interest due", result.InterestDue, true, result.NetRoundOff == 0);
        if (!isMulti && result.ExcessCredit > 0)
            DrawTableRow(g, rightX, rightW, ref rightTableY, "Excess credit", result.ExcessCredit, false);
        if (result.NetRoundOff != 0)
            DrawTableRow(g, rightX, rightW, ref rightTableY, "Net round off", result.NetRoundOff, true, true);

        y = Math.Max(leftTableY, rightTableY) + 12;

        var printedBills = 0;
        if (isMulti && result.Bills.Count > 0)
        {
            g.DrawString("Bill-wise interest details", SubHeading, Ink, Left, y + 10);
            y += 16;
            var headers = new[] { "BILL", "DATE", "DUE DATE", "TOTAL DAYS", "INT. DAYS", "AMOUNT", "PRINCIPAL DUE", "INTEREST" };
            var xs = new[] { Left, 88d, 148, 210, 268, 328, 412, 502 };
            g.DrawRectangle(TableHeadBg, Left, y, Right - Left, 16);
            for (var i = 0; i < headers.Length; i++)
                g.DrawString(headers[i], new XFont("Arial", 7.2, XFontStyleEx.Bold), Ink, xs[i] + 2, y + 11);
            y += 17;

            var billLimit = multiFitsOnePage ? result.Bills.Count : 10;
            foreach (var bill in result.Bills.Take(billLimit))
            {
                if (y > 600) break;
                var values = new[]
                {
                    bill.Number, Format.Date(bill.Date), Format.Date(bill.Due),
                    bill.TotalDays?.ToString() ?? "—", bill.InterestDays.ToString(),
                    Format.Money(bill.Amount), Format.Money(bill.PrincipalDue), Format.Money(bill.Interest)
                };
                for (var i = 0; i < values.Length; i++)
                    g.DrawString(values[i], Small, Ink, xs[i] + 2, y + 11);
                y += 15;
                g.DrawLine(LightRule, Left, y, Right, y);
                printedBills++;
            }

            if (printedBills == result.Bills.Count)
            {
                g.DrawString("Total", SmallBold, Ink, xs[0] + 2, y + 11);
                g.DrawString(Format.Money(result.Gross), SmallBold, Ink, xs[5] + 2, y + 11);
                g.DrawString(Format.Money(result.PrincipalDue), SmallBold, Ink, xs[6] + 2, y + 11);
                g.DrawString(Format.Money(result.InterestBeforeGst), SmallBold, Ink, xs[7] + 2, y + 11);
                y += 15;
                g.DrawLine(Rule, Left, y, Right, y);
                y += 6;
            }
        }

        if (isMulti && multiFitsOnePage && payments.Count > 0)
        {
            g.DrawString("Payment history", SubHeading, Ink, Left, y + 10);
            y += 16;
            g.DrawRectangle(TableHeadBg, Left, y, Right - Left, 16);
            g.DrawString("PAYMENT DATE", SmallBold, Ink, Left + 4, y + 11);
            g.DrawString("AMOUNT RECEIVED", SmallBold, Ink, new XRect(Left, y + 4, Right - Left - 4, 12), XStringFormats.TopRight);
            y += 17;

            foreach (var p in payments)
            {
                g.DrawString(p[0], Normal, Ink, Left + 4, y + 11);
                if (decimal.TryParse(p[1], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var amt))
                    g.DrawString(Format.Money(amt), Normal, Ink, new XRect(Left, y + 3, Right - Left - 4, 12), XStringFormats.TopRight);
                y += 15;
                g.DrawLine(LightRule, Left, y, Right, y);
            }
            DrawTableRow(g, Left, Right - Left, ref y, "Total received", result.TotalPayments, true, true);
            y += 10;
        }

        // Net Payable Box with Rupees in Words
        g.DrawRectangle(Rule, NetBg, Left, y, Right - Left, 38);
        g.DrawString("Net amount payable: " + Format.Money(result.NetPayable), NetFont, Ink, Left + 8, y + 18);
        g.DrawString(NumberToWords.Rupees(result.NetPayable), SmallBold, Ink, Left + 8, y + 32);
        y += 48;

        if (F(f, "remarks").Length > 0)
            y = DrawWrapped(g, "Note : " + F(f, "remarks"), Left, y, Right - Left, Normal, 13) + 4;

        if (isMulti)
        {
            y = DrawWrapped(g,
                "Being interest charged on delayed payment of the above-mentioned sales invoices after allowing the agreed credit period. Kindly remit the outstanding amount and update your books of accounts accordingly.",
                Left, y, Right - Left, Normal, 12.5) + 6;
        }

        DrawBankDetails(g, company, ref y);

        var signatureY = Math.Max(718, y + 12);
        if (signatureY > PageBottom - 78) signatureY = PageBottom - 78;
        g.DrawString("Receiver's signature", Small, Ink, Left, signatureY + 46);
        g.DrawString("For " + company.Name, SmallBold, Ink, new XRect(355, signatureY, Right - 355, 12), XStringFormats.TopRight);
        DrawSignature(g, company, signatureY);
        g.DrawString("Authorised Signatory", Small, Ink, new XRect(355, signatureY + 46, Right - 355, 12), XStringFormats.TopRight);
        g.DrawLine(LightRule, Left, 792, Right, 792);
        g.DrawString("This is a computer-generated document.", Small, Muted, new XRect(Left, 796, Right - Left, 12), XStringFormats.TopCenter);

        var remPayments = isMulti ? (multiFitsOnePage ? [] : payments) : payments.Skip(16).ToList();
        var remBills = result.Bills.Skip(printedBills).ToList();
        if (remPayments.Count > 0 || remBills.Count > 0)
            DrawContinuationPages(pdf, company, copy, totalPages, remPayments, remBills, result);
    }

    private static void DrawGraceRateLine(XGraphics g, double x, double y, string prefix, int graceDays, decimal ratePercent)
    {
        var curX = x;
        if (prefix.Length > 0)
        {
            g.DrawString(prefix, Normal, Ink, curX, y);
            curX += g.MeasureString(prefix, Normal).Width;
        }
        const string graceLabel = "Grace Days:";
        g.DrawString(graceLabel, Bold, Ink, curX, y);
        curX += g.MeasureString(graceLabel, Bold).Width;

        var mid = $" {graceDays} days | ";
        g.DrawString(mid, Normal, Ink, curX, y);
        curX += g.MeasureString(mid, Normal).Width;

        const string rateLabel = "Rate:";
        g.DrawString(rateLabel, Bold, Ink, curX, y);
        curX += g.MeasureString(rateLabel, Bold).Width;

        g.DrawString($" {ratePercent:0.####}% P.A.", Normal, Ink, curX, y);
    }

    private static void DrawTableRow(XGraphics g, double x, double width, ref double y, string label, decimal value, bool bold, bool thickBottom = false)
    {
        var font = bold ? Bold : Normal;
        g.DrawString(label, font, Ink, x + 4, y + 11);
        g.DrawString(Format.Money(value), font, Ink, new XRect(x, y + 3, width - 4, 12), XStringFormats.TopRight);
        y += 15;
        g.DrawLine(thickBottom ? Rule : LightRule, x, y, x + width, y);
    }

    private static void DrawPunchMark(XGraphics g, PdfPage page)
    {
        var cy = page.Height.Point / 2.0;
        g.DrawPolygon(new XPen(XColor.FromArgb(67, 84, 106), 0.5), Muted, new[]
        {
            new XPoint(10.0, cy - 3.2),
            new XPoint(3.0, cy),
            new XPoint(10.0, cy + 3.2)
        }, XFillMode.Winding);
    }

    private static void DrawContinuationPages(PdfDocument pdf, CompanyData company, string copy, int totalPages, List<List<string>> payments, List<BillResult> bills, CalculationResult result)
    {
        var paymentIndex = 0;
        var billIndex = 0;
        var pageNumber = 2;
        while (paymentIndex < payments.Count || billIndex < bills.Count)
        {
            var page = pdf.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            using var g = XGraphics.FromPdfPage(page);
            DrawPunchMark(g, page);
            DrawHeader(g, company, $"{copy} — {pageNumber++}/{totalPages}", "INTEREST DEBIT NOTE — CONTINUATION", 22, out var y);

            if (billIndex < bills.Count)
            {
                g.DrawString("Bill-wise interest details (continued)", SubHeading, Ink, Left, y + 10);
                y += 16;
                var headers = new[] { "BILL", "DATE", "DUE DATE", "TOTAL DAYS", "INT. DAYS", "AMOUNT", "PRINCIPAL DUE", "INTEREST" };
                var xs = new[] { Left, 88d, 148, 210, 268, 328, 412, 502 };
                g.DrawRectangle(TableHeadBg, Left, y, Right - Left, 16);
                for (var i = 0; i < headers.Length; i++)
                    g.DrawString(headers[i], new XFont("Arial", 7.2, XFontStyleEx.Bold), Ink, xs[i] + 2, y + 11);
                y += 17;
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
                        g.DrawString(values[i], Small, Ink, xs[i] + 2, y + 11);
                    y += 15;
                    g.DrawLine(LightRule, Left, y, Right, y);
                }
                y += 14;
            }

            if (paymentIndex < payments.Count && y < 710)
            {
                g.DrawString("Payment history", SubHeading, Ink, Left, y + 10);
                y += 16;
                g.DrawRectangle(TableHeadBg, Left, y, Right - Left, 16);
                g.DrawString("PAYMENT DATE", SmallBold, Ink, Left + 4, y + 11);
                g.DrawString("AMOUNT RECEIVED", SmallBold, Ink, new XRect(Left, y + 4, Right - Left - 4, 12), XStringFormats.TopRight);
                y += 17;
                while (paymentIndex < payments.Count && y < 740)
                {
                    var p = payments[paymentIndex++];
                    g.DrawString(p[0], Normal, Ink, Left + 4, y + 11);
                    if (decimal.TryParse(p[1], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var amt))
                        g.DrawString(Format.Money(amt), Normal, Ink, new XRect(Left, y + 3, Right - Left - 4, 12), XStringFormats.TopRight);
                    y += 15;
                    g.DrawLine(LightRule, Left, y, Right, y);
                }
                if (paymentIndex == payments.Count)
                    DrawTableRow(g, Left, Right - Left, ref y, "Total received", result.TotalPayments, true, true);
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

    private static void DrawBankDetails(XGraphics g, CompanyData company, ref double y)
    {
        if (!company.PrintBankDetails || company.BankAccounts is not { Count: > 0 })
            return;

        var boxH = 18 + company.BankAccounts.Take(3).Count() * 17;
        g.DrawString("BANK DETAILS FOR PAYMENT", Bold, Muted, Left, y + 12);
        var by = y + 27;
        foreach (var b in company.BankAccounts.Take(3))
        {
            var textX = Left;
            if (IndianBanks.HasLogo(b.BankName))
            {
                try
                {
                    using var ms = new MemoryStream(IndianBanks.CreateLogoPngBytes(b.BankName, 32));
                    using var img = XImage.FromStream(ms);
                    g.DrawImage(img, Left, by - 10, 12, 12);
                    textX = Left + 16;
                }
                catch { }
            }
            g.DrawString($"{b.BankName}  |  A/C: {b.AccountNumber}  |  IFSC: {b.IfscCode}", Bold, Ink, textX, by);
            by += 17;
        }
        y += boxH + 8;
    }

    private static void DrawSignature(XGraphics g, CompanyData company, double signatureY)
    {
        if (string.IsNullOrWhiteSpace(company.SignatureImage)) return;
        try
        {
            var comma = company.SignatureImage.IndexOf(',');
            var bytes = Convert.FromBase64String(company.SignatureImage[(comma + 1)..]);
            using var ms = new MemoryStream(bytes);
            using var img = XImage.FromStream(ms);
            const double maxW = 140;
            const double maxH = 34;
            var scale = Math.Min(maxW / img.PixelWidth, maxH / img.PixelHeight);
            var w = img.PixelWidth * scale;
            var h = img.PixelHeight * scale;
            var x = Math.Min(Right - w, Right - 41 - w / 2.0);
            g.DrawImage(img, x, signatureY + 11 + (maxH - h) / 2.0, w, h);
        }
        catch { }
    }
}
