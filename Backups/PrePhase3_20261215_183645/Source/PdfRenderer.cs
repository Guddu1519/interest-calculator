using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace InterestCalculatorNative;

public static class PdfRenderer
{
    private const double A4Width = 595.28;
    private const double A4Height = 841.89;
    private const double MmToPt = 72.0 / 25.4;

    private static readonly XPdfFontOptions UnicodeFontOpts = new(PdfFontEncoding.Unicode);
    private static readonly XFont Normal = new("Arial", 8.8, XFontStyleEx.Regular, UnicodeFontOpts);
    private static readonly XFont Small = new("Arial", 7.8, XFontStyleEx.Regular, UnicodeFontOpts);
    private static readonly XFont Bold = new("Arial", 8.8, XFontStyleEx.Bold, UnicodeFontOpts);
    private static readonly XFont SmallBold = new("Arial", 7.8, XFontStyleEx.Bold, UnicodeFontOpts);
    private static readonly XFont CompanyHeading = new("Arial", 14.5, XFontStyleEx.Bold, UnicodeFontOpts);
    private static readonly XFont DocTitleFont = new("Arial", 11.5, XFontStyleEx.Bold, UnicodeFontOpts);
    private static readonly XFont SectionFont = new("Arial", 9.8, XFontStyleEx.Bold, UnicodeFontOpts);
    private static readonly XFont TotalFont = new("Arial", 10.5, XFontStyleEx.Bold, UnicodeFontOpts);

    private static readonly XPen Rule = new(XColor.FromArgb(45, 58, 75), 0.9);
    private static readonly XPen LightRule = new(XColor.FromArgb(208, 213, 219), 0.55);
    private static readonly XPen CutPen = new(XColor.FromArgb(148, 163, 184), 0.6) { DashStyle = XDashStyle.Dash };
    private static readonly XBrush Ink = new XSolidBrush(XColor.FromArgb(20, 28, 38));
    private static readonly XBrush Muted = new XSolidBrush(XColor.FromArgb(82, 96, 112));
    private static readonly XBrush TableHeadBg = new XSolidBrush(XColor.FromArgb(239, 242, 245));
    private static readonly XBrush SubtleBg = new XSolidBrush(XColor.FromArgb(248, 249, 251));

    private sealed class PageContext
    {
        public required PdfDocument Pdf { get; init; }
        public required CompanyData Company { get; init; }
        public required string DocTitle { get; init; }
        public required string CopyLabel { get; init; }
        public double Left { get; init; }
        public double Right { get; init; }
        public double Top { get; init; }
        public double Bottom { get; init; }
        public double Width => Right - Left;
        public List<PdfPage> Pages { get; } = [];
        public PdfPage CurrentPage { get; set; } = null!;
        public XGraphics G { get; set; } = null!;
        public double Y { get; set; }

        public void NewPage(bool drawHeader = true)
        {
            G?.Dispose();
            var page = Pdf.AddPage();
            page.Width = XUnit.FromPoint(A4Width);
            page.Height = XUnit.FromPoint(A4Height);
            Pages.Add(page);
            CurrentPage = page;
            G = XGraphics.FromPdfPage(page);
            Y = Top;
            if (drawHeader)
                DrawCompanyHeader(this);
        }

        public bool EnsureSpace(double needed, Action? repeatHeader = null)
        {
            if (Y + needed <= Bottom - 24) return false;
            NewPage(drawHeader: true);
            repeatHeader?.Invoke();
            return true;
        }
    }

    public static void Create(
        string path,
        NoteSnapshot note,
        CalculationResult result,
        CompanyData company,
        bool partyOnly,
        DocumentKind documentKind = DocumentKind.InterestDebitNote,
        PrintLayoutMode layout = PrintLayoutMode.A4Portrait,
        decimal unpaidPreviousNotes = 0m)
    {
        var copies = documentKind == DocumentKind.CalculationStatement || partyOnly
            ? new[] { documentKind == DocumentKind.CalculationStatement ? "CALCULATION STATEMENT" : "CUSTOMER COPY" }
            : new[] { "CUSTOMER COPY", "OFFICE COPY" };

        if (layout == PrintLayoutMode.A4Portrait)
        {
            using var pdf = new PdfDocument();
            pdf.Info.Title = documentKind == DocumentKind.CalculationStatement
                ? $"Interest Calculation Statement - {F(note.Fields, "buyer")}"
                : $"Interest Debit Note {F(note.Fields, "noteNo")} - {F(note.Fields, "buyer")}";
            foreach (var copy in copies)
                RenderDocumentIntoPdf(pdf, note, result, company, copy, documentKind, unpaidPreviousNotes);
            pdf.Save(path);
            return;
        }

        // Render A4 source pages to a temp PDF, then compose onto A5 Landscape or Dual A5-on-A4 Portrait
        var tempPath = Path.Combine(Path.GetTempPath(), $"pdn_src_{Guid.NewGuid():N}.pdf");
        try
        {
            using (var srcPdf = new PdfDocument())
            {
                foreach (var copy in copies)
                    RenderDocumentIntoPdf(srcPdf, note, result, company, copy, documentKind, unpaidPreviousNotes);
                srcPdf.Save(tempPath);
            }
            ComposeScaledLayout(tempPath, path, layout);
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
        }
    }

    public static void CreateBatch(
        string path,
        List<(NoteSnapshot Note, CalculationResult Result)> items,
        CompanyData company,
        PrintLayoutMode layout = PrintLayoutMode.A4Portrait)
    {
        if (layout == PrintLayoutMode.A4Portrait)
        {
            using var pdf = new PdfDocument();
            pdf.Info.Title = $"Interest Debit Notes ({items.Count})";
            foreach (var (note, result) in items)
            {
                foreach (var copy in new[] { "CUSTOMER COPY", "OFFICE COPY" })
                    RenderDocumentIntoPdf(pdf, note, result, company, copy, DocumentKind.InterestDebitNote, 0m);
            }
            pdf.Save(path);
            return;
        }

        var tempPath = Path.Combine(Path.GetTempPath(), $"pdn_batch_{Guid.NewGuid():N}.pdf");
        try
        {
            using (var srcPdf = new PdfDocument())
            {
                foreach (var (note, result) in items)
                {
                    foreach (var copy in new[] { "CUSTOMER COPY", "OFFICE COPY" })
                        RenderDocumentIntoPdf(srcPdf, note, result, company, copy, DocumentKind.InterestDebitNote, 0m);
                }
                srcPdf.Save(tempPath);
            }
            ComposeScaledLayout(tempPath, path, layout);
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
        }
    }

