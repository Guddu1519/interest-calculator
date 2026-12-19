using System.Globalization;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace InterestCalculatorNative;

public sealed record MeasuredRect(int PageIndex, string ElementId, string ParentId, string Label, double X, double Y, double Width, double Height, bool IsSubElement = false);

public sealed record LayoutValidationIssue(string ElementId, string SectionName, string Message, string HowToFix);

public sealed class MeasuredLayoutResult
{
    public double PageWidth { get; init; }
    public double PageHeight { get; init; }
    public int PageCount => Pages.Count;
    public List<List<Action<XGraphics>>> Pages { get; } = [];
    public List<MeasuredRect> Bounds { get; } = [];
    public List<LayoutValidationIssue> Issues { get; } = [];
    public bool IsValid => Issues.Count == 0;
}

public static partial class PdfRenderer
{
    public const double PtPerMm = 72.0 / 25.4;

    public static PrintLayoutTemplate CreateDefaultTemplate(bool isA5)
    {
        if (isA5)
        {
            var t = new PrintLayoutTemplate
            {
                SchemaVersion = 9,
                IsEnabled = false,
                PageWidth = A5LandWidth,
                PageHeight = A5LandHeight,
                Elements =
                [
                    new() { Id = "logo", Kind = "Block", BindingKey = "CompanyLogo", Label = "Company Logo", X = 22, Y = 12, Width = 112.0, Height = 33.6, AnchorMode = "Fixed" },
                    new() { Id = "cname", Kind = "Text", Label = "{CompanyName}", X = 140.0, Y = 12, Width = 315.28, Height = 18, FontFamily = "IBM Plex Sans", FontSize = 15.08, IsBold = true, TextAlign = "Center", TextColorHex = "#14264A", AnchorMode = "Fixed" },
                    new() { Id = "caddr", Kind = "Text", Label = "{CompanyAddress}", X = 140.0, Y = 30, Width = 315.28, Height = 12, FontFamily = "IBM Plex Sans", FontSize = 8.32, TextAlign = "Center", TextColorHex = "#141C26", AnchorMode = "Fixed" },
                    new() { Id = "title", Kind = "Text", Label = "INTEREST DEBIT NOTE", X = 461.28, Y = 14, Width = 112.0, Height = 15, FontFamily = "IBM Plex Sans", FontSize = 9.92, IsBold = true, TextAlign = "Center", TextColorHex = "#14264A", FillColorHex = "Transparent", AnchorMode = "Fixed" },
                    new() { Id = "copy", Kind = "Text", Label = "{Copy}", X = 461.28, Y = 29, Width = 112.0, Height = 12, FontFamily = "IBM Plex Sans", FontSize = 7.44, TextAlign = "Center", TextColorHex = "#3B5066", FillColorHex = "Transparent", AnchorMode = "Fixed" },
                    new() { Id = "cstrip", Kind = "Block", BindingKey = "DesignCContactStrip", Label = "Contact Strip", X = 22, Y = 50, Width = 551.28, Height = 15.2, FontFamily = "IBM Plex Sans", FontSize = 7.44, AnchorMode = "Fixed" },
                    new() { Id = "btitle", Kind = "Text", Label = "BILLED TO", X = 22, Y = 68, Width = 280, Height = 10, FontFamily = "IBM Plex Sans", FontSize = 7.4, IsBold = true, TextColorHex = "#526070", AnchorMode = "Fixed" },
                    new() { Id = "bname", Kind = "Text", Label = "{Buyer}", X = 22, Y = 79, Width = 280, Height = 13, FontFamily = "IBM Plex Sans", FontSize = 10.2, IsBold = true, TextColorHex = "#14264A", AnchorMode = "Fixed" },
                    new() { Id = "baddr", Kind = "Text", Label = "{BuyerAddress}", X = 22, Y = 92, Width = 280, Height = 11, FontFamily = "IBM Plex Sans", FontSize = 8.8, AnchorMode = "Fixed" },
                    new() { Id = "bcity", Kind = "Text", Label = "{BuyerCityState}", X = 22, Y = 103, Width = 280, Height = 11, FontFamily = "IBM Plex Sans", FontSize = 8.8, AnchorMode = "Fixed" },
                    new() { Id = "bgst", Kind = "Text", Label = "GSTIN: {BuyerGst}", X = 22, Y = 114, Width = 280, Height = 11, FontFamily = "IBM Plex Sans", FontSize = 8.8, AnchorMode = "Fixed" },
                    new() { Id = "nnolbl", Kind = "Text", Label = "DEBIT NOTE NO.", X = 319, Y = 68, Width = 125, Height = 10, FontFamily = "IBM Plex Sans", FontSize = 7.4, IsBold = true, TextColorHex = "#526070", AnchorMode = "Fixed" },
                    new() { Id = "nno", Kind = "Text", Label = "{NoteNo}", X = 319, Y = 79, Width = 125, Height = 13, FontFamily = "IBM Plex Sans", FontSize = 9.8, IsBold = true, TextColorHex = "#14264A", AnchorMode = "Fixed" },
                    new() { Id = "ndatelbl", Kind = "Text", Label = "DEBIT NOTE DATE", X = 448, Y = 68, Width = 125.28, Height = 10, FontFamily = "IBM Plex Sans", FontSize = 7.4, IsBold = true, TextAlign = "Right", TextColorHex = "#526070", AnchorMode = "Fixed" },
                    new() { Id = "ndate", Kind = "Text", Label = "{NoteDate}", X = 448, Y = 79, Width = 125.28, Height = 13, FontFamily = "IBM Plex Sans", FontSize = 9.8, IsBold = true, TextAlign = "Right", TextColorHex = "#14264A", AnchorMode = "Fixed" },
                    new() { Id = "pos", Kind = "Text", Label = "Place of Supply: {PlaceOfSupply}", X = 319, Y = 95, Width = 254, Height = 11, FontFamily = "IBM Plex Sans", FontSize = 8.2, AnchorMode = "Fixed" },
                    new() { Id = "hsn", Kind = "Text", Label = "HSN / SAC: {HsnCode}", X = 319, Y = 106, Width = 254, Height = 11, FontFamily = "IBM Plex Sans", FontSize = 8.2, AnchorMode = "Fixed" },
                    new() { Id = "hline2", Kind = "Line", Label = "Divider Line", X = 22, Y = 126, Width = 551.28, Height = 1, BorderThickness = 0.6, BorderColorHex = "#D0D5DB", AnchorMode = "Fixed" },
                    new() { Id = "inv", Kind = "Block", BindingKey = "InvoiceDetails", Label = "Invoice Details", X = 22, Y = 132, Width = 551.28, Height = 60, FontFamily = "IBM Plex Sans", FontSize = 8.8, AnchorMode = "Flow", FlowGap = 6, Padding = 4, RowSpacing = 3 },
                    new() { Id = "pay", Kind = "Block", BindingKey = "PaymentDetails", Label = "Payment Details", X = 22, Y = 198, Width = 551.28, Height = 72, FontFamily = "IBM Plex Sans", FontSize = 8.8, AnchorMode = "Flow", FlowGap = 7, Padding = 4, RowSpacing = 4.5 },
                    new() { Id = "sum", Kind = "Block", BindingKey = "InterestSummary", Label = "Interest Breakdown", X = 22, Y = 276, Width = 268.6, Height = 82, FontFamily = "IBM Plex Sans", FontSize = 8.8, AnchorMode = "Flow", FlowGap = 7, Padding = 4, RowSpacing = 2.5 },
                    new() { Id = "paybox", Kind = "Block", BindingKey = "AmountPayable", Label = "Balance Summary", X = 304.6, Y = 276, Width = 268.6, Height = 82, FontFamily = "IBM Plex Sans", FontSize = 8.8, AnchorMode = "Flow", FlowGap = 7, Padding = 4, RowSpacing = 2.5 },
                    new() { Id = "bank", Kind = "Block", BindingKey = "BankDetails", Label = "Bank Details", X = 22, Y = 362, Width = 551.28, Height = 34, FontFamily = "Arial", FontSize = 10.0, AnchorMode = "Flow", FlowGap = 6, Padding = 4, RowSpacing = 2 },
                    new() { Id = "forco", Kind = "Text", Label = "For {CompanyName}", X = 449.28, Y = 354, Width = 124.0, Height = 10, FontFamily = "IBM Plex Sans", FontSize = 7.83, IsBold = true, TextAlign = "Center", TextColorHex = "#14264A", AnchorMode = "Fixed" },
                    new() { Id = "sigimg", Kind = "Block", BindingKey = "SignatureImage", Label = "Signature Image", X = 486.7, Y = 365, Width = 49.2, Height = 21.3, AnchorMode = "Fixed" },
                    new() { Id = "sigline", Kind = "Line", Label = "Signing Line", X = 449.28, Y = 387, Width = 124.0, Height = 1, BorderThickness = 0.6, BorderColorHex = "#94A3B8", AnchorMode = "Fixed" },
                    new() { Id = "siglbl", Kind = "Text", Label = "Authorised Signatory", X = 449.28, Y = 390, Width = 124.0, Height = 10, FontFamily = "IBM Plex Sans", FontSize = 7.83, IsBold = true, TextAlign = "Center", TextColorHex = "#14264A", AnchorMode = "Fixed" },
                    new() { Id = "fstrip", Kind = "Block", BindingKey = "DesignCFooterStrip", Label = "Page Number Footer", X = 22, Y = 390, Width = 551.28, Height = 11.5, FontFamily = "IBM Plex Sans", FontSize = 7.6, AnchorMode = "Fixed" }
                ]
            };
            EnsureTemplateDefaults(t, true);
            return t;
        }

        var a4 = new PrintLayoutTemplate
        {
            SchemaVersion = 9,
            IsEnabled = false,
            PageWidth = A4Width,
            PageHeight = A4Height,
            Elements =
            [
                new() { Id = "logo", Kind = "Block", BindingKey = "CompanyLogo", Label = "Company Logo", X = 28, Y = 24, Width = 136, Height = 42, AnchorMode = "Fixed" },
                new() { Id = "cname", Kind = "Text", Label = "{CompanyName}", X = 170, Y = 24, Width = 255.28, Height = 24, FontFamily = "IBM Plex Sans", FontSize = 18.85, IsBold = true, TextAlign = "Center", TextColorHex = "#14264A", AnchorMode = "Fixed" },
                new() { Id = "caddr", Kind = "Text", Label = "{CompanyAddress}", X = 170, Y = 49, Width = 255.28, Height = 15, FontFamily = "IBM Plex Sans", FontSize = 10.4, TextAlign = "Center", TextColorHex = "#141C26", AnchorMode = "Fixed" },
                new() { Id = "title", Kind = "Text", Label = "INTEREST DEBIT NOTE", X = 431.28, Y = 27, Width = 136, Height = 17, FontFamily = "IBM Plex Sans", FontSize = 12.4, IsBold = true, TextAlign = "Center", TextColorHex = "#14264A", FillColorHex = "Transparent", AnchorMode = "Fixed" },
                new() { Id = "copy", Kind = "Text", Label = "{Copy}", X = 431.28, Y = 45.5, Width = 136, Height = 14, FontFamily = "IBM Plex Sans", FontSize = 9.3, TextAlign = "Center", TextColorHex = "#3B5066", FillColorHex = "Transparent", AnchorMode = "Fixed" },
                new() { Id = "cstrip", Kind = "Block", BindingKey = "DesignCContactStrip", Label = "Contact Strip", X = 28, Y = 74, Width = 539.28, Height = 19, FontFamily = "IBM Plex Sans", FontSize = 9.3, AnchorMode = "Fixed" },
                new() { Id = "btitle", Kind = "Text", Label = "BILLED TO", X = 28, Y = 108, Width = 270, Height = 12, FontFamily = "IBM Plex Sans", FontSize = 8.5, IsBold = true, TextColorHex = "#526070", AnchorMode = "Fixed" },
                new() { Id = "bname", Kind = "Text", Label = "{Buyer}", X = 28, Y = 122, Width = 270, Height = 16, FontFamily = "IBM Plex Sans", FontSize = 12.0, IsBold = true, TextColorHex = "#14264A", AnchorMode = "Fixed" },
                new() { Id = "baddr", Kind = "Text", Label = "{BuyerAddress}", X = 28, Y = 139, Width = 270, Height = 14, FontFamily = "IBM Plex Sans", FontSize = 10.5, AnchorMode = "Fixed" },
                new() { Id = "bcity", Kind = "Text", Label = "{BuyerCityState}", X = 28, Y = 153, Width = 270, Height = 14, FontFamily = "IBM Plex Sans", FontSize = 10.5, AnchorMode = "Fixed" },
                new() { Id = "bgst", Kind = "Text", Label = "GSTIN: {BuyerGst}", X = 28, Y = 167, Width = 270, Height = 14, FontFamily = "IBM Plex Sans", FontSize = 10.5, AnchorMode = "Fixed" },
                new() { Id = "nnolbl", Kind = "Text", Label = "DEBIT NOTE NO.", X = 319, Y = 108, Width = 120, Height = 12, FontFamily = "IBM Plex Sans", FontSize = 8.5, IsBold = true, TextColorHex = "#526070", AnchorMode = "Fixed" },
                new() { Id = "nno", Kind = "Text", Label = "{NoteNo}", X = 319, Y = 122, Width = 120, Height = 16, FontFamily = "IBM Plex Sans", FontSize = 11.5, IsBold = true, TextColorHex = "#14264A", AnchorMode = "Fixed" },
                new() { Id = "ndatelbl", Kind = "Text", Label = "DEBIT NOTE DATE", X = 447, Y = 108, Width = 120.28, Height = 12, FontFamily = "IBM Plex Sans", FontSize = 8.5, IsBold = true, TextAlign = "Right", TextColorHex = "#526070", AnchorMode = "Fixed" },
                new() { Id = "ndate", Kind = "Text", Label = "{NoteDate}", X = 447, Y = 122, Width = 120.28, Height = 16, FontFamily = "IBM Plex Sans", FontSize = 11.5, IsBold = true, TextAlign = "Right", TextColorHex = "#14264A", AnchorMode = "Fixed" },
                new() { Id = "pos", Kind = "Text", Label = "Place of Supply: {PlaceOfSupply}", X = 319, Y = 142, Width = 248, Height = 14, FontFamily = "IBM Plex Sans", FontSize = 9.8, AnchorMode = "Fixed" },
                new() { Id = "hsn", Kind = "Text", Label = "HSN / SAC: {HsnCode}", X = 319, Y = 156, Width = 248, Height = 14, FontFamily = "IBM Plex Sans", FontSize = 9.8, AnchorMode = "Fixed" },
                new() { Id = "hline2", Kind = "Line", Label = "Divider Line", X = 28, Y = 183, Width = 539.28, Height = 1, BorderThickness = 0.6, BorderColorHex = "#D0D5DB", AnchorMode = "Fixed" },
                new() { Id = "inv", Kind = "Block", BindingKey = "InvoiceDetails", Label = "Invoice Details", X = 28, Y = 194, Width = 539.28, Height = 82, FontFamily = "IBM Plex Sans", FontSize = 10.5, AnchorMode = "Flow", FlowGap = 10, Padding = 5, RowSpacing = 4 },
                new() { Id = "pay", Kind = "Block", BindingKey = "PaymentDetails", Label = "Payment Details", X = 28, Y = 288, Width = 539.28, Height = 128, FontFamily = "IBM Plex Sans", FontSize = 10.5, AnchorMode = "Flow", FlowGap = 10, Padding = 6, RowSpacing = 6 },
                new() { Id = "sum", Kind = "Block", BindingKey = "InterestSummary", Label = "Interest Breakdown", X = 28, Y = 428, Width = 258.6, Height = 155, FontFamily = "IBM Plex Sans", FontSize = 10.5, AnchorMode = "Flow", FlowGap = 10, Padding = 6, RowSpacing = 4 },
                new() { Id = "paybox", Kind = "Block", BindingKey = "AmountPayable", Label = "Balance Summary", X = 308.6, Y = 428, Width = 258.6, Height = 155, FontFamily = "IBM Plex Sans", FontSize = 10.5, AnchorMode = "Flow", FlowGap = 10, Padding = 6, RowSpacing = 4 },
                new() { Id = "bank", Kind = "Block", BindingKey = "BankDetails", Label = "Bank Details", X = 28, Y = 626, Width = 539.28, Height = 64, FontFamily = "Arial", FontSize = 11.2, AnchorMode = "Flow", FlowGap = 10, Padding = 6, RowSpacing = 3 },
                new() { Id = "forco", Kind = "Text", Label = "For {CompanyName}", X = 419.28, Y = 762, Width = 148.0, Height = 12, FontFamily = "IBM Plex Sans", FontSize = 9.55, IsBold = true, TextAlign = "Center", TextColorHex = "#14264A", AnchorMode = "Fixed" },
                new() { Id = "sigimg", Kind = "Block", BindingKey = "SignatureImage", Label = "Signature Image", X = 463.28, Y = 775, Width = 60, Height = 26, AnchorMode = "Fixed" },
                new() { Id = "sigline", Kind = "Line", Label = "Signing Line", X = 419.28, Y = 802, Width = 148.0, Height = 1, BorderThickness = 0.6, BorderColorHex = "#94A3B8", AnchorMode = "Fixed" },
                new() { Id = "siglbl", Kind = "Text", Label = "Authorised Signatory", X = 419.28, Y = 805, Width = 148.0, Height = 12, FontFamily = "IBM Plex Sans", FontSize = 9.55, IsBold = true, TextAlign = "Center", TextColorHex = "#14264A", AnchorMode = "Fixed" },
                new() { Id = "fstrip", Kind = "Block", BindingKey = "DesignCFooterStrip", Label = "Page Number Footer", X = 28, Y = 805, Width = 539.28, Height = 12, FontFamily = "IBM Plex Sans", FontSize = 9.3, AnchorMode = "Fixed" }
            ]
        };
        EnsureTemplateDefaults(a4, false);
        return a4;
    }

