using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace InterestCalculatorNative;

public static class PdfRenderer
{
    private const double A4Width = 595.28;
    private const double A4Height = 841.89;
    private const double A5LandWidth = 595.28;
    private const double A5LandHeight = 419.53;
    private const double MmToPt = 72.0 / 25.4;

    private static readonly XPdfFontOptions UnicodeFontOpts = new(PdfFontEncoding.Unicode);

    private static readonly XPen Rule = new(XColor.FromArgb(45, 58, 75), 0.9);
    private static readonly XPen LightRule = new(XColor.FromArgb(208, 213, 219), 0.6);
    private static readonly XPen CutPen = new(XColor.FromArgb(148, 163, 184), 0.6) { DashStyle = XDashStyle.Dash };
    private static readonly XBrush Ink = new XSolidBrush(XColor.FromArgb(20, 28, 38));
    private static readonly XBrush Muted = new XSolidBrush(XColor.FromArgb(82, 96, 112));
    private static readonly XBrush TableHeadBg = new XSolidBrush(XColor.FromArgb(239, 242, 245));
    private static readonly XBrush SubtleBg = new XSolidBrush(XColor.FromArgb(248, 249, 251));

    private sealed class PdfTypography
    {
        public required XFont Company { get; init; }
        public required XFont CompanySub { get; init; }
        public required XFont DocTitle { get; init; }
        public required XFont CustomerName { get; init; }
        public required XFont Section { get; init; }
        public required XFont Body { get; init; }
        public required XFont BodyBold { get; init; }
        public required XFont TableHead { get; init; }
        public required XFont Table { get; init; }
        public required XFont TableBold { get; init; }
        public required XFont DnValue { get; init; }
        public required XFont TotalPayable { get; init; }
        public required XFont SubText { get; init; }
        public required XFont SubBold { get; init; }
        public required XFont Footer { get; init; }
        public required double BodyLineH { get; init; }
        public required double SubLineH { get; init; }
        public required double TableRowH { get; init; }
        public required double TableHeadH { get; init; }
        public required double SummaryRowH { get; init; }
        public required double SectionGap { get; init; }
        public required bool IsCompact { get; init; }

        public static PdfTypography ForA4() => new()
        {
            Company = new("Arial", 20.5, XFontStyleEx.Bold, UnicodeFontOpts),
            CompanySub = new("Arial", 10.5, XFontStyleEx.Regular, UnicodeFontOpts),
            DocTitle = new("Arial", 16.0, XFontStyleEx.Bold, UnicodeFontOpts),
            CustomerName = new("Arial", 13.0, XFontStyleEx.Bold, UnicodeFontOpts),
            Section = new("Arial", 11.5, XFontStyleEx.Bold, UnicodeFontOpts),
            Body = new("Arial", 11.2, XFontStyleEx.Regular, UnicodeFontOpts),
            BodyBold = new("Arial", 11.2, XFontStyleEx.Bold, UnicodeFontOpts),
            TableHead = new("Arial", 10.8, XFontStyleEx.Bold, UnicodeFontOpts),
            Table = new("Arial", 11.0, XFontStyleEx.Regular, UnicodeFontOpts),
            TableBold = new("Arial", 11.0, XFontStyleEx.Bold, UnicodeFontOpts),
            DnValue = new("Arial", 13.5, XFontStyleEx.Bold, UnicodeFontOpts),
            TotalPayable = new("Arial", 15.5, XFontStyleEx.Bold, UnicodeFontOpts),
            SubText = new("Arial", 10.5, XFontStyleEx.Regular, UnicodeFontOpts),
            SubBold = new("Arial", 10.5, XFontStyleEx.Bold, UnicodeFontOpts),
            Footer = new("Arial", 9.2, XFontStyleEx.Regular, UnicodeFontOpts),
            BodyLineH = 14.2,
            SubLineH = 13.0,
            TableRowH = 17.5,
            TableHeadH = 19.0,
            SummaryRowH = 15.5,
            SectionGap = 6.5,
            IsCompact = false
        };

        public static PdfTypography ForA5() => new()
        {
            Company = new("Arial", 15.5, XFontStyleEx.Bold, UnicodeFontOpts),
            CompanySub = new("Arial", 9.2, XFontStyleEx.Regular, UnicodeFontOpts),
            DocTitle = new("Arial", 13.0, XFontStyleEx.Bold, UnicodeFontOpts),
            CustomerName = new("Arial", 11.2, XFontStyleEx.Bold, UnicodeFontOpts),
            Section = new("Arial", 10.2, XFontStyleEx.Bold, UnicodeFontOpts),
            Body = new("Arial", 10.0, XFontStyleEx.Regular, UnicodeFontOpts),
            BodyBold = new("Arial", 10.0, XFontStyleEx.Bold, UnicodeFontOpts),
            TableHead = new("Arial", 9.5, XFontStyleEx.Bold, UnicodeFontOpts),
            Table = new("Arial", 9.8, XFontStyleEx.Regular, UnicodeFontOpts),
            TableBold = new("Arial", 9.8, XFontStyleEx.Bold, UnicodeFontOpts),
            DnValue = new("Arial", 11.8, XFontStyleEx.Bold, UnicodeFontOpts),
            TotalPayable = new("Arial", 13.0, XFontStyleEx.Bold, UnicodeFontOpts),
            SubText = new("Arial", 9.2, XFontStyleEx.Regular, UnicodeFontOpts),
            SubBold = new("Arial", 9.2, XFontStyleEx.Bold, UnicodeFontOpts),
            Footer = new("Arial", 8.5, XFontStyleEx.Regular, UnicodeFontOpts),
            BodyLineH = 12.8,
            SubLineH = 11.6,
            TableRowH = 16.5,
            TableHeadH = 18.5,
            SummaryRowH = 14.5,
            SectionGap = 7.0,
            IsCompact = true
        };
    }

    private sealed class PageContext
    {
        public required PdfDocument Pdf { get; init; }
        public required CompanyData Company { get; init; }
        public required string DocTitle { get; init; }
        public required string CopyLabel { get; init; }
        public required PdfTypography T { get; init; }
        public required double PageW { get; init; }
        public required double PageH { get; init; }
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
            page.Width = XUnit.FromPoint(PageW);
            page.Height = XUnit.FromPoint(PageH);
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

        if (layout != PrintLayoutMode.DualA5OnA4Portrait)
        {
            using var pdf = new PdfDocument();
            pdf.Info.Title = documentKind == DocumentKind.CalculationStatement
                ? $"Interest Calculation Statement - {F(note.Fields, "buyer")}"
                : $"Interest Debit Note {F(note.Fields, "noteNo")} - {F(note.Fields, "buyer")}";
            foreach (var copy in copies)
                RenderDocumentIntoPdf(pdf, note, result, company, copy, documentKind, layout, unpaidPreviousNotes);
            pdf.Save(path);
            return;
        }

        // Native A5 Landscape pages composed 2-up onto A4 Portrait with cutting guide
        var tempPath = Path.Combine(Path.GetTempPath(), $"pdn_a5_{Guid.NewGuid():N}.pdf");
        try
        {
            using (var srcPdf = new PdfDocument())
            {
                foreach (var copy in copies)
                    RenderDocumentIntoPdf(srcPdf, note, result, company, copy, documentKind, PrintLayoutMode.A5Landscape, unpaidPreviousNotes);
                srcPdf.Save(tempPath);
            }
            ComposeDualA5OnA4(tempPath, path);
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
        if (layout != PrintLayoutMode.DualA5OnA4Portrait)
        {
            using var pdf = new PdfDocument();
            pdf.Info.Title = $"Interest Debit Notes ({items.Count})";
            foreach (var (note, result) in items)
            {
                foreach (var copy in new[] { "CUSTOMER COPY", "OFFICE COPY" })
                    RenderDocumentIntoPdf(pdf, note, result, company, copy, DocumentKind.InterestDebitNote, layout, 0m);
            }
            pdf.Save(path);
            return;
        }

        var tempPath = Path.Combine(Path.GetTempPath(), $"pdn_batch_a5_{Guid.NewGuid():N}.pdf");
        try
        {
            using (var srcPdf = new PdfDocument())
            {
                foreach (var (note, result) in items)
                {
                    foreach (var copy in new[] { "CUSTOMER COPY", "OFFICE COPY" })
                        RenderDocumentIntoPdf(srcPdf, note, result, company, copy, DocumentKind.InterestDebitNote, PrintLayoutMode.A5Landscape, 0m);
                }
                srcPdf.Save(tempPath);
            }
            ComposeDualA5OnA4(tempPath, path);
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
        }
    }