    private static void ComposeScaledLayout(string sourcePdfPath, string outputPath, PrintLayoutMode layout)
    {
        using var form = XPdfForm.FromFile(sourcePdfPath);
        using var outPdf = new PdfDocument();

        if (layout == PrintLayoutMode.A5Landscape)
        {
            const double a5W = 595.28;
            const double a5H = 419.53;
            for (var i = 0; i < form.PageCount; i++)
            {
                form.PageNumber = i + 1;
                var page = outPdf.AddPage();
                page.Width = XUnit.FromPoint(a5W);
                page.Height = XUnit.FromPoint(a5H);
                using var g = XGraphics.FromPdfPage(page);
                var scale = Math.Min(a5W / A4Width, a5H / A4Height);
                var drawW = A4Width * scale;
                var drawH = A4Height * scale;
                g.DrawImage(form, (a5W - drawW) / 2.0, (a5H - drawH) / 2.0, drawW, drawH);
            }
        }
        else // DualA5OnA4Portrait
        {
            for (var i = 0; i < form.PageCount; i += 2)
            {
                var page = outPdf.AddPage();
                page.Width = XUnit.FromPoint(A4Width);
                page.Height = XUnit.FromPoint(A4Height);
                using var g = XGraphics.FromPdfPage(page);

                var halfH = A4Height / 2.0;
                var scale = Math.Min(A4Width / A4Width, (halfH - 8) / A4Height);
                var drawW = A4Width * scale;
                var drawH = A4Height * scale;
                var x = (A4Width - drawW) / 2.0;

                form.PageNumber = i + 1;
                g.DrawImage(form, x, 2, drawW, drawH);

                // Subtle center cutting guide only in dual-copy mode
                g.DrawLine(CutPen, 16, halfH, A4Width - 16, halfH);

                if (i + 1 < form.PageCount)
                {
                    form.PageNumber = i + 2;
                    g.DrawImage(form, x, halfH + 6, drawW, drawH);
                }
            }
        }

        outPdf.Save(outputPath);
    }

