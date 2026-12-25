using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace InterestCalculatorNative;

public enum PrintCopyOption
{
    BothCopies,
    CustomerCopyOnly,
    OfficeCopyOnly
}

public static partial class PdfRenderer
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
    private static readonly XColor DesignCNavy = XColor.FromArgb(20, 38, 74);      // #14264A
    private static readonly XColor DesignCSlate = XColor.FromArgb(59, 80, 102);    // #3B5066
    private static readonly XColor DesignCStripBg = XColor.FromArgb(238, 242, 247); // #EEF2F7
    private static readonly XColor DesignCDivider = XColor.FromArgb(203, 213, 225); // #CBD5E1
    private static readonly XPen DesignCNavyRule = new(DesignCNavy, 0.78);
    private static readonly XPen DesignCFineRule = new(DesignCDivider, 0.55);
    private static readonly XBrush DesignCNavyBrush = new XSolidBrush(DesignCNavy);
    private static readonly XBrush DesignCSlateBrush = new XSolidBrush(DesignCSlate);
    private static readonly XBrush DesignCStripBrush = new XSolidBrush(DesignCStripBg);

    static PdfRenderer() => PlexFontResolver.EnsureRegistered();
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
        public required XFont BankHead { get; init; }
        public required XFont BankBody { get; init; }
        public required XFont LabelSmall { get; init; }
        public required double BodyLineH { get; init; }
        public required double SubLineH { get; init; }
        public required double TableRowH { get; init; }
        public required double TableHeadH { get; init; }
        public required double SummaryRowH { get; init; }
        public required double SectionGap { get; init; }
        public required bool IsCompact { get; init; }

        public static PdfTypography ForA4() => new()
        {
            Company = SafeFont("IBM Plex Sans", 20.5, XFontStyleEx.Bold),
            CompanySub = SafeFont("IBM Plex Sans", 10.5, XFontStyleEx.Regular),
            DocTitle = SafeFont("IBM Plex Sans", 16.0, XFontStyleEx.Bold),
            CustomerName = SafeFont("IBM Plex Sans", 12.0, XFontStyleEx.Bold),
            Section = SafeFont("IBM Plex Sans", 12.0, XFontStyleEx.Bold),
            Body = SafeFont("IBM Plex Sans", 10.5, XFontStyleEx.Regular),
            BodyBold = SafeFont("IBM Plex Sans", 10.5, XFontStyleEx.Bold),
            TableHead = SafeFont("IBM Plex Sans", 10.2, XFontStyleEx.Bold),
            Table = SafeFont("IBM Plex Sans", 10.5, XFontStyleEx.Regular),
            TableBold = SafeFont("IBM Plex Sans", 10.5, XFontStyleEx.Bold),
            DnValue = SafeFont("IBM Plex Sans", 11.0, XFontStyleEx.Bold),
            TotalPayable = SafeFont("IBM Plex Sans", 18.0, XFontStyleEx.Bold),
            SubText = SafeFont("IBM Plex Sans", 9.8, XFontStyleEx.Regular),
            SubBold = SafeFont("IBM Plex Sans", 9.8, XFontStyleEx.Bold),
            Footer = SafeFont("IBM Plex Sans", 9.2, XFontStyleEx.Regular),
            BankHead = new("Arial", 11.5, XFontStyleEx.Bold, UnicodeFontOpts),
            BankBody = new("Arial", 11.2, XFontStyleEx.Regular, UnicodeFontOpts),
            LabelSmall = SafeFont("IBM Plex Sans", 8.5, XFontStyleEx.Bold),
            BodyLineH = 14.2,
            SubLineH = 13.0,
            TableRowH = 21.0,
            TableHeadH = 21.0,
            SummaryRowH = 16.0,
            SectionGap = 8.0,
            IsCompact = false
        };

        public static PdfTypography ForA5() => new()
        {
            Company = SafeFont("IBM Plex Sans", 15.5, XFontStyleEx.Bold),
            CompanySub = SafeFont("IBM Plex Sans", 9.2, XFontStyleEx.Regular),
            DocTitle = SafeFont("IBM Plex Sans", 13.0, XFontStyleEx.Bold),
            CustomerName = SafeFont("IBM Plex Sans", 10.2, XFontStyleEx.Bold),
            Section = SafeFont("IBM Plex Sans", 10.0, XFontStyleEx.Bold),
            Body = SafeFont("IBM Plex Sans", 8.8, XFontStyleEx.Regular),
            BodyBold = SafeFont("IBM Plex Sans", 8.8, XFontStyleEx.Bold),
            TableHead = SafeFont("IBM Plex Sans", 8.5, XFontStyleEx.Bold),
            Table = SafeFont("IBM Plex Sans", 8.8, XFontStyleEx.Regular),
            TableBold = SafeFont("IBM Plex Sans", 8.8, XFontStyleEx.Bold),
            DnValue = SafeFont("IBM Plex Sans", 9.5, XFontStyleEx.Bold),
            TotalPayable = SafeFont("IBM Plex Sans", 13.5, XFontStyleEx.Bold),
            SubText = SafeFont("IBM Plex Sans", 8.2, XFontStyleEx.Regular),
            SubBold = SafeFont("IBM Plex Sans", 8.2, XFontStyleEx.Bold),
            Footer = SafeFont("IBM Plex Sans", 8.5, XFontStyleEx.Regular),
            BankHead = new("Arial", 10.2, XFontStyleEx.Bold, UnicodeFontOpts),
            BankBody = new("Arial", 10.0, XFontStyleEx.Regular, UnicodeFontOpts),
            LabelSmall = SafeFont("IBM Plex Sans", 7.4, XFontStyleEx.Bold),
            BodyLineH = 12.0,
            SubLineH = 11.0,
            TableRowH = 17.0,
            TableHeadH = 17.5,
            SummaryRowH = 13.5,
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
        public Action<PageContext>? DrawContinuationHeader { get; set; }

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
            {
                DrawCompanyHeader(this);
                DrawContinuationHeader?.Invoke(this);
            }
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
        decimal unpaidPreviousNotes = 0m,
        IList<string>? pageCopyLabels = null,
        PrintCopyOption copyOption = PrintCopyOption.BothCopies)
    {
        var copies = documentKind == DocumentKind.CalculationStatement
            ? new[] { "CALCULATION STATEMENT" }
            : (partyOnly || copyOption == PrintCopyOption.CustomerCopyOnly)
                ? new[] { "CUSTOMER COPY" }
                : copyOption == PrintCopyOption.OfficeCopyOnly
                    ? new[] { "OFFICE COPY" }
                    : new[] { "CUSTOMER COPY", "OFFICE COPY" };

        if (layout != PrintLayoutMode.DualA5OnA4Portrait)
        {
            using var pdf = new PdfDocument();
            pdf.Info.Title = documentKind == DocumentKind.CalculationStatement
                ? $"Interest Calculation Statement - {F(note.Fields, "buyer")}"
                : $"Interest Debit Note {F(note.Fields, "noteNo")} - {F(note.Fields, "buyer")}";
            foreach (var copy in copies)
            {
                var before = pdf.PageCount;
                RenderDocumentIntoPdf(pdf, note, result, company, copy, documentKind, layout, unpaidPreviousNotes);
                var label = FormatCopyLabel(copy);
                for (var p = before; p < pdf.PageCount; p++)
                    pageCopyLabels?.Add(label);
            }
            pdf.Save(path);
            return;
        }

        // Native A5 Landscape pages composed 2-up onto A4 Portrait with cutting guide
        if (copies.Length == 1)
        {
            var tempPath = Path.Combine(Path.GetTempPath(), $"pdn_a5_{Guid.NewGuid():N}.pdf");
            try
            {
                using (var srcPdf = new PdfDocument())
                {
                    RenderDocumentIntoPdf(srcPdf, note, result, company, copies[0], documentKind, PrintLayoutMode.A5Landscape, unpaidPreviousNotes);
                    srcPdf.Save(tempPath);
                }
                var sheets = ComposeDualA5OnA4(tempPath, path);
                var label = FormatCopyLabel(copies[0]);
                for (var p = 0; p < sheets; p++)
                    pageCopyLabels?.Add(label);
            }
            finally
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            }
            return;
        }

        var custPath = Path.Combine(Path.GetTempPath(), $"pdn_a5_c_{Guid.NewGuid():N}.pdf");
        var offPath = Path.Combine(Path.GetTempPath(), $"pdn_a5_o_{Guid.NewGuid():N}.pdf");
        try
        {
            using (var cPdf = new PdfDocument())
            {
                RenderDocumentIntoPdf(cPdf, note, result, company, copies[0], documentKind, PrintLayoutMode.A5Landscape, unpaidPreviousNotes);
                cPdf.Save(custPath);
            }
            using (var oPdf = new PdfDocument())
            {
                RenderDocumentIntoPdf(oPdf, note, result, company, copies[1], documentKind, PrintLayoutMode.A5Landscape, unpaidPreviousNotes);
                oPdf.Save(offPath);
            }
            var sheets = ComposeDualA5OnA4Paired(custPath, offPath, path);
            for (var p = 0; p < sheets; p++)
                pageCopyLabels?.Add("Customer & Office Copy");
        }
        finally
        {
            try { if (File.Exists(custPath)) File.Delete(custPath); } catch { }
            try { if (File.Exists(offPath)) File.Delete(offPath); } catch { }
        }
    }

    public static void CreateBatch(
        string path,
        List<(NoteSnapshot Note, CalculationResult Result)> items,
        CompanyData company,
        PrintLayoutMode layout = PrintLayoutMode.A4Portrait,
        IList<string>? pageCopyLabels = null,
        PrintCopyOption copyOption = PrintCopyOption.BothCopies)
    {
        var copies = copyOption switch
        {
            PrintCopyOption.CustomerCopyOnly => new[] { "CUSTOMER COPY" },
            PrintCopyOption.OfficeCopyOnly => new[] { "OFFICE COPY" },
            _ => new[] { "CUSTOMER COPY", "OFFICE COPY" }
        };

        if (layout != PrintLayoutMode.DualA5OnA4Portrait)
        {
            using var pdf = new PdfDocument();
            pdf.Info.Title = $"Interest Debit Notes ({items.Count})";
            foreach (var (note, result) in items)
            {
                foreach (var copy in copies)
                {
                    var before = pdf.PageCount;
                    RenderDocumentIntoPdf(pdf, note, result, company, copy, DocumentKind.InterestDebitNote, layout, 0m);
                    var label = FormatCopyLabel(copy);
                    for (var p = before; p < pdf.PageCount; p++)
                        pageCopyLabels?.Add(label);
                }
            }
            pdf.Save(path);
            return;
        }

        if (copies.Length == 1)
        {
            var singlePath = Path.Combine(Path.GetTempPath(), $"pdn_batch_single_{Guid.NewGuid():N}.pdf");
            try
            {
                using (var singlePdf = new PdfDocument())
                {
                    foreach (var (note, result) in items)
                        RenderDocumentIntoPdf(singlePdf, note, result, company, copies[0], DocumentKind.InterestDebitNote, PrintLayoutMode.A5Landscape, 0m);
                    singlePdf.Save(singlePath);
                }
                var sheets = ComposeDualA5OnA4(singlePath, path);
                var label = FormatCopyLabel(copies[0]);
                for (var p = 0; p < sheets; p++)
                    pageCopyLabels?.Add(label);
            }
            finally
            {
                try { if (File.Exists(singlePath)) File.Delete(singlePath); } catch { }
            }
            return;
        }

        var custPath = Path.Combine(Path.GetTempPath(), $"pdn_batch_c_{Guid.NewGuid():N}.pdf");
        var offPath = Path.Combine(Path.GetTempPath(), $"pdn_batch_o_{Guid.NewGuid():N}.pdf");
        try
        {
            using (var cPdf = new PdfDocument())
            using (var oPdf = new PdfDocument())
            {
                foreach (var (note, result) in items)
                {
                    RenderDocumentIntoPdf(cPdf, note, result, company, "CUSTOMER COPY", DocumentKind.InterestDebitNote, PrintLayoutMode.A5Landscape, 0m);
                    RenderDocumentIntoPdf(oPdf, note, result, company, "OFFICE COPY", DocumentKind.InterestDebitNote, PrintLayoutMode.A5Landscape, 0m);
                }
                cPdf.Save(custPath);
                oPdf.Save(offPath);
            }
            var sheets = ComposeDualA5OnA4Paired(custPath, offPath, path);
            for (var p = 0; p < sheets; p++)
                pageCopyLabels?.Add("Customer & Office Copy");
        }
        finally
        {
            try { if (File.Exists(custPath)) File.Delete(custPath); } catch { }
            try { if (File.Exists(offPath)) File.Delete(offPath); } catch { }
        }
    }

    private static string FormatCopyLabel(string copy) => copy switch
    {
        "CUSTOMER COPY" => "Customer Copy",
        "OFFICE COPY" => "Office Copy",
        _ => "Calculation Statement"
    };

    private static int ComposeDualA5OnA4(string a5PdfPath, string outputPath)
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
        var pageCount = outPdf.PageCount;
        outPdf.Save(outputPath);
        return pageCount;
    }

    private static int ComposeDualA5OnA4Paired(string customerA5Path, string officeA5Path, string outputPath)
    {
        using var custForm = XPdfForm.FromFile(customerA5Path);
        using var offForm = XPdfForm.FromFile(officeA5Path);
        using var outPdf = new PdfDocument();
        var count = Math.Max(custForm.PageCount, offForm.PageCount);
        for (var i = 0; i < count; i++)
        {
            var page = outPdf.AddPage();
            page.Width = XUnit.FromPoint(A4Width);
            page.Height = XUnit.FromPoint(A4Height);
            using var g = XGraphics.FromPdfPage(page);

            var halfH = A4Height / 2.0;
            if (i < custForm.PageCount)
            {
                custForm.PageNumber = i + 1;
                g.DrawImage(custForm, 0, 0, A4Width, halfH - 2);
            }
            g.DrawLine(CutPen, 16, halfH, A4Width - 16, halfH);
            if (i < offForm.PageCount)
            {
                offForm.PageNumber = i + 1;
                g.DrawImage(offForm, 0, halfH + 2, A4Width, halfH - 2);
            }
        }
        var pageCount = outPdf.PageCount;
        outPdf.Save(outputPath);
        return pageCount;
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
        ctx.NewPage(drawHeader: false);

        var t = ctx.T;

        // Isolated Register-only letterhead: company identity stacked cleanly ABOVE separate report title (zero overlap!)
        if (!company.LetterheadMode)
        {
            var g = ctx.G;
            var nameFont = SafeFont("IBM Plex Sans", 15.5, XFontStyleEx.Bold);
            var subFont = SafeFont("IBM Plex Sans", 8.6, XFontStyleEx.Regular);
            var badgeFont = SafeFont("IBM Plex Sans", 7.8, XFontStyleEx.Bold);

            byte[]? logoBytes = null;
            double logoW = 0, logoH = 0;
            if (!string.IsNullOrWhiteSpace(company.Logo))
            {
                try
                {
                    var comma = company.Logo.IndexOf(',');
                    logoBytes = Convert.FromBase64String(company.Logo[(comma + 1)..]);
                    using var ms = new MemoryStream(logoBytes);
                    using var img = XImage.FromStream(ms);
                    if (img.PixelWidth > 0 && img.PixelHeight > 0)
                    {
                        var scale = Math.Min(42.0 / img.PixelHeight, 68.0 / img.PixelWidth);
                        logoW = img.PixelWidth * scale;
                        logoH = img.PixelHeight * scale;
                    }
                }
                catch { logoBytes = null; logoW = 0; logoH = 0; }
            }

            var textX = ctx.Left + (logoBytes is not null && logoW > 0 ? logoW + 10.0 : 0.0);
            var badgeW = 78.0;
            var textW = Math.Max(120.0, ctx.Right - textX - badgeW - 10.0);

            var startY = ctx.Y;
            if (logoBytes is not null && logoW > 0)
            {
                using var ms = new MemoryStream(logoBytes);
                using var img = XImage.FromStream(ms);
                g.DrawImage(img, ctx.Left, startY, logoW, logoH);
            }

            var infoY = startY;
            var compName = string.IsNullOrWhiteSpace(company.Name) ? "COMPANY NAME" : company.Name.Trim().ToUpperInvariant();
            infoY = DrawWrapped(g, compName, textX, infoY, textW, nameFont, 17.5, Ink);

            if (!string.IsNullOrWhiteSpace(company.Address))
                infoY = DrawWrapped(g, company.Address.Trim(), textX, infoY + 1, textW, subFont, 11.0, Muted);

            if (!string.IsNullOrWhiteSpace(company.Gst))
                infoY = DrawWrapped(g, $"GSTIN: {company.Gst.Trim().ToUpperInvariant()}", textX, infoY + 1, textW, subFont, 11.0, Muted);

            var contactParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(company.Mobile)) contactParts.Add($"Ph: {company.Mobile.Trim()}");
            if (!string.IsNullOrWhiteSpace(company.Email)) contactParts.Add($"Email: {company.Email.Trim()}");
            if (contactParts.Count > 0)
                infoY = DrawWrapped(g, string.Join("   |   ", contactParts), textX, infoY + 1, textW, subFont, 11.0, Muted);

            // Compact right-aligned OFFICE RECORD pill
            var badgeRect = new XRect(ctx.Right - badgeW, startY + 2, badgeW, 16);
            g.DrawRectangle(LightRule, TableHeadBg, badgeRect);
            g.DrawString("OFFICE RECORD", badgeFont, Ink, badgeRect, XStringFormats.Center);

            ctx.Y = Math.Max(infoY, startY + logoH) + 8;
            g.DrawLine(new XPen(XColor.FromArgb(16, 43, 75), 1.2), ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            ctx.Y += 10;
        }

        // Report title on its own separate dedicated line
        var titleFontReg = SafeFont("IBM Plex Sans", 12.0, XFontStyleEx.Bold);
        var metaFontReg = SafeFont("IBM Plex Sans", 8.5, XFontStyleEx.Regular);
        ctx.G.DrawString("INTEREST DEBIT NOTE REGISTER", titleFontReg, Ink, ctx.Left, ctx.Y + 10);
        var genStr = $"Filter: {filterLabel}   |   Generated: {Format.PdfDate(DateOnly.FromDateTime(DateTime.Now))}";
        ctx.G.DrawString(genStr, metaFontReg, Muted, new XRect(ctx.Left, ctx.Y + 1, ctx.Width, 12), XStringFormats.TopRight);
        ctx.Y += 20;

        // Column widths scaled proportionally to ctx.Width (539.28 pt on A4 Portrait)
        var s = ctx.Width / 539.28;
        double cDnX = ctx.Left, cDnW = 58 * s;
        double cIssueX = cDnX + cDnW, cIssueW = 60 * s;
        double cCalcX = cIssueX + cIssueW, cCalcW = 62 * s;
        double cCustX = cCalcX + cCalcW, cCustW = 148 * s;
        double cStatX = cCustX + cCustW, cStatW = 61 * s;
        double cValX = cStatX + cStatW, cValW = 75 * s;
        double cBalX = cValX + cValW, cBalW = ctx.Right - cBalX;

        var headFont = SafeFont("IBM Plex Sans", 7.8, XFontStyleEx.Bold);
        var rowFont = SafeFont("IBM Plex Sans", 8.0, XFontStyleEx.Regular);
        var rowBoldFont = SafeFont("IBM Plex Sans", 8.0, XFontStyleEx.Bold);
        var headH = 22.0;

        void DrawRegHeader()
        {
            ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, headH);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y + headH, ctx.Right, ctx.Y + headH);
            ctx.G.DrawString("DN No.", headFont, Ink, new XRect(cDnX + 4, ctx.Y, cDnW - 6, headH), XStringFormats.CenterLeft);
            ctx.G.DrawString("Issue Date", headFont, Ink, new XRect(cIssueX + 2, ctx.Y, cIssueW - 4, headH), XStringFormats.CenterLeft);
            ctx.G.DrawString("Calc. Through", headFont, Ink, new XRect(cCalcX + 2, ctx.Y, cCalcW - 4, headH), XStringFormats.CenterLeft);
            ctx.G.DrawString("Customer Name", headFont, Ink, new XRect(cCustX + 3, ctx.Y, cCustW - 6, headH), XStringFormats.CenterLeft);
            ctx.G.DrawString("Status", headFont, Ink, new XRect(cStatX + 2, ctx.Y, cStatW - 4, headH), XStringFormats.Center);
            ctx.G.DrawString("DN Value (₹)", headFont, Ink, new XRect(cValX, ctx.Y, cValW - 4, headH), XStringFormats.CenterRight);
            ctx.G.DrawString("Balance (₹)", headFont, Ink, new XRect(cBalX, ctx.Y, cBalW - 4, headH), XStringFormats.CenterRight);
            ctx.Y += headH;
        }

        DrawRegHeader();

        var altRowBg = new XSolidBrush(XColor.FromArgb(248, 250, 252));
        decimal sumTotal = 0m, sumPending = 0m;
        var rowIdx = 0;

        foreach (var n in notes.OrderBy(n => n.Id))
        {
            var custLines = WrapTextLines(ctx.G, n.Buyer ?? "", cCustW - 6, rowFont);
            if (custLines.Count == 0) custLines = [""];
            var lineH = 10.6;
            var rowH = Math.Max(19.0, custLines.Count * lineH + 7.0);

            // Prevent individual rows from splitting across pages; repeat header on new page
            ctx.EnsureSpace(rowH + 2, DrawRegHeader);

            if (rowIdx % 2 == 1)
                ctx.G.DrawRectangle(altRowBg, ctx.Left, ctx.Y, ctx.Width, rowH);

            var status = n.EffectiveStatus;
            var dnValue = n.EffectiveDebitNoteValue;
            var bal = n.OutstandingInterestBalance;
            if (!n.IsCancelled) { sumTotal += dnValue; sumPending += bal; }

            var cellY = ctx.Y;
            ctx.G.DrawString(n.Number, rowBoldFont, Ink, new XRect(cDnX + 4, cellY, cDnW - 6, rowH), XStringFormats.CenterLeft);
            ctx.G.DrawString(ToPdfDateStr(n.Date), rowFont, Ink, new XRect(cIssueX + 2, cellY, cIssueW - 4, rowH), XStringFormats.CenterLeft);
            ctx.G.DrawString(ToPdfDateStr(n.EffectiveCalculatedThrough), rowFont, Muted, new XRect(cCalcX + 2, cellY, cCalcW - 4, rowH), XStringFormats.CenterLeft);

            // Multiline wrapped customer name — ZERO truncation / ellipses!
            var custBlockH = custLines.Count * lineH;
            var custStartY = cellY + (rowH - custBlockH) / 2.0;
            for (var li = 0; li < custLines.Count; li++)
                ctx.G.DrawString(custLines[li], rowFont, Ink, new XRect(cCustX + 3, custStartY + li * lineH, cCustW - 6, lineH), XStringFormats.TopLeft);

            ctx.G.DrawString(status, rowFont, Ink, new XRect(cStatX + 2, cellY, cStatW - 4, rowH), XStringFormats.Center);
            ctx.G.DrawString(FormatMoneyPlain(dnValue), rowFont, Ink, new XRect(cValX, cellY, cValW - 4, rowH), XStringFormats.CenterRight);
            ctx.G.DrawString(FormatMoneyPlain(bal), rowBoldFont, Ink, new XRect(cBalX, cellY, cBalW - 4, rowH), XStringFormats.CenterRight);

            ctx.Y += rowH;
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            rowIdx++;
        }

        // Totals summary row
        ctx.EnsureSpace(42, DrawRegHeader);
        ctx.Y += 8;
        var sumRect = new XRect(ctx.Left, ctx.Y, ctx.Width, 28);
        ctx.G.DrawRectangle(LightRule, SubtleBg, sumRect);
        ctx.G.DrawString($"Active Notes: {notes.Count(n => !n.IsCancelled)}   |   Cancelled: {notes.Count(n => n.IsCancelled)}", rowBoldFont, Ink, new XRect(ctx.Left + 8, ctx.Y, cCustX + cCustW - ctx.Left, 28), XStringFormats.CenterLeft);
        ctx.G.DrawString(FormatMoneyPlain(sumTotal), rowBoldFont, Ink, new XRect(cValX, ctx.Y, cValW - 4, 28), XStringFormats.CenterRight);
        ctx.G.DrawString(FormatMoneyPlain(sumPending), rowBoldFont, Ink, new XRect(cBalX, ctx.Y, cBalW - 4, 28), XStringFormats.CenterRight);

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
        var defBot = isA5 ? 18.0 : 25.0;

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

    private static void DrawDebitNotePartyHeader(PageContext ctx, Dictionary<string, string> f, CompanyData company)
    {
        var t = ctx.T;
        var col1X = ctx.Left + ctx.Width * 0.54;
        var col2X = ctx.Left + ctx.Width * 0.78;
        var leftW = col1X - ctx.Left - 14;
        var leftY = ctx.Y;
        var rightY = ctx.Y;

        ctx.G.DrawString("BILLED TO", t.LabelSmall, Muted, ctx.Left, leftY + t.LabelSmall.Size);
        leftY += t.LabelSmall.Size + 5;
        leftY = DrawWrapped(ctx.G, F(f, "buyer"), ctx.Left, leftY, leftW, t.CustomerName, t.BodyLineH + 1, DesignCNavyBrush);
        if (F(f, "buyerAddress").Length > 0)
            leftY = DrawWrapped(ctx.G, F(f, "buyerAddress"), ctx.Left, leftY, leftW, t.Body, t.BodyLineH);
        if (F(f, "buyerCityState").Length > 0)
            leftY = DrawWrapped(ctx.G, F(f, "buyerCityState"), ctx.Left, leftY, leftW, t.Body, t.BodyLineH);
        if (F(f, "buyerGST").Length > 0)
            leftY = DrawWrapped(ctx.G, "GSTIN: " + F(f, "buyerGST"), ctx.Left, leftY, leftW, t.Body, t.BodyLineH);

        var issueDate = DateOnly.TryParseExact(F(f, "noteDate"), ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsedIssue)
            ? parsedIssue : DateOnly.FromDateTime(DateTime.Now);

        ctx.G.DrawString("DEBIT NOTE NO.", t.LabelSmall, Muted, col1X, rightY + t.LabelSmall.Size);
        ctx.G.DrawString("DEBIT NOTE DATE", t.LabelSmall, Muted, new XRect(col2X, rightY + 1, ctx.Right - col2X, t.LabelSmall.Size + 4), XStringFormats.TopRight);
        rightY += t.LabelSmall.Size + 5;

        var noteValFont = SafeFont("IBM Plex Sans", t.IsCompact ? 9.8 : 11.5, XFontStyleEx.Bold);
        ctx.G.DrawString(F(f, "noteNo"), noteValFont, DesignCNavyBrush, col1X, rightY + noteValFont.Size);
        ctx.G.DrawString(Format.PdfDate(issueDate), noteValFont, DesignCNavyBrush, new XRect(col2X, rightY + 1, ctx.Right - col2X, noteValFont.Size + 4), XStringFormats.TopRight);
        rightY += noteValFont.Size + 6;

        if (F(f, "placeOfSupply").Length > 0)
        {
            ctx.G.DrawString("Place of Supply: " + F(f, "placeOfSupply"), t.SubText, Ink, col1X, rightY + t.SubText.Size);
            rightY += t.SubLineH;
        }
        if (!string.IsNullOrWhiteSpace(company.HsnCode))
        {
            ctx.G.DrawString("HSN / SAC: " + company.HsnCode.Trim(), t.SubText, Ink, col1X, rightY + t.SubText.Size);
            rightY += t.SubLineH;
        }
        if (F(f, "irn").Length > 0)
        {
            ctx.G.DrawString("IRN: " + Truncate(F(f, "irn"), 32), t.SubText, Muted, col1X, rightY + t.SubText.Size);
            rightY += t.SubLineH;
        }

        var blockBottom = Math.Max(leftY, rightY) + 6;
        ctx.G.DrawLine(LightRule, ctx.Left, blockBottom, ctx.Right, blockBottom);
        ctx.Y = blockBottom + t.SectionGap;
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
        if (TryRenderCustomDebitNote(pdf, note, result, company, copyLabel, kind, layout, unpaidPreviousNotes))
            return;

        var title = kind == DocumentKind.CalculationStatement ? "INTEREST CALCULATION STATEMENT" : "INTEREST DEBIT NOTE";
        var ctx = CreateContext(pdf, company, title, copyLabel, layout);
        var f = note.Fields;
        var isMulti = F(f, "mode") == "multi";

        if (kind == DocumentKind.CalculationStatement)
        {
            ctx.NewPage(drawHeader: true);
            RenderCalculationStatementBody(ctx, result, company, f, isMulti, unpaidPreviousNotes);
            return;
        }

        // Repeat BILLED TO, DEBIT NOTE NO., and DEBIT NOTE DATE on every A4 page (1, 2, 3, 4, ...)
        var t = ctx.T;
        if (!t.IsCompact)
            ctx.DrawContinuationHeader = c => DrawDebitNotePartyHeader(c, f, company);
        ctx.NewPage(drawHeader: true);
        if (t.IsCompact)
            DrawDebitNotePartyHeader(ctx, f, company);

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

        if (ctx.Y > ctx.Bottom - (t.IsCompact ? 0.82 : 1.0) * 54.0 - 4.0)
            ctx.NewPage(drawHeader: true);
        DrawSignatoryBlock(ctx, showAck: company.IncludeCustomerAcknowledgement);

        StampFooters(ctx, kind);
        ctx.G.Dispose();
    }

    private static void DrawSimpleSingleInvoiceSection(PageContext ctx, CalculationResult result, Dictionary<string, string> f)
    {
        var g = ctx.G;
        var t = ctx.T;
        var s = ctx.Width / 539.28;

        var cutoffPhrase = result.PrincipalDue <= 0m
            ? $"Interest on overdue payments through {Format.PdfDate(result.CalculatedUpTo)}"
            : $"Interest on overdue balances through {Format.PdfDate(result.CalculatedUpTo)}";

        g.DrawString("Invoice details", t.Section, DesignCNavyBrush, ctx.Left, ctx.Y + t.Section.Size);
        g.DrawString(cutoffPhrase, t.SubText, Muted, new XRect(ctx.Left + 140 * s, ctx.Y + 2, ctx.Width - 140 * s, 16), XStringFormats.TopRight);
        ctx.Y += t.Section.Size + 6;
        g.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        ctx.Y += 8;

        var colGap = t.IsCompact ? 16.0 : 28.0;
        var colW = (ctx.Width - colGap) / 2.0;
        var leftX = ctx.Left;
        var rightX = ctx.Left + colW + colGap;
        var rowStep = t.IsCompact ? 15.0 : 19.0;

        var invNumbers = result.Bills.Count > 0
            ? string.Join(", ", result.Bills.Select(b => b.Number.Trim()).Where(n => n.Length > 0))
            : F(f, "invoice");
        var isPluralInv = result.Bills.Count > 1 || invNumbers.Contains(',');
        var invLabel = isPluralInv ? "Invoice nos." : "Invoice no.";

        void DrawPair(double x, string label, string value)
        {
            g.DrawString(label, t.BodyBold, Muted, x, ctx.Y + t.Body.Size);
            g.DrawString(value, t.Body, Ink, new XRect(x + colW * 0.45, ctx.Y + 1, colW * 0.55, rowStep), XStringFormats.TopRight);
        }

        var invValW = colW * 0.55;
        var invLines = WrapTextLines(g, invNumbers, invValW, t.Body);
        var firstRowH = Math.Max(rowStep, invLines.Count * t.BodyLineH + 3.0);

        g.DrawString(invLabel, t.BodyBold, Muted, leftX, ctx.Y + t.Body.Size);
        for (var li = 0; li < invLines.Count; li++)
            g.DrawString(invLines[li], t.Body, Ink, new XRect(leftX + colW * 0.45, ctx.Y + 1 + li * t.BodyLineH, invValW, t.BodyLineH), XStringFormats.TopRight);
        DrawPair(rightX, "Invoice amount", Format.Money(result.Gross));
        ctx.Y += firstRowH;

        DrawPair(leftX, "Invoice date", ToPdfDateStr(F(f, "bill")));
        DrawPair(rightX, "Credit period", $"{result.GraceDays} days");
        ctx.Y += rowStep;

        DrawPair(leftX, "Due date", Format.PdfDate(result.DueDate));
        DrawPair(rightX, "Interest rate", $"{result.AnnualRatePercent:0.##}% p.a.");
        ctx.Y += rowStep + t.SectionGap;

        var paymentRows = result.Rows.Where(r => r.Payment > 0m).ToList();
        ctx.EnsureSpace(54);
        g.DrawString("Payment history", t.Section, DesignCNavyBrush, ctx.Left, ctx.Y + t.Section.Size);
        var totLbl = "Total received  ";
        var totVal = Format.Money(result.TotalPayments);
        var valW = g.MeasureString(totVal, t.BodyBold).Width;
        g.DrawString(totVal, t.BodyBold, DesignCNavyBrush, new XRect(ctx.Right - valW - 2, ctx.Y + 1, valW + 2, 16), XStringFormats.TopRight);
        g.DrawString(totLbl, t.SubText, Muted, new XRect(ctx.Left + 140 * s, ctx.Y + 2, ctx.Width - 140 * s - valW - 4, 16), XStringFormats.TopRight);
        ctx.Y += t.Section.Size + 6;

        if (paymentRows.Count == 0)
        {
            g.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            ctx.Y += 6;
            g.DrawString("No payments received against this invoice.", t.Body, Muted, ctx.Left, ctx.Y + t.Body.Size);
            ctx.Y += t.BodyLineH + t.SectionGap;
            return;
        }

        var payBillDate = DateOnly.TryParseExact(F(f, "bill"), ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var pbd)
            ? pbd : result.DueDate.AddDays(-result.GraceDays);

        void DrawSimplePayHeader()
        {
            ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y + t.TableHeadH, ctx.Right, ctx.Y + t.TableHeadH);
            var hPad = (t.TableHeadH - t.TableHead.Size) * 0.45;
            ctx.G.DrawString("Payment date", t.TableHead, Ink, ctx.Left + 8, ctx.Y + hPad + t.TableHead.Size * 0.88);
            ctx.G.DrawString("Cleared in", t.TableHead, Ink, new XRect(ctx.Left + 130 * s, ctx.Y + hPad, 70 * s, t.TableHeadH), XStringFormats.TopRight);
            ctx.G.DrawString("Amount received (₹)", t.TableHead, Ink, new XRect(ctx.Left + 210 * s, ctx.Y + hPad, 145 * s, t.TableHeadH), XStringFormats.TopRight);
            ctx.G.DrawString("Principal remaining (₹)", t.TableHead, Ink, new XRect(ctx.Left + 365 * s, ctx.Y + hPad, ctx.Width - 373 * s, t.TableHeadH), XStringFormats.TopRight);
            ctx.Y += t.TableHeadH;
        }

        DrawSimplePayHeader();
        var hadPriorPart = false;
        for (var i = 0; i < paymentRows.Count; i++)
        {
            var pr = paymentRows[i];
            var isLast = i == paymentRows.Count - 1;
            var clearDays = Math.Max(0, pr.To.DayNumber - payBillDate.DayNumber);
            var payTag = GetPaymentStatusTag(pr.Closing, hadPriorPart);
            if (pr.Closing > 0m) hadPriorPart = true;
            ctx.EnsureSpace(t.TableRowH + 4, DrawSimplePayHeader);
            var rPad = (t.TableRowH - t.Table.Size) * 0.45;
            ctx.G.DrawString($"{Format.PdfDate(pr.To)} ({payTag})", t.Table, Ink, ctx.Left + 8, ctx.Y + rPad + t.Table.Size * 0.88);
            ctx.G.DrawString($"{clearDays} days", t.Table, Muted, new XRect(ctx.Left + 130 * s, ctx.Y + rPad, 70 * s, t.TableRowH), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(pr.Payment), t.Table, Ink, new XRect(ctx.Left + 210 * s, ctx.Y + rPad, 145 * s, t.TableRowH), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(pr.Closing), isLast ? t.TableBold : t.Table, Ink, new XRect(ctx.Left + 365 * s, ctx.Y + rPad, ctx.Width - 373 * s, t.TableRowH), XStringFormats.TopRight);
            ctx.Y += t.TableRowH;
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        }
        ctx.Y += t.SectionGap + 4;
    }

    internal static string GetPaymentStatusTag(decimal closing, bool hadPriorPart) =>
        closing > 0m ? "Part" : (hadPriorPart ? "Cleared" : "Full");

    private static void DrawSimpleMultiInvoiceSection(PageContext ctx, CalculationResult result)
    {
        var t = ctx.T;
        var s = ctx.Width / 539.28;
        var cutoffPrefix = result.PrincipalDue <= 0m
            ? $"Interest on overdue payments through {Format.PdfDate(result.CalculatedUpTo)} "
            : $"Interest on overdue balances through {Format.PdfDate(result.CalculatedUpTo)} ";
        var cutoffSuffix = $"({result.GraceDays} days | {result.AnnualRatePercent:0.##}% p.a.)";

        ctx.G.DrawString("Invoice details", t.Section, DesignCNavyBrush, ctx.Left, ctx.Y + t.Section.Size);
        var sufW = ctx.G.MeasureString(cutoffSuffix, t.SubBold).Width;
        ctx.G.DrawString(cutoffSuffix, t.SubBold, Ink, new XRect(ctx.Right - sufW - 2, ctx.Y + 2, sufW + 2, 16), XStringFormats.TopRight);
        ctx.G.DrawString(cutoffPrefix, t.SubText, Muted, new XRect(ctx.Left + 110 * s, ctx.Y + 2, ctx.Width - 110 * s - sufW - 2, 16), XStringFormats.TopRight);
        ctx.Y += t.Section.Size + 6;
        ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        ctx.Y += 6;

        if (result.Bills.Count > 0)
        {
            var invNums = string.Join(", ", result.Bills.Select(b => b.Number.Trim()).Where(n => n.Length > 0));
            var invLbl = result.Bills.Count > 1 ? "Invoice nos. " : "Invoice no. ";
            var lblW = ctx.G.MeasureString(invLbl, t.BodyBold).Width;
            var firstW = Math.Max(60.0, ctx.Width - lblW);
            var lines = WrapTextLines(ctx.G, invNums, firstW, t.Body);
            ctx.EnsureSpace(t.BodyLineH + 4);
            ctx.G.DrawString(invLbl, t.BodyBold, Muted, ctx.Left, ctx.Y + t.Body.Size);
            for (var li = 0; li < lines.Count; li++)
            {
                if (li > 0 && ctx.Y + t.BodyLineH > ctx.Bottom)
                    ctx.NewPage(drawHeader: true);
                ctx.G.DrawString(lines[li], t.Body, Ink, ctx.Left + lblW, ctx.Y + t.Body.Size);
                ctx.Y += t.BodyLineH;
            }
            ctx.Y += 4;
        }

        void DrawSimpleBillHeader()
        {
            ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y + t.TableHeadH, ctx.Right, ctx.Y + t.TableHeadH);
            var hPad = (t.TableHeadH - t.TableHead.Size) * 0.45;
            ctx.G.DrawString("Inv. no.", t.TableHead, Ink, ctx.Left + 5, ctx.Y + hPad + t.TableHead.Size * 0.88);
            ctx.G.DrawString("Inv. date", t.TableHead, Ink, ctx.Left + 62 * s, ctx.Y + hPad + t.TableHead.Size * 0.88);
            ctx.G.DrawString("Due date", t.TableHead, Ink, ctx.Left + 132 * s, ctx.Y + hPad + t.TableHead.Size * 0.88);
            ctx.G.DrawString("Invoice amt", t.TableHead, Ink, new XRect(ctx.Left + 202 * s, ctx.Y + hPad, 80 * s, t.TableHeadH), XStringFormats.TopRight);
            ctx.G.DrawString("Payments", t.TableHead, Ink, new XRect(ctx.Left + 286 * s, ctx.Y + hPad, 80 * s, t.TableHeadH), XStringFormats.TopRight);
            ctx.G.DrawString("Outstanding", t.TableHead, Ink, new XRect(ctx.Left + 370 * s, ctx.Y + hPad, 82 * s, t.TableHeadH), XStringFormats.TopRight);
            ctx.G.DrawString("Interest (₹)", t.TableHead, Ink, new XRect(ctx.Left + 456 * s, ctx.Y + hPad, ctx.Width - 460 * s, t.TableHeadH), XStringFormats.TopRight);
            ctx.Y += t.TableHeadH;
        }

        DrawSimpleBillHeader();
        foreach (var bill in result.Bills)
        {
            ctx.EnsureSpace(t.TableRowH + 4, DrawSimpleBillHeader);
            var allocated = Math.Max(0m, bill.Amount - bill.PrincipalDue);
            var rPad = (t.TableRowH - t.Table.Size) * 0.45;
            ctx.G.DrawString(Truncate(bill.Number, 10), t.Table, Ink, ctx.Left + 5, ctx.Y + rPad + t.Table.Size * 0.88);
            ctx.G.DrawString(Format.PdfDate(bill.Date), t.Table, Ink, ctx.Left + 62 * s, ctx.Y + rPad + t.Table.Size * 0.88);
            ctx.G.DrawString(Format.PdfDate(bill.Due), t.Table, Ink, ctx.Left + 132 * s, ctx.Y + rPad + t.Table.Size * 0.88);
            ctx.G.DrawString(FormatMoneyPlain(bill.Amount), t.Table, Ink, new XRect(ctx.Left + 202 * s, ctx.Y + rPad, 80 * s, t.TableRowH), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(allocated), t.Table, Ink, new XRect(ctx.Left + 286 * s, ctx.Y + rPad, 80 * s, t.TableRowH), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(bill.PrincipalDue), t.Table, Ink, new XRect(ctx.Left + 370 * s, ctx.Y + rPad, 82 * s, t.TableRowH), XStringFormats.TopRight);
            ctx.G.DrawString(FormatMoneyPlain(bill.Interest), t.Table, Ink, new XRect(ctx.Left + 456 * s, ctx.Y + rPad, ctx.Width - 460 * s, t.TableRowH), XStringFormats.TopRight);
            ctx.Y += t.TableRowH;
            ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        }

        ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
        var tPad = (t.TableHeadH - t.TableHead.Size) * 0.45;
        ctx.G.DrawString("Total", t.TableHead, Ink, ctx.Left + 5, ctx.Y + tPad + t.TableHead.Size * 0.88);
        ctx.G.DrawString(FormatMoneyPlain(result.Gross), t.TableBold, Ink, new XRect(ctx.Left + 202 * s, ctx.Y + tPad, 80 * s, t.TableHeadH), XStringFormats.TopRight);
        ctx.G.DrawString(FormatMoneyPlain(Math.Max(0m, result.Gross - result.PrincipalDue)), t.TableBold, Ink, new XRect(ctx.Left + 286 * s, ctx.Y + tPad, 80 * s, t.TableHeadH), XStringFormats.TopRight);
        ctx.G.DrawString(FormatMoneyPlain(result.PrincipalDue), t.TableBold, Ink, new XRect(ctx.Left + 370 * s, ctx.Y + tPad, 82 * s, t.TableHeadH), XStringFormats.TopRight);
        ctx.G.DrawString(FormatMoneyPlain(result.InterestBeforeGst), t.TableBold, Ink, new XRect(ctx.Left + 456 * s, ctx.Y + tPad, ctx.Width - 460 * s, t.TableHeadH), XStringFormats.TopRight);
        ctx.Y += t.TableHeadH + t.SectionGap;

        var paymentRows = result.Rows.Where(r => r.Payment > 0m).ToList();
        if (paymentRows.Count > 0)
        {
            ctx.EnsureSpace(54);
            ctx.G.DrawString("Payment history", t.Section, DesignCNavyBrush, ctx.Left, ctx.Y + t.Section.Size);
            var totVal = Format.Money(result.TotalPayments);
            var valW = ctx.G.MeasureString(totVal, t.BodyBold).Width;
            ctx.G.DrawString(totVal, t.BodyBold, DesignCNavyBrush, new XRect(ctx.Right - valW - 2, ctx.Y + 1, valW + 2, 16), XStringFormats.TopRight);
            ctx.G.DrawString("Total received  ", t.SubText, Muted, new XRect(ctx.Left + 140 * s, ctx.Y + 2, ctx.Width - 140 * s - valW - 4, 16), XStringFormats.TopRight);
            ctx.Y += t.Section.Size + 6;

            void DrawSimpleMultiPayHeader()
            {
                ctx.G.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, t.TableHeadH);
                ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
                ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y + t.TableHeadH, ctx.Right, ctx.Y + t.TableHeadH);
                var hPad = (t.TableHeadH - t.TableHead.Size) * 0.45;
                ctx.G.DrawString("Payment date", t.TableHead, Ink, ctx.Left + 8, ctx.Y + hPad + t.TableHead.Size * 0.88);
                ctx.G.DrawString("Invoice adjusted", t.TableHead, Ink, ctx.Left + 130 * s, ctx.Y + hPad + t.TableHead.Size * 0.88);
                ctx.G.DrawString("Cleared in", t.TableHead, Ink, new XRect(ctx.Left + 260 * s, ctx.Y + hPad, 80 * s, t.TableHeadH), XStringFormats.TopRight);
                ctx.G.DrawString("Amount received (₹)", t.TableHead, Ink, new XRect(ctx.Left + 350 * s, ctx.Y + hPad, ctx.Width - 358 * s, t.TableHeadH), XStringFormats.TopRight);
                ctx.Y += t.TableHeadH;
            }

            DrawSimpleMultiPayHeader();
            var billDateByNo = new Dictionary<string, DateOnly>(result.Bills.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var b in result.Bills)
                billDateByNo.TryAdd(b.Number.Trim(), b.Date);
            var priorPartBills = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pr in paymentRows)
            {
                var billKey = pr.Bill.Trim();
                var daysTxt = billDateByNo.TryGetValue(billKey, out var billDate) ? $"{Math.Max(0, pr.To.DayNumber - billDate.DayNumber)} days" : "-";
                var payTag = GetPaymentStatusTag(pr.Closing, priorPartBills.Contains(billKey));
                if (pr.Closing > 0m) priorPartBills.Add(billKey);
                var billLabel = string.IsNullOrEmpty(billKey) ? payTag : $"{billKey} ({payTag})";
                ctx.EnsureSpace(t.TableRowH + 4, DrawSimpleMultiPayHeader);
                var rPad = (t.TableRowH - t.Table.Size) * 0.45;
                ctx.G.DrawString(Format.PdfDate(pr.To), t.Table, Ink, ctx.Left + 8, ctx.Y + rPad + t.Table.Size * 0.88);
                ctx.G.DrawString(billLabel, t.Table, Ink, ctx.Left + 130 * s, ctx.Y + rPad + t.Table.Size * 0.88);
                ctx.G.DrawString(daysTxt, t.Table, Muted, new XRect(ctx.Left + 260 * s, ctx.Y + rPad, 80 * s, t.TableRowH), XStringFormats.TopRight);
                ctx.G.DrawString(FormatMoneyPlain(pr.Payment), t.Table, Ink, new XRect(ctx.Left + 350 * s, ctx.Y + rPad, ctx.Width - 358 * s, t.TableRowH), XStringFormats.TopRight);
                ctx.Y += t.TableRowH;
                ctx.G.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
            }
            ctx.Y += t.SectionGap + 4;
        }
    }

    private static void DrawSimpleFinancialSummary(PageContext ctx, CalculationResult result, decimal unpaidPreviousNotes)
    {
        var g = ctx.G;
        var t = ctx.T;
        var gap = t.IsCompact ? 14.0 : 22.0;
        var boxW = (ctx.Width - gap) / 2.0;
        var leftX = ctx.Left;
        var rightX = ctx.Left + boxW + gap;
        var startY = ctx.Y;

        var rowsA = new List<(string Label, string Value, bool BoldLbl, bool BoldVal, bool RuleAbove)>();
        var paymentRows = result.Rows.Where(r => r.Payment > 0m).ToList();
        var hasPeriodSplit = false;
        if (paymentRows.Count > 0 && result.InterestUpToLastPayment > 0m)
        {
            var lastPayDate = paymentRows.Max(r => r.To);
            rowsA.Add(($"Through last payment ({Format.PdfDate(lastPayDate)})", Format.Money(result.InterestUpToLastPayment), false, false, false));
            hasPeriodSplit = true;
            if (result.AdditionalInterestOnPrincipal > 0m)
            {
                var addRow = result.Rows.LastOrDefault(r => r.Payment == 0m && r.Interest > 0m);
                var addFrom = addRow is not null ? addRow.From : lastPayDate.AddDays(1);
                var addLabel = result.PrincipalDue > 0m
                    ? $"{Format.PdfDate(addFrom)} to {Format.PdfDate(result.CalculatedUpTo)}"
                    : $"Additional interest (to {Format.PdfDate(result.CalculatedUpTo)})";
                rowsA.Add((addLabel, Format.Money(result.AdditionalInterestOnPrincipal), false, false, false));
            }
        }
        else if (result.PrincipalDue > 0m && result.TotalPayments <= 0m && result.InterestBeforeGst > 0m)
        {
            var firstUnpaid = result.Rows.FirstOrDefault(r => r.Interest > 0m);
            var fromDt = firstUnpaid is not null ? firstUnpaid.From : result.DueDate.AddDays(1);
            rowsA.Add(($"{Format.PdfDate(fromDt)} to {Format.PdfDate(result.CalculatedUpTo)}", Format.Money(result.InterestBeforeGst), false, false, false));
            hasPeriodSplit = true;
        }

        rowsA.Add(("Interest before GST", Format.Money(result.InterestBeforeGst), false, false, hasPeriodSplit));

        if (result.PreviouslyChargedInterest > 0m)
        {
            rowsA.Add(("Less: Previously charged", "−" + Format.Money(result.PreviouslyChargedInterest), false, false, false));
            rowsA.Add(("Net taxable interest", Format.Money(Math.Max(0m, result.InterestBeforeGst - result.PreviouslyChargedInterest)), false, true, false));
        }

        if (result.TaxBreakdowns.Count > 1)
        {
            foreach (var tb in result.TaxBreakdowns.Where(tb => tb.TotalTax > 0m))
                rowsA.Add((tb.TaxTreatment == TaxTreatments.Igst ? $"IGST at {tb.IgstRate:0.##}%" : $"CGST + SGST at {tb.GstPercent:0.##}%", Format.Money(tb.TotalTax), false, false, false));
        }
        else if (result.TaxTreatment == TaxTreatments.Igst && result.IgstAmount > 0m)
        {
            rowsA.Add(($"IGST at {result.IgstRate:0.##}%", Format.Money(result.IgstAmount), false, false, false));
        }
        else if (result.GstOnInterest > 0m)
        {
            rowsA.Add(($"CGST at {result.CgstRate:0.##}%", Format.Money(result.CgstAmount), false, false, false));
            rowsA.Add(($"SGST at {result.SgstRate:0.##}%", Format.Money(result.SgstAmount), false, false, false));
        }

        if (result.InterestRoundOff != 0m)
            rowsA.Add(("Round-off adjustment", FormatSignedMoney(result.InterestRoundOff), false, false, false));

        var dnLabel = result.GstOnInterest > 0m ? "Debit note including GST" : "Debit note value";
        rowsA.Add((dnLabel, Format.Money(result.InterestIncludingGst), true, true, true));

        var totalPayable = result.PrincipalDue + unpaidPreviousNotes + result.InterestDue;
        var rowsB = new List<(string Label, string Value, bool BoldLbl, bool BoldVal, bool RuleAbove)>
        {
            ("Invoice amount", Format.Money(result.Gross), false, false, false)
        };
        if (result.TotalPayments > 0m)
            rowsB.Add(("Payments received", "−" + Format.Money(result.TotalPayments), false, false, false));
        rowsB.Add(("Outstanding principal", Format.Money(result.PrincipalDue), false, true, result.TotalPayments > 0m));
        if (unpaidPreviousNotes > 0m)
            rowsB.Add(("Prev. unpaid debit notes", "+" + Format.Money(unpaidPreviousNotes), false, false, false));
        rowsB.Add((dnLabel, "+" + Format.Money(result.InterestDue), false, false, false));
        if (result.InterestReceived > 0m)
            rowsB.Add(("Less: Interest paid / credit", "−" + Format.Money(result.InterestReceived), false, false, false));
        if (result.ExcessCredit > 0m)
            rowsB.Add(("Excess credit balance", Format.Money(result.ExcessCredit), false, false, false));

        g.DrawString("Interest breakdown", t.Section, DesignCNavyBrush, leftX, startY + t.Section.Size);
        g.DrawString("Balance summary", t.Section, DesignCNavyBrush, rightX, startY + t.Section.Size);
        var headLineY = startY + t.Section.Size + 6;
        g.DrawLine(LightRule, leftX, headLineY, leftX + boxW, headLineY);
        g.DrawLine(LightRule, rightX, headLineY, rightX + boxW, headLineY);

        var ay = headLineY + 7;
        foreach (var (lbl, val, bLbl, bVal, ruleAbove) in rowsA)
        {
            if (ruleAbove)
            {
                g.DrawLine(LightRule, leftX, ay - 2, leftX + boxW, ay - 2);
                ay += 4;
            }
            var lf = bLbl ? t.BodyBold : t.Body;
            var vf = bVal ? (lbl == dnLabel ? t.DnValue : t.BodyBold) : t.Body;
            g.DrawString(lbl, lf, bLbl ? DesignCNavyBrush : Ink, leftX, ay + lf.Size);
            g.DrawString(val, vf, bLbl ? DesignCNavyBrush : Ink, new XRect(leftX + boxW * 0.42, ay + 1, boxW * 0.58, t.SummaryRowH), XStringFormats.TopRight);
            ay += t.SummaryRowH;
        }
        ay += 3;
        ay = DrawWrapped(g, NumberToWords.Rupees(result.InterestIncludingGst), leftX, ay, boxW, t.SubText, t.SubLineH, Muted);

        var by = headLineY + 7;
        foreach (var (lbl, val, bLbl, bVal, ruleAbove) in rowsB)
        {
            if (ruleAbove)
            {
                g.DrawLine(LightRule, rightX, by - 2, rightX + boxW, by - 2);
                by += 4;
            }
            var lf = bLbl ? t.BodyBold : t.Body;
            var vf = bVal ? t.BodyBold : t.Body;
            g.DrawString(lbl, lf, Ink, rightX, by + lf.Size);
            g.DrawString(val, vf, Ink, new XRect(rightX + boxW * 0.42, by + 1, boxW * 0.58, t.SummaryRowH), XStringFormats.TopRight);
            by += t.SummaryRowH;
        }

        by += 6;
        var payPadH = t.IsCompact ? 8.0 : 10.0;
        var payPadV = t.IsCompact ? 5.0 : 6.0;
        var payBoxH = t.IsCompact ? 30.0 : 38.0;
        var totalStr = Format.Money(totalPayable);
        var lblW = g.MeasureString("TOTAL AMOUNT PAYABLE", t.LabelSmall).Width;
        var valW = g.MeasureString(totalStr, t.TotalPayable).Width;
        var payBoxW = Math.Min(boxW, Math.Max(lblW, valW) + payPadH * 2.0 + 4.0);
        var payBoxX = rightX + boxW - payBoxW;
        g.DrawRectangle(DesignCStripBrush, payBoxX, by, payBoxW, payBoxH);
        g.DrawLine(DesignCNavyRule, payBoxX, by, payBoxX + payBoxW, by);
        g.DrawString("TOTAL AMOUNT PAYABLE", t.LabelSmall, DesignCNavyBrush, new XRect(payBoxX + payPadH, by + payPadV, payBoxW - payPadH * 2, 11), XStringFormats.TopRight);
        g.DrawString(totalStr, t.TotalPayable, DesignCNavyBrush, new XRect(payBoxX + payPadH, by + payPadV + (t.IsCompact ? 9 : 11), payBoxW - payPadH * 2, payBoxH - payPadV), XStringFormats.TopRight);
        by += payBoxH;

        ctx.Y = Math.Max(ay, by) + t.SectionGap + 4;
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
        var bankHeadH = t.IsCompact ? 18.5 : 19.0;
        var rowH = (t.IsCompact ? 16.5 : 17.5) + 2.0;
        var boxH = bankHeadH + accounts.Count * rowH + 4.0;
        var sigBlockH = (t.IsCompact ? 0.82 : 1.0) * 54.0;
        var gapAboveSig = t.IsCompact ? 8.0 : 12.0;
        if (ctx.Y + boxH + gapAboveSig > ctx.Bottom - sigBlockH)
            ctx.NewPage(drawHeader: true);

        var g = ctx.G;
        g.DrawRectangle(TableHeadBg, ctx.Left, ctx.Y, ctx.Width, bankHeadH);
        g.DrawLine(LightRule, ctx.Left, ctx.Y, ctx.Right, ctx.Y);
        g.DrawLine(LightRule, ctx.Left, ctx.Y + bankHeadH, ctx.Right, ctx.Y + bankHeadH);
        g.DrawString("BANK DETAILS", t.BankHead, Ink, ctx.Left + 8, ctx.Y + (t.IsCompact ? 13 : 15));

        var ry = ctx.Y + bankHeadH + 2.0;
        var logoSz = t.IsCompact ? 11.0 : 13.0;
        var textOffsetY = t.IsCompact ? 13.0 : 14.5;

        for (var ai = 0; ai < accounts.Count; ai++)
        {
            var b = accounts[ai];
            if (!string.IsNullOrWhiteSpace(b.BankName))
            {
                DrawBankLogo(g, b.BankName, ctx.Left + 8, ry + (rowH - logoSz) / 2.0, logoSz);
            }

            g.DrawString(Truncate(b.BankName, 22), t.BankBody, Ink, ctx.Left + 8 + logoSz + 6, ry + textOffsetY);

            if (!string.IsNullOrWhiteSpace(b.AccountNumber))
                g.DrawString($"A/C: {b.AccountNumber}", t.BankBody, Ink, ctx.Left + 175 * s, ry + textOffsetY);
            if (!string.IsNullOrWhiteSpace(b.IfscCode))
                g.DrawString($"IFSC: {b.IfscCode}", t.BankBody, Ink, ctx.Left + 348 * s, ry + textOffsetY);
            if (!string.IsNullOrWhiteSpace(b.Branch))
                g.DrawString(Truncate(b.Branch, 12), t.BankBody, Muted, new XRect(ctx.Left + 455 * s, ry + 4, ctx.Width - 463 * s, 16), XStringFormats.TopRight);

            ry += rowH;
            if (ai < accounts.Count - 1 && !string.Equals(accounts[ai].BankName?.Trim(), accounts[ai + 1].BankName?.Trim(), StringComparison.OrdinalIgnoreCase))
                g.DrawLine(LightRule, ctx.Left, ry, ctx.Right, ry);
        }

        g.DrawLine(LightRule, ctx.Left, ctx.Y + boxH, ctx.Right, ctx.Y + boxH);
        ctx.Y += boxH + Math.Min(t.SectionGap, gapAboveSig);
    }

    private static void DrawBankLogo(XGraphics g, string bankName, double x, double y, double size)
    {
        if (TryDrawVectorBankLogo(g, bankName, x, y, size))
            return;

        try
        {
            var logoBytes = IndianBanks.CreateLogoPngBytes(bankName, 256);
            using var ms = new MemoryStream(logoBytes);
            using var logoImg = XImage.FromStream(ms);
            var sc = Math.Min(size / logoImg.PixelWidth, size / logoImg.PixelHeight);
            var lw = logoImg.PixelWidth * sc;
            var lh = logoImg.PixelHeight * sc;
            g.DrawImage(logoImg, x + (size - lw) / 2.0, y + (size - lh) / 2.0, lw, lh);
        }
        catch { }
    }

    private static bool TryDrawVectorBankLogo(XGraphics g, string bankName, double x, double y, double size)
    {
        var n = (bankName ?? "").Trim();
        var code = n.Contains("HDFC", StringComparison.OrdinalIgnoreCase) ? "HDFC"
            : (n.Contains("State Bank of India", StringComparison.OrdinalIgnoreCase) || string.Equals(n, "SBI", StringComparison.OrdinalIgnoreCase)) ? "SBI"
            : n.Contains("Axis Bank", StringComparison.OrdinalIgnoreCase) ? "AXIS"
            : n.Contains("Deutsche Bank", StringComparison.OrdinalIgnoreCase) ? "DB"
            : n.Contains("IDBI", StringComparison.OrdinalIgnoreCase) ? "IDBI"
            : "";
        var white = XBrushes.White;

        switch (code)
        {
            case "HDFC":
            {
                var red = new XSolidBrush(XColor.FromArgb(237, 35, 42));
                var blue = new XSolidBrush(XColor.FromArgb(0, 76, 143));
                g.DrawRectangle(red, x, y, size, size);
                var gap = size * 0.145;
                g.DrawRectangle(white, x + (size - gap) / 2.0, y, gap, size);
                g.DrawRectangle(white, x, y + (size - gap) / 2.0, size, gap);
                var inner = size * 0.56;
                g.DrawRectangle(white, x + (size - inner) / 2.0, y + (size - inner) / 2.0, inner, inner);
                var core = size * 0.285;
                g.DrawRectangle(blue, x + (size - core) / 2.0, y + (size - core) / 2.0, core, core);
                return true;
            }
            case "SBI":
            {
                var sbiBlue = new XSolidBrush(XColor.FromArgb(0, 181, 239));
                g.DrawEllipse(sbiBlue, x, y, size, size);
                var hole = size * 0.28;
                g.DrawEllipse(white, x + (size - hole) / 2.0, y + (size - hole) / 2.0, hole, hole);
                var slotW = size * 0.10;
                g.DrawRectangle(white, x + (size - slotW) / 2.0, y + size * 0.50, slotW, size * 0.50);
                return true;
            }
            case "AXIS":
            {
                var maroon = new XSolidBrush(XColor.FromArgb(151, 20, 77));
                var s = size;
                // Left diagonal leg
                g.DrawPolygon(maroon,
                [
                    new XPoint(x + s * 0.04, y + s * 0.90),
                    new XPoint(x + s * 0.29, y + s * 0.90),
                    new XPoint(x + s * 0.62, y + s * 0.30),
                    new XPoint(x + s * 0.49, y + s * 0.08)
                ], XFillMode.Winding);
                // Right bottom foot
                g.DrawPolygon(maroon,
                [
                    new XPoint(x + s * 0.62, y + s * 0.90),
                    new XPoint(x + s * 0.96, y + s * 0.90),
                    new XPoint(x + s * 0.78, y + s * 0.58),
                    new XPoint(x + s * 0.50, y + s * 0.58)
                ], XFillMode.Winding);
                return true;
            }
            case "DB":
            {
                var dbBlue = new XSolidBrush(XColor.FromArgb(0, 24, 168));
                var pen = new XPen(XColor.FromArgb(0, 24, 168), size * 0.14);
                var pad = size * 0.09;
                g.DrawRectangle(pen, x + pad, y + pad, size - pad * 2, size - pad * 2);
                g.DrawPolygon(dbBlue,
                [
                    new XPoint(x + size * 0.24, y + size * 0.78),
                    new XPoint(x + size * 0.40, y + size * 0.78),
                    new XPoint(x + size * 0.76, y + size * 0.22),
                    new XPoint(x + size * 0.60, y + size * 0.22)
                ], XFillMode.Winding);
                return true;
            }
            case "IDBI":
            {
                var green = new XSolidBrush(XColor.FromArgb(0, 139, 93));
                var orange = new XSolidBrush(XColor.FromArgb(244, 121, 32));
                var r = size * 0.16;
                g.DrawRoundedRectangle(green, x, y, size, size, r, r);
                g.DrawPolygon(orange,
                [
                    new XPoint(x + size * 0.18, y + size * 0.72),
                    new XPoint(x + size * 0.46, y + size * 0.24),
                    new XPoint(x + size * 0.60, y + size * 0.24),
                    new XPoint(x + size * 0.32, y + size * 0.72)
                ], XFillMode.Winding);
                g.DrawPolygon(white,
                [
                    new XPoint(x + size * 0.46, y + size * 0.72),
                    new XPoint(x + size * 0.66, y + size * 0.38),
                    new XPoint(x + size * 0.80, y + size * 0.38),
                    new XPoint(x + size * 0.60, y + size * 0.72)
                ], XFillMode.Winding);
                return true;
            }
            default:
                return false;
        }
    }

    private static void DrawSignatoryBlock(PageContext ctx, bool showAck)
    {
        var g = ctx.G;
        var t = ctx.T;
        var s = t.IsCompact ? 0.82 : 1.0;
        var blockH = 54.0 * s;
        var sigY = ctx.Bottom - blockH;

        var forFont = SafeFont("IBM Plex Sans", 9.55 * s, XFontStyleEx.Bold);
        var authFont = SafeFont("IBM Plex Sans", 9.55 * s, XFontStyleEx.Bold);
        var forText = "For " + ctx.Company.Name;
        var authText = "Authorised Signatory";
        var textMaxW = Math.Max(g.MeasureString(forText, forFont).Width, g.MeasureString(authText, authFont).Width);
        var sigW = Math.Max(148.0 * s, Math.Min(ctx.Width * 0.44, textMaxW + 4.0 * s));
        var sigX = ctx.Right - sigW;
        var centerX = sigX + sigW / 2.0;

        g.DrawString(forText, forFont, DesignCNavyBrush, new XRect(sigX, sigY, sigW, 12 * s), XStringFormats.TopCenter);

        if (ctx.Company.PrintSignatureImage)
            DrawSignature(g, ctx.Company, sigY + 13.0 * s, centerX, s);

        var lineY = sigY + 40.0 * s;
        var sigPen = new XPen(XColor.FromArgb(148, 163, 184), 0.6);
        g.DrawLine(sigPen, sigX, lineY, ctx.Right, lineY);
        g.DrawString(authText, authFont, DesignCNavyBrush, new XRect(sigX, lineY + 3.0 * s, sigW, 12 * s), XStringFormats.TopCenter);
        ctx.Y = ctx.Bottom;
    }

    private static void DrawCompanyHeader(PageContext ctx)
    {
        if (ctx.Company.LetterheadMode) return;

        var g = ctx.G;
        var t = ctx.T;
        var c = ctx.Company;
        var s = t.IsCompact ? 0.80 : 1.0;

        var logoMaxH = 42.0 * s;
        var titleFont = SafeFont("IBM Plex Sans", 12.4 * s, XFontStyleEx.Bold);
        var copyFont = SafeFont("IBM Plex Sans", 9.3 * s, XFontStyleEx.Regular);
        var nameFont = SafeFont("IBM Plex Sans", 18.85 * s, XFontStyleEx.Bold);
        var addrFont = SafeFont("IBM Plex Sans", 10.4 * s, XFontStyleEx.Regular);

        var measuredTitleW = g.MeasureString(ctx.DocTitle, titleFont).Width;
        var measuredCopyW = g.MeasureString(ctx.CopyLabel, copyFont).Width;
        var sideW = Math.Clamp(Math.Ceiling(Math.Max(measuredTitleW, measuredCopyW)) + 2.0 * s, 110.0 * s, ctx.Width * 0.28);
        var gap = 6.0 * s;
        var centerX = ctx.Left + sideW + gap;
        var centerW = Math.Max(80.0, ctx.Width - 2.0 * (sideW + gap));
        var titleX = ctx.Right - sideW;

        var upperName = (c.Name ?? "").ToUpperInvariant();
        var addrText = (c.Address ?? "").Trim();

        byte[]? logoBytes = null;
        double logoW = 0, logoH = 0;
        if (!string.IsNullOrWhiteSpace(c.Logo))
        {
            try
            {
                var comma = c.Logo.IndexOf(',');
                logoBytes = Convert.FromBase64String(c.Logo[(comma + 1)..]);
                using var ms = new MemoryStream(logoBytes);
                using var img = XImage.FromStream(ms);
                if (img.PixelWidth > 0 && img.PixelHeight > 0)
                {
                    var scale = Math.Min(logoMaxH / img.PixelHeight, sideW / img.PixelWidth);
                    logoW = img.PixelWidth * scale;
                    logoH = img.PixelHeight * scale;
                }
            }
            catch { logoBytes = null; logoW = 0; logoH = 0; }
        }

        // Measure heights of all three sections to vertically centre relative to overall header height
        var nameLines = WrapTextLines(g, upperName, centerW, nameFont);
        var nameLineH = 22.0 * s;
        var addrLineH = 13.5 * s;
        var addrLines = string.IsNullOrWhiteSpace(addrText) ? [] : WrapTextLines(g, addrText, centerW, addrFont);
        var centerH = nameLines.Count * nameLineH + (addrLines.Count > 0 ? 2.5 * s + addrLines.Count * addrLineH : 0.0);

        var titleLineH = 15.0 * s;
        var copyLineH = 12.0 * s;
        var rightH = titleLineH + 3.0 * s + copyLineH;

        var headerH = Math.Max(logoMaxH, Math.Max(logoH, Math.Max(centerH, rightH)));
        var headerTop = ctx.Y;

        // 1. Left section — Company logo at left printable margin, vertically centred
        if (logoBytes is not null && logoW > 0 && logoH > 0)
        {
            try
            {
                using var ms = new MemoryStream(logoBytes);
                using var img = XImage.FromStream(ms);
                var logoY = headerTop + (headerH - logoH) / 2.0;
                g.DrawImage(img, ctx.Left, logoY, logoW, logoH);
            }
            catch { }
        }

        // 2. Centre section — Company name & address horizontally centred to entire printable width, vertically centred
        var cy = headerTop + (headerH - centerH) / 2.0;
        foreach (var nl in nameLines)
        {
            g.DrawString(nl, nameFont, DesignCNavyBrush, new XRect(centerX, cy, centerW, nameLineH), XStringFormats.TopCenter);
            cy += nameLineH;
        }
        if (addrLines.Count > 0)
        {
            cy += 2.5 * s;
            foreach (var al in addrLines)
            {
                g.DrawString(al, addrFont, Ink, new XRect(centerX, cy, centerW, addrLineH), XStringFormats.TopCenter);
                cy += addrLineH;
            }
        }

        // 3. Right section — Document title & copy label aligned with right printable margin, vertically centred
        var ry = headerTop + (headerH - rightH) / 2.0;
        g.DrawString(ctx.DocTitle, titleFont, DesignCNavyBrush, new XRect(titleX, ry, sideW, titleLineH), XStringFormats.TopCenter);
        g.DrawString(ctx.CopyLabel, copyFont, DesignCSlateBrush, new XRect(titleX, ry + titleLineH + 3.0 * s, sideW, copyLineH), XStringFormats.TopCenter);

        var stripY = headerTop + headerH + 8.0 * s;

        // Single 9.3 pt contact strip beneath logo & title
        var stripH = 19.0 * s;
        g.DrawLine(DesignCFineRule, ctx.Left, stripY, ctx.Right, stripY);
        DrawDesignCContactRow(g, c, ctx.Left, stripY, ctx.Width, stripH, 9.3 * s);
        g.DrawLine(DesignCNavyRule, ctx.Left, stripY + stripH, ctx.Right, stripY + stripH);

        ctx.Y = stripY + stripH + t.SectionGap;
    }

    private static void DrawDesignCContactRow(XGraphics g, CompanyData c, double x, double y, double width, double height, double fontSize)
    {
        var boldF = SafeFont("IBM Plex Sans", fontSize, XFontStyleEx.Bold);
        var regF = SafeFont("IBM Plex Sans", fontSize, XFontStyleEx.Regular);

        var groups = new List<(string? Prefix, string Text)>();
        if (!string.IsNullOrWhiteSpace(c.Gst))
            groups.Add(("GSTIN ", c.Gst.Trim()));
        if (!string.IsNullOrWhiteSpace(c.Mobile))
        {
            var phones = c.Mobile.Split([',', '/', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (phones.Length > 0) groups.Add((null, string.Join("  ·  ", phones)));
        }
        if (!string.IsNullOrWhiteSpace(c.Email))
        {
            var emails = c.Email.Split(['|', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (emails.Length > 0) groups.Add((null, string.Join("  ·  ", emails)));
        }
        if (groups.Count == 0) return;

        var widths = groups.Select(grp =>
            (grp.Prefix is not null ? g.MeasureString(grp.Prefix, boldF).Width : 0.0) +
            g.MeasureString(grp.Text, regF).Width).ToList();

        var totalTextW = widths.Sum();
        var gapsCount = Math.Max(0, groups.Count - 1);
        var gap = gapsCount > 0 ? Math.Clamp((width - totalTextW) / (gapsCount + 1), 10.0, 26.0) : 0.0;

        var totalRowW = totalTextW + gap * gapsCount;
        var cx = x + Math.Max(2.0, (width - totalRowW) / 2.0);
        var baseY = y + height * 0.68;
        for (var i = 0; i < groups.Count; i++)
        {
            var (prefix, text) = groups[i];
            if (prefix is not null)
            {
                g.DrawString(prefix, boldF, DesignCNavyBrush, cx, baseY);
                cx += g.MeasureString(prefix, boldF).Width;
            }
            g.DrawString(text, regF, Ink, cx, baseY);
            cx += g.MeasureString(text, regF).Width;

            if (i < groups.Count - 1)
            {
                var divX = cx + gap / 2.0;
                g.DrawLine(DesignCFineRule, divX, y + 3.5, divX, y + height - 3.5);
                cx += gap;
            }
        }
    }

    private static void DrawPunchHoleArrow(XGraphics g, double pageH)
    {
        // Subtle left-margin center alignment mark (lucide move-left geometry) for 2-hole filing punch
        var pen = new XPen(XColor.FromArgb(148, 163, 184), 0.9)
        {
            LineCap = XLineCap.Round,
            LineJoin = XLineJoin.Round
        };
        const double tipX = 5.0;
        const double tailX = 18.0;
        const double headDx = 3.2;
        const double headDy = 3.2;
        var midY = pageH / 2.0;

        g.DrawLine(pen, tipX, midY, tailX, midY);
        g.DrawLine(pen, tipX + headDx, midY - headDy, tipX, midY);
        g.DrawLine(pen, tipX, midY, tipX + headDx, midY + headDy);
    }

    private static void StampFooters(PageContext ctx, DocumentKind kind)
    {
        var total = ctx.Pages.Count;
        var s = ctx.T.IsCompact ? 0.82 : 1.0;
        var pageF = SafeFont("IBM Plex Sans", 9.3 * s, XFontStyleEx.Regular);
        var textY = ctx.Bottom - 11.0 * s;

        for (var i = 0; i < total; i++)
        {
            var isLast = i == total - 1;
            using var g = isLast ? ctx.G : XGraphics.FromPdfPage(ctx.Pages[i]);
            if (total > 1)
                g.DrawString($"Page {i + 1} of {total}", pageF, Ink, new XRect(ctx.Left, textY, ctx.Width, 12.0 * s), XStringFormats.TopCenter);
            if (!ctx.T.IsCompact)
                DrawPunchHoleArrow(g, ctx.PageH);
        }
    }

    private static void DrawSignature(XGraphics g, CompanyData company, double sigTopY, double centerX, double scaleFactor)
    {
        if (string.IsNullOrWhiteSpace(company.SignatureImage)) return;
        try
        {
            var comma = company.SignatureImage.IndexOf(',');
            var bytes = Convert.FromBase64String(company.SignatureImage[(comma + 1)..]);
            using var ms = new MemoryStream(bytes);
            using var img = XImage.FromStream(ms);
            var maxW = 60.0 * scaleFactor;
            var maxH = 26.0 * scaleFactor;
            var scale = Math.Min(maxW / img.PixelWidth, maxH / img.PixelHeight);
            var w = img.PixelWidth * scale;
            var h = img.PixelHeight * scale;
            g.DrawImage(img, centerX - w / 2.0, sigTopY + (maxH - h) / 2.0, w, h);
        }
        catch { }
    }

    private static List<string> WrapTextLines(XGraphics g, string text, double width, XFont font)
    {
        var lines = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return [""];
        var words = text.Replace("\r", "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var line = "";
        foreach (var word in words)
        {
            var test = line.Length > 0 ? $"{line} {word}" : word;
            if (g.MeasureString(test, font).Width > width && line.Length > 0)
            {
                lines.Add(line);
                line = word;
            }
            else
            {
                line = test;
            }
        }
        if (line.Length > 0) lines.Add(line);
        return lines.Count > 0 ? lines : [""];
    }

    private static double DrawWrapped(XGraphics g, string text, double x, double y, double width, XFont font, double lineHeight, XBrush? brush = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return y;
        var b = brush ?? Ink;
        var words = text.Replace("\r", "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var line = "";
        foreach (var word in words)
        {
            var test = line.Length > 0 ? $"{line} {word}" : word;
            if (g.MeasureString(test, font).Width > width && line.Length > 0)
            {
                g.DrawString(line, font, b, x, y + lineHeight - 3);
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
            g.DrawString(line, font, b, x, y + lineHeight - 3);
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