    public static void EnsureTemplateDefaults(PrintLayoutTemplate template, bool isA5)
    {
        if (template.SchemaVersion < 9 && template.Elements.Count > 0)
        {
            var def = CreateDefaultTemplate(isA5);
            var headerIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "logo", "cname", "caddr", "cgst", "ctel", "cemail", "title", "copy", "hline1", "cstrip" };
            var footerIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "forco", "sigimg", "sigline", "siglbl", "ack", "ackline", "sigtxt", "footl", "footr", "fstrip" };
            var oldBodyIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "btitle", "bname", "baddr", "bcity", "bgst", "nnolbl", "nno", "ndatelbl", "ndate", "pos", "hsn", "hline2", "exp", "inv", "pay", "sum", "paybox", "words" };
            var newHeaders = template.SchemaVersion >= 8
                ? template.Elements.Where(e => headerIds.Contains(e.Id)).ToList()
                : def.Elements.Where(e => headerIds.Contains(e.Id)).ToList();
            var preservedLogoVis = template.Elements.FirstOrDefault(e => e.Id == "logo")?.IsVisible;
            if (preservedLogoVis.HasValue && newHeaders.FirstOrDefault(e => e.Id == "logo") is { } nl)
                nl.IsVisible = preservedLogoVis.Value;
            var newFooters = template.Elements.Any(e => e.Id == "sigline") && template.SchemaVersion >= 7
                ? template.Elements.Where(e => footerIds.Contains(e.Id)).ToList()
                : def.Elements.Where(e => footerIds.Contains(e.Id)).ToList();
            var preservedBody = template.SchemaVersion >= 4
                ? template.Elements.Where(e => !headerIds.Contains(e.Id) && !footerIds.Contains(e.Id)).ToList()
                : [.. def.Elements.Where(e => oldBodyIds.Contains(e.Id)), .. template.Elements.Where(e => !headerIds.Contains(e.Id) && !footerIds.Contains(e.Id) && !oldBodyIds.Contains(e.Id))];
            if (preservedBody.FirstOrDefault(e => e.BindingKey == "PaymentDetails") is { } payEl)
                payEl.Columns.Clear();
            template.Elements = [.. newHeaders, .. preservedBody, .. newFooters];
            template.SchemaVersion = 9;
        }
        var baseBody = isA5 ? 8.8 : 10.5;
        var baseHead = isA5 ? 8.5 : 10.2;
        var baseBold = isA5 ? 10.0 : 12.0;
        var bankBody = isA5 ? 10.0 : 11.2;
        var bankHead = isA5 ? 10.2 : 11.5;

        foreach (var el in template.Elements)
        {
            if (string.IsNullOrWhiteSpace(el.AnchorMode))
                el.AnchorMode = el.BindingKey is "InvoiceDetails" or "PaymentDetails" or "InterestSummary" or "AmountPayable" or "BankDetails" ? "Flow" : "Fixed";

            if (el.BindingKey == "BankDetails" && el.SubElements.Count == 0)
            {
                var scale = el.Width / 539.28;
                el.SubElements =
                [
                    new() { Id = $"{el.Id}_head", Kind = "Text", BindingKey = "Heading", Label = "BANK DETAILS", X = 8, Y = 4, Width = 160, Height = 16, FontFamily = "Arial", FontSize = bankHead, IsBold = true },
                    new() { Id = $"{el.Id}_bname", Kind = "Text", BindingKey = "BankName", Label = "{BankName}", X = 26, Y = 4, Width = 140 * scale, Height = 16, FontFamily = "Arial", FontSize = bankBody },
                    new() { Id = $"{el.Id}_ac", Kind = "Text", BindingKey = "AccountNumber", Label = "A/C: {AccountNumber}", X = 175 * scale, Y = 4, Width = 165 * scale, Height = 16, FontFamily = "Arial", FontSize = bankBody },
                    new() { Id = $"{el.Id}_ifsc", Kind = "Text", BindingKey = "IfscCode", Label = "IFSC: {IfscCode}", X = 348 * scale, Y = 4, Width = 110 * scale, Height = 16, FontFamily = "Arial", FontSize = bankBody },
                    new() { Id = $"{el.Id}_branch", Kind = "Text", BindingKey = "Branch", Label = "{Branch}", X = 460 * scale, Y = 4, Width = Math.Max(40, el.Width - 468 * scale), Height = 16, FontFamily = "Arial", FontSize = bankBody, TextAlign = "Right", TextColorHex = "#526070" },
                    new() { Id = $"{el.Id}_sep", Kind = "Line", BindingKey = "Separator", Label = "Row Separator", X = 0, Y = 0, Width = el.Width, Height = 1, BorderThickness = 0.6, BorderColorHex = "#D0D5DB", IsVisible = false },
                    new() { Id = $"{el.Id}_border", Kind = "Box", BindingKey = "Border", Label = "Outer Border", X = 0, Y = 0, Width = el.Width, Height = el.Height, BorderThickness = 0.6, BorderColorHex = "#D0D5DB", IsVisible = true }
                ];
            }

            if (el.BindingKey is "InterestSummary" or "AmountPayable" && el.SubElements.Count == 0)
            {
                var isPay = el.BindingKey == "AmountPayable";
                el.SubElements =
                [
                    new() { Id = $"{el.Id}_head", Kind = "Text", BindingKey = "Heading", Label = isPay ? "Balance summary" : "Interest breakdown", X = 0, Y = 0, Width = el.Width, Height = 18, FontFamily = "IBM Plex Sans", FontSize = baseBold, IsBold = true, TextColorHex = "#14264A" },
                    new() { Id = $"{el.Id}_rlbl", Kind = "Text", BindingKey = "RowLabel", Label = "Row Label", X = 0, Y = 0, Width = el.Width * 0.56, Height = 14, FontFamily = "IBM Plex Sans", FontSize = baseBody },
                    new() { Id = $"{el.Id}_rval", Kind = "Text", BindingKey = "RowValue", Label = "Row Value", X = el.Width * 0.44, Y = 0, Width = el.Width * 0.56, Height = 14, FontFamily = "IBM Plex Sans", FontSize = baseBody, TextAlign = "Right" },
                    new() { Id = $"{el.Id}_tlbl", Kind = "Text", BindingKey = "TotalLabel", Label = isPay ? "TOTAL AMOUNT PAYABLE" : "Debit note including GST", X = 0, Y = 0, Width = el.Width * 0.58, Height = 16, FontFamily = "IBM Plex Sans", FontSize = isPay ? (isA5 ? 7.4 : 8.5) : baseBody, IsBold = true, TextColorHex = "#14264A" },
                    new() { Id = $"{el.Id}_tval", Kind = "Text", BindingKey = "TotalValue", Label = "Total Value", X = el.Width * 0.40, Y = 0, Width = el.Width * 0.60, Height = 22, FontFamily = "IBM Plex Sans", FontSize = isPay ? (isA5 ? 13.5 : 18.0) : (isA5 ? 9.5 : 11.0), IsBold = true, TextAlign = "Right", TextColorHex = "#14264A" },
                    new() { Id = $"{el.Id}_sep", Kind = "Line", BindingKey = "Separator", Label = "Total Separator", X = 0, Y = 0, Width = el.Width, Height = 1, BorderThickness = 0.6, BorderColorHex = "#D0D5DB" },
                    new() { Id = $"{el.Id}_border", Kind = "Box", BindingKey = "Border", Label = "Outer Border", X = 0, Y = 0, Width = el.Width, Height = el.Height, BorderThickness = 0.0, BorderColorHex = "#D0D5DB", IsVisible = false }
                ];
            }

            if (el.BindingKey == "InvoiceDetails")
            {
                el.HeaderStyle ??= new PrintTextStyle { FontFamily = "IBM Plex Sans", FontSize = baseHead, IsBold = true, FillColorHex = "#EFF2F5", BorderColorHex = "#D0D5DB", BorderThickness = 0.6 };
                el.BodyStyle ??= new PrintTextStyle { FontFamily = "IBM Plex Sans", FontSize = baseBody, IsBold = false, BorderColorHex = "#D0D5DB", BorderThickness = 0.6 };
                if (el.Columns.Count == 0)
                {
                    var s = el.Width / 539.28;
                    el.Columns =
                    [
                        new() { Key = "InvNo", Header = "Inv. no.", Width = Math.Round(56 * s, 1), Align = "Left" },
                        new() { Key = "InvDate", Header = "Inv. date", Width = Math.Round(68 * s, 1), Align = "Left" },
                        new() { Key = "DueDate", Header = "Due date", Width = Math.Round(68 * s, 1), Align = "Left" },
                        new() { Key = "Amount", Header = "Invoice amt", Width = Math.Round(84 * s, 1), Align = "Right" },
                        new() { Key = "Payments", Header = "Payments", Width = Math.Round(84 * s, 1), Align = "Right" },
                        new() { Key = "Outstanding", Header = "Outstanding", Width = Math.Round(86 * s, 1), Align = "Right" },
                        new() { Key = "Interest", Header = "Interest (₹)", Width = Math.Round(93 * s, 1), Align = "Right" }
                    ];
                }
            }

            if (el.BindingKey == "PaymentDetails")
            {
                el.HeaderStyle ??= new PrintTextStyle { FontFamily = "IBM Plex Sans", FontSize = baseHead, IsBold = true, FillColorHex = "#EFF2F5", BorderColorHex = "#D0D5DB", BorderThickness = 0.6 };
                el.BodyStyle ??= new PrintTextStyle { FontFamily = "IBM Plex Sans", FontSize = baseBody, IsBold = false, BorderColorHex = "#D0D5DB", BorderThickness = 0.6 };
                if (el.Columns.Count == 0)
                {
                    var s = el.Width / 539.28;
                    el.Columns =
                    [
                        new() { Key = "PayDate", Header = "Payment date", Width = Math.Round(130 * s, 1), Align = "Left" },
                        new() { Key = "PayDays", Header = "Cleared in", Width = Math.Round(78 * s, 1), Align = "Right" },
                        new() { Key = "PayAmount", Header = "Amount received (₹)", Width = Math.Round(155 * s, 1), Align = "Right" },
                        new() { Key = "Remaining", Header = "Principal remaining (₹)", Width = Math.Round(176 * s, 1), Align = "Right" }
                    ];
                }
                else
                {
                    foreach (var col in el.Columns)
                    {
                        if (col.Key == "PayDays" && string.Equals(col.Header, "Days", StringComparison.OrdinalIgnoreCase))
                            col.Header = "Cleared in";
                    }
                }
            }
        }
    }

    public static (byte[] PdfBytes, MeasuredLayoutResult Measured) RenderCustomPreviewBytes(
        PrintLayoutTemplate template,
        NoteSnapshot note,
        CalculationResult result,
        CompanyData company,
        PrintLayoutMode layout,
        string copyLabel = "CUSTOMER COPY",
        decimal unpaidPreviousNotes = 0m)
    {
        var measured = MeasureCustomDebitNote(template, note, result, company, copyLabel, layout, unpaidPreviousNotes);
        using var pdf = new PdfDocument();
        RenderMeasuredPages(pdf, measured);
        using var ms = new MemoryStream();
        pdf.Save(ms, false);
        return (ms.ToArray(), measured);
    }

    private static bool TryRenderCustomDebitNote(
        PdfDocument pdf,
        NoteSnapshot note,
        CalculationResult result,
        CompanyData company,
        string copyLabel,
        DocumentKind kind,
        PrintLayoutMode layout,
        decimal unpaidPreviousNotes)
    {
        if (kind != DocumentKind.InterestDebitNote) return false;
        var isA5 = layout == PrintLayoutMode.A5Landscape;
        var template = isA5 ? company.CustomA5Layout : company.CustomA4Layout;
        if (template is null || !template.IsEnabled || template.Elements.Count == 0)
            return false;

        var measured = MeasureCustomDebitNote(template, note, result, company, copyLabel, layout, unpaidPreviousNotes);
        RenderMeasuredPages(pdf, measured);
        return true;
    }

    private static void RenderMeasuredPages(PdfDocument pdf, MeasuredLayoutResult measured)
    {
        foreach (var ops in measured.Pages)
        {
            var page = pdf.AddPage();
            page.Width = XUnit.FromPoint(measured.PageWidth);
            page.Height = XUnit.FromPoint(measured.PageHeight);
            using var g = XGraphics.FromPdfPage(page);
            foreach (var op in ops)
                op(g);
        }
    }

    public static MeasuredLayoutResult MeasureCustomDebitNote(
        PrintLayoutTemplate template,
        NoteSnapshot note,
        CalculationResult result,
        CompanyData company,
        string copyLabel,
        PrintLayoutMode layout,
        decimal unpaidPreviousNotes = 0m)
    {
        var isA5 = layout == PrintLayoutMode.A5Landscape;
        EnsureTemplateDefaults(template, isA5);

        var pageW = template.PageWidth > 0 ? template.PageWidth : (isA5 ? A5LandWidth : A4Width);
        var pageH = template.PageHeight > 0 ? template.PageHeight : (isA5 ? A5LandHeight : A4Height);
        var res = new MeasuredLayoutResult { PageWidth = pageW, PageHeight = pageH };

        using var scratchPdf = new PdfDocument();
        var scratchPage = scratchPdf.AddPage();
        scratchPage.Width = XUnit.FromPoint(pageW);
        scratchPage.Height = XUnit.FromPoint(pageH);
        using var mg = XGraphics.FromPdfPage(scratchPage);

        var footerBoundaryY = pageH - (isA5 ? 28.0 : 54.0);
        var headerMaxY = 0.0;
        var footerMinY = pageH - (isA5 ? 16.0 : 28.0);

        var visible = template.Elements.Where(e => e.IsVisible).ToList();
        var sigIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "forco", "sigimg", "sigline", "siglbl" };
        var fixedFooterEls = visible.Where(e => e.BindingKey == "DesignCFooterStrip" || (e.AnchorMode == "Fixed" && e.Y >= footerBoundaryY && !sigIds.Contains(e.Id))).ToList();
        var fixedLastPageSigEls = visible.Where(e => e.AnchorMode == "Fixed" && sigIds.Contains(e.Id)).ToList();
        var fixedBodyEls = new List<PrintLayoutElement>();
        var fixedHeaderEls = new List<PrintLayoutElement>();
        var flowEls = new List<PrintLayoutElement>();

        // Identify fixed header region (all Fixed elements above the first Flow element, or Y < 220)
        var firstFlowY = visible.Where(e => e.AnchorMode == "Flow").Select(e => e.Y).DefaultIfEmpty(isA5 ? 125.0 : 195.0).Min();
        var colCursorY = new Dictionary<int, double>();
        var topHdrIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "logo", "cname", "caddr", "title", "copy" };
        foreach (var el in visible)
        {
            if (fixedFooterEls.Contains(el) || fixedLastPageSigEls.Contains(el)) continue;
            if (el.AnchorMode == "Fixed" && el.Y < firstFlowY)
            {
                fixedHeaderEls.Add(el);
                if (topHdrIds.Contains(el.Id)) continue;
                var colBucket = (int)Math.Round(el.X / 40.0);
                var effY = el.Y;
                if (el.Kind == "Text" && colCursorY.TryGetValue(colBucket, out var prevBottom) && effY < prevBottom + 1.0)
                    effY = prevBottom + 1.0;

                var (mh, _, _) = MeasureSingleElement(mg, el, note, result, company, copyLabel, unpaidPreviousNotes, isA5, "1", "1");
                if (el.Kind == "Text" && mh > 0)
                    colCursorY[colBucket] = effY + mh;
                headerMaxY = Math.Max(headerMaxY, effY + Math.Max(el.Height, mh));
            }
            else if (el.AnchorMode == "Fixed")
                fixedBodyEls.Add(el);
            else
                flowEls.Add(el);
        }

        // Pre-compute symmetric 3-section header geometry so contentTop shifts smoothly when long company names wrap
        var sScale = isA5 ? 0.80 : 1.0;
        var marginLR = isA5 ? 22.0 : 28.0;
        var printableW = pageW - 2.0 * marginLR;
        var printableRight = pageW - marginLR;
        var logoEl = fixedHeaderEls.FirstOrDefault(e => e.BindingKey == "CompanyLogo");
        var cnameEl = fixedHeaderEls.FirstOrDefault(e => e.Id == "cname");
        var caddrEl = fixedHeaderEls.FirstOrDefault(e => e.Id == "caddr");
        var titleEl = fixedHeaderEls.FirstOrDefault(e => e.Id == "title");
        var copyEl = fixedHeaderEls.FirstOrDefault(e => e.Id == "copy");
        var cstripEl = fixedHeaderEls.FirstOrDefault(e => e.BindingKey == "DesignCContactStrip");
        var rawLogoEl = template.Elements.FirstOrDefault(e => e.BindingKey == "CompanyLogo");

        double headerTopY = logoEl?.Y ?? cnameEl?.Y ?? (isA5 ? 12.0 : 24.0);
        double symSideW = isA5 ? 112.0 : 136.0;
        if (titleEl is not null)
        {
            var tf = MakeElementFont(titleEl);
            var cf = copyEl is not null ? MakeElementFont(copyEl) : tf;
            var tW = mg.MeasureString(ExpandCustomTokens(titleEl.Label, company, note, result, copyLabel, "1", "1"), tf).Width;
            var cW = copyEl is not null ? mg.MeasureString(ExpandCustomTokens(copyEl.Label, company, note, result, copyLabel, "1", "1"), cf).Width : 0.0;
            symSideW = Math.Clamp(Math.Ceiling(Math.Max(tW, cW)) + 2.0 * sScale, 108.0 * sScale, printableW * 0.28);
        }
        var symGap = 6.0 * sScale;
        var symCenterX = marginLR + symSideW + symGap;
        var symCenterW = Math.Max(80.0, printableW - 2.0 * (symSideW + symGap));
        var symTitleX = printableRight - symSideW;

        double symLogoW = 0, symLogoH = 0;
        if (logoEl is { IsVisible: true } && !string.IsNullOrWhiteSpace(company.Logo))
        {
            try
            {
                var comma = company.Logo.IndexOf(',');
                var bytes = Convert.FromBase64String(company.Logo[(comma + 1)..]);
                using var ms = new MemoryStream(bytes);
                using var img = XImage.FromStream(ms);
                if (img.PixelWidth > 0 && img.PixelHeight > 0)
                {
                    var sc = Math.Min(logoEl.Height / img.PixelHeight, symSideW / img.PixelWidth);
                    symLogoW = img.PixelWidth * sc;
                    symLogoH = img.PixelHeight * sc;
                }
            }
            catch { }
        }

        double symNameH = 0, symAddrH = 0;
        if (cnameEl is not null)
        {
            var nf = MakeElementFont(cnameEl);
            var upperN = ExpandCustomTokens(cnameEl.Label, company, note, result, copyLabel, "1", "1").ToUpperInvariant();
            if (!string.IsNullOrWhiteSpace(upperN))
                symNameH = WrapLines(mg, upperN, symCenterW, nf).Count * Math.Max(8.0, cnameEl.FontSize * 1.28);
        }
        if (caddrEl is not null)
        {
            var af = MakeElementFont(caddrEl);
            var aTxt = ExpandCustomTokens(caddrEl.Label, company, note, result, copyLabel, "1", "1").Trim();
            if (!string.IsNullOrWhiteSpace(aTxt))
                symAddrH = WrapLines(mg, aTxt, symCenterW, af).Count * Math.Max(8.0, caddrEl.FontSize * 1.28);
        }
        var symCenterTotalH = symNameH + (symAddrH > 0 ? 2.0 * sScale + symAddrH : 0.0);
        var symRightTotalH = (titleEl is not null ? titleEl.Height : 0.0) + (copyEl is not null ? copyEl.Height : 0.0);
        var symHeaderH = Math.Max(rawLogoEl?.Height ?? 42.0 * sScale, Math.Max(symLogoH, Math.Max(symCenterTotalH, symRightTotalH)));
        var symStripY = headerTopY + symHeaderH + 8.0 * sScale;
        var symBodyShift = Math.Max(0.0, symStripY - (cstripEl?.Y ?? symStripY));
        headerMaxY = Math.Max(headerMaxY + symBodyShift, symStripY + (cstripEl?.Height ?? 19.0 * sScale));

        if (fixedFooterEls.Count > 0)
            footerMinY = fixedFooterEls.Min(e => e.Y) - 6.0;

        var contentTop = Math.Max(isA5 ? 14.0 : 24.0, headerMaxY + 4.0);
        var contentBottom = Math.Min(pageH - (isA5 ? 14.0 : 24.0), footerMinY);
        if (company.LetterheadMode)
        {
            contentTop = Math.Max(contentTop, company.LetterheadTopMm * PtPerMm);
            contentBottom = Math.Min(contentBottom, pageH - company.LetterheadBottomMm * PtPerMm);
        }

        var usableH = Math.Max(40.0, contentBottom - contentTop);

        void EnsurePage(int idx)
        {
            while (res.Pages.Count <= idx)
                res.Pages.Add([]);
        }

        EnsurePage(0);
        var currentPage = 0;
        var flowY = contentTop;
        double? prevRowTemplateY = null;
        var prevRowPage = 0;
        var prevRowStartY = contentTop;
        var prevRowMaxBottom = contentTop;
        double prevRowRight = 0;

        // Horizontal bounds check for all visible elements
        foreach (var el in visible)
        {
            if (el.X < 0 || el.X + el.Width > pageW + 0.5)
                res.Issues.Add(new(el.Id, ElementDisplayName(el), $"Element extends beyond page width ({el.X + el.Width:0.#} pt > {pageW:0.#} pt).", "Reduce Width or move X left."));
        }

        var f = note.Fields;
        var isMulti = F(f, "mode") == "multi";

        // 1. Place Flow elements (sequentially with pagination & keep-together)
        for (var fi = 0; fi < flowEls.Count; fi++)
        {
            var el = flowEls[fi];
            var sameRowAsPrev = prevRowTemplateY.HasValue && Math.Abs(el.Y - prevRowTemplateY.Value) <= 6.0 && el.X >= prevRowRight - 2.0;
            double targetY;
            int targetPage;

            if (sameRowAsPrev)
            {
                targetPage = prevRowPage;
                targetY = prevRowStartY;
            }
            else
            {
                targetPage = currentPage;
                targetY = targetPage == 0 ? Math.Max(el.Y, flowY + el.FlowGap) : flowY + el.FlowGap;
            }

            if (el.BindingKey is "InvoiceDetails" or "PaymentDetails")
            {
                var endState = MeasureTableFlow(res, mg, el, note, result, company, isMulti, isA5, targetPage, targetY, contentTop, contentBottom, usableH);
                currentPage = endState.EndPage;
                flowY = endState.EndY;
                prevRowTemplateY = el.Y;
                prevRowPage = endState.EndPage;
                prevRowStartY = targetY;
                prevRowMaxBottom = endState.EndY;
                prevRowRight = el.X + el.Width;
                continue;
            }

            var (measuredH, drawAction, subBounds) = MeasureSingleElement(mg, el, note, result, company, copyLabel, unpaidPreviousNotes, isA5, totalPagesToken: "{TotalPages}", pageNoToken: "{PageNo}");
            if (measuredH > usableH)
            {
                res.Issues.Add(new(el.Id, ElementDisplayName(el), $"Section height ({measuredH:0.#} pt) exceeds usable page height ({usableH:0.#} pt).", "Reduce font size, padding, or row spacing, or enlarge usable area."));
            }

            var rowCheckH = measuredH;
            if (!sameRowAsPrev && fi + 1 < flowEls.Count)
            {
                var nextEl = flowEls[fi + 1];
                if (Math.Abs(nextEl.Y - el.Y) <= 6.0 && nextEl.X >= el.X + el.Width - 2.0)
                {
                    var (nextH, _, _) = MeasureSingleElement(mg, nextEl, note, result, company, copyLabel, unpaidPreviousNotes, isA5, totalPagesToken: "{TotalPages}", pageNoToken: "{PageNo}");
                    rowCheckH = Math.Max(rowCheckH, nextH);
                }
            }

            var effectiveBottom = contentBottom;
            if (el.BindingKey == "BankDetails" && fixedLastPageSigEls.Count > 0)
            {
                var sigTop = fixedLastPageSigEls.Min(e => e.Y);
                if (company.LetterheadMode)
                {
                    var sigBot = fixedLastPageSigEls.Max(e => e.Y + e.Height);
                    var maxBot = pageH - company.LetterheadBottomMm * PtPerMm;
                    if (sigBot > maxBot)
                        sigTop += maxBot - sigBot;
                }
                effectiveBottom = Math.Min(effectiveBottom, sigTop - 6.0);
            }

            if (!sameRowAsPrev && targetY + rowCheckH > effectiveBottom && targetY > contentTop + 2.0)
            {
                targetPage++;
                EnsurePage(targetPage);
                targetY = contentTop;
            }

            var drawX = el.X;
            var drawY = targetY;
            EnsurePage(targetPage);
            res.Pages[targetPage].Add(g => drawAction(g, drawX, drawY));
            res.Bounds.Add(new(targetPage, el.Id, "", ElementDisplayName(el), drawX, drawY, el.Width, Math.Max(el.Height, measuredH)));
            foreach (var sb in subBounds)
                res.Bounds.Add(new(targetPage, sb.ElementId, el.Id, sb.Label, drawX + sb.X, drawY + sb.Y, sb.Width, sb.Height, true));

            if (sameRowAsPrev)
            {
                prevRowMaxBottom = Math.Max(prevRowMaxBottom, drawY + measuredH);
                prevRowRight = Math.Max(prevRowRight, el.X + el.Width);
                flowY = prevRowMaxBottom;
                currentPage = Math.Max(currentPage, targetPage);
            }
            else
            {
                prevRowTemplateY = el.Y;
                prevRowPage = targetPage;
                prevRowStartY = drawY;
                prevRowMaxBottom = drawY + measuredH;
                prevRowRight = el.X + el.Width;
                currentPage = targetPage;
                flowY = prevRowMaxBottom;
            }
        }

        // 2. Place Fixed Body elements (warn if overlapping flow content or overflowing page)
        foreach (var el in fixedBodyEls)
        {
            var (measuredH, drawAction, subBounds) = MeasureSingleElement(mg, el, note, result, company, copyLabel, unpaidPreviousNotes, isA5, "{TotalPages}", "{PageNo}");
            if (el.Y + measuredH > contentBottom)
                res.Issues.Add(new(el.Id, ElementDisplayName(el), $"Fixed section extends into footer area ({el.Y + measuredH:0.#} pt > {contentBottom:0.#} pt).", "Switch Anchor Mode to 'Flow' or move Y higher."));
            if (currentPage == 0 && flowY > el.Y && el.Y < flowY && flowEls.Any(fe => fe.Y < el.Y && RangesOverlap(fe.X, fe.Width, el.X, el.Width)))
                res.Issues.Add(new(el.Id, ElementDisplayName(el), "Fixed element may be overlapped by an expanded preceding table.", "Switch Anchor Mode to 'Flow' so it shifts down automatically."));

            var targetPage = el.BindingKey is "SignatoryImage" or "AmountPayable" or "InterestSummary" or "BankDetails" ? currentPage : 0;
            EnsurePage(targetPage);
            var drawX = el.X;
            var drawY = el.Y;
            res.Pages[targetPage].Add(g => drawAction(g, drawX, drawY));
            res.Bounds.Add(new(targetPage, el.Id, "", ElementDisplayName(el), drawX, drawY, el.Width, Math.Max(el.Height, measuredH)));
            foreach (var sb in subBounds)
                res.Bounds.Add(new(targetPage, sb.ElementId, el.Id, sb.Label, drawX + sb.X, drawY + sb.Y, sb.Width, sb.Height, true));
        }

        // 2b. Place Fixed Signature Block anchored to bottom-right of final page (advance page only if content reaches it)
        if (fixedLastPageSigEls.Count > 0)
        {
            var sigTopY = fixedLastPageSigEls.Min(e => e.Y);
            var sigBottomY = fixedLastPageSigEls.Max(e => e.Y + e.Height);
            var sigShiftY = 0.0;
            if (company.LetterheadMode)
            {
                var maxBot = pageH - company.LetterheadBottomMm * PtPerMm;
                if (sigBottomY > maxBot)
                {
                    sigShiftY = maxBot - sigBottomY;
                    sigTopY += sigShiftY;
                }
            }
            if (flowY > sigTopY - 6.0 && flowY > contentTop + 2.0)
            {
                currentPage++;
                EnsurePage(currentPage);
            }
            foreach (var el in fixedLastPageSigEls)
            {
                var (measuredH, drawAction, subBounds) = MeasureSingleElement(mg, el, note, result, company, copyLabel, unpaidPreviousNotes, isA5, "{TotalPages}", "{PageNo}");
                EnsurePage(currentPage);
                var drawX = el.X;
                var drawY = el.Y + sigShiftY;
                res.Pages[currentPage].Add(g => drawAction(g, drawX, drawY));
                res.Bounds.Add(new(currentPage, el.Id, "", ElementDisplayName(el), drawX, drawY, el.Width, Math.Max(el.Height, measuredH)));
                foreach (var sb in subBounds)
                    res.Bounds.Add(new(currentPage, sb.ElementId, el.Id, sb.Label, drawX + sb.X, drawY + sb.Y, sb.Width, sb.Height, true));
            }
        }

        // 3. Stamp Fixed Header & Fixed Footer on EVERY generated page (with accurate Page X of Y)
        var totalPages = res.Pages.Count;
        for (var p = 0; p < totalPages; p++)
        {
            var pageNoStr = (p + 1).ToString(CultureInfo.InvariantCulture);
            var totalStr = totalPages.ToString(CultureInfo.InvariantCulture);

            var hdrColY = new Dictionary<int, double>();
            foreach (var el in fixedHeaderEls)
            {
                var effEl = el;
                double? overrideY = null;
                if (el == logoEl)
                {
                    if (symLogoW <= 0) continue;
                    effEl = new PrintLayoutElement
                    {
                        Id = el.Id, Kind = el.Kind, BindingKey = el.BindingKey, Label = el.Label,
                        X = marginLR, Y = headerTopY + (symHeaderH - symLogoH) / 2.0, Width = symLogoW, Height = symLogoH,
                        IsVisible = el.IsVisible
                    };
                    overrideY = effEl.Y;
                }
                else if (el == cnameEl)
                {
                    effEl = CloneHeaderTextEl(el, symCenterX, headerTopY + (symHeaderH - symCenterTotalH) / 2.0, symCenterW, "Center");
                    overrideY = effEl.Y;
                }
                else if (el == caddrEl)
                {
                    effEl = CloneHeaderTextEl(el, symCenterX, headerTopY + (symHeaderH - symCenterTotalH) / 2.0 + symNameH + 2.0 * sScale, symCenterW, "Center");
                    overrideY = effEl.Y;
                }
                else if (el == titleEl)
                {
                    effEl = CloneHeaderTextEl(el, symTitleX, headerTopY + (symHeaderH - symRightTotalH) / 2.0, symSideW, "Center");
                    overrideY = effEl.Y;
                }
                else if (el == copyEl)
                {
                    effEl = CloneHeaderTextEl(el, symTitleX, headerTopY + (symHeaderH - symRightTotalH) / 2.0 + (titleEl?.Height ?? 0.0), symSideW, "Center");
                    overrideY = effEl.Y;
                }
                else if (el == cstripEl)
                {
                    overrideY = symStripY;
                }

                var (measuredH, drawAction, subBounds) = MeasureSingleElement(mg, effEl, note, result, company, copyLabel, unpaidPreviousNotes, isA5, totalStr, pageNoStr);
                var dx = effEl.X;
                var dy = overrideY ?? (effEl.Y + symBodyShift);
                if (!overrideY.HasValue)
                {
                    var colBucket = (int)Math.Round(effEl.X / 40.0);
                    if (effEl.Kind == "Text" && hdrColY.TryGetValue(colBucket, out var prevB) && dy < prevB + 1.0)
                        dy = prevB + 1.0;
                    else if (effEl.Id == "hline2" && headerMaxY + symBodyShift > dy + 2.0)
                        dy = headerMaxY + symBodyShift - 2.0;

                    if (effEl.Kind == "Text" && measuredH > 0)
                        hdrColY[colBucket] = dy + measuredH;
                }

                var finalDy = dy;
                res.Pages[p].Add(g => drawAction(g, dx, finalDy));
                res.Bounds.Add(new(p, effEl.Id, "", ElementDisplayName(effEl), dx, finalDy, effEl.Width, Math.Max(effEl.Height, measuredH)));
                foreach (var sb in subBounds)
                    res.Bounds.Add(new(p, sb.ElementId, effEl.Id, sb.Label, dx + sb.X, finalDy + sb.Y, sb.Width, sb.Height, true));
            }

            foreach (var el in fixedFooterEls)
            {
                var (measuredH, drawAction, subBounds) = MeasureSingleElement(mg, el, note, result, company, copyLabel, unpaidPreviousNotes, isA5, totalStr, pageNoStr);
                var dx = el.X;
                var dy = el.Y;
                res.Pages[p].Add(g => drawAction(g, dx, dy));
                res.Bounds.Add(new(p, el.Id, "", ElementDisplayName(el), dx, dy, el.Width, Math.Max(el.Height, measuredH)));
                foreach (var sb in subBounds)
                    res.Bounds.Add(new(p, sb.ElementId, el.Id, sb.Label, dx + sb.X, dy + sb.Y, sb.Width, sb.Height, true));
            }
        }

        return res;
    }

    private static (int EndPage, double EndY) MeasureTableFlow(
        MeasuredLayoutResult res,
        XGraphics mg,
        PrintLayoutElement el,
        NoteSnapshot note,
        CalculationResult result,
        CompanyData company,
        bool isMulti,
        bool isA5,
        int startPage,
        double startY,
        double contentTop,
        double contentBottom,
        double usableH)
    {
        var pad = Math.Max(2.0, el.Padding);
        var rowGap = Math.Max(1.0, el.RowSpacing);
        var hStyle = el.HeaderStyle ?? new PrintTextStyle { FontFamily = el.FontFamily, FontSize = el.FontSize, IsBold = true, FillColorHex = "#EFF2F5", BorderColorHex = "#D0D5DB", BorderThickness = 0.6 };
        var bStyle = el.BodyStyle ?? new PrintTextStyle { FontFamily = el.FontFamily, FontSize = el.FontSize, IsBold = false, BorderColorHex = "#D0D5DB", BorderThickness = 0.6 };

        var hFont = SafeFont(hStyle.FontFamily, hStyle.FontSize, hStyle.IsBold ? XFontStyleEx.Bold : XFontStyleEx.Regular);
        var bFont = SafeFont(bStyle.FontFamily, bStyle.FontSize, bStyle.IsBold ? XFontStyleEx.Bold : XFontStyleEx.Regular);
        var bBoldFont = SafeFont(bStyle.FontFamily, bStyle.FontSize, XFontStyleEx.Bold);
        var secFont = SafeFont(el.FontFamily, isA5 ? 10.0 : 12.0, XFontStyleEx.Bold);
        var subFont = SafeFont(el.FontFamily, isA5 ? 8.2 : 9.8, XFontStyleEx.Regular);
        var subBoldFont = SafeFont(el.FontFamily, isA5 ? 8.2 : 9.8, XFontStyleEx.Bold);
        var headH = Math.Max(isA5 ? 17.5 : 22.0, hFont.Size + pad * 1.8);
        var rowH = el.BindingKey == "PaymentDetails"
            ? Math.Max(isA5 ? 17.0 : 22.0, bFont.Size + rowGap * 1.9)
            : Math.Max(isA5 ? 15.0 : 19.0, bFont.Size + rowGap * 1.9);

        if (el.BindingKey == "InvoiceDetails" && !isMulti)
        {
            var f = note.Fields;
            var invNumbers = result.Bills.Count > 0
                ? string.Join(", ", result.Bills.Select(b => b.Number.Trim()).Where(n => n.Length > 0))
                : F(f, "invoice");
            var colGap = el.Width < 540 ? 20.0 : 28.0;
            var colW = (el.Width - colGap) / 2.0;
            var invLines = WrapLines(mg, invNumbers, colW * 0.55, bFont);
            var lineH = bFont.Size * 1.32;
            var firstRowH = Math.Max(rowH, invLines.Count * lineH + 3.0);

            var invHeadH = secFont.Size + 6.0;
            var totalH = invHeadH + 8.0 + firstRowH + 2 * rowH + pad * 0.5;
            var pg = startPage;
            var y = startY;
            if (y + totalH > contentBottom && y > contentTop + 2.0) { pg++; while (res.Pages.Count <= pg) res.Pages.Add([]); y = contentTop; }
            res.Pages[pg].Add(g => DrawSingleInvoiceTableAt(g, el, result, f, bFont, bBoldFont, secFont, subFont, bStyle, invHeadH, rowH, y));
            res.Bounds.Add(new(pg, el.Id, "", ElementDisplayName(el), el.X, y, el.Width, totalH));
            return (pg, y + totalH);
        }

        // Build repeating rows (Multi-Invoice or Payment History)
        var cols = el.Columns.Where(c => c.IsVisible).ToList();
        var colSum = cols.Sum(c => c.Width);
        var colScale = colSum > 1 ? el.Width / colSum : 1.0;

        var rows = new List<(Dictionary<string, string> Cells, bool IsBold)>();
        if (el.BindingKey == "InvoiceDetails")
        {
            foreach (var bill in result.Bills)
            {
                var allocated = Math.Max(0m, bill.Amount - bill.PrincipalDue);
                rows.Add((new()
                {
                    ["InvNo"] = bill.Number,
                    ["InvDate"] = Format.PdfDate(bill.Date),
                    ["DueDate"] = Format.PdfDate(bill.Due),
                    ["Amount"] = FormatMoneyPlain(bill.Amount),
                    ["Payments"] = FormatMoneyPlain(allocated),
                    ["Outstanding"] = FormatMoneyPlain(bill.PrincipalDue),
                    ["Interest"] = FormatMoneyPlain(bill.Interest)
                }, false));
            }
            if (rows.Count > 0)
            {
                rows.Add((new()
                {
                    ["InvNo"] = "Total",
                    ["InvDate"] = "",
                    ["DueDate"] = "",
                    ["Amount"] = Format.Money(result.Gross),
                    ["Payments"] = Format.Money(Math.Max(0m, result.Gross - result.PrincipalDue)),
                    ["Outstanding"] = Format.Money(result.PrincipalDue),
                    ["Interest"] = Format.Money(result.InterestBeforeGst)
                }, true));
            }
        }
        else
        {
            var payList = result.Rows.Where(r => r.Payment > 0m).ToList();
            var singleBillDate = DateOnly.TryParseExact(F(note.Fields, "bill"), ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var sbd)
                ? sbd : result.DueDate.AddDays(-result.GraceDays);
            var billDateByNo = new Dictionary<string, DateOnly>(result.Bills.Count, StringComparer.OrdinalIgnoreCase);
            if (isMulti)
            {
                foreach (var b in result.Bills)
                    billDateByNo.TryAdd(b.Number.Trim(), b.Date);
            }
            var priorPartBills = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var pi = 0; pi < payList.Count; pi++)
            {
                var pr = payList[pi];
                var billKey = pr.Bill.Trim();
                var refDate = isMulti && billDateByNo.TryGetValue(billKey, out var bDate) ? bDate : singleBillDate;
                var clearDays = Math.Max(0, pr.To.DayNumber - refDate.DayNumber);
                var payTag = GetPaymentStatusTag(pr.Closing, priorPartBills.Contains(billKey));
                if (pr.Closing > 0m) priorPartBills.Add(billKey);
                rows.Add((new()
                {
                    ["PayDate"] = isMulti ? Format.PdfDate(pr.To) : $"{Format.PdfDate(pr.To)} ({payTag})",
                    ["PayBill"] = string.IsNullOrEmpty(billKey) ? payTag : $"{billKey} ({payTag})",
                    ["PayDays"] = $"{clearDays} days",
                    ["PayAmount"] = FormatMoneyPlain(pr.Payment),
                    ["Remaining"] = FormatMoneyPlain(pr.Closing)
                }, pi == payList.Count - 1));
            }
        }

        var curPage = startPage;
        var curY = startY;
        var titleH = secFont.Size + 6.0;
        var invListLines = new List<string>();
        var invListLbl = "";
        var invListLblW = 0.0;
        var invListH = 0.0;
        if (el.BindingKey == "InvoiceDetails" && result.Bills.Count > 0)
        {
            var invNums = string.Join(", ", result.Bills.Select(b => b.Number.Trim()).Where(n => n.Length > 0));
            invListLbl = result.Bills.Count > 1 ? "Invoice nos. " : "Invoice no. ";
            invListLblW = mg.MeasureString(invListLbl, bBoldFont).Width;
            invListLines = WrapLines(mg, invNums, Math.Max(60.0, el.Width - invListLblW), bFont);
            invListH = 6.0 + invListLines.Count * (bFont.Size * 1.32) + 4.0;
        }
        var pageStartY = curY;

        if (rows.Count == 0)
        {
            var emptyH = titleH + rowH;
            if (curY + emptyH > contentBottom && curY > contentTop + 2.0) { curPage++; while (res.Pages.Count <= curPage) res.Pages.Add([]); curY = contentTop; }
            var ey = curY;
            var msg = el.BindingKey == "InvoiceDetails" ? "No invoices entered." : "No payments received against this invoice.";
            res.Pages[curPage].Add(g =>
            {
                g.DrawString(el.BindingKey == "InvoiceDetails" ? "INVOICE DETAILS" : "PAYMENT DETAILS", secFont, Ink, el.X, ey + secFont.Size);
                g.DrawString(msg, bFont, Muted, el.X, ey + titleH + bFont.Size);
            });
            res.Bounds.Add(new(curPage, el.Id, "", ElementDisplayName(el), el.X, ey, el.Width, emptyH));
            return (curPage, ey + emptyH);
        }

        var invLineH = bFont.Size * 1.32;
        if (curY + titleH + (invListLines.Count > 0 ? 6.0 + invLineH : 0.0) + headH + rowH > contentBottom && curY > contentTop + 2.0)
        {
            curPage++;
            while (res.Pages.Count <= curPage) res.Pages.Add([]);
            curY = contentTop;
            pageStartY = curY;
        }

        void EmitTableHeader(int pg, double yPos, bool showTitle, bool drawInvListInline)
        {
            var yDraw = yPos;
            var hx = el.X;
            res.Pages[pg].Add(g =>
            {
                if (showTitle)
                {
                    if (el.BindingKey == "InvoiceDetails")
                    {
                        var cutoffPrefix = result.PrincipalDue <= 0m
                            ? $"Interest on overdue payments through {Format.PdfDate(result.CalculatedUpTo)} "
                            : $"Interest on overdue balances through {Format.PdfDate(result.CalculatedUpTo)} ";
                        var cutoffSuffix = $"({result.GraceDays} days | {result.AnnualRatePercent:0.##}% p.a.)";
                        g.DrawString("Invoice details", secFont, DesignCNavyBrush, el.X, yDraw + secFont.Size);
                        var sufW = g.MeasureString(cutoffSuffix, subBoldFont).Width;
                        g.DrawString(cutoffSuffix, subBoldFont, Ink, new XRect(el.X + el.Width - sufW - 2, yDraw + 2, sufW + 2, titleH), XStringFormats.TopRight);
                        g.DrawString(cutoffPrefix, subFont, Muted, new XRect(el.X + 100, yDraw + 2, el.Width - 100 - sufW - 2, titleH), XStringFormats.TopRight);
                        if (drawInvListInline && invListH > 0)
                        {
                            var bPen = new XPen(ParseXColor(bStyle.BorderColorHex, XColor.FromArgb(208, 213, 219)), Math.Max(0.4, bStyle.BorderThickness));
                            var ly = yDraw + titleH;
                            g.DrawLine(bPen, el.X, ly, el.X + el.Width, ly);
                            ly += 6.0;
                            g.DrawString(invListLbl, bBoldFont, Muted, el.X, ly + bFont.Size);
                            for (var li = 0; li < invListLines.Count; li++)
                            {
                                g.DrawString(invListLines[li], bFont, Ink, el.X + invListLblW, ly + bFont.Size);
                                ly += invLineH;
                            }
                        }
                    }
                    else
                    {
                        g.DrawString("Payment history", secFont, DesignCNavyBrush, el.X, yDraw + secFont.Size);
                        var totVal = Format.Money(result.TotalPayments);
                        var valW = g.MeasureString(totVal, bBoldFont).Width;
                        g.DrawString(totVal, bBoldFont, DesignCNavyBrush, new XRect(el.X + el.Width - valW - 2, yDraw + 1, valW + 2, titleH), XStringFormats.TopRight);
                        g.DrawString("Total received  ", subFont, Muted, new XRect(el.X + 120, yDraw + 2, el.Width - 120 - valW - 4, titleH), XStringFormats.TopRight);
                    }
                }
                if (drawInvListInline || el.BindingKey != "InvoiceDetails")
                {
                    var hy = showTitle ? yDraw + titleH + (drawInvListInline ? invListH : 0.0) : yDraw;
                    var hFill = ParseXColor(hStyle.FillColorHex, XColor.FromArgb(239, 242, 245));
                    var hPen = new XPen(ParseXColor(hStyle.BorderColorHex, XColor.FromArgb(208, 213, 219)), Math.Max(0.4, hStyle.BorderThickness));
                    var hBrush = new XSolidBrush(ParseXColor(hStyle.TextColorHex, XColor.FromArgb(20, 28, 38)));
                    g.DrawRectangle(new XSolidBrush(hFill), el.X, hy, el.Width, headH);
                    g.DrawLine(hPen, el.X, hy, el.X + el.Width, hy);
                    g.DrawLine(hPen, el.X, hy + headH, el.X + el.Width, hy + headH);

                    var cx = hx;
                    var hTopPad = (headH - hFont.Size) * 0.45;
                    foreach (var col in cols)
                    {
                        var cw = col.Width * colScale;
                        var fmt = col.Align == "Right" ? XStringFormats.TopRight : col.Align == "Center" ? XStringFormats.TopCenter : XStringFormats.TopLeft;
                        g.DrawString(col.Header, hFont, hBrush, new XRect(cx + 4, hy + hTopPad, Math.Max(8, cw - 8), headH), fmt);
                        cx += cw;
                    }
                }
            });
        }

        var fitsInvListInline = curY + titleH + invListH + headH + rowH <= contentBottom;
        if (fitsInvListInline || el.BindingKey != "InvoiceDetails")
        {
            EmitTableHeader(curPage, curY, true, true);
            curY += titleH + invListH + headH;
        }
        else
        {
            EmitTableHeader(curPage, curY, true, false);
            var bPenInline = new XPen(ParseXColor(bStyle.BorderColorHex, XColor.FromArgb(208, 213, 219)), Math.Max(0.4, bStyle.BorderThickness));
            var ruleY = curY + titleH;
            res.Pages[curPage].Add(g => g.DrawLine(bPenInline, el.X, ruleY, el.X + el.Width, ruleY));
            curY += titleH + 6.0;
            for (var li = 0; li < invListLines.Count; li++)
            {
                if (curY + invLineH > contentBottom)
                {
                    res.Bounds.Add(new(curPage, el.Id, "", ElementDisplayName(el), el.X, pageStartY, el.Width, Math.Max(20, curY - pageStartY)));
                    curPage++;
                    while (res.Pages.Count <= curPage) res.Pages.Add([]);
                    curY = contentTop;
                    pageStartY = curY;
                }
                var lineText = invListLines[li];
                var lineY = curY;
                var drawLbl = li == 0;
                res.Pages[curPage].Add(g =>
                {
                    if (drawLbl) g.DrawString(invListLbl, bBoldFont, Muted, el.X, lineY + bFont.Size);
                    g.DrawString(lineText, bFont, Ink, el.X + invListLblW, lineY + bFont.Size);
                });
                curY += invLineH;
            }
            curY += 4.0;
            if (curY + headH + rowH > contentBottom)
            {
                res.Bounds.Add(new(curPage, el.Id, "", ElementDisplayName(el), el.X, pageStartY, el.Width, Math.Max(20, curY - pageStartY)));
                curPage++;
                while (res.Pages.Count <= curPage) res.Pages.Add([]);
                curY = contentTop;
                pageStartY = curY;
            }
            var hyOnly = curY;
            res.Pages[curPage].Add(g =>
            {
                var hFill = ParseXColor(hStyle.FillColorHex, XColor.FromArgb(239, 242, 245));
                var hPen = new XPen(ParseXColor(hStyle.BorderColorHex, XColor.FromArgb(208, 213, 219)), Math.Max(0.4, hStyle.BorderThickness));
                var hBrush = new XSolidBrush(ParseXColor(hStyle.TextColorHex, XColor.FromArgb(20, 28, 38)));
                g.DrawRectangle(new XSolidBrush(hFill), el.X, hyOnly, el.Width, headH);
                g.DrawLine(hPen, el.X, hyOnly, el.X + el.Width, hyOnly);
                g.DrawLine(hPen, el.X, hyOnly + headH, el.X + el.Width, hyOnly + headH);
                var cx = el.X;
                var hTopPad = (headH - hFont.Size) * 0.45;
                foreach (var col in cols)
                {
                    var cw = col.Width * colScale;
                    var fmt = col.Align == "Right" ? XStringFormats.TopRight : col.Align == "Center" ? XStringFormats.TopCenter : XStringFormats.TopLeft;
                    g.DrawString(col.Header, hFont, hBrush, new XRect(cx + 4, hyOnly + hTopPad, Math.Max(8, cw - 8), headH), fmt);
                    cx += cw;
                }
            });
            curY += headH;
        }

        var rowPen = new XPen(ParseXColor(bStyle.BorderColorHex, XColor.FromArgb(208, 213, 219)), Math.Max(0.4, bStyle.BorderThickness));
        var rowBrush = new XSolidBrush(ParseXColor(bStyle.TextColorHex, XColor.FromArgb(20, 28, 38)));
        for (var ri = 0; ri < rows.Count; ri++)
        {
            var (cells, isBoldRow) = rows[ri];
            var isInvTotal = el.BindingKey == "InvoiceDetails" && isBoldRow;
            var rH = isInvTotal ? headH : rowH;
            if (curY + rH > contentBottom)
            {
                res.Bounds.Add(new(curPage, el.Id, "", ElementDisplayName(el), el.X, pageStartY, el.Width, Math.Max(20, curY - pageStartY)));
                curPage++;
                while (res.Pages.Count <= curPage) res.Pages.Add([]);
                curY = contentTop;
                pageStartY = curY;
                EmitTableHeader(curPage, curY, false, true);
                curY += headH;
            }

            var ry = curY;
            res.Pages[curPage].Add(g =>
            {
                if (isInvTotal)
                    g.DrawRectangle(TableHeadBg, el.X, ry, el.Width, rH);
                var cx = el.X;
                var rTopPad = (rH - bFont.Size) * 0.45;
                foreach (var col in cols)
                {
                    var cw = col.Width * colScale;
                    var val = cells.GetValueOrDefault(col.Key, "");
                    var fmt = col.Align == "Right" ? XStringFormats.TopRight : col.Align == "Center" ? XStringFormats.TopCenter : XStringFormats.TopLeft;
                    var cellFont = isInvTotal || (isBoldRow && col.Key == "Remaining") ? bBoldFont : bFont;
                    g.DrawString(val, cellFont, rowBrush, new XRect(cx + 4, ry + rTopPad, Math.Max(8, cw - 8), rH), fmt);
                    cx += cw;
                }
                g.DrawLine(rowPen, el.X, ry + rH, el.X + el.Width, ry + rH);
            });
            curY += rH;
        }

        res.Bounds.Add(new(curPage, el.Id, "", ElementDisplayName(el), el.X, pageStartY, el.Width, Math.Max(20, curY - pageStartY)));
        return (curPage, curY);
    }

    private static void DrawSingleInvoiceTableAt(
        XGraphics g, PrintLayoutElement el, CalculationResult result, Dictionary<string, string> f,
        XFont bFont, XFont bBoldFont, XFont secFont, XFont subFont,
        PrintTextStyle bStyle, double headH, double rowH, double y)
    {
        var bPen = new XPen(ParseXColor(bStyle.BorderColorHex, XColor.FromArgb(208, 213, 219)), Math.Max(0.4, bStyle.BorderThickness));
        var bBrush = new XSolidBrush(ParseXColor(bStyle.TextColorHex, XColor.FromArgb(20, 28, 38)));

        var cutoffPhrase = result.PrincipalDue <= 0m
            ? $"Interest on overdue payments through {Format.PdfDate(result.CalculatedUpTo)}"
            : $"Interest on overdue balances through {Format.PdfDate(result.CalculatedUpTo)}";

        g.DrawString("Invoice details", secFont, DesignCNavyBrush, el.X, y + secFont.Size);
        g.DrawString(cutoffPhrase, subFont, Muted, new XRect(el.X + 120, y + 2, el.Width - 120, headH), XStringFormats.TopRight);
        y += headH;
        g.DrawLine(bPen, el.X, y, el.X + el.Width, y);
        y += 8;

        var billDate = DateOnly.TryParseExact(F(f, "bill"), ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var bd) ? bd : result.DueDate.AddDays(-result.GraceDays);
        var invNumbers = result.Bills.Count > 0
            ? string.Join(", ", result.Bills.Select(b => b.Number.Trim()).Where(n => n.Length > 0))
            : F(f, "invoice");
        var isPluralInv = result.Bills.Count > 1 || invNumbers.Contains(',');
        var invLabel = isPluralInv ? "Invoice nos." : "Invoice no.";

        var colGap = el.Width < 540 ? 20.0 : 28.0;
        var colW = (el.Width - colGap) / 2.0;
        var rightX = el.X + colW + colGap;

        var invLines = WrapLines(g, invNumbers, colW * 0.55, bFont);
        var lineH = bFont.Size * 1.32;
        var firstRowH = Math.Max(rowH, invLines.Count * lineH + 3.0);

        g.DrawString(invLabel, bBoldFont, Muted, el.X, y + bFont.Size);
        for (var li = 0; li < invLines.Count; li++)
            g.DrawString(invLines[li], bFont, bBrush, new XRect(el.X + colW * 0.45, y + 1 + li * lineH, colW * 0.55, lineH), XStringFormats.TopRight);
        g.DrawString("Invoice amount", bBoldFont, Muted, rightX, y + bFont.Size);
        g.DrawString(Format.Money(result.Gross), bFont, bBrush, new XRect(rightX + colW * 0.45, y + 1, colW * 0.55, rowH), XStringFormats.TopRight);
        y += firstRowH;

        var leftRows = new (string L, string V)[] { ("Invoice date", Format.PdfDate(billDate)), ("Due date", Format.PdfDate(result.DueDate)) };
        var rightRows = new (string L, string V)[] { ("Credit period", $"{result.GraceDays} days"), ("Interest rate", $"{result.AnnualRatePercent:0.##}% p.a.") };

        for (var i = 0; i < 2; i++)
        {
            g.DrawString(leftRows[i].L, bBoldFont, Muted, el.X, y + bFont.Size);
            g.DrawString(leftRows[i].V, bFont, bBrush, new XRect(el.X + colW * 0.45, y + 1, colW * 0.55, rowH), XStringFormats.TopRight);
            g.DrawString(rightRows[i].L, bBoldFont, Muted, rightX, y + bFont.Size);
            g.DrawString(rightRows[i].V, bFont, bBrush, new XRect(rightX + colW * 0.45, y + 1, colW * 0.55, rowH), XStringFormats.TopRight);
            y += rowH;
        }
    }

    private static (double MeasuredH, Action<XGraphics, double, double> Draw, List<MeasuredRect> SubBounds) MeasureSingleElement(
        XGraphics mg,
        PrintLayoutElement el,
        NoteSnapshot note,
        CalculationResult result,
        CompanyData company,
        string copyLabel,
        decimal unpaidPreviousNotes,
        bool isA5,
        string totalPagesToken,
        string pageNoToken)
    {
        var subs = new List<MeasuredRect>();

        if (el.Kind == "Line")
        {
            var pen = new XPen(ParseXColor(el.BorderColorHex, XColor.FromArgb(45, 58, 75)), Math.Max(0.4, el.BorderThickness));
            return (Math.Max(1.0, el.Height), (g, dx, dy) =>
            {
                if (el.Width >= el.Height)
                    g.DrawLine(pen, dx, dy + el.Height / 2.0, dx + el.Width, dy + el.Height / 2.0);
                else
                    g.DrawLine(pen, dx + el.Width / 2.0, dy, dx + el.Width / 2.0, dy + el.Height);
            }, subs);
        }

        if (el.Kind == "Box")
        {
            return (Math.Max(4.0, el.Height), (g, dx, dy) =>
            {
                var r = new XRect(dx, dy, el.Width, el.Height);
                if (!string.IsNullOrWhiteSpace(el.FillColorHex) && !el.FillColorHex.Equals("Transparent", StringComparison.OrdinalIgnoreCase))
                    g.DrawRectangle(new XSolidBrush(ParseXColor(el.FillColorHex, ColorsWhite())), r);
                if (el.BorderThickness > 0)
                    g.DrawRectangle(new XPen(ParseXColor(el.BorderColorHex, XColor.FromArgb(208, 213, 219)), el.BorderThickness), r);
            }, subs);
        }

        if (el.Kind == "Text")
        {
            var text = ExpandCustomTokens(el.Label, company, note, result, copyLabel, pageNoToken, totalPagesToken);
            if (el.Id == "cname") text = text.ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(text))
                return (0.0, (_, _, _) => { }, subs);

            var font = MakeElementFont(el);
            var lineH = Math.Max(8.0, el.FontSize * 1.28);
            var brush = new XSolidBrush(ParseXColor(el.TextColorHex, XColor.FromArgb(20, 28, 38)));
            var lines = el.Width > 30 ? WrapLines(mg, text, el.Width, font) : [text];
            var h = Math.Max(el.Height, lines.Count * lineH);
            return (h, (g, dx, dy) =>
            {
                if (!string.IsNullOrWhiteSpace(el.FillColorHex) && !el.FillColorHex.Equals("Transparent", StringComparison.OrdinalIgnoreCase))
                    g.DrawRectangle(new XSolidBrush(ParseXColor(el.FillColorHex, ColorsWhite())), dx, dy, el.Width, h);
                if (el.BorderThickness > 0)
                    g.DrawRectangle(new XPen(ParseXColor(el.BorderColorHex, XColor.FromArgb(208, 213, 219)), el.BorderThickness), dx, dy, el.Width, h);

                var fmt = el.TextAlign switch { "Center" => XStringFormats.TopCenter, "Right" => XStringFormats.TopRight, _ => XStringFormats.TopLeft };
                if (lines.Count == 1 && el.TextAlign != "Left")
                    g.DrawString(lines[0], font, brush, new XRect(dx, dy, el.Width, h), fmt);
                else
                {
                    var cy = dy;
                    foreach (var ln in lines)
                    {
                        if (el.TextAlign != "Left")
                            g.DrawString(ln, font, brush, new XRect(dx, cy, el.Width, lineH), fmt);
                        else
                            g.DrawString(ln, font, brush, dx, cy + font.Size * 0.85);
                        cy += lineH;
                    }
                }
            }, subs);
        }

        if (el.BindingKey == "CompanyLogo")
        {
            if (string.IsNullOrWhiteSpace(company.Logo))
                return (0.0, (_, _, _) => { }, subs);

            return (el.Height, (g, dx, dy) =>
            {
                try
                {
                    var comma = company.Logo.IndexOf(',');
                    var bytes = Convert.FromBase64String(company.Logo[(comma + 1)..]);
                    using var ms = new MemoryStream(bytes);
                    using var img = XImage.FromStream(ms);
                    var sc = Math.Min(el.Width / img.PixelWidth, el.Height / img.PixelHeight);
                    var lw = img.PixelWidth * sc;
                    var lh = img.PixelHeight * sc;
                    g.DrawImage(img, dx, dy + Math.Max(0.0, (el.Height - lh) / 2.0), lw, lh);
                }
                catch { }
            }, subs);
        }

        if (el.BindingKey == "SignatureImage")
        {
            return (el.Height, (g, dx, dy) =>
            {
                if (!company.PrintSignatureImage || string.IsNullOrWhiteSpace(company.SignatureImage)) return;
                try
                {
                    var comma = company.SignatureImage.IndexOf(',');
                    var bytes = Convert.FromBase64String(company.SignatureImage[(comma + 1)..]);
                    using var ms = new MemoryStream(bytes);
                    using var img = XImage.FromStream(ms);
                    var sc = Math.Min(el.Width / img.PixelWidth, el.Height / img.PixelHeight);
                    var w = img.PixelWidth * sc;
                    var h = img.PixelHeight * sc;
                    g.DrawImage(img, dx + (el.Width - w) / 2.0, dy + (el.Height - h) / 2.0, w, h);
                }
                catch { }
            }, subs);
        }

        if (el.BindingKey == "DesignCContactStrip")
        {
            return (el.Height, (g, dx, dy) =>
            {
                g.DrawLine(DesignCFineRule, dx, dy, dx + el.Width, dy);
                DrawDesignCContactRow(g, company, dx, dy, el.Width, el.Height, el.FontSize);
                g.DrawLine(DesignCNavyRule, dx, dy + el.Height, dx + el.Width, dy + el.Height);
            }, subs);
        }

        if (el.BindingKey == "DesignCFooterStrip")
        {
            return (el.Height, (g, dx, dy) =>
            {
                if (int.TryParse(totalPagesToken, out var tp) && tp <= 1) return;
                var pageF = SafeFont(string.IsNullOrWhiteSpace(el.FontFamily) ? "IBM Plex Sans" : el.FontFamily, el.FontSize > 0 ? el.FontSize : (isA5 ? 7.6 : 9.3), XFontStyleEx.Regular);
                g.DrawString($"Page {pageNoToken} of {totalPagesToken}", pageF, Ink, new XRect(dx, dy, el.Width, el.Height), XStringFormats.TopCenter);
            }, subs);
        }

        if (el.BindingKey == "BankDetails")
            return MeasureBankDetailsBlock(el, company, isA5, subs);

        if (el.BindingKey is "InterestSummary" or "AmountPayable")
            return MeasureSummaryBlock(mg, el, result, unpaidPreviousNotes, isA5, subs);

        return (el.Height, (_, _, _) => { }, subs);
    }

    private static PrintLayoutElement CloneHeaderTextEl(PrintLayoutElement el, double x, double y, double width, string align) => new()
    {
        Id = el.Id, Kind = el.Kind, BindingKey = el.BindingKey, Label = el.Label,
        X = x, Y = y, Width = width, Height = el.Height,
        FontSize = el.FontSize, FontFamily = el.FontFamily, IsBold = el.IsBold, IsItalic = el.IsItalic,
        TextAlign = align, TextColorHex = el.TextColorHex, BorderColorHex = el.BorderColorHex,
        FillColorHex = el.FillColorHex, BorderThickness = el.BorderThickness, IsVisible = el.IsVisible
    };

    private static (double MeasuredH, Action<XGraphics, double, double> Draw, List<MeasuredRect> SubBounds) MeasureBankDetailsBlock(
        PrintLayoutElement el, CompanyData company, bool isA5, List<MeasuredRect> subs)
    {
        if (!company.PrintBankDetails)
            return (0.0, (_, _, _) => { }, subs);

        var accounts = company.BankAccounts.Where(b => b.IsSelected && (!string.IsNullOrWhiteSpace(b.BankName) || !string.IsNullOrWhiteSpace(b.AccountNumber))).Take(4).ToList();
        if (accounts.Count == 0)
            return (0.0, (_, _, _) => { }, subs);

        var subHead = el.SubElements.FirstOrDefault(s => s.BindingKey == "Heading");
        var subName = el.SubElements.FirstOrDefault(s => s.BindingKey == "BankName");
        var subAc = el.SubElements.FirstOrDefault(s => s.BindingKey == "AccountNumber");
        var subIfsc = el.SubElements.FirstOrDefault(s => s.BindingKey == "IfscCode");
        var subBranch = el.SubElements.FirstOrDefault(s => s.BindingKey == "Branch");
        var subSep = el.SubElements.FirstOrDefault(s => s.BindingKey == "Separator");
        var subBorder = el.SubElements.FirstOrDefault(s => s.BindingKey == "Border");

        var headH = (subHead?.IsVisible ?? true) ? Math.Max(14.0, (subHead?.FontSize ?? 11.5) + el.Padding * 1.2) : 0.0;
        var rowH = Math.Max(14.0, Math.Max(subName?.FontSize ?? 10.5, Math.Max(subAc?.FontSize ?? 10.5, subIfsc?.FontSize ?? 10.5)) + el.RowSpacing * 2.0);
        var boxH = Math.Max(el.Height, headH + accounts.Count * rowH + el.Padding * 0.8);

        if (subHead is { IsVisible: true })
            subs.Add(new(0, subHead.Id, el.Id, "Heading", subHead.X, 0, subHead.Width, headH, true));
        if (subName is { IsVisible: true })
            subs.Add(new(0, subName.Id, el.Id, "Bank Name", subName.X, headH + 2, subName.Width, rowH, true));
        if (subAc is { IsVisible: true })
            subs.Add(new(0, subAc.Id, el.Id, "Account No.", subAc.X, headH + 2, subAc.Width, rowH, true));
        if (subIfsc is { IsVisible: true })
            subs.Add(new(0, subIfsc.Id, el.Id, "IFSC Code", subIfsc.X, headH + 2, subIfsc.Width, rowH, true));
        if (subBranch is { IsVisible: true })
            subs.Add(new(0, subBranch.Id, el.Id, "Branch", subBranch.X, headH + 2, subBranch.Width, rowH, true));

        return (boxH, (g, dx, dy) =>
        {
            var borderPen = new XPen(ParseXColor(subBorder?.BorderColorHex ?? el.BorderColorHex, XColor.FromArgb(208, 213, 219)), Math.Max(0.4, subBorder?.BorderThickness ?? 0.6));
            if (subHead is { IsVisible: true })
            {
                g.DrawRectangle(TableHeadBg, dx, dy, el.Width, headH);
                g.DrawLine(borderPen, dx, dy, dx + el.Width, dy);
                g.DrawLine(borderPen, dx, dy + headH, dx + el.Width, dy + headH);
                var hf = MakeElementFont(subHead);
                g.DrawString(string.IsNullOrWhiteSpace(subHead.Label) ? "BANK DETAILS" : subHead.Label, hf, new XSolidBrush(ParseXColor(subHead.TextColorHex, XColor.FromArgb(20, 28, 38))), dx + subHead.X, dy + headH * 0.72);
            }

            var ry = dy + headH + 2.0;
            var logoSz = isA5 ? 10.5 : 13.0;

            for (var ai = 0; ai < accounts.Count; ai++)
            {
                var b = accounts[ai];
                if (subName is { IsVisible: true })
                {
                    if (!string.IsNullOrWhiteSpace(b.BankName))
                    {
                        try
                        {
                            var logoBytes = IndianBanks.CreateLogoPngBytes(b.BankName, 64);
                            using var ms = new MemoryStream(logoBytes);
                            using var logoImg = XImage.FromStream(ms);
                            var sc = Math.Min(logoSz / logoImg.PixelWidth, logoSz / logoImg.PixelHeight);
                            var lw = logoImg.PixelWidth * sc;
                            var lh = logoImg.PixelHeight * sc;
                            g.DrawImage(logoImg, dx + 8 + (logoSz - lw) / 2.0, ry + (rowH - lh) / 2.0, lw, lh);
                        }
                        catch { }
                    }
                    var nf = MakeElementFont(subName);
                    g.DrawString(Truncate(b.BankName, 22), nf, new XSolidBrush(ParseXColor(subName.TextColorHex, XColor.FromArgb(20, 28, 38))), dx + subName.X, ry + rowH * 0.72);
                }

                if (subAc is { IsVisible: true } && !string.IsNullOrWhiteSpace(b.AccountNumber))
                {
                    var af = MakeElementFont(subAc);
                    var txt = (string.IsNullOrWhiteSpace(subAc.Label) ? "A/C: {AccountNumber}" : subAc.Label).Replace("{AccountNumber}", b.AccountNumber, StringComparison.OrdinalIgnoreCase);
                    g.DrawString(txt, af, new XSolidBrush(ParseXColor(subAc.TextColorHex, XColor.FromArgb(20, 28, 38))), dx + subAc.X, ry + rowH * 0.72);
                }

                if (subIfsc is { IsVisible: true } && !string.IsNullOrWhiteSpace(b.IfscCode))
                {
                    var iff = MakeElementFont(subIfsc);
                    var txt = (string.IsNullOrWhiteSpace(subIfsc.Label) ? "IFSC: {IfscCode}" : subIfsc.Label).Replace("{IfscCode}", b.IfscCode, StringComparison.OrdinalIgnoreCase);
                    g.DrawString(txt, iff, new XSolidBrush(ParseXColor(subIfsc.TextColorHex, XColor.FromArgb(20, 28, 38))), dx + subIfsc.X, ry + rowH * 0.72);
                }

                if (subBranch is { IsVisible: true } && !string.IsNullOrWhiteSpace(b.Branch))
                {
                    var bf = MakeElementFont(subBranch);
                    var txt = (string.IsNullOrWhiteSpace(subBranch.Label) ? "{Branch}" : subBranch.Label).Replace("{Branch}", Truncate(b.Branch, 14), StringComparison.OrdinalIgnoreCase);
                    var fmt = subBranch.TextAlign == "Right" ? XStringFormats.TopRight : XStringFormats.TopLeft;
                    g.DrawString(txt, bf, new XSolidBrush(ParseXColor(subBranch.TextColorHex, XColor.FromArgb(82, 96, 112))), new XRect(dx + subBranch.X, ry + 3, subBranch.Width, rowH), fmt);
                }

                ry += rowH;
                if (subSep is { IsVisible: true } && ai < accounts.Count - 1)
                {
                    var sepPen = new XPen(ParseXColor(subSep.BorderColorHex, XColor.FromArgb(208, 213, 219)), Math.Max(0.4, subSep.BorderThickness));
                    g.DrawLine(sepPen, dx + subSep.X, ry, dx + subSep.X + subSep.Width, ry);
                }
                else if (!(subSep?.IsVisible ?? false) && ai < accounts.Count - 1 && !string.Equals(accounts[ai].BankName?.Trim(), accounts[ai + 1].BankName?.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    g.DrawLine(borderPen, dx, ry, dx + el.Width, ry);
                }
            }

            if (subBorder is { IsVisible: true })
                g.DrawLine(borderPen, dx, dy + boxH, dx + el.Width, dy + boxH);
        }, subs);
    }

    private static (double MeasuredH, Action<XGraphics, double, double> Draw, List<MeasuredRect> SubBounds) MeasureSummaryBlock(
        XGraphics mg, PrintLayoutElement el, CalculationResult result, decimal unpaidPreviousNotes, bool isA5, List<MeasuredRect> subs)
    {
        var isPay = el.BindingKey == "AmountPayable";
        var dnLabel = result.GstOnInterest > 0m ? "Debit note including GST" : "Debit note value";
        var rows = new List<(string Label, string Value, bool IsBold, bool RuleAbove)>();
        if (!isPay)
        {
            var paymentRows = result.Rows.Where(r => r.Payment > 0m).ToList();
            var hasPeriodSplit = false;
            if (paymentRows.Count > 0 && result.InterestUpToLastPayment > 0m)
            {
                var lastPayDate = paymentRows.Max(r => r.To);
                rows.Add(($"Through last payment ({Format.PdfDate(lastPayDate)})", Format.Money(result.InterestUpToLastPayment), false, false));
                hasPeriodSplit = true;
                if (result.PrincipalDue > 0m && result.AdditionalInterestOnPrincipal > 0m)
                {
                    var addRow = result.Rows.LastOrDefault(r => r.Payment == 0m && r.Interest > 0m);
                    var addFrom = addRow is not null ? addRow.From : lastPayDate.AddDays(1);
                    rows.Add(($"{Format.PdfDate(addFrom)} to {Format.PdfDate(result.CalculatedUpTo)}", Format.Money(result.AdditionalInterestOnPrincipal), false, false));
                }
            }
            else if (result.PrincipalDue > 0m && result.TotalPayments <= 0m && result.InterestBeforeGst > 0m)
            {
                var firstUnpaid = result.Rows.FirstOrDefault(r => r.Interest > 0m);
                var fromDt = firstUnpaid is not null ? firstUnpaid.From : result.DueDate.AddDays(1);
                rows.Add(($"{Format.PdfDate(fromDt)} to {Format.PdfDate(result.CalculatedUpTo)}", Format.Money(result.InterestBeforeGst), false, false));
                hasPeriodSplit = true;
            }
            rows.Add(("Interest before GST", Format.Money(result.InterestBeforeGst), false, hasPeriodSplit));
            if (result.PreviouslyChargedInterest > 0m)
            {
                rows.Add(("Less: Previously charged", "−" + Format.Money(result.PreviouslyChargedInterest), false, false));
                rows.Add(("Net taxable interest", Format.Money(Math.Max(0m, result.InterestBeforeGst - result.PreviouslyChargedInterest)), true, false));
            }
            if (result.TaxBreakdowns.Count > 1)
            {
                foreach (var tb in result.TaxBreakdowns.Where(tb => tb.TotalTax > 0m))
                    rows.Add((tb.TaxTreatment == TaxTreatments.Igst ? $"IGST at {tb.IgstRate:0.##}%" : $"CGST + SGST at {tb.GstPercent:0.##}%", Format.Money(tb.TotalTax), false, false));
            }
            else if (result.TaxTreatment == TaxTreatments.Igst && result.IgstAmount > 0m)
                rows.Add(($"IGST at {result.IgstRate:0.##}%", Format.Money(result.IgstAmount), false, false));
            else if (result.GstOnInterest > 0m)
            {
                rows.Add(($"CGST at {result.CgstRate:0.##}%", Format.Money(result.CgstAmount), false, false));
                rows.Add(($"SGST at {result.SgstRate:0.##}%", Format.Money(result.SgstAmount), false, false));
            }
            if (result.InterestRoundOff != 0m)
                rows.Add(("Round-off adjustment", FormatSignedMoney(result.InterestRoundOff), false, false));
        }
        else
        {
            rows.Add(("Invoice amount", Format.Money(result.Gross), false, false));
            if (result.TotalPayments > 0m)
                rows.Add(("Payments received", "−" + Format.Money(result.TotalPayments), false, false));
            rows.Add(("Outstanding principal", Format.Money(result.PrincipalDue), true, result.TotalPayments > 0m));
            if (unpaidPreviousNotes > 0m)
                rows.Add(("Prev. unpaid debit notes", "+" + Format.Money(unpaidPreviousNotes), false, false));
            rows.Add((dnLabel, "+" + Format.Money(result.InterestDue), false, false));
            if (result.InterestReceived > 0m)
                rows.Add(("Less: Interest paid / credit", "−" + Format.Money(result.InterestReceived), false, false));
            if (result.ExcessCredit > 0m)
                rows.Add(("Excess credit balance", Format.Money(result.ExcessCredit), false, false));
        }

        var subHead = el.SubElements.FirstOrDefault(s => s.BindingKey == "Heading");
        var subRowLbl = el.SubElements.FirstOrDefault(s => s.BindingKey == "RowLabel");
        var subRowVal = el.SubElements.FirstOrDefault(s => s.BindingKey == "RowValue");
        var subTotLbl = el.SubElements.FirstOrDefault(s => s.BindingKey == "TotalLabel");
        var subTotVal = el.SubElements.FirstOrDefault(s => s.BindingKey == "TotalValue");
        var subSep = el.SubElements.FirstOrDefault(s => s.BindingKey == "Separator");
        var subBorder = el.SubElements.FirstOrDefault(s => s.BindingKey == "Border");

        var headH = (subHead?.IsVisible ?? true) ? Math.Max(14.0, (subHead?.FontSize ?? (isA5 ? 10.0 : 12.0)) + 6.0) : 0.0;
        var rowH = Math.Max(13.0, Math.Max(subRowLbl?.FontSize ?? (isA5 ? 8.8 : 10.5), subRowVal?.FontSize ?? (isA5 ? 8.8 : 10.5)) + el.RowSpacing * 1.6);
        var rulePad = rows.Count(r => r.RuleAbove) * 4.0;
        var wordsText = !isPay ? NumberToWords.Rupees(result.InterestIncludingGst) : "";
        var wordsFont = SafeFont(el.FontFamily, isA5 ? 8.2 : 9.8, XFontStyleEx.Regular);
        var wordsLineH = isA5 ? 11.0 : 13.0;
        var wordsLines = !isPay ? WrapLines(mg, wordsText, el.Width, wordsFont).Count : 0;
        var footH = isPay
            ? (isA5 ? 30.0 : 38.0)
            : Math.Max(20.0, (subTotVal?.FontSize ?? 11.0) + 10.0) + wordsLines * wordsLineH + 4.0;
        var boxH = Math.Max(el.Height, headH + 8 + rows.Count * rowH + rulePad + footH);

        if (subHead is { IsVisible: true })
            subs.Add(new(0, subHead.Id, el.Id, "Heading", subHead.X, 0, subHead.Width, headH, true));
        if (subRowLbl is { IsVisible: true })
            subs.Add(new(0, subRowLbl.Id, el.Id, "Row Labels", subRowLbl.X, headH + 4, subRowLbl.Width, rows.Count * rowH, true));
        if (subRowVal is { IsVisible: true })
            subs.Add(new(0, subRowVal.Id, el.Id, "Row Values", subRowVal.X, headH + 4, subRowVal.Width, rows.Count * rowH, true));
        if (subTotLbl is { IsVisible: true })
            subs.Add(new(0, subTotLbl.Id, el.Id, "Total Label", subTotLbl.X, boxH - footH, subTotLbl.Width, footH, true));
        if (subTotVal is { IsVisible: true })
            subs.Add(new(0, subTotVal.Id, el.Id, "Total Value", subTotVal.X, boxH - footH, subTotVal.Width, footH, true));

        return (boxH, (g, dx, dy) =>
        {
            var bPen = new XPen(ParseXColor(subBorder?.BorderColorHex ?? "#D0D5DB", XColor.FromArgb(208, 213, 219)), Math.Max(0.4, subBorder?.BorderThickness ?? 0.6));
            if (subBorder is { IsVisible: true })
                g.DrawRectangle(bPen, XBrushes.White, dx, dy, el.Width, boxH);
            if (subHead is { IsVisible: true })
            {
                var hf = MakeElementFont(subHead);
                var title = string.IsNullOrWhiteSpace(subHead.Label) ? (isPay ? "Balance summary" : "Interest breakdown") : subHead.Label;
                g.DrawString(title, hf, new XSolidBrush(ParseXColor(subHead.TextColorHex, DesignCNavy)), dx + subHead.X, dy + hf.Size);
                g.DrawLine(bPen, dx, dy + headH, dx + el.Width, dy + headH);
            }

            var ry = dy + headH + 7;
            foreach (var (lbl, val, isB, ruleAbove) in rows)
            {
                if (ruleAbove)
                {
                    g.DrawLine(bPen, dx, ry - 2, dx + el.Width, ry - 2);
                    ry += 4;
                }
                if (subRowLbl is { IsVisible: true })
                {
                    var lf = MakeElementFont(subRowLbl);
                    g.DrawString(lbl, lf, new XSolidBrush(ParseXColor(subRowLbl.TextColorHex, XColor.FromArgb(20, 28, 38))), dx + subRowLbl.X, ry + lf.Size);
                }
                if (subRowVal is { IsVisible: true })
                {
                    var vf = MakeElementFont(subRowVal, overrideBold: isB || subRowVal.IsBold);
                    var fmt = subRowVal.TextAlign == "Left" ? XStringFormats.TopLeft : XStringFormats.TopRight;
                    g.DrawString(val, vf, new XSolidBrush(ParseXColor(subRowVal.TextColorHex, XColor.FromArgb(20, 28, 38))), new XRect(dx + subRowVal.X, ry + 1, subRowVal.Width, rowH), fmt);
                }
                ry += rowH;
            }

            if (isPay)
            {
                ry += 6;
                var payPadH = isA5 ? 8.0 : 10.0;
                var payPadV = isA5 ? 5.0 : 6.0;
                var tlf = subTotLbl is { IsVisible: true } ? MakeElementFont(subTotLbl) : SafeFont(el.FontFamily, isA5 ? 7.4 : 8.5, XFontStyleEx.Bold);
                var tvf = subTotVal is { IsVisible: true } ? MakeElementFont(subTotVal) : SafeFont(el.FontFamily, isA5 ? 13.5 : 18.0, XFontStyleEx.Bold);
                var totLbl = string.IsNullOrWhiteSpace(subTotLbl?.Label) ? "TOTAL AMOUNT PAYABLE" : subTotLbl!.Label;
                var totAmt = result.PrincipalDue + unpaidPreviousNotes + result.InterestDue;
                var totStr = Format.Money(totAmt);
                var payBoxW = Math.Min(el.Width, Math.Max(g.MeasureString(totLbl, tlf).Width, g.MeasureString(totStr, tvf).Width) + payPadH * 2.0 + 4.0);
                var payBoxX = dx + el.Width - payBoxW;
                g.DrawRectangle(DesignCStripBrush, payBoxX, ry, payBoxW, footH);
                g.DrawLine(DesignCNavyRule, payBoxX, ry, payBoxX + payBoxW, ry);
                if (subTotLbl is { IsVisible: true })
                    g.DrawString(totLbl, tlf, new XSolidBrush(ParseXColor(subTotLbl.TextColorHex, DesignCNavy)), new XRect(payBoxX + payPadH, ry + payPadV, payBoxW - payPadH * 2, 11), XStringFormats.TopRight);
                if (subTotVal is { IsVisible: true })
                    g.DrawString(totStr, tvf, new XSolidBrush(ParseXColor(subTotVal.TextColorHex, DesignCNavy)), new XRect(payBoxX + payPadH, ry + payPadV + (isA5 ? 9 : 11), payBoxW - payPadH * 2, footH - payPadV), XStringFormats.TopRight);
            }
            else
            {
                if (subSep is { IsVisible: true })
                {
                    var sPen = new XPen(ParseXColor(subSep.BorderColorHex, XColor.FromArgb(208, 213, 219)), Math.Max(0.4, subSep.BorderThickness));
                    g.DrawLine(sPen, dx, ry - 1, dx + el.Width, ry - 1);
                }
                ry += 4;
                if (subTotLbl is { IsVisible: true })
                {
                    var tlf = MakeElementFont(subTotLbl);
                    g.DrawString(dnLabel, tlf, new XSolidBrush(ParseXColor(subTotLbl.TextColorHex, DesignCNavy)), dx + subTotLbl.X, ry + tlf.Size);
                }
                if (subTotVal is { IsVisible: true })
                {
                    var tvf = MakeElementFont(subTotVal);
                    g.DrawString(Format.Money(result.InterestIncludingGst), tvf, new XSolidBrush(ParseXColor(subTotVal.TextColorHex, DesignCNavy)), new XRect(dx + subTotVal.X, ry + 1, subTotVal.Width, 18), XStringFormats.TopRight);
                }
                ry += Math.Max(18.0, (subTotVal?.FontSize ?? 11.0) + 8.0);
                DrawWrapped(g, wordsText, dx, ry, el.Width, wordsFont, wordsLineH, Muted);
            }
        }, subs);
    }

    private static List<string> WrapLines(XGraphics g, string text, double maxW, XFont font)
    {
        var lines = new List<string>();
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var line = "";
        foreach (var w in words)
        {
            var test = line.Length == 0 ? w : line + " " + w;
            if (line.Length > 0 && g.MeasureString(test, font).Width > maxW)
            {
                lines.Add(line);
                line = w;
            }
            else line = test;
        }
        if (line.Length > 0) lines.Add(line);
        if (lines.Count == 0) lines.Add("");
        return lines;
    }

    private static bool RangesOverlap(double x1, double w1, double x2, double w2) => x1 < x2 + w2 && x2 < x1 + w1;
    private static XColor ColorsWhite() => XColor.FromArgb(255, 255, 255);
    private static string ElementDisplayName(PrintLayoutElement el) => string.IsNullOrWhiteSpace(el.BindingKey) ? (string.IsNullOrWhiteSpace(el.Label) ? el.Kind : Truncate(el.Label, 24)) : el.BindingKey;

    private static XFont MakeElementFont(PrintLayoutElement el, double? overrideSize = null, bool? overrideBold = null, bool? overrideItalic = null)
    {
        var bold = overrideBold ?? el.IsBold;
        var italic = overrideItalic ?? el.IsItalic;
        var style = (bold, italic) switch
        {
            (true, true) => XFontStyleEx.BoldItalic,
            (true, false) => XFontStyleEx.Bold,
            (false, true) => XFontStyleEx.Italic,
            _ => XFontStyleEx.Regular
        };
        return SafeFont(string.IsNullOrWhiteSpace(el.FontFamily) ? "Arial" : el.FontFamily, Math.Clamp(overrideSize ?? el.FontSize, 5.0, 48.0), style);
    }

    private static XFont SafeFont(string family, double size, XFontStyleEx style)
    {
        try { return new XFont(family, size, style, UnicodeFontOpts); }
        catch { return new XFont("Arial", size, style, UnicodeFontOpts); }
    }

    private static XColor ParseXColor(string? hex, XColor fallback)
    {
        if (string.IsNullOrWhiteSpace(hex) || hex.Equals("Transparent", StringComparison.OrdinalIgnoreCase)) return fallback;
        var h = hex.Trim().TrimStart('#');
        try
        {
            if (h.Length == 6) return XColor.FromArgb(byte.Parse(h[..2], NumberStyles.HexNumber), byte.Parse(h[2..4], NumberStyles.HexNumber), byte.Parse(h[4..6], NumberStyles.HexNumber));
            if (h.Length == 8) return XColor.FromArgb(byte.Parse(h[..2], NumberStyles.HexNumber), byte.Parse(h[2..4], NumberStyles.HexNumber), byte.Parse(h[4..6], NumberStyles.HexNumber), byte.Parse(h[6..8], NumberStyles.HexNumber));
        }
        catch { }
        return fallback;
    }

    private static string ExpandCustomTokens(string text, CompanyData company, NoteSnapshot note, CalculationResult result, string copyLabel, string pageNo, string totalPages)
    {
        var f = note.Fields;
        var issueDate = DateOnly.TryParseExact(F(f, "noteDate"), ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? Format.PdfDate(d) : F(f, "noteDate");
        var stateStr = string.IsNullOrWhiteSpace(company.StateName) ? "" : string.IsNullOrWhiteSpace(company.StateCode) ? $"State: {company.StateName}" : $"State: {company.StateName} (Code: {company.StateCode})";
        var explanation = result.PrincipalDue <= 0m
            ? "Interest has been charged for payments received after the applicable credit period."
            : result.TotalPayments <= 0m
                ? $"Interest has been calculated on the outstanding invoice amount up to {Format.PdfDate(result.CalculatedUpTo)}."
                : $"Interest has been charged on overdue payments and the remaining unpaid invoice balance up to {Format.PdfDate(result.CalculatedUpTo)}.";
        var sigLabel = string.IsNullOrWhiteSpace(company.SignatoryName)
            ? (string.IsNullOrWhiteSpace(company.SignatoryDesignation) ? "Authorised Signatory" : company.SignatoryDesignation)
            : $"{company.SignatoryName} ({(string.IsNullOrWhiteSpace(company.SignatoryDesignation) ? "Authorised Signatory" : company.SignatoryDesignation)})";

        var raw = text ?? "";
        if (raw.StartsWith("Place of Supply:", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(F(f, "placeOfSupply"))) return "";
        if (raw.StartsWith("HSN / SAC:", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(company.HsnCode)) return "";
        if (raw.StartsWith("GSTIN: {BuyerGst}", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(F(f, "buyerGST"))) return "";
        if (raw.StartsWith("Tel:", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(company.Mobile)) return "";
        if (raw.StartsWith("Email:", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(company.Email)) return "";

        return raw
            .Replace("{CompanyName}", company.Name, StringComparison.OrdinalIgnoreCase)
            .Replace("{CompanyAddress}", company.Address, StringComparison.OrdinalIgnoreCase)
            .Replace("{CompanyGst}", company.Gst, StringComparison.OrdinalIgnoreCase)
            .Replace("{CompanyState}", stateStr, StringComparison.OrdinalIgnoreCase)
            .Replace("{CompanyMobile}", company.Mobile.Trim(), StringComparison.OrdinalIgnoreCase)
            .Replace("{CompanyEmail}", company.Email.Trim(), StringComparison.OrdinalIgnoreCase)
            .Replace("{Buyer}", F(f, "buyer"), StringComparison.OrdinalIgnoreCase)
            .Replace("{BuyerAddress}", F(f, "buyerAddress"), StringComparison.OrdinalIgnoreCase)
            .Replace("{BuyerCityState}", F(f, "buyerCityState"), StringComparison.OrdinalIgnoreCase)
            .Replace("{BuyerGst}", F(f, "buyerGST"), StringComparison.OrdinalIgnoreCase)
            .Replace("{NoteNo}", F(f, "noteNo"), StringComparison.OrdinalIgnoreCase)
            .Replace("{NoteDate}", issueDate, StringComparison.OrdinalIgnoreCase)
            .Replace("{PlaceOfSupply}", F(f, "placeOfSupply"), StringComparison.OrdinalIgnoreCase)
            .Replace("{HsnCode}", company.HsnCode.Trim(), StringComparison.OrdinalIgnoreCase)
            .Replace("{Explanation}", explanation, StringComparison.OrdinalIgnoreCase)
            .Replace("{AmountInWords}", NumberToWords.Rupees(result.InterestIncludingGst), StringComparison.OrdinalIgnoreCase)
            .Replace("{SignatoryLabel}", sigLabel, StringComparison.OrdinalIgnoreCase)
            .Replace("{PageNo}", pageNo, StringComparison.OrdinalIgnoreCase)
            .Replace("{TotalPages}", totalPages, StringComparison.OrdinalIgnoreCase)
            .Replace("{Copy}", copyLabel, StringComparison.OrdinalIgnoreCase)
            .Replace("{Principal}", Format.Money(result.PrincipalDue), StringComparison.OrdinalIgnoreCase)
            .Replace("{Interest}", Format.Money(result.InterestIncludingGst), StringComparison.OrdinalIgnoreCase)
            .Replace("{Total}", Format.Money(result.NetPayable), StringComparison.OrdinalIgnoreCase);
    }
}