    private static void ComposeDualA5OnA4(string a5PdfPath, string outputPath)
    {
        using var form = XPdfForm.FromFile(a5PdfPath);
        using var outPdf = new PdfDocument();
        for (var i = 0; i < form.PageCount; i += 2)
        {
            var page = outPdf.AddPage();
            page.Width = XUnit.FromPoint(A4Width);
            page.Height = XUnit.FromPoint(A4Height);
            using var g = XGraphics.FromPdfPage(page);

            var halfH = A4Height / 2.0;
            form.PageNumber = i + 1;
            g.DrawImage(form, 0, 0, A4Width, halfH - 2);
            g.DrawLine(CutPen, 16, halfH, A4Width - 16, halfH);

            if (i + 1 < form.PageCount)
            {
                form.PageNumber = i + 2;
                g.DrawImage(form, 0, halfH + 2, A4Width, halfH - 2);
            }
        }
        outPdf.Save(outputPath);
    }

    public static void CreatePartyStatement(string path, string buyerName, List<NoteRecord> notes, CompanyData company)
    {
        using var pdf = new PdfDocument();
        pdf.Info.Title = $"Customer Outstanding Statement - {buyerName}";
        var ctx = CreateContext(pdf, company, "CUSTOMER OUTSTANDING STATEMENT", "STATEMENT", PrintLayoutMode.A4Portrait);
        ctx.NewPage(drawHeader: true);

        var t = ctx.T;
        var g = ctx.G;
        g.DrawString(buyerName, t.CustomerName, Ink, ctx.Left, ctx.Y + 12);
        g.DrawString($"Statement Date: {Format.PdfDate(DateOnly.FromDateTime(DateTime.Now))}", t.Body, Ink, new XRect(ctx.Left, ctx.Y + 1, ctx.Width, 16), XStringFormats.TopRight);
        ctx.Y += 24;

        var s = ctx.Width / 539.28;
        void DrawTableHeader()
        {
            ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y + t.TableHeadH, ctx.Right, ctx.Y + t.TableHeadH);
            ctx.G.DrawString("Debit Note No.", t.TableHead, Ink, ctx.Left + 6, ctx.Y + 14);
            ctx.G.DrawString("Issue Date", t.TableHead, Ink, ctx.Left + 108 * s, ctx.Y + 14);
            ctx.G.DrawString("Invoice Ref.", t.TableHead, Ink, ctx.Left + 188 * s, ctx.Y + 14);
            ctx.G.DrawString("Status", t.TableHead, Ink, ctx.Left + 292 * s, ctx.Y + 14);
            ctx.G.DrawString("DN Value (₹)", t.TableHead, Ink, new XRect(ctx.Left + 350 * s, ctx.Y + 5, 90 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString("Balance Due (₹)", t.TableHead, Ink, new XRect(ctx.Left + 444 * s, ctx.Y + 5, ctx.Width - 450 * s, 14), XStringFormats.TopRight);
            ctx.Y += t.TableHeadH + 1;
        }

        DrawTableHeader();

        decimal totalIssued = 0m, totalPending = 0m;
        foreach (var n in notes.OrderBy(n => n.Id))
        {
            ctx.EnsureSpace(t.TableRowH + 4, DrawTableHeader);
            var invRef = n.Data.Fields.GetValueOrDefault("mode") == "multi"
                ? $"{n.Data.Bills.Count} invoices"
                : n.Data.Fields.GetValueOrDefault("invoice", "");
            var status = n.EffectiveStatus;
            var dnValue = n.EffectiveDebitNoteValue;
            var balance = n.OutstandingInterestBalance;
            if (!n.IsCancelled)
            {
                totalIssued += dnValue;
                totalPending += balance;
            }
            var dateStr = ToPdfDateStr(n.Date);

            ctx.G.DrawString(n.Number, t.Table, Ink, ctx.Left + 6, ctx.Y + 14);
            ctx.G.DrawString(dateStr, t.Table, Ink, ctx.Left + 108 * s, ctx.Y + 14);
            ctx.G.DrawString(Truncate(invRef, 18), t.Table, Ink, ctx.Left + 188 * s, ctx.Y + 14);
            ctx.G.DrawString(status, t.Table, n.IsSettled ? Muted : Ink, ctx.Left + 292 * s, ctx.Y + 14);
            ctx.G.DrawString(FormatMoneyPlain(dnValue), t.Table, Ink, new XRect(ctx.Left + 350 * s, ctx.Y + 4, 90 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(balance), t.TableBold, Ink, new XRect(ctx.Left + 444 * s, ctx.Y + 4, ctx.Width - 450 * s, 14), XStringFormats.TopRight);
            ctx.Y += t.TableRowH;
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        }

        ctx.EnsureSpace(150);
        ctx.Y += 12;
        ctx.G.DrawRectangle(LightRule, SubtleBg, ctx.Left, ctx.Y, ctx.Width, 38);
        ctx.G.DrawString($"Total Issued: {Format.Money(totalIssued)}", t.BodyBold, Ink, ctx.Left + 10, ctx.Y + 24);
        ctx.G.DrawString($"Total Amount Payable: {Format.Money(totalPending)}", t.TotalPayable, Ink, new XRect(ctx.Left, ctx.Y + 10, ctx.Width - 10, 20), XStringFormats.TopRight);
        ctx.Y += 48;

        DrawBankDetails(ctx);
        DrawSignatoryBlock(ctx, showAck: false);
        StampFooters(ctx, DocumentKind.CustomerOutstandingStatement);
        ctx.G.Dispose();
        pdf.Save(path);
    }

    public static void CreateRegisterReport(string path, List<NoteRecord> notes, CompanyData company, string filterLabel)
    {
        using var pdf = new PdfDocument();
        pdf.Info.Title = "Interest Debit Note Register";
        var ctx = CreateContext(pdf, company, "INTEREST DEBIT NOTE REGISTER", "OFFICE RECORD", PrintLayoutMode.A4Portrait);
        ctx.NewPage(drawHeader: true);

        var t = ctx.T;
        ctx.G.DrawString($"Filter: {filterLabel}   |   Generated: {Format.PdfDate(DateOnly.FromDateTime(DateTime.Now))}", t.Body, Muted, ctx.Left, ctx.Y + 11);
        ctx.Y += 22;

        var s = ctx.Width / 539.28;
        void DrawRegHeader()
        {
            ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y + t.TableHeadH, ctx.Right, ctx.Y + t.TableHeadH);
            ctx.G.DrawString("DN No.", t.TableHead, Ink, ctx.Left + 5, ctx.Y + 14);
            ctx.G.DrawString("Date", t.TableHead, Ink, ctx.Left + 92 * s, ctx.Y + 14);
            ctx.G.DrawString("Customer Name", t.TableHead, Ink, ctx.Left + 158 * s, ctx.Y + 14);
            ctx.G.DrawString("Invoice(s)", t.TableHead, Ink, ctx.Left + 294 * s, ctx.Y + 14);
            ctx.G.DrawString("Status", t.TableHead, Ink, ctx.Left + 356 * s, ctx.Y + 14);
            ctx.G.DrawString("DN Value (₹)", t.TableHead, Ink, new XRect(ctx.Left + 408 * s, ctx.Y + 5, 62 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString("Balance (₹)", t.TableHead, Ink, new XRect(ctx.Left + 474 * s, ctx.Y + 5, ctx.Width - 479 * s, 14), XStringFormats.TopRight);
            ctx.Y += t.TableHeadH + 1;
        }

        DrawRegHeader();

        decimal sumTotal = 0m, sumPending = 0m;
        foreach (var n in notes.OrderBy(n => n.Id))
        {
            ctx.EnsureSpace(t.TableRowH + 4, DrawRegHeader);
            var invRef = n.Data.Fields.GetValueOrDefault("mode") == "multi"
                ? $"{n.Data.Bills.Count} bills"
                : n.Data.Fields.GetValueOrDefault("invoice", "");
            var status = n.EffectiveStatus;
            var dnValue = n.EffectiveDebitNoteValue;
            var bal = n.OutstandingInterestBalance;
            if (!n.IsCancelled) { sumTotal += dnValue; sumPending += bal; }

            ctx.G.DrawString(Truncate(n.Number, 14), t.Table, Ink, ctx.Left + 5, ctx.Y + 14);
            ctx.G.DrawString(ToPdfDateStr(n.Date), t.Table, Ink, ctx.Left + 92 * s, ctx.Y + 14);
            ctx.G.DrawString(Truncate(n.Buyer, 19), t.Table, Ink, ctx.Left + 158 * s, ctx.Y + 14);
            ctx.G.DrawString(Truncate(invRef, 9), t.Table, Ink, ctx.Left + 294 * s, ctx.Y + 14);
            ctx.G.DrawString(status, t.Table, Ink, ctx.Left + 356 * s, ctx.Y + 14);
            ctx.G.DrawString(FormatMoneyPlain(dnValue), t.Table, Ink, new XRect(ctx.Left + 408 * s, ctx.Y + 4, 62 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(bal), t.TableBold, Ink, new XRect(ctx.Left + 474 * s, ctx.Y + 4, ctx.Width - 479 * s, 14), XStringFormats.TopRight);
            ctx.Y += t.TableRowH;
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        }

        ctx.EnsureSpace(45);
        ctx.Y += 10;
        ctx.G.DrawRectangle(LightRule, SubtleBg, ctx.Left, ctx.Y, ctx.Width, 30);
        ctx.G.DrawString($"Active Notes: {notes.Count(n => !n.IsCancelled)}   |   Total Debit Note Value: {Format.Money(sumTotal)}   |   Pending Balance: {Format.Money(sumPending)}", t.BodyBold, Ink, ctx.Left + 10, ctx.Y + 19);

        StampFooters(ctx, DocumentKind.InterestRegister);
        ctx.G.Dispose();
        pdf.Save(path);
    }

    private static PageContext CreateContext(PdfDocument pdf, CompanyData company, string docTitle, string copyLabel, PrintLayoutMode layout)
    {
        var isA5 = layout == PrintLayoutMode.A5Landscape;
        var t = isA5 ? PdfTypography.ForA5() : PdfTypography.ForA4();
        var pageW = isA5 ? A5LandWidth : A4Width;
        var pageH = isA5 ? A5LandHeight : A4Height;
        var defLR = isA5 ? 22.0 : 28.0;
        var defTop = isA5 ? 16.0 : 24.0;
        var defBot = isA5 ? 24.0 : 34.0;

        var left = company.LetterheadMode ? Math.Max(18, company.LetterheadLeftMm * MmToPt) : defLR;
        var right = pageW - (company.LetterheadMode ? Math.Max(18, company.LetterheadRightMm * MmToPt) : defLR);
        var top = company.LetterheadMode ? Math.Max(20, company.LetterheadTopMm * MmToPt) : defTop;
        var bottom = pageH - (company.LetterheadMode ? Math.Max(22, company.LetterheadBottomMm * MmToPt) : defBot);

        return new PageContext
        {
            Pdf = pdf,
            Company = company,
            DocTitle = docTitle,
            CopyLabel = copyLabel,
            T = t,
            PageW = pageW,
            PageH = pageH,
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
        PrintLayoutMode layout,
        decimal unpaidPreviousNotes)
    {
        var title = kind == DocumentKind.CalculationStatement ? "INTEREST CALCULATION STATEMENT" : "INTEREST DEBIT NOTE";
        var ctx = CreateContext(pdf, company, title, copyLabel, layout);
        ctx.NewPage(drawHeader: true);

        var f = note.Fields;
        var isMulti = F(f, "mode") == "multi";

        if (kind == DocumentKind.CalculationStatement)
        {
            RenderCalculationStatementBody(ctx, result, company, f, isMulti, unpaidPreviousNotes);
            return;
        }

        // --- CUSTOMER-FIRST INTEREST DEBIT NOTE ---
        var t = ctx.T;
        var colSplit = ctx.Left + ctx.Width * 0.54;
        var leftW = colSplit - ctx.Left - 12;
        var rightX = colSplit + 12;
        var leftY = ctx.Y;
        var rightY = ctx.Y;

        leftY = DrawWrapped(ctx.G, F(f, "buyer"), ctx.Left, leftY, leftW, t.CustomerName, t.BodyLineH + 1);
        if (F(f, "buyerAddress").Length > 0)
            leftY = DrawWrapped(ctx.G, F(f, "buyerAddress"), ctx.Left, leftY, leftW, t.Body, t.BodyLineH);
        if (F(f, "buyerCityState").Length > 0)
            leftY = DrawWrapped(ctx.G, F(f, "buyerCityState"), ctx.Left, leftY, leftW, t.Body, t.BodyLineH);
        if (F(f, "buyerGST").Length > 0)
            leftY = DrawWrapped(ctx.G, "GSTIN: " + F(f, "buyerGST"), ctx.Left, leftY, leftW, t.Body, t.BodyLineH);

        var issueDate = DateOnly.TryParseExact(F(f, "noteDate"), ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsedIssue)
            ? parsedIssue : DateOnly.FromDateTime(DateTime.Now);

        ctx.G.DrawString("Debit Note No.: " + F(f, "noteNo"), t.BodyBold, Ink, rightX, rightY + 11); rightY += t.BodyLineH;
        ctx.G.DrawString("Debit Note Date: " + Format.PdfDate(issueDate), t.Body, Ink, rightX, rightY + 11); rightY += t.BodyLineH;
        if (F(f, "placeOfSupply").Length > 0)
        {
            ctx.G.DrawString("Place of Supply: " + F(f, "placeOfSupply"), t.Body, Ink, rightX, rightY + 11);
            rightY += t.BodyLineH;
        }
        if (!string.IsNullOrWhiteSpace(company.HsnCode))
        {
            ctx.G.DrawString("HSN / SAC: " + company.HsnCode.Trim(), t.Body, Ink, rightX, rightY + 11);
            rightY += t.BodyLineH;
        }
        if (F(f, "irn").Length > 0)
        {
            ctx.G.DrawString("IRN: " + Truncate(F(f, "irn"), 32), t.SubText, Ink, rightX, rightY + 10);
            rightY += t.SubLineH;
        }

        var blockBottom = Math.Max(leftY, rightY) + 4;
        ctx.G.DrawLine(LightRule, colSplit, ctx.Y, colSplit, blockBottom);
        ctx.G.DrawLine(LightRule, ctx.Left, blockBottom, ctx.Right, blockBottom);
        ctx.Y = blockBottom + t.SectionGap;

        var explanation = result.PrincipalDue <= 0m
            ? "Interest has been charged for payments received after the applicable credit period."
            : result.TotalPayments <= 0m
                ? $"Interest has been calculated on the outstanding invoice amount up to {Format.PdfDate(result.CalculatedUpTo)}."
                : $"Interest has been charged on overdue payments and the remaining unpaid invoice balance up to {Format.PdfDate(result.CalculatedUpTo)}.";
        ctx.Y = DrawWrapped(ctx.G, explanation, ctx.Left, ctx.Y, ctx.Width, t.Body, t.BodyLineH) + t.SectionGap;

        if (!isMulti)
            DrawSimpleSingleInvoiceSection(ctx, result, f);
        else
            DrawSimpleMultiInvoiceSection(ctx, result);

        var summaryNeed = (t.IsCompact ? 175 : 230) + (company.PrintBankDetails && company.BankAccounts.Any(b => b.IsSelected) ? 54 : 0);
        ctx.EnsureSpace(Math.Min(summaryNeed, ctx.Bottom - ctx.Top - 28));

        DrawSimpleFinancialSummary(ctx, result, unpaidPreviousNotes);

        if (F(f, "remarks").Length > 0)
        {
            ctx.EnsureSpace(28);
            ctx.Y = DrawWrapped(ctx.G, "Remarks: " + F(f, "remarks"), ctx.Left, ctx.Y, ctx.Width, t.Body, t.BodyLineH) + 6;
        }

        DrawBankDetails(ctx, F(f, "noteNo"), kind);

        ctx.EnsureSpace(t.IsCompact ? 54 : 70);
        DrawSignatoryBlock(ctx, showAck: company.IncludeCustomerAcknowledgement);

        StampFooters(ctx, kind);
        ctx.G.Dispose();
    }

    private static void DrawSimpleSingleInvoiceSection(PageContext ctx, CalculationResult result, Dictionary<string, string> f)
    {
        var g = ctx.G;
        var t = ctx.T;
        var s = ctx.Width / 539.28;

        g.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
        g.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        g.DrawLine(LightRule, ctx.Left, ctx.Y + t.TableHeadH, ctx.Right, ctx.Y + t.TableHeadH);
        g.DrawString("INVOICE DETAILS", t.Section, Ink, ctx.Left + 8, ctx.Y + (t.IsCompact ? 13 : 15));
        ctx.Y += t.TableHeadH + 6;

        var leftLblX = ctx.Left + 8;
        var leftValX = ctx.Left + 162 * s;
        var rightLblX = ctx.Left + ctx.Width * 0.52 + 8;
        var rightValX = ctx.Left + ctx.Width * 0.52 + 148 * s;
        var rowStep = t.BodyLineH + 3.5;

        void DrawPair(double lx, double vx, string label, string value, bool boldValue = false)
        {
            g.DrawString(label, t.Body, Muted, lx, ctx.Y + 11);
            g.DrawString(value, boldValue ? t.BodyBold : t.Body, Ink, vx, ctx.Y + 11);
        }

        DrawPair(leftLblX, leftValX, "Invoice No.", F(f, "invoice"));
        DrawPair(rightLblX, rightValX, "Invoice Amount", Format.Money(result.Gross));
        ctx.Y += rowStep;

        DrawPair(leftLblX, leftValX, "Invoice Date", ToPdfDateStr(F(f, "bill")));
        DrawPair(rightLblX, rightValX, "Credit Period", $"{result.GraceDays} days");
        ctx.Y += rowStep;

        DrawPair(leftLblX, leftValX, "Due Date", Format.PdfDate(result.DueDate));
        DrawPair(rightLblX, rightValX, "Interest Rate", $"{result.AnnualRatePercent:0.##}% p.a.");
        ctx.Y += rowStep;

        DrawPair(leftLblX, leftValX, "Interest Calculated Up To", Format.PdfDate(result.CalculatedUpTo));
        DrawPair(rightLblX, rightValX, "Outstanding Principal", Format.Money(result.PrincipalDue), boldValue: true);
        ctx.Y += rowStep + 4;

        g.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        ctx.Y += t.SectionGap;

        var paymentRows = result.Rows.Where(r => r.Payment > 0m).ToList();
        if (paymentRows.Count > 0)
        {
            ctx.EnsureSpace(54);
            g.DrawString("PAYMENT DETAILS", t.Section, Ink, ctx.Left, ctx.Y + 11);
            ctx.Y += t.BodyLineH + 2;

            void DrawSimplePayHeader()
            {
                ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
                ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
                ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y + t.TableHeadH, ctx.Right, ctx.Y + t.TableHeadH);
                ctx.G.DrawString("Payment Date", t.TableHead, Ink, ctx.Left + 8, ctx.Y + (t.IsCompact ? 13 : 15));
                ctx.G.DrawString("Amount Received (₹)", t.TableHead, Ink, new XRect(ctx.Left + 180 * s, ctx.Y + 5, 150 * s, 14), XStringFormats.TopRight);
                ctx.G.DrawString("Remaining Principal (₹)", t.TableHead, Ink, new XRect(ctx.Left + 340 * s, ctx.Y + 5, ctx.Width - 348 * s, 14), XStringFormats.TopRight);
                ctx.Y += t.TableHeadH + 1;
            }

            DrawSimplePayHeader();
            foreach (var pr in paymentRows)
            {
                ctx.EnsureSpace(t.TableRowH + 4, DrawSimplePayHeader);
                ctx.G.DrawString(Format.PdfDate(pr.To), t.Table, Ink, ctx.Left + 8, ctx.Y + (t.IsCompact ? 12 : 14));
                ctx.G.DrawString(FormatMoneyPlain(pr.Payment), t.Table, Ink, new XRect(ctx.Left + 180 * s, ctx.Y + 4, 150 * s, 14), XStringFormats.TopRight);
                ctx.G.DrawString(FormatMoneyPlain(pr.Closing), t.Table, Ink, new XRect(ctx.Left + 340 * s, ctx.Y + 4, ctx.Width - 348 * s, 14), XStringFormats.TopRight);
                ctx.Y += t.TableRowH;
                ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            }

            ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
            ctx.G.DrawString("Total Payments Received", t.TableHead, Ink, ctx.Left + 8, ctx.Y + (t.IsCompact ? 13 : 15));
            ctx.G.DrawString(Format.Money(result.TotalPayments), t.TableBold, Ink, new XRect(ctx.Left + 180 * s, ctx.Y + 5, 150 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString(Format.Money(result.PrincipalDue), t.TableBold, Ink, new XRect(ctx.Left + 340 * s, ctx.Y + 5, ctx.Width - 348 * s, 14), XStringFormats.TopRight);
            ctx.Y += t.TableHeadH + t.SectionGap;
        }
    }

    private static void DrawSimpleMultiInvoiceSection(PageContext ctx, CalculationResult result)
    {
        var t = ctx.T;
        var s = ctx.Width / 539.28;
        ctx.G.DrawString($"INVOICE DETAILS (Credit Period: {result.GraceDays} days  |  Rate: {result.AnnualRatePercent:0.##}% p.a.  |  Calculated Up To: {Format.PdfDate(result.CalculatedUpTo)})", t.Section, Ink, ctx.Left, ctx.Y + 11);
        ctx.Y += t.BodyLineH + 2;

        void DrawSimpleBillHeader()
        {
            ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y + t.TableHeadH, ctx.Right, ctx.Y + t.TableHeadH);
            ctx.G.DrawString("Inv. No.", t.TableHead, Ink, ctx.Left + 5, ctx.Y + (t.IsCompact ? 13 : 15));
            ctx.G.DrawString("Inv. Date", t.TableHead, Ink, ctx.Left + 62 * s, ctx.Y + (t.IsCompact ? 13 : 15));
            ctx.G.DrawString("Due Date", t.TableHead, Ink, ctx.Left + 132 * s, ctx.Y + (t.IsCompact ? 13 : 15));
            ctx.G.DrawString("Invoice Amt", t.TableHead, Ink, new XRect(ctx.Left + 202 * s, ctx.Y + 5, 80 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString("Payments", t.TableHead, Ink, new XRect(ctx.Left + 286 * s, ctx.Y + 5, 80 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString("Outstanding", t.TableHead, Ink, new XRect(ctx.Left + 370 * s, ctx.Y + 5, 82 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString("Interest (₹)", t.TableHead, Ink, new XRect(ctx.Left + 456 * s, ctx.Y + 5, ctx.Width - 460 * s, 14), XStringFormats.TopRight);
            ctx.Y += t.TableHeadH + 1;
        }

        DrawSimpleBillHeader();
        foreach (var bill in result.Bills)
        {
            ctx.EnsureSpace(t.TableRowH + 4, DrawSimpleBillHeader);
            var allocated = Math.Max(0m, bill.Amount - bill.PrincipalDue);
            ctx.G.DrawString(Truncate(bill.Number, 10), t.Table, Ink, ctx.Left + 5, ctx.Y + (t.IsCompact ? 12 : 14));
            ctx.G.DrawString(Format.PdfDate(bill.Date), t.Table, Ink, ctx.Left + 62 * s, ctx.Y + (t.IsCompact ? 12 : 14));
            ctx.G.DrawString(Format.PdfDate(bill.Due), t.Table, Ink, ctx.Left + 132 * s, ctx.Y + (t.IsCompact ? 12 : 14));
            ctx.G.DrawString(FormatMoneyPlain(bill.Amount), t.Table, Ink, new XRect(ctx.Left + 202 * s, ctx.Y + 4, 80 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(allocated), t.Table, Ink, new XRect(ctx.Left + 286 * s, ctx.Y + 4, 80 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(bill.PrincipalDue), t.Table, Ink, new XRect(ctx.Left + 370 * s, ctx.Y + 4, 82 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(bill.Interest), t.Table, Ink, new XRect(ctx.Left + 456 * s, ctx.Y + 4, ctx.Width - 460 * s, 14), XStringFormats.TopRight);
            ctx.Y += t.TableRowH;
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        }

        ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
        ctx.G.DrawString("Total", t.TableHead, Ink, ctx.Left + 5, ctx.Y + (t.IsCompact ? 13 : 15));
        ctx.G.DrawString(FormatMoneyPlain(result.Gross), t.TableBold, Ink, new XRect(ctx.Left + 202 * s, ctx.Y + 5, 80 * s, 14), XStringFormats.TopRight);
        ctx.G.DrawString(FormatMoneyPlain(Math.Max(0m, result.Gross - result.PrincipalDue)), t.TableBold, Ink, new XRect(ctx.Left + 286 * s, ctx.Y + 5, 80 * s, 14), XStringFormats.TopRight);
        ctx.G.DrawString(FormatMoneyPlain(result.PrincipalDue), t.TableBold, Ink, new XRect(ctx.Left + 370 * s, ctx.Y + 5, 82 * s, 14), XStringFormats.TopRight);
        ctx.G.DrawString(FormatMoneyPlain(result.InterestBeforeGst), t.TableBold, Ink, new XRect(ctx.Left + 456 * s, ctx.Y + 5, ctx.Width - 460 * s, 14), XStringFormats.TopRight);
        ctx.Y += t.TableHeadH + t.SectionGap;

        var paymentRows = result.Rows.Where(r => r.Payment > 0m).ToList();
        if (paymentRows.Count > 0)
        {
            ctx.EnsureSpace(54);
            ctx.G.DrawString("PAYMENT DETAILS", t.Section, Ink, ctx.Left, ctx.Y + 11);
            ctx.Y += t.BodyLineH + 2;

            void DrawSimpleMultiPayHeader()
            {
                ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
                ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
                ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y + t.TableHeadH, ctx.Right, ctx.Y + t.TableHeadH);
                ctx.G.DrawString("Payment Date", t.TableHead, Ink, ctx.Left + 8, ctx.Y + (t.IsCompact ? 13 : 15));
                ctx.G.DrawString("Invoice Adjusted", t.TableHead, Ink, ctx.Left + 130 * s, ctx.Y + (t.IsCompact ? 13 : 15));
                ctx.G.DrawString("Amount Received (₹)", t.TableHead, Ink, new XRect(ctx.Left + 330 * s, ctx.Y + 5, ctx.Width - 338 * s, 14), XStringFormats.TopRight);
                ctx.Y += t.TableHeadH + 1;
            }

            DrawSimpleMultiPayHeader();
            foreach (var pr in paymentRows)
            {
                ctx.EnsureSpace(t.TableRowH + 4, DrawSimpleMultiPayHeader);
                ctx.G.DrawString(Format.PdfDate(pr.To), t.Table, Ink, ctx.Left + 8, ctx.Y + (t.IsCompact ? 12 : 14));
                ctx.G.DrawString(pr.Bill, t.Table, Ink, ctx.Left + 130 * s, ctx.Y + (t.IsCompact ? 12 : 14));
                ctx.G.DrawString(FormatMoneyPlain(pr.Payment), t.Table, Ink, new XRect(ctx.Left + 330 * s, ctx.Y + 4, ctx.Width - 338 * s, 14), XStringFormats.TopRight);
                ctx.Y += t.TableRowH;
                ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            }
            ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
            ctx.G.DrawString("Total Payments Received", t.TableHead, Ink, ctx.Left + 8, ctx.Y + (t.IsCompact ? 13 : 15));
            ctx.G.DrawString(Format.Money(result.TotalPayments), t.TableBold, Ink, new XRect(ctx.Left + 330 * s, ctx.Y + 5, ctx.Width - 338 * s, 14), XStringFormats.TopRight);
            ctx.Y += t.TableHeadH + t.SectionGap;
        }
    }

    private static void DrawSimpleFinancialSummary(PageContext ctx, CalculationResult result, decimal unpaidPreviousNotes)
    {
        var g = ctx.G;
        var t = ctx.T;
        var gap = 14.0;
        var boxW = (ctx.Width - gap) / 2.0;
        var leftX = ctx.Left;
        var rightX = ctx.Left + boxW + gap;
        var startY = ctx.Y;

        var rowsA = new List<(string Label, string Value, bool IsBold)>();
        if (result.PrincipalDue > 0m && result.InterestUpToLastPayment > 0m && result.AdditionalInterestOnPrincipal > 0m)
        {
            rowsA.Add(("Interest up to Last Payment", Format.Money(result.InterestUpToLastPayment), false));
            rowsA.Add(("Interest on Unpaid Principal", Format.Money(result.AdditionalInterestOnPrincipal), false));
        }
        rowsA.Add(("Total Interest (Excl. GST)", Format.Money(result.InterestBeforeGst), false));

        if (result.PreviouslyChargedInterest > 0m)
        {
            rowsA.Add(("Less: Previously Charged", "-" + Format.Money(result.PreviouslyChargedInterest), false));
            rowsA.Add(("Net Taxable Interest", Format.Money(Math.Max(0m, result.InterestBeforeGst - result.PreviouslyChargedInterest)), false));
        }

        if (result.TaxBreakdowns.Count > 1)
        {
            foreach (var tb in result.TaxBreakdowns.Where(tb => tb.TotalTax > 0m))
                rowsA.Add((tb.TaxTreatment == TaxTreatments.Igst ? $"IGST @ {tb.IgstRate:0.##}%" : $"CGST + SGST @ {tb.GstPercent:0.##}%", Format.Money(tb.TotalTax), false));
        }
        else if (result.TaxTreatment == TaxTreatments.Igst && result.IgstAmount > 0m)
        {
            rowsA.Add(($"IGST @ {result.IgstRate:0.##}%", Format.Money(result.IgstAmount), false));
        }
        else if (result.GstOnInterest > 0m)
        {
            rowsA.Add(($"CGST @ {result.CgstRate:0.##}%", Format.Money(result.CgstAmount), false));
            rowsA.Add(($"SGST @ {result.SgstRate:0.##}%", Format.Money(result.SgstAmount), false));
        }

        if (result.InterestRoundOff != 0m)
            rowsA.Add(("Round-off Adjustment", FormatSignedMoney(result.InterestRoundOff), false));

        var totalPayable = result.PrincipalDue + unpaidPreviousNotes + result.InterestDue;
        var rowsB = new List<(string Label, string Value, bool IsBold)>
        {
            ("Outstanding Principal", Format.Money(result.PrincipalDue), true),
            ("Interest Payable", Format.Money(result.InterestDue), false)
        };
        if (unpaidPreviousNotes > 0m)
            rowsB.Insert(1, ("Prev. Unpaid Debit Notes", Format.Money(unpaidPreviousNotes), false));
        if (result.InterestReceived > 0m)
            rowsB.Add(("Less: Excess Credit", "-" + Format.Money(result.InterestReceived), false));
        if (result.ExcessCredit > 0m)
            rowsB.Add(("Excess Credit Balance", Format.Money(result.ExcessCredit), false));

        var headH = t.TableHeadH;
        var footH = t.IsCompact ? 24.0 : 28.0;
        var maxRows = Math.Max(rowsA.Count, rowsB.Count);
        var boxH = headH + 8 + maxRows * t.SummaryRowH + footH;

        g.DrawRectangle(LightRule, XBrushes.White, leftX, startY, boxW, boxH);
        g.DrawRectangle(TableHeadBg, leftX, startY, boxW, headH);
        g.DrawLine(LightRule, leftX, startY + headH, leftX + boxW, startY + headH);
        g.DrawString("INTEREST SUMMARY", t.Section, Ink, leftX + 8, startY + (t.IsCompact ? 13 : 15));

        g.DrawRectangle(LightRule, XBrushes.White, rightX, startY, boxW, boxH);
        g.DrawRectangle(TableHeadBg, rightX, startY, boxW, headH);
        g.DrawLine(LightRule, rightX, startY + headH, rightX + boxW, startY + headH);
        g.DrawString("AMOUNT PAYABLE", t.Section, Ink, rightX + 8, startY + (t.IsCompact ? 13 : 15));

        var ay = startY + headH + 6;
        foreach (var (lbl, val, isB) in rowsA)
        {
            var font = isB ? t.BodyBold : t.Body;
            g.DrawString(lbl, font, Ink, leftX + 8, ay + 11);
            g.DrawString(val, font, Ink, new XRect(leftX + 8, ay + 2, boxW - 16, 14), XStringFormats.TopRight);
            ay += t.SummaryRowH;
        }

        var by = startY + headH + 6;
        foreach (var (lbl, val, isB) in rowsB)
        {
            var font = isB ? t.BodyBold : t.Body;
            g.DrawString(lbl, font, Ink, rightX + 8, by + 11);
            g.DrawString(val, font, Ink, new XRect(rightX + 8, by + 2, boxW - 16, 14), XStringFormats.TopRight);
            by += t.SummaryRowH;
        }

        var footY = startY + boxH - footH;
        g.DrawRectangle(SubtleBg, leftX + 1, footY, boxW - 2, footH - 1);
        g.DrawLine(Rule, leftX, footY, leftX + boxW, footY);
        g.DrawString("Interest Debit Note Value", t.BodyBold, Ink, leftX + 8, footY + (t.IsCompact ? 16 : 18));
        g.DrawString(Format.Money(result.InterestIncludingGst), t.DnValue, Ink, new XRect(leftX + 8, footY + (t.IsCompact ? 5 : 6), boxW - 16, 18), XStringFormats.TopRight);

        g.DrawRectangle(SubtleBg, rightX + 1, footY, boxW - 2, footH - 1);
        g.DrawLine(Rule, rightX, footY, rightX + boxW, footY);
        g.DrawString("Total Amount Payable", t.BodyBold, Ink, rightX + 8, footY + (t.IsCompact ? 16 : 18));
        g.DrawString(Format.Money(totalPayable), t.TotalPayable, Ink, new XRect(rightX + 8, footY + (t.IsCompact ? 4 : 5), boxW - 16, 20), XStringFormats.TopRight);

        ctx.Y = startY + boxH + 8;
        ctx.Y = DrawWrapped(g, "Debit Note Value in Words: " + NumberToWords.Rupees(result.InterestIncludingGst), ctx.Left, ctx.Y, ctx.Width, t.SubBold, t.SubLineH) + 6;
    }

    private static void RenderCalculationStatementBody(
        PageContext ctx,
        CalculationResult result,
        CompanyData company,
        Dictionary<string, string> f,
        bool isMulti,
        decimal unpaidPreviousNotes)
    {
        var t = ctx.T;
        var kind = DocumentKind.CalculationStatement;
        ctx.G.DrawRectangle(LightRule, SubtleBg, ctx.Left, ctx.Y, ctx.Width, 20);
        ctx.G.DrawString("NON-POSTING CALCULATION STATEMENT — FOR VERIFICATION ONLY", t.SubBold, Muted, new XRect(ctx.Left, ctx.Y + 4, ctx.Width, 14), XStringFormats.TopCenter);
        ctx.Y += 26;

        var colSplit = ctx.Left + ctx.Width * 0.50;
        var leftW = colSplit - ctx.Left - 10;
        var rightX = colSplit + 10;
        var leftY = ctx.Y;
        var rightY = ctx.Y;

        leftY = DrawWrapped(ctx.G, F(f, "buyer"), ctx.Left, leftY, leftW, t.CustomerName, t.BodyLineH + 1);
        if (F(f, "buyerAddress").Length > 0)
            leftY = DrawWrapped(ctx.G, F(f, "buyerAddress"), ctx.Left, leftY, leftW, t.Body, t.BodyLineH);
        if (F(f, "buyerCityState").Length > 0)
            leftY = DrawWrapped(ctx.G, F(f, "buyerCityState"), ctx.Left, leftY, leftW, t.Body, t.BodyLineH);
        if (F(f, "buyerGST").Length > 0)
            leftY = DrawWrapped(ctx.G, "GSTIN: " + F(f, "buyerGST"), ctx.Left, leftY, leftW, t.Body, t.BodyLineH);
        if (!isMulti && F(f, "invoice").Length > 0)
            leftY = DrawWrapped(ctx.G, $"Invoice No.: {F(f, "invoice")}   |   Date: {ToPdfDateStr(F(f, "bill"))}", ctx.Left, leftY, leftW, t.Body, t.BodyLineH);

        var issueDate = DateOnly.TryParseExact(F(f, "noteDate"), ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsedIssue)
            ? parsedIssue : DateOnly.FromDateTime(DateTime.Now);

        ctx.G.DrawString($"Statement Date: {Format.PdfDate(issueDate)}", t.BodyBold, Ink, rightX, rightY + 11); rightY += t.BodyLineH;
        ctx.G.DrawString($"Credit Period: {result.GraceDays} days   |   Rate: {result.AnnualRatePercent:0.##}% p.a.", t.Body, Ink, rightX, rightY + 11); rightY += t.BodyLineH;
        ctx.G.DrawString($"Calculated Through: {Format.PdfDate(result.CalculatedUpTo)}", t.Body, Ink, rightX, rightY + 11); rightY += t.BodyLineH;

        var blockBottom = Math.Max(leftY, rightY) + 4;
        ctx.G.DrawLine(LightRule, colSplit, ctx.Y, colSplit, blockBottom);
        ctx.G.DrawLine(LightRule, ctx.Left, blockBottom, ctx.Right, blockBottom);
        ctx.Y = blockBottom + 8;

        ctx.G.DrawString("Methodology: Simple Interest (Actual/365: End − Start days, excl. credit period)  |  Allocation: FIFO", t.SubText, Muted, ctx.Left, ctx.Y + 10);
        ctx.Y += t.SubLineH + 6;

        if (!isMulti)
            DrawSingleStatementTables(ctx, result);
        else
            DrawMultiStatementTables(ctx, result);

        ctx.EnsureSpace(230);
        DrawSimpleFinancialSummary(ctx, result, unpaidPreviousNotes);
        DrawBankDetails(ctx, "", kind);
        ctx.EnsureSpace(80);
        DrawSignatoryBlock(ctx, showAck: false);
        StampFooters(ctx, kind);
        ctx.G.Dispose();
    }

    private static void DrawSingleStatementTables(PageContext ctx, CalculationResult result)
    {
        var t = ctx.T;
        var s = ctx.Width / 539.28;
        ctx.G.DrawString("INTEREST CALCULATION SCHEDULE", t.Section, Ink, ctx.Left, ctx.Y + 11);
        ctx.Y += t.BodyLineH + 2;

        void DrawSchedHeader()
        {
            ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y + t.TableHeadH, ctx.Right, ctx.Y + t.TableHeadH);
            ctx.G.DrawString("Start", t.TableHead, Ink, ctx.Left + 4, ctx.Y + 14);
            ctx.G.DrawString("End", t.TableHead, Ink, ctx.Left + 68 * s, ctx.Y + 14);
            ctx.G.DrawString("Days", t.TableHead, Ink, new XRect(ctx.Left + 132 * s, ctx.Y + 5, 34 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString("Principal", t.TableHead, Ink, new XRect(ctx.Left + 170 * s, ctx.Y + 5, 76 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString("Payment", t.TableHead, Ink, new XRect(ctx.Left + 250 * s, ctx.Y + 5, 74 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString("Rate", t.TableHead, Ink, new XRect(ctx.Left + 328 * s, ctx.Y + 5, 34 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString("Interest", t.TableHead, Ink, new XRect(ctx.Left + 366 * s, ctx.Y + 5, 80 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString("Balance", t.TableHead, Ink, new XRect(ctx.Left + 450 * s, ctx.Y + 5, ctx.Width - 454 * s, 14), XStringFormats.TopRight);
            ctx.Y += t.TableHeadH + 1;
        }

        DrawSchedHeader();
        foreach (var row in result.Rows)
        {
            ctx.EnsureSpace(t.TableRowH + 4, DrawSchedHeader);
            if (row.Payment == 0m && row.Closing > 0m)
                ctx.G.DrawRectangle(SubtleBg, ctx.Left, ctx.Y, ctx.Width, t.TableRowH);
            ctx.G.DrawString(Format.PdfDate(row.From), t.Table, Ink, ctx.Left + 4, ctx.Y + 14);
            ctx.G.DrawString(Format.PdfDate(row.To), t.Table, Ink, ctx.Left + 68 * s, ctx.Y + 14);
            ctx.G.DrawString(row.Days.ToString(), t.Table, Ink, new XRect(ctx.Left + 132 * s, ctx.Y + 4, 34 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(row.Opening), t.Table, Ink, new XRect(ctx.Left + 170 * s, ctx.Y + 4, 76 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString(row.Payment > 0m ? FormatMoneyPlain(row.Payment) : "Unpaid", t.Table, row.Payment > 0m ? Ink : Muted, new XRect(ctx.Left + 250 * s, ctx.Y + 4, 74 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString($"{result.AnnualRatePercent:0.##}%", t.Table, Ink, new XRect(ctx.Left + 328 * s, ctx.Y + 4, 34 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(row.Interest), t.Table, Ink, new XRect(ctx.Left + 366 * s, ctx.Y + 4, 80 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(row.Closing), t.Table, Ink, new XRect(ctx.Left + 450 * s, ctx.Y + 4, ctx.Width - 454 * s, 14), XStringFormats.TopRight);
            ctx.Y += t.TableRowH;
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        }

        ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
        ctx.G.DrawString("Total", t.TableHead, Ink, ctx.Left + 4, ctx.Y + 14);
        ctx.G.DrawString(result.Rows.Sum(r => r.Days).ToString(), t.TableBold, Ink, new XRect(ctx.Left + 132 * s, ctx.Y + 5, 34 * s, 14), XStringFormats.TopRight);
        ctx.G.DrawString(FormatMoneyPlain(result.TotalPayments), t.TableBold, Ink, new XRect(ctx.Left + 250 * s, ctx.Y + 5, 74 * s, 14), XStringFormats.TopRight);
        ctx.G.DrawString(FormatMoneyPlain(result.InterestBeforeGst), t.TableBold, Ink, new XRect(ctx.Left + 366 * s, ctx.Y + 5, 80 * s, 14), XStringFormats.TopRight);
        ctx.G.DrawString(FormatMoneyPlain(result.PrincipalDue), t.TableBold, Ink, new XRect(ctx.Left + 450 * s, ctx.Y + 5, ctx.Width - 454 * s, 14), XStringFormats.TopRight);
        ctx.Y += t.TableHeadH + t.SectionGap;
    }

    private static void DrawMultiStatementTables(PageContext ctx, CalculationResult result)
    {
        DrawSimpleMultiInvoiceSection(ctx, result);

        var t = ctx.T;
        var s = ctx.Width / 539.28;
        ctx.EnsureSpace(54);
        ctx.G.DrawString("DETAILED INTEREST CALCULATION SCHEDULE", t.Section, Ink, ctx.Left, ctx.Y + 11);
        ctx.Y += t.BodyLineH + 2;

        void DrawMultiSchedHeader()
        {
            ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y + t.TableHeadH, ctx.Right, ctx.Y + t.TableHeadH);
            ctx.G.DrawString("Inv.", t.TableHead, Ink, ctx.Left + 4, ctx.Y + 14);
            ctx.G.DrawString("Start", t.TableHead, Ink, ctx.Left + 48 * s, ctx.Y + 14);
            ctx.G.DrawString("End", t.TableHead, Ink, ctx.Left + 112 * s, ctx.Y + 14);
            ctx.G.DrawString("Days", t.TableHead, Ink, new XRect(ctx.Left + 174 * s, ctx.Y + 5, 30 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString("Principal", t.TableHead, Ink, new XRect(ctx.Left + 208 * s, ctx.Y + 5, 72 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString("Payment", t.TableHead, Ink, new XRect(ctx.Left + 284 * s, ctx.Y + 5, 72 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString("Interest", t.TableHead, Ink, new XRect(ctx.Left + 360 * s, ctx.Y + 5, 82 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString("Balance", t.TableHead, Ink, new XRect(ctx.Left + 446 * s, ctx.Y + 5, ctx.Width - 450 * s, 14), XStringFormats.TopRight);
            ctx.Y += t.TableHeadH + 1;
        }

        DrawMultiSchedHeader();
        foreach (var row in result.Rows)
        {
            ctx.EnsureSpace(t.TableRowH + 4, DrawMultiSchedHeader);
            if (row.Payment == 0m && row.Closing > 0m)
                ctx.G.DrawRectangle(SubtleBg, ctx.Left, ctx.Y, ctx.Width, t.TableRowH);
            ctx.G.DrawString(Truncate(row.Bill, 8), t.Table, Ink, ctx.Left + 4, ctx.Y + 14);
            ctx.G.DrawString(Format.PdfDate(row.From), t.Table, Ink, ctx.Left + 48 * s, ctx.Y + 14);
            ctx.G.DrawString(Format.PdfDate(row.To), t.Table, Ink, ctx.Left + 112 * s, ctx.Y + 14);
            ctx.G.DrawString(row.Days.ToString(), t.Table, Ink, new XRect(ctx.Left + 174 * s, ctx.Y + 4, 30 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(row.Opening), t.Table, Ink, new XRect(ctx.Left + 208 * s, ctx.Y + 4, 72 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString(row.Payment > 0m ? FormatMoneyPlain(row.Payment) : "Unpaid", t.Table, row.Payment > 0m ? Ink : Muted, new XRect(ctx.Left + 284 * s, ctx.Y + 4, 72 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(row.Interest), t.Table, Ink, new XRect(ctx.Left + 360 * s, ctx.Y + 4, 82 * s, 14), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(row.Closing), t.Table, Ink, new XRect(ctx.Left + 446 * s, ctx.Y + 4, ctx.Width - 450 * s, 14), XStringFormats.TopRight);
            ctx.Y += t.TableRowH;
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        }
        ctx.Y += t.SectionGap;
    }

    private static void DrawBankDetails(PageContext ctx, string noteNo = "", DocumentKind kind = DocumentKind.InterestDebitNote)
    {
        if (!ctx.Company.PrintBankDetails) return;
        var accounts = ctx.Company.BankAccounts.Where(b => b.IsSelected && (!string.IsNullOrWhiteSpace(b.BankName) || !string.IsNullOrWhiteSpace(b.AccountNumber))).Take(3).ToList();
        if (accounts.Count == 0) return;

        var t = ctx.T;
        var s = ctx.Width / 539.28;
        var rowH = t.TableRowH + 2.0;
        var boxH = t.TableHeadH + accounts.Count * rowH + 4.0;
        ctx.EnsureSpace(boxH + 6);

        var g = ctx.G;
        g.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
        g.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        g.DrawLine(LightRule, ctx.Left, ctx.Y + t.TableHeadH, ctx.Right, ctx.Y + t.TableHeadH);
        g.DrawString("BANK DETAILS", t.Section, Ink, ctx.Left + 8, ctx.Y + (t.IsCompact ? 13 : 15));

        var ry = ctx.Y + t.TableHeadH + 2.0;
        var logoSz = t.IsCompact ? 11.0 : 13.0;
        var textOffsetY = t.IsCompact ? 13.0 : 14.5;

        var groups = accounts
            .GroupBy(b => (b.BankName ?? "").Trim(), StringComparer.OrdinalIgnoreCase)
            .ToList();

        for (var gi = 0; gi < groups.Count; gi++)
        {
            var groupAccounts = groups[gi].ToList();
            for (var ai = 0; ai < groupAccounts.Count; ai++)
            {
                var b = groupAccounts[ai];
                if (ai == 0)
                {
                    if (!string.IsNullOrWhiteSpace(b.BankName))
                    {
                        try
                        {
                            var logoBytes = IndianBanks.CreateLogoPngBytes(b.BankName, 64);
                            using var ms = new MemoryStream(logoBytes);
                            using var logoImg = XImage.FromStream(ms);
                            g.DrawImage(logoImg, ctx.Left + 8, ry + (rowH - logoSz) / 2.0, logoSz, logoSz);
                        }
                        catch { }
                    }

                    g.DrawString(Truncate(b.BankName, 22), t.Body, Ink, ctx.Left + 8 + logoSz + 6, ry + textOffsetY);
                }

                if (!string.IsNullOrWhiteSpace(b.AccountNumber))
                    g.DrawString($"A/C: {b.AccountNumber}", t.Body, Ink, ctx.Left + 175 * s, ry + textOffsetY);
                if (!string.IsNullOrWhiteSpace(b.IfscCode))
                    g.DrawString($"IFSC: {b.IfscCode}", t.Body, Ink, ctx.Left + 348 * s, ry + textOffsetY);
                if (!string.IsNullOrWhiteSpace(b.Branch))
                    g.DrawString(Truncate(b.Branch, 12), t.Body, Muted, new XRect(ctx.Left + 455 * s, ry + 4, ctx.Width - 463 * s, 16), XStringFormats.TopRight);

                ry += rowH;
            }

            if (gi < groups.Count - 1)
                g.DrawLine(LightRule, ctx.Left, ry, ctx.Right, ry);
        }

        g.DrawLine(LightRule, ctx.Left, ctx.Y + boxH, ctx.Right, ctx.Y + boxH);
        ctx.Y += boxH + t.SectionGap;
    }

    private static void DrawSignatoryBlock(PageContext ctx, bool showAck)
    {
        var g = ctx.G;
        var t = ctx.T;
        var blockH = t.IsCompact ? 52.0 : 68.0;
        var sigY = Math.Max(ctx.Y, ctx.Bottom - blockH - 16);
        var labelOffset = t.IsCompact ? 39.0 : 54.0;

        if (showAck)
            g.DrawString("Customer Acknowledgement", t.SubText, Ink, ctx.Left, sigY + labelOffset);

        g.DrawString("For " + ctx.Company.Name, t.SubBold, Ink, new XRect(ctx.Left + ctx.Width * 0.45, sigY, ctx.Width * 0.55, 14), XStringFormats.TopRight);
        if (ctx.Company.PrintSignatureImage)
            DrawSignature(g, ctx.Company, sigY, ctx.Right, t.IsCompact);

        var sigLabel = string.IsNullOrWhiteSpace(ctx.Company.SignatoryName)
            ? (string.IsNullOrWhiteSpace(ctx.Company.SignatoryDesignation) ? "Authorised Signatory" : ctx.Company.SignatoryDesignation)
            : $"{ctx.Company.SignatoryName} ({(string.IsNullOrWhiteSpace(ctx.Company.SignatoryDesignation) ? "Authorised Signatory" : ctx.Company.SignatoryDesignation)})";
        g.DrawString(sigLabel, t.SubText, Ink, new XRect(ctx.Left + ctx.Width * 0.45, sigY + labelOffset, ctx.Width * 0.55, 14), XStringFormats.TopRight);
        ctx.Y = sigY + blockH;
    }

    private static void DrawCompanyHeader(PageContext ctx)
    {
        if (ctx.Company.LetterheadMode) return;

        var g = ctx.G;
        var t = ctx.T;
        var c = ctx.Company;
        var textX = ctx.Left;
        if (!string.IsNullOrWhiteSpace(c.Logo))
        {
            try
            {
                var comma = c.Logo.IndexOf(',');
                var bytes = Convert.FromBase64String(c.Logo[(comma + 1)..]);
                using var ms = new MemoryStream(bytes);
                using var img = XImage.FromStream(ms);
                var maxW = t.IsCompact ? 76.0 : 96.0;
                var maxH = t.IsCompact ? 34.0 : 44.0;
                var scale = Math.Min(maxW / img.PixelWidth, maxH / img.PixelHeight);
                var logoW = img.PixelWidth * scale;
                var logoH = img.PixelHeight * scale;
                g.DrawImage(img, ctx.Left, ctx.Y + 2, logoW, logoH);
                textX = ctx.Left + logoW + 10;
            }
            catch { }
        }

        var titleRightW = t.IsCompact ? 185.0 : 230.0;
        var centerW = ctx.Right - titleRightW - textX - 10;
        var hy = ctx.Y;
        g.DrawString(c.Name, t.Company, Ink, textX, hy + (t.IsCompact ? 14 : 18));
        hy += t.IsCompact ? 18 : 23;

        if (!string.IsNullOrWhiteSpace(c.Address))
            hy = DrawWrapped(g, c.Address, textX, hy, centerW, t.CompanySub, t.SubLineH);

        var taxLineParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(c.Gst)) taxLineParts.Add($"GSTIN: {c.Gst}");
        if (!string.IsNullOrWhiteSpace(c.StateName))
            taxLineParts.Add(string.IsNullOrWhiteSpace(c.StateCode) ? $"State: {c.StateName}" : $"State: {c.StateName} (Code: {c.StateCode})");
        if (taxLineParts.Count > 0)
            hy = DrawWrapped(g, string.Join("  |  ", taxLineParts), textX, hy, centerW, t.CompanySub, t.SubLineH);

        if (!string.IsNullOrWhiteSpace(c.Mobile))
            hy = DrawWrapped(g, $"Tel: {c.Mobile.Trim()}", textX, hy, centerW, t.CompanySub, t.SubLineH);
        if (!string.IsNullOrWhiteSpace(c.Email))
            hy = DrawWrapped(g, $"Email: {c.Email.Trim()}", textX, hy, centerW, t.CompanySub, t.SubLineH);

        var titleY = ctx.Y + 2;
        if (g.MeasureString(ctx.DocTitle, t.DocTitle).Width > titleRightW && ctx.DocTitle.Contains(' '))
        {
            var words = ctx.DocTitle.Split(' ');
            var mid = words.Length / 2;
            var line1 = string.Join(" ", words.Take(mid));
            var line2 = string.Join(" ", words.Skip(mid));
            g.DrawString(line1, t.DocTitle, Ink, new XRect(ctx.Right - titleRightW, titleY, titleRightW, 18), XStringFormats.TopRight);
            titleY += t.IsCompact ? 14 : 18;
            g.DrawString(line2, t.DocTitle, Ink, new XRect(ctx.Right - titleRightW, titleY, titleRightW, 18), XStringFormats.TopRight);
            titleY += t.IsCompact ? 16 : 20;
        }
        else
        {
            g.DrawString(ctx.DocTitle, t.DocTitle, Ink, new XRect(ctx.Right - titleRightW, titleY, titleRightW, 20), XStringFormats.TopRight);
            titleY += t.IsCompact ? 16 : 21;
        }
        g.DrawString(ctx.CopyLabel, t.SubBold, Muted, new XRect(ctx.Right - titleRightW, titleY, titleRightW, 14), XStringFormats.TopRight);

        var headerBottom = Math.Max(hy + 4, ctx.Y + (t.IsCompact ? 44 : 56));
        g.DrawLine(Rule, ctx.Left, headerBottom, ctx.Right, headerBottom);
        ctx.Y = headerBottom + t.SectionGap;
    }

    private static void StampFooters(PageContext ctx, DocumentKind kind)
    {
        var total = ctx.Pages.Count;
        var t = ctx.T;
        for (var i = 0; i < total; i++)
        {
            var isLast = i == total - 1;
            using var g = isLast ? ctx.G : XGraphics.FromPdfPage(ctx.Pages[i]);
            var footerY = ctx.Bottom - 12;
            g.DrawLine(LightRule, ctx.Left, footerY - 4, ctx.Right, footerY - 4);
            var leftNote = kind == DocumentKind.CalculationStatement
                ? "Interest Calculation Statement — Issued for verification only"
                : ctx.Company.Name;
            g.DrawString(leftNote, t.Footer, Muted, ctx.Left, footerY + 8);
            g.DrawString($"Page {i + 1} of {total}", t.Footer, Muted, new XRect(ctx.Left, footerY, ctx.Width, 14), XStringFormats.TopRight);
        }
    }

    private static void DrawSignature(XGraphics g, CompanyData company, double signatureY, double right, bool isCompact)
    {
        if (string.IsNullOrWhiteSpace(company.SignatureImage)) return;
        try
        {
            var comma = company.SignatureImage.IndexOf(',');
            var bytes = Convert.FromBase64String(company.SignatureImage[(comma + 1)..]);
            using var ms = new MemoryStream(bytes);
            using var img = XImage.FromStream(ms);
            var maxW = isCompact ? 105.0 : 135.0;
            var maxH = isCompact ? 21.0 : 30.0;
            var scale = Math.Min(maxW / img.PixelWidth, maxH / img.PixelHeight);
            var w = img.PixelWidth * scale;
            var h = img.PixelHeight * scale;
            var x = Math.Min(right - w, right - 41 - w / 2.0);
            g.DrawImage(img, x, signatureY + 14 + (maxH - h) / 2.0, w, h);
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
                g.DrawString(line, font, Ink, x, y + lineHeight - 3);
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
            g.DrawString(line, font, Ink, x, y + lineHeight - 3);
            y += lineHeight;
        }
        return y;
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