    public static void CreatePartyStatement(string path, string buyerName, List<NoteRecord> notes, CompanyData company)
    {
        using var pdf = new PdfDocument();
        pdf.Info.Title = $"Customer Outstanding Statement - {buyerName}";
        var ctx = CreateContext(pdf, company, "CUSTOMER OUTSTANDING STATEMENT", "STATEMENT", out _);
        ctx.NewPage(drawHeader: true);

        var g = ctx.G;
        g.DrawString($"Customer Name: {buyerName}", Bold, Ink, ctx.Left, ctx.Y + 10);
        g.DrawString($"Statement Date: {Format.PdfDate(DateOnly.FromDateTime(DateTime.Now))}", Normal, Ink, new XRect(ctx.Left, ctx.Y, ctx.Width, 12), XStringFormats.TopRight);
        ctx.Y += 18;

        void DrawTableHeader()
        {
            ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, 18);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y + 18, ctx.Right, ctx.Y + 18);
            ctx.G.DrawString("Debit Note No.", SmallBold, Ink, ctx.Left + 5, ctx.Y + 12);
            ctx.G.DrawString("Issue Date", SmallBold, Ink, ctx.Left + 105, ctx.Y + 12);
            ctx.G.DrawString("Invoice Ref.", SmallBold, Ink, ctx.Left + 178, ctx.Y + 12);
            ctx.G.DrawString("Status", SmallBold, Ink, ctx.Left + 295, ctx.Y + 12);
            ctx.G.DrawString("Debit Note Value (₹)", SmallBold, Ink, new XRect(ctx.Left + 345, ctx.Y + 4, 95, 12), XStringFormats.TopRight);
            ctx.G.DrawString("Balance Due (₹)", SmallBold, Ink, new XRect(ctx.Left + 445, ctx.Y + 4, ctx.Width - 450, 12), XStringFormats.TopRight);
            ctx.Y += 19;
        }

        DrawTableHeader();

        decimal totalIssued = 0m, totalPending = 0m;
        foreach (var n in notes.OrderBy(n => n.Id))
        {
            ctx.EnsureSpace(18, DrawTableHeader);
            var invRef = n.Data.Fields.GetValueOrDefault("mode") == "multi"
                ? $"{n.Data.Bills.Count} invoices"
                : n.Data.Fields.GetValueOrDefault("invoice", "");
            var status = n.IsCancelled ? "Cancelled" : (n.IsSettled ? "Settled" : "Pending");
            var balance = n.OutstandingInterestBalance;
            if (!n.IsCancelled)
            {
                totalIssued += n.Total;
                totalPending += balance;
            }
            var dateStr = DateOnly.TryParseExact(n.Date, ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)
                ? Format.PdfDate(d) : n.Date;

            ctx.G.DrawString(n.Number, Normal, Ink, ctx.Left + 5, ctx.Y + 12);
            ctx.G.DrawString(dateStr, Normal, Ink, ctx.Left + 105, ctx.Y + 12);
            ctx.G.DrawString(Truncate(invRef, 22), Normal, Ink, ctx.Left + 178, ctx.Y + 12);
            ctx.G.DrawString(status, Normal, n.IsSettled ? Muted : Ink, ctx.Left + 295, ctx.Y + 12);
            ctx.G.DrawString(FormatMoneyPlain(n.Total), Normal, Ink, new XRect(ctx.Left + 345, ctx.Y + 3, 95, 12), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(balance), Bold, Ink, new XRect(ctx.Left + 445, ctx.Y + 3, ctx.Width - 450, 12), XStringFormats.TopRight);
            ctx.Y += 16;
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        }

        ctx.EnsureSpace(130);
        ctx.Y += 10;
        ctx.G.DrawRectangle(LightRule, SubtleBg, ctx.Left, ctx.Y, ctx.Width, 34);
        ctx.G.DrawString($"Total Issued: {Format.Money(totalIssued)}", Bold, Ink, ctx.Left + 10, ctx.Y + 21);
        ctx.G.DrawString($"Total Amount Outstanding: {Format.Money(totalPending)}", TotalFont, Ink, new XRect(ctx.Left, ctx.Y + 10, ctx.Width - 10, 16), XStringFormats.TopRight);
        ctx.Y += 44;

        DrawBankDetails(ctx);
        DrawSignatoryBlock(ctx, null, showAck: false);
        StampFooters(ctx, DocumentKind.CustomerOutstandingStatement);
        ctx.G.Dispose();
        pdf.Save(path);
    }

    public static void CreateRegisterReport(string path, List<NoteRecord> notes, CompanyData company, string filterLabel)
    {
        using var pdf = new PdfDocument();
        pdf.Info.Title = "Interest Debit Note Register";
        var ctx = CreateContext(pdf, company, "INTEREST DEBIT NOTE REGISTER", "OFFICE RECORD", out _);
        ctx.NewPage(drawHeader: true);

        ctx.G.DrawString($"Filter: {filterLabel}   |   Generated: {Format.PdfDate(DateOnly.FromDateTime(DateTime.Now))}", Normal, Muted, ctx.Left, ctx.Y + 10);
        ctx.Y += 18;

        void DrawRegHeader()
        {
            ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, 18);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y + 18, ctx.Right, ctx.Y + 18);
            ctx.G.DrawString("DN No.", SmallBold, Ink, ctx.Left + 4, ctx.Y + 12);
            ctx.G.DrawString("Date", SmallBold, Ink, ctx.Left + 68, ctx.Y + 12);
            ctx.G.DrawString("Customer Name", SmallBold, Ink, ctx.Left + 128, ctx.Y + 12);
            ctx.G.DrawString("Invoice(s)", SmallBold, Ink, ctx.Left + 275, ctx.Y + 12);
            ctx.G.DrawString("Status", SmallBold, Ink, ctx.Left + 365, ctx.Y + 12);
            ctx.G.DrawString("DN Value (₹)", SmallBold, Ink, new XRect(ctx.Left + 405, ctx.Y + 4, 65, 12), XStringFormats.TopRight);
            ctx.G.DrawString("Balance (₹)", SmallBold, Ink, new XRect(ctx.Left + 472, ctx.Y + 4, ctx.Width - 476, 12), XStringFormats.TopRight);
            ctx.Y += 19;
        }

        DrawRegHeader();

        decimal sumTotal = 0m, sumPending = 0m;
        foreach (var n in notes.OrderBy(n => n.Id))
        {
            ctx.EnsureSpace(17, DrawRegHeader);
            var invRef = n.Data.Fields.GetValueOrDefault("mode") == "multi"
                ? $"{n.Data.Bills.Count} bills"
                : n.Data.Fields.GetValueOrDefault("invoice", "");
            var status = n.IsCancelled ? "Cancelled" : (n.IsSettled ? "Settled" : "Pending");
            var bal = n.OutstandingInterestBalance;
            if (!n.IsCancelled) { sumTotal += n.Total; sumPending += bal; }

            ctx.G.DrawString(n.Number, Small, Ink, ctx.Left + 4, ctx.Y + 11);
            ctx.G.DrawString(n.Date, Small, Ink, ctx.Left + 68, ctx.Y + 11);
            ctx.G.DrawString(Truncate(n.Buyer, 26), Small, Ink, ctx.Left + 128, ctx.Y + 11);
            ctx.G.DrawString(Truncate(invRef, 16), Small, Ink, ctx.Left + 275, ctx.Y + 11);
            ctx.G.DrawString(status, Small, Ink, ctx.Left + 365, ctx.Y + 11);
            ctx.G.DrawString(FormatMoneyPlain(n.Total), Small, Ink, new XRect(ctx.Left + 405, ctx.Y + 3, 65, 12), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(bal), SmallBold, Ink, new XRect(ctx.Left + 472, ctx.Y + 3, ctx.Width - 476, 12), XStringFormats.TopRight);
            ctx.Y += 15;
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        }

        ctx.EnsureSpace(45);
        ctx.Y += 8;
        ctx.G.DrawRectangle(LightRule, SubtleBg, ctx.Left, ctx.Y, ctx.Width, 26);
        ctx.G.DrawString($"Active Notes: {notes.Count(n => !n.IsCancelled)}   |   Total Debit Note Value: {Format.Money(sumTotal)}   |   Pending Balance: {Format.Money(sumPending)}", Bold, Ink, ctx.Left + 8, ctx.Y + 17);

        StampFooters(ctx, DocumentKind.InterestRegister);
        ctx.G.Dispose();
        pdf.Save(path);
    }

    private static PageContext CreateContext(PdfDocument pdf, CompanyData company, string docTitle, string copyLabel, out (double Left, double Top, double Right, double Bottom) margins)
    {
        var left = company.LetterheadMode ? Math.Max(18, company.LetterheadLeftMm * MmToPt) : 28.0;
        var right = A4Width - (company.LetterheadMode ? Math.Max(18, company.LetterheadRightMm * MmToPt) : 28.0);
        var top = company.LetterheadMode ? Math.Max(24, company.LetterheadTopMm * MmToPt) : 24.0;
        var bottom = A4Height - (company.LetterheadMode ? Math.Max(28, company.LetterheadBottomMm * MmToPt) : 34.0);
        margins = (left, top, right, bottom);
        return new PageContext
        {
            Pdf = pdf,
            Company = company,
            DocTitle = docTitle,
            CopyLabel = copyLabel,
            Left = left,
            Right = right,
            Top = top,
            Bottom = bottom
        };
    }

    private static void RenderDocumentIntoPdf(
        PdfDocument pdf,
        NoteSnapshot note,
        CalculationResult result,
        CompanyData company,
        string copyLabel,
        DocumentKind kind,
        decimal unpaidPreviousNotes)
    {
        var title = kind == DocumentKind.CalculationStatement ? "INTEREST CALCULATION STATEMENT" : "INTEREST DEBIT NOTE";
        var ctx = CreateContext(pdf, company, title, copyLabel, out _);
        ctx.NewPage(drawHeader: true);

        var f = note.Fields;
        var isMulti = F(f, "mode") == "multi";

        if (kind == DocumentKind.CalculationStatement)
        {
            ctx.G.DrawRectangle(LightRule, SubtleBg, ctx.Left, ctx.Y, ctx.Width, 16);
            ctx.G.DrawString("NON-POSTING CALCULATION STATEMENT — FOR VERIFICATION ONLY (NO ACCOUNTING LIABILITY CREATED)", SmallBold, Muted, new XRect(ctx.Left, ctx.Y + 3, ctx.Width, 12), XStringFormats.TopCenter);
            ctx.Y += 20;
        }

        // Customer & Document Metadata two-column block
        var colSplit = ctx.Left + ctx.Width * 0.50;
        var leftW = colSplit - ctx.Left - 10;
        var rightX = colSplit + 8;
        var rightW = ctx.Right - rightX;
        var leftY = ctx.Y;
        var rightY = ctx.Y;

        leftY = DrawWrapped(ctx.G, "Customer Name: " + F(f, "buyer"), ctx.Left, leftY, leftW, Bold, 11.5);
        if (F(f, "buyerAddress").Length > 0)
            leftY = DrawWrapped(ctx.G, "Billing Address: " + F(f, "buyerAddress"), ctx.Left, leftY, leftW, Normal, 11.5);
        if (F(f, "buyerCityState").Length > 0)
            leftY = DrawWrapped(ctx.G, F(f, "buyerCityState"), ctx.Left, leftY, leftW, Normal, 11.5);
        if (F(f, "buyerGST").Length > 0)
            leftY = DrawWrapped(ctx.G, "GSTIN: " + F(f, "buyerGST"), ctx.Left, leftY, leftW, Normal, 11.5);
        if (!isMulti && F(f, "invoice").Length > 0)
            leftY = DrawWrapped(ctx.G, $"Invoice No.: {F(f, "invoice")}   |   Invoice Date: {ToPdfDateStr(F(f, "bill"))}", ctx.Left, leftY, leftW, Normal, 11.5);

        var issueDate = DateOnly.TryParseExact(F(f, "noteDate"), ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsedIssue)
            ? parsedIssue : DateOnly.FromDateTime(DateTime.Now);

        if (kind == DocumentKind.InterestDebitNote)
        {
            ctx.G.DrawString("Debit Note No.: " + F(f, "noteNo"), Bold, Ink, rightX, rightY + 9); rightY += 12;
            ctx.G.DrawString($"Date of Issue: {Format.PdfDate(issueDate)}   |   FY: {Format.FinancialYear(issueDate)}", Normal, Ink, rightX, rightY + 9); rightY += 12;
        }
        else
        {
            ctx.G.DrawString($"Statement Date: {Format.PdfDate(issueDate)}", Bold, Ink, rightX, rightY + 9); rightY += 12;
        }

        if (!isMulti)
        {
            ctx.G.DrawString($"Invoice Due Date: {Format.PdfDate(result.DueDate)}   |   Credit Period: {result.GraceDays} days", Normal, Ink, rightX, rightY + 9); rightY += 12;
        }
        else
        {
            ctx.G.DrawString($"Credit Period: {result.GraceDays} days   |   Invoices: {result.Bills.Count}", Normal, Ink, rightX, rightY + 9); rightY += 12;
        }
        ctx.G.DrawString($"Annual Interest Rate: {result.AnnualRatePercent:0.##}% p.a.   |   Calculated Through: {Format.PdfDate(result.CalculatedUpTo)}", Normal, Ink, rightX, rightY + 9); rightY += 12;
        ctx.G.DrawString($"Basis: {(F(f, "basis") == "net" ? "Invoice Value Excl. GST" : "Invoice Value Incl. GST")}{(string.IsNullOrWhiteSpace(company.HsnCode) ? "" : $"   |   HSN/SAC: {company.HsnCode.Trim()}")}", Normal, Ink, rightX, rightY + 9); rightY += 12;

        var blockBottom = Math.Max(leftY, rightY) + 2;
        ctx.G.DrawLine(LightRule, colSplit, ctx.Y, colSplit, blockBottom);
        ctx.G.DrawLine(LightRule, ctx.Left, blockBottom, ctx.Right, blockBottom);
        ctx.Y = blockBottom + 6;

        // Methodology disclosure bar
        ctx.G.DrawString("Methodology: Simple Interest (365-day year basis)  |  Allocation: FIFO  |  Formula: Principal × Rate × Days ÷ (365 × 100)", Small, Muted, ctx.Left, ctx.Y + 8);
        ctx.Y += 14;

        if (!isMulti)
        {
            var invStatus = GetInvoiceStatus(result.Gross, result.PrincipalDue, result.DueDate, result.CalculatedUpTo);
            var statusLine = result.ClearedOn is DateOnly cleared
                ? $"Invoice Status: {invStatus} (Cleared on {Format.PdfDate(cleared)})   |   Overdue Days: {result.InterestDays ?? 0}"
                : $"Invoice Status: {invStatus}   |   Overdue Days: {result.InterestDays ?? 0}";
            ctx.G.DrawString(statusLine, Bold, Ink, ctx.Left, ctx.Y + 9);
            ctx.Y += 16;

            DrawSingleInvoiceTables(ctx, result, f);
        }
        else
        {
            DrawMultiInvoiceTables(ctx, result, f);
        }

        // Keep Financial Summary (Section A + Section B), Remarks, Bank Details & Signatory cleanly grouped
        var summaryNeed = 235 + (company.PrintBankDetails && company.BankAccounts.Any(b => b.IsSelected) ? 50 : 0);
        ctx.EnsureSpace(Math.Min(summaryNeed, ctx.Bottom - ctx.Top - 30));

        DrawFinancialSummary(ctx, result, f, kind, unpaidPreviousNotes);

        if (F(f, "remarks").Length > 0)
        {
            ctx.EnsureSpace(28);
            ctx.Y = DrawWrapped(ctx.G, "Remarks: " + F(f, "remarks"), ctx.Left, ctx.Y, ctx.Width, Normal, 11.5) + 4;
        }

        DrawBankDetails(ctx, F(f, "noteNo"), kind);

        ctx.EnsureSpace(96);
        DrawDeclarations(ctx, result, kind);
        DrawSignatoryBlock(ctx, result, showAck: company.IncludeCustomerAcknowledgement && kind == DocumentKind.InterestDebitNote);

        StampFooters(ctx, kind);
        ctx.G.Dispose();
    }

    private static void DrawSingleInvoiceTables(PageContext ctx, CalculationResult result, Dictionary<string, string> f)
    {
        // 1. Detailed Interest Calculation Schedule
        ctx.G.DrawString("INTEREST CALCULATION SCHEDULE", SmallBold, Ink, ctx.Left, ctx.Y + 9);
        ctx.Y += 13;

        void DrawScheduleHeader()
        {
            ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, 16);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y + 16, ctx.Right, ctx.Y + 16);
            ctx.G.DrawString("Period Start", SmallBold, Ink, ctx.Left + 4, ctx.Y + 11);
            ctx.G.DrawString("Period End", SmallBold, Ink, ctx.Left + 66, ctx.Y + 11);
            ctx.G.DrawString("Days", SmallBold, Ink, new XRect(ctx.Left + 126, ctx.Y + 3, 32, 11), XStringFormats.TopRight);
            ctx.G.DrawString("Principal (₹)", SmallBold, Ink, new XRect(ctx.Left + 162, ctx.Y + 3, 76, 11), XStringFormats.TopRight);
            ctx.G.DrawString("Payment (₹)", SmallBold, Ink, new XRect(ctx.Left + 242, ctx.Y + 3, 76, 11), XStringFormats.TopRight);
            ctx.G.DrawString("Rate", SmallBold, Ink, new XRect(ctx.Left + 320, ctx.Y + 3, 36, 11), XStringFormats.TopRight);
            ctx.G.DrawString("Interest (₹)", SmallBold, Ink, new XRect(ctx.Left + 360, ctx.Y + 3, 76, 11), XStringFormats.TopRight);
            ctx.G.DrawString("Balance (₹)", SmallBold, Ink, new XRect(ctx.Left + 440, ctx.Y + 3, ctx.Width - 444, 11), XStringFormats.TopRight);
            ctx.Y += 17;
        }

        DrawScheduleHeader();

        foreach (var row in result.Rows)
        {
            ctx.EnsureSpace(16, DrawScheduleHeader);
            var isContinuing = row.Payment == 0m && row.Closing > 0m;
            if (isContinuing)
                ctx.G.DrawRectangle(SubtleBg, ctx.Left, ctx.Y, ctx.Width, 14);

            ctx.G.DrawString(Format.PdfDate(row.From), Small, Ink, ctx.Left + 4, ctx.Y + 10);
            ctx.G.DrawString(Format.PdfDate(row.To), Small, Ink, ctx.Left + 66, ctx.Y + 10);
            ctx.G.DrawString(row.Days.ToString(), Small, Ink, new XRect(ctx.Left + 126, ctx.Y + 2, 32, 11), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(row.Opening), Small, Ink, new XRect(ctx.Left + 162, ctx.Y + 2, 76, 11), XStringFormats.TopRight);
            ctx.G.DrawString(row.Payment > 0m ? FormatMoneyPlain(row.Payment) : "— (Unpaid)", Small, row.Payment > 0m ? Ink : Muted, new XRect(ctx.Left + 242, ctx.Y + 2, 76, 11), XStringFormats.TopRight);
            ctx.G.DrawString($"{result.AnnualRatePercent:0.##}%", Small, Ink, new XRect(ctx.Left + 320, ctx.Y + 2, 36, 11), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(row.Interest), SmallBold, Ink, new XRect(ctx.Left + 360, ctx.Y + 2, 76, 11), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(row.Closing), Small, Ink, new XRect(ctx.Left + 440, ctx.Y + 2, ctx.Width - 444, 11), XStringFormats.TopRight);
            ctx.Y += 14;
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        }

        // Totals Row
        ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, 16);
        ctx.G.DrawString("Total", SmallBold, Ink, ctx.Left + 4, ctx.Y + 11);
        ctx.G.DrawString(result.Rows.Sum(r => r.Days).ToString(), SmallBold, Ink, new XRect(ctx.Left + 126, ctx.Y + 3, 32, 11), XStringFormats.TopRight);
        ctx.G.DrawString(FormatMoneyPlain(result.TotalPayments), SmallBold, Ink, new XRect(ctx.Left + 242, ctx.Y + 3, 76, 11), XStringFormats.TopRight);
        ctx.G.DrawString(FormatMoneyPlain(result.InterestBeforeGst), SmallBold, Ink, new XRect(ctx.Left + 360, ctx.Y + 3, 76, 11), XStringFormats.TopRight);
        ctx.G.DrawString(FormatMoneyPlain(result.PrincipalDue), SmallBold, Ink, new XRect(ctx.Left + 440, ctx.Y + 3, ctx.Width - 444, 11), XStringFormats.TopRight);
        ctx.Y += 16;
        ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        ctx.Y += 8;

        // 2. Payment History
        DrawPaymentHistoryTable(ctx, result);
    }

    private static void DrawMultiInvoiceTables(PageContext ctx, CalculationResult result, Dictionary<string, string> f)
    {
        ctx.G.DrawString("INVOICE-WISE INTEREST SUMMARY (FIFO ALLOCATION)", SmallBold, Ink, ctx.Left, ctx.Y + 9);
        ctx.Y += 13;

        void DrawBillHeader()
        {
            ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, 16);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y + 16, ctx.Right, ctx.Y + 16);
            ctx.G.DrawString("Invoice No.", SmallBold, Ink, ctx.Left + 4, ctx.Y + 11);
            ctx.G.DrawString("Inv. Date", SmallBold, Ink, ctx.Left + 68, ctx.Y + 11);
            ctx.G.DrawString("Due Date", SmallBold, Ink, ctx.Left + 126, ctx.Y + 11);
            ctx.G.DrawString("Status", SmallBold, Ink, ctx.Left + 184, ctx.Y + 11);
            ctx.G.DrawString("Amount (₹)", SmallBold, Ink, new XRect(ctx.Left + 245, ctx.Y + 3, 66, 11), XStringFormats.TopRight);
            ctx.G.DrawString("Allocated (₹)", SmallBold, Ink, new XRect(ctx.Left + 314, ctx.Y + 3, 66, 11), XStringFormats.TopRight);
            ctx.G.DrawString("Principal Due", SmallBold, Ink, new XRect(ctx.Left + 382, ctx.Y + 3, 68, 11), XStringFormats.TopRight);
            ctx.G.DrawString("Days", SmallBold, Ink, new XRect(ctx.Left + 452, ctx.Y + 3, 28, 11), XStringFormats.TopRight);
            ctx.G.DrawString("Interest (₹)", SmallBold, Ink, new XRect(ctx.Left + 482, ctx.Y + 3, ctx.Width - 486, 11), XStringFormats.TopRight);
            ctx.Y += 17;
        }

        DrawBillHeader();

        foreach (var bill in result.Bills)
        {
            ctx.EnsureSpace(16, DrawBillHeader);
            var allocated = Math.Max(0m, bill.Amount - bill.PrincipalDue);
            var status = GetInvoiceStatus(bill.Amount, bill.PrincipalDue, bill.Due, result.CalculatedUpTo);
            ctx.G.DrawString(Truncate(bill.Number, 12), Small, Ink, ctx.Left + 4, ctx.Y + 10);
            ctx.G.DrawString(Format.PdfDate(bill.Date), Small, Ink, ctx.Left + 68, ctx.Y + 10);
            ctx.G.DrawString(Format.PdfDate(bill.Due), Small, Ink, ctx.Left + 126, ctx.Y + 10);
            ctx.G.DrawString(status, Small, Ink, ctx.Left + 184, ctx.Y + 10);
            ctx.G.DrawString(FormatMoneyPlain(bill.Amount), Small, Ink, new XRect(ctx.Left + 245, ctx.Y + 2, 66, 11), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(allocated), Small, Ink, new XRect(ctx.Left + 314, ctx.Y + 2, 66, 11), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(bill.PrincipalDue), Small, Ink, new XRect(ctx.Left + 382, ctx.Y + 2, 68, 11), XStringFormats.TopRight);
            ctx.G.DrawString(bill.InterestDays.ToString(), Small, Ink, new XRect(ctx.Left + 452, ctx.Y + 2, 28, 11), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(bill.Interest), SmallBold, Ink, new XRect(ctx.Left + 482, ctx.Y + 2, ctx.Width - 486, 11), XStringFormats.TopRight);
            ctx.Y += 14;
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        }

        ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, 16);
        ctx.G.DrawString("Total", SmallBold, Ink, ctx.Left + 4, ctx.Y + 11);
        ctx.G.DrawString(FormatMoneyPlain(result.Gross), SmallBold, Ink, new XRect(ctx.Left + 245, ctx.Y + 3, 66, 11), XStringFormats.TopRight);
        ctx.G.DrawString(FormatMoneyPlain(Math.Max(0m, result.Gross - result.PrincipalDue)), SmallBold, Ink, new XRect(ctx.Left + 314, ctx.Y + 3, 66, 11), XStringFormats.TopRight);
        ctx.G.DrawString(FormatMoneyPlain(result.PrincipalDue), SmallBold, Ink, new XRect(ctx.Left + 382, ctx.Y + 3, 68, 11), XStringFormats.TopRight);
        ctx.G.DrawString(FormatMoneyPlain(result.InterestBeforeGst), SmallBold, Ink, new XRect(ctx.Left + 482, ctx.Y + 3, ctx.Width - 486, 11), XStringFormats.TopRight);
        ctx.Y += 16;
        ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        ctx.Y += 8;

        DrawPaymentHistoryTable(ctx, result);
    }

    private static void DrawPaymentHistoryTable(PageContext ctx, CalculationResult result)
    {
        var paymentRows = result.Rows.Where(r => r.Payment > 0m).ToList();
        if (paymentRows.Count == 0)
        {
            ctx.G.DrawString("PAYMENT HISTORY: No payments received up to the calculation date.", SmallBold, Muted, ctx.Left, ctx.Y + 9);
            ctx.Y += 16;
            return;
        }

        ctx.EnsureSpace(40);
        ctx.G.DrawString("PAYMENT HISTORY", SmallBold, Ink, ctx.Left, ctx.Y + 9);
        ctx.Y += 13;

        void DrawPayHeader()
        {
            ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, 16);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y + 16, ctx.Right, ctx.Y + 16);
            ctx.G.DrawString("Payment Date", SmallBold, Ink, ctx.Left + 4, ctx.Y + 11);
            ctx.G.DrawString("Invoice Reference", SmallBold, Ink, ctx.Left + 92, ctx.Y + 11);
            ctx.G.DrawString("Amount Allocated (₹)", SmallBold, Ink, new XRect(ctx.Left + 260, ctx.Y + 3, 120, 11), XStringFormats.TopRight);
            ctx.G.DrawString("Remaining Principal (₹)", SmallBold, Ink, new XRect(ctx.Left + 390, ctx.Y + 3, ctx.Width - 394, 11), XStringFormats.TopRight);
            ctx.Y += 17;
        }

        DrawPayHeader();
        foreach (var pr in paymentRows)
        {
            ctx.EnsureSpace(15, DrawPayHeader);
            ctx.G.DrawString(Format.PdfDate(pr.To), Small, Ink, ctx.Left + 4, ctx.Y + 10);
            ctx.G.DrawString(string.IsNullOrWhiteSpace(pr.Bill) ? "Single Invoice" : pr.Bill, Small, Ink, ctx.Left + 92, ctx.Y + 10);
            ctx.G.DrawString(FormatMoneyPlain(pr.Payment), Small, Ink, new XRect(ctx.Left + 260, ctx.Y + 2, 120, 11), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(pr.Closing), Small, Ink, new XRect(ctx.Left + 390, ctx.Y + 2, ctx.Width - 394, 11), XStringFormats.TopRight);
            ctx.Y += 14;
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        }

        ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, 16);
        ctx.G.DrawString("Total Payments Received", SmallBold, Ink, ctx.Left + 4, ctx.Y + 11);
        if (result.ExtraPayment > 0m)
            ctx.G.DrawString($"(Incl. unallocated credit: {Format.Money(result.ExtraPayment)})", Small, Muted, ctx.Left + 140, ctx.Y + 11);
        ctx.G.DrawString(Format.Money(result.TotalPayments), SmallBold, Ink, new XRect(ctx.Left + 260, ctx.Y + 3, 120, 11), XStringFormats.TopRight);
        ctx.Y += 22;
    }

    private static void DrawFinancialSummary(PageContext ctx, CalculationResult result, Dictionary<string, string> f, DocumentKind kind, decimal unpaidPreviousNotes)
    {
        var g = ctx.G;
        var gap = 14.0;
        var boxW = (ctx.Width - gap) / 2.0;
        var leftX = ctx.Left;
        var rightX = ctx.Left + boxW + gap;
        var startY = ctx.Y;

        // Section A: Interest Debit Note Summary
        var rowsA = new List<(string Label, string Value, bool IsBold)>
        {
            ("Interest up to Last Payment", Format.Money(result.InterestUpToLastPayment), false),
            ("Additional Interest on Principal", Format.Money(result.AdditionalInterestOnPrincipal), false),
            ("Accrued Interest (Excl. GST)", Format.Money(result.InterestBeforeGst), true)
        };
        if (result.PreviouslyChargedInterest > 0m)
        {
            rowsA.Add(("Less: Previously Charged Interest", "-" + Format.Money(result.PreviouslyChargedInterest), false));
            rowsA.Add(("Net Taxable Interest Amount", Format.Money(Math.Max(0m, result.InterestBeforeGst - result.PreviouslyChargedInterest)), true));
        }
        if (result.TaxTreatment == TaxTreatments.Igst && result.IgstAmount > 0m)
        {
            rowsA.Add(($"IGST @ {result.IgstRate:0.##}%", Format.Money(result.IgstAmount), false));
        }
        else if (result.GstOnInterest > 0m)
        {
            rowsA.Add(($"CGST @ {result.CgstRate:0.##}%", Format.Money(result.CgstAmount), false));
            rowsA.Add(($"SGST @ {result.SgstRate:0.##}%", Format.Money(result.SgstAmount), false));
        }
        else
        {
            rowsA.Add(("GST on Interest", Format.Money(0m), false));
        }
        rowsA.Add(("Round-off Adjustment", FormatSignedMoney(result.InterestRoundOff), false));

        // Section B: Customer Outstanding Summary
        var totalOutstanding = result.PrincipalDue + unpaidPreviousNotes + result.InterestDue;
        var rowsB = new List<(string Label, string Value, bool IsBold)>
        {
            ("Original Invoice Amount", Format.Money(result.Gross), false),
            ("Total Payments Received", Format.Money(result.TotalPayments), false),
            ("Outstanding Invoice Principal", Format.Money(result.PrincipalDue), true)
        };
        if (unpaidPreviousNotes > 0m)
            rowsB.Add(("Unpaid Previous Debit Notes", Format.Money(unpaidPreviousNotes), false));
        if (result.InterestReceived > 0m)
            rowsB.Add(("Less: Excess Credit Adjusted", "-" + Format.Money(result.InterestReceived), false));
        rowsB.Add(("Current Interest Debit Note Value", Format.Money(result.InterestDue), false));
        if (result.ExcessCredit > 0m)
            rowsB.Add(("Excess Advance Credit Balance", Format.Money(result.ExcessCredit), false));

        var maxRows = Math.Max(rowsA.Count, rowsB.Count);
        var boxH = 22 + maxRows * 13.5 + 24;

        g.DrawRectangle(LightRule, XBrushes.White, leftX, startY, boxW, boxH);
        g.DrawRectangle(TableHeadBg, leftX, startY, boxW, 18);
        g.DrawLine(LightRule, leftX, startY + 18, leftX + boxW, startY + 18);
        g.DrawString("SECTION A: INTEREST DEBIT NOTE SUMMARY", SmallBold, Ink, leftX + 6, startY + 12);

        g.DrawRectangle(LightRule, XBrushes.White, rightX, startY, boxW, boxH);
        g.DrawRectangle(TableHeadBg, rightX, startY, boxW, 18);
        g.DrawLine(LightRule, rightX, startY + 18, rightX + boxW, startY + 18);
        g.DrawString("SECTION B: CUSTOMER OUTSTANDING SUMMARY", SmallBold, Ink, rightX + 6, startY + 12);

        var ay = startY + 23;
        foreach (var (lbl, val, isB) in rowsA)
        {
            var font = isB ? SmallBold : Small;
            g.DrawString(lbl, font, Ink, leftX + 6, ay + 9);
            g.DrawString(val, font, Ink, new XRect(leftX + 6, ay + 1, boxW - 12, 11), XStringFormats.TopRight);
            ay += 13.5;
        }

        var by = startY + 23;
        foreach (var (lbl, val, isB) in rowsB)
        {
            var font = isB ? SmallBold : Small;
            g.DrawString(lbl, font, Ink, rightX + 6, by + 9);
            g.DrawString(val, font, Ink, new XRect(rightX + 6, by + 1, boxW - 12, 11), XStringFormats.TopRight);
            by += 13.5;
        }

        var footY = startY + boxH - 22;
        g.DrawRectangle(SubtleBg, leftX + 1, footY, boxW - 2, 21);
        g.DrawLine(Rule, leftX, footY, leftX + boxW, footY);
        g.DrawString("Total Debit Note Value", Bold, Ink, leftX + 6, footY + 14);
        g.DrawString(Format.Money(result.InterestIncludingGst), TotalFont, Ink, new XRect(leftX + 6, footY + 4, boxW - 12, 14), XStringFormats.TopRight);

        g.DrawRectangle(SubtleBg, rightX + 1, footY, boxW - 2, 21);
        g.DrawLine(Rule, rightX, footY, rightX + boxW, footY);
        g.DrawString("Total Amount Outstanding", Bold, Ink, rightX + 6, footY + 14);
        g.DrawString(Format.Money(totalOutstanding), TotalFont, Ink, new XRect(rightX + 6, footY + 4, boxW - 12, 14), XStringFormats.TopRight);

        ctx.Y = startY + boxH + 6;
        g.DrawString("Debit Note Value in Words: " + NumberToWords.Rupees(result.InterestIncludingGst), SmallBold, Ink, ctx.Left, ctx.Y + 9);
        ctx.Y += 15;
    }

    private static void DrawBankDetails(PageContext ctx, string noteNo = "", DocumentKind kind = DocumentKind.InterestDebitNote)
    {
        if (!ctx.Company.PrintBankDetails) return;
        var accounts = ctx.Company.BankAccounts.Where(b => b.IsSelected && (!string.IsNullOrWhiteSpace(b.BankName) || !string.IsNullOrWhiteSpace(b.AccountNumber))).Take(3).ToList();
        if (accounts.Count == 0) return;

        var boxH = 18 + accounts.Count * 13 + (string.IsNullOrWhiteSpace(noteNo) || kind != DocumentKind.InterestDebitNote ? 0 : 12);
        ctx.EnsureSpace(boxH + 8);

        var g = ctx.G;
        g.DrawRectangle(LightRule, SubtleBg, ctx.Left, ctx.Y, ctx.Width, boxH);
        g.DrawString("PAYMENT INSTRUCTIONS & BANK DETAILS", SmallBold, Ink, ctx.Left + 6, ctx.Y + 11);
        var by = ctx.Y + 23;
        foreach (var b in accounts)
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(b.BeneficiaryName)) parts.Add($"Beneficiary: {b.BeneficiaryName}");
            if (!string.IsNullOrWhiteSpace(b.BankName)) parts.Add(b.BankName);
            if (!string.IsNullOrWhiteSpace(b.AccountNumber)) parts.Add($"A/C: {b.AccountNumber}");
            if (!string.IsNullOrWhiteSpace(b.IfscCode)) parts.Add($"IFSC: {b.IfscCode}");
            if (!string.IsNullOrWhiteSpace(b.Branch)) parts.Add($"Branch: {b.Branch}");
            if (!string.IsNullOrWhiteSpace(b.AccountType)) parts.Add(b.AccountType);
            g.DrawString(string.Join("  |  ", parts), Small, Ink, ctx.Left + 6, by);
            by += 13;
        }
        if (!string.IsNullOrWhiteSpace(noteNo) && kind == DocumentKind.InterestDebitNote)
            g.DrawString($"Payment Reference: Please quote Debit Note No. {noteNo} while remitting payment.", SmallBold, Muted, ctx.Left + 6, by);

        ctx.Y += boxH + 6;
    }

    private static void DrawDeclarations(PageContext ctx, CalculationResult result, DocumentKind kind)
    {
        var g = ctx.G;
        ctx.Y = DrawWrapped(g, "Declaration: Interest has been calculated on overdue invoice balances using the applicable credit terms and payment allocation method up to the stated calculation date.", ctx.Left, ctx.Y, ctx.Width, Small, 10.5);
        if (result.PrincipalDue > 0m)
            ctx.Y = DrawWrapped(g, "Note: Interest on the outstanding principal continues to accrue until payment is received, subject to the applicable credit terms.", ctx.Left, ctx.Y, ctx.Width, Small, 10.5);
        ctx.Y += 6;
    }

    private static void DrawSignatoryBlock(PageContext ctx, CalculationResult? result, bool showAck)
    {
        var g = ctx.G;
        var sigY = Math.Max(ctx.Y, ctx.Bottom - 84);
        if (showAck)
            g.DrawString("Customer Acknowledgement", Small, Ink, ctx.Left, sigY + 46);

        g.DrawString("For " + ctx.Company.Name, SmallBold, Ink, new XRect(ctx.Left + ctx.Width * 0.45, sigY, ctx.Width * 0.55, 12), XStringFormats.TopRight);
        if (ctx.Company.PrintSignatureImage)
            DrawSignature(g, ctx.Company, sigY, ctx.Right);

        var sigLabel = string.IsNullOrWhiteSpace(ctx.Company.SignatoryName)
            ? (string.IsNullOrWhiteSpace(ctx.Company.SignatoryDesignation) ? "Authorised Signatory" : ctx.Company.SignatoryDesignation)
            : $"{ctx.Company.SignatoryName} ({(string.IsNullOrWhiteSpace(ctx.Company.SignatoryDesignation) ? "Authorised Signatory" : ctx.Company.SignatoryDesignation)})";
        g.DrawString(sigLabel, Small, Ink, new XRect(ctx.Left + ctx.Width * 0.45, sigY + 46, ctx.Width * 0.55, 12), XStringFormats.TopRight);
        ctx.Y = sigY + 60;
    }

    private static void DrawCompanyHeader(PageContext ctx)
    {
        if (ctx.Company.LetterheadMode) return;

        var g = ctx.G;
        var c = ctx.Company;
        var textX = ctx.Left;
        var logoW = 0.0;
        if (!string.IsNullOrWhiteSpace(c.Logo))
        {
            try
            {
                var comma = c.Logo.IndexOf(',');
                var bytes = Convert.FromBase64String(c.Logo[(comma + 1)..]);
                using var ms = new MemoryStream(bytes);
                using var img = XImage.FromStream(ms);
                var scale = Math.Min(92.0 / img.PixelWidth, 38.0 / img.PixelHeight);
                logoW = img.PixelWidth * scale;
                var logoH = img.PixelHeight * scale;
                g.DrawImage(img, ctx.Left, ctx.Y + 2, logoW, logoH);
                textX = ctx.Left + logoW + 10;
            }
            catch { }
        }

        var titleRightW = 195.0;
        var centerW = ctx.Right - titleRightW - textX - 8;
        var hy = ctx.Y;
        g.DrawString(c.Name, CompanyHeading, Ink, textX, hy + 12);
        hy += 16;

        if (!string.IsNullOrWhiteSpace(c.Address))
            hy = DrawWrapped(g, c.Address, textX, hy, centerW, Small, 10);

        var taxLineParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(c.Gst)) taxLineParts.Add($"GSTIN: {c.Gst}");
        if (!string.IsNullOrWhiteSpace(c.StateName))
            taxLineParts.Add(string.IsNullOrWhiteSpace(c.StateCode) ? $"State: {c.StateName}" : $"State: {c.StateName} (Code: {c.StateCode})");
        if (taxLineParts.Count > 0)
            hy = DrawWrapped(g, string.Join("  |  ", taxLineParts), textX, hy, centerW, Small, 10);

        var contactParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(c.Mobile)) contactParts.Add($"Tel: {c.Mobile}");
        if (!string.IsNullOrWhiteSpace(c.Email)) contactParts.Add($"Email: {c.Email}");
        if (contactParts.Count > 0)
            hy = DrawWrapped(g, string.Join("  |  ", contactParts), textX, hy, centerW, Small, 10);

        // Document title & copy designation on top right
        g.DrawString(ctx.DocTitle, DocTitleFont, Ink, new XRect(ctx.Right - titleRightW, ctx.Y + 2, titleRightW, 16), XStringFormats.TopRight);
        g.DrawString(ctx.CopyLabel, SmallBold, Muted, new XRect(ctx.Right - titleRightW, ctx.Y + 19, titleRightW, 12), XStringFormats.TopRight);

        var headerBottom = Math.Max(hy + 4, ctx.Y + 46);
        g.DrawLine(Rule, ctx.Left, headerBottom, ctx.Right, headerBottom);
        ctx.Y = headerBottom + 8;
    }

    private static void StampFooters(PageContext ctx, DocumentKind kind)
    {
        var total = ctx.Pages.Count;
        for (var i = 0; i < total; i++)
        {
            var isLast = i == total - 1;
            using var g = isLast ? ctx.G : XGraphics.FromPdfPage(ctx.Pages[i]);
            var footerY = ctx.Bottom - 12;
            g.DrawLine(LightRule, ctx.Left, footerY - 4, ctx.Right, footerY - 4);
            var leftNote = kind == DocumentKind.CalculationStatement
                ? "Non-posting Interest Calculation Statement — Issued for verification only"
                : $"{ctx.Company.Name} — {ctx.DocTitle}";
            g.DrawString(leftNote, Small, Muted, ctx.Left, footerY + 7);
            g.DrawString($"Page {i + 1} of {total}", SmallBold, Muted, new XRect(ctx.Left, footerY - 1, ctx.Width, 12), XStringFormats.TopRight);
        }
    }

    private static void DrawSignature(XGraphics g, CompanyData company, double signatureY, double right)
    {
        if (string.IsNullOrWhiteSpace(company.SignatureImage)) return;
        try
        {
            var comma = company.SignatureImage.IndexOf(',');
            var bytes = Convert.FromBase64String(company.SignatureImage[(comma + 1)..]);
            using var ms = new MemoryStream(bytes);
            using var img = XImage.FromStream(ms);
            const double maxW = 135;
            const double maxH = 33;
            var scale = Math.Min(maxW / img.PixelWidth, maxH / img.PixelHeight);
            var w = img.PixelWidth * scale;
            var h = img.PixelHeight * scale;
            var x = Math.Min(right - w, right - 41 - w / 2.0);
            g.DrawImage(img, x, signatureY + 11 + (maxH - h) / 2.0, w, h);
        }
        catch { }
    }

    private static double DrawWrapped(XGraphics g, string text, double x, double y, double width, XFont font, double lineHeight)
    {
        if (string.IsNullOrWhiteSpace(text)) return y;
        var words = text.Replace("\r", "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var line = "";
        foreach (var word in words)
        {
            var test = line.Length > 0 ? $"{line} {word}" : word;
            if (g.MeasureString(test, font).Width > width && line.Length > 0)
            {
                g.DrawString(line, font, Ink, x, y + lineHeight - 2);
                y += lineHeight;
                line = word;
            }
            else
            {
                line = test;
            }
        }
        if (line.Length > 0)
        {
            g.DrawString(line, font, Ink, x, y + lineHeight - 2);
            y += lineHeight;
        }
        return y;
    }

    private static string GetInvoiceStatus(decimal gross, decimal principalDue, DateOnly dueDate, DateOnly asOf)
    {
        if (principalDue <= 0m) return "Fully Paid";
        if (principalDue < gross) return "Partially Paid";
        return asOf <= dueDate ? "Not Yet Due" : "Unpaid";
    }

    private static string F(Dictionary<string, string> values, string key) => values.GetValueOrDefault(key, "").Trim();

    private static string ToPdfDateStr(string raw)
    {
        if (DateOnly.TryParseExact(raw.Trim(), ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d))
            return Format.PdfDate(d);
        return raw;
    }

    private static string FormatMoneyPlain(decimal amount) => amount.ToString("#,##0.00", Format.India);

    private static string FormatSignedMoney(decimal amount) => amount >= 0m ? $"+{Format.Money(amount)}" : $"-{Format.Money(Math.Abs(amount))}";

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
}
