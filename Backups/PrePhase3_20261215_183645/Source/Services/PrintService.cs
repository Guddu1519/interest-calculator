using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;
using WinRT.Interop;

namespace InterestCalculatorNative;

public sealed class PrintService
{
    private bool _isPrinting;

    public void Register(Window window) { }
    public void Unregister() { }

    public Task PrintAsync(
        Window window,
        NoteSnapshot note,
        CalculationResult result,
        CompanyData company,
        DocumentKind kind = DocumentKind.InterestDebitNote,
        PrintLayoutMode layout = PrintLayoutMode.A4Portrait,
        decimal unpaidPreviousNotes = 0m,
        bool partyOnly = false)
    {
        var docTitle = kind == DocumentKind.CalculationStatement
            ? $"Interest Calculation Statement - {note.Fields.GetValueOrDefault("buyer", "")}".Trim()
            : $"Interest Debit Note {note.Fields.GetValueOrDefault("noteNo", "")}".Trim();
        return PrintFromPdfAsync(docTitle, layout, tempPdf => PdfRenderer.Create(tempPdf, note, result, company, partyOnly, kind, layout, unpaidPreviousNotes));
    }

    public Task PrintBatchAsync(Window window, List<(NoteSnapshot Note, CalculationResult Result)> items, CompanyData company, PrintLayoutMode layout = PrintLayoutMode.A4Portrait)
    {
        var docTitle = $"{items.Count} Interest Debit Notes";
        return PrintFromPdfAsync(docTitle, layout, tempPdf => PdfRenderer.CreateBatch(tempPdf, items, company, layout));
    }

    private async Task PrintFromPdfAsync(string docTitle, PrintLayoutMode layout, Action<string> buildPdf)
    {
        if (_isPrinting) return;
        _isPrinting = true;

        var tempPdf = Path.Combine(Path.GetTempPath(), $"InterestNote_{Guid.NewGuid():N}.pdf");
        var pageImages = new List<Bitmap>();
        var previewImages = new List<BitmapImage>();

        try
        {
            await Task.Run(() => buildPdf(tempPdf));

            var file = await StorageFile.GetFileFromPathAsync(tempPdf);
            var pdfDoc = await PdfDocument.LoadFromFileAsync(file);

            for (uint i = 0; i < pdfDoc.PageCount; i++)
            {
                using var page = pdfDoc.GetPage(i);
                var opts = new PdfPageRenderOptions
                {
                    DestinationWidth = (uint)Math.Max(1, Math.Round(page.Size.Width * 200.0 / 96.0)),
                    DestinationHeight = (uint)Math.Max(1, Math.Round(page.Size.Height * 200.0 / 96.0)),
                    BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255)
                };

                using var stream = new InMemoryRandomAccessStream();
                await page.RenderToStreamAsync(stream, opts);
                stream.Seek(0);
                using var netStream = stream.AsStreamForRead();
                var bmpCopy = await Task.Run(() =>
                {
                    using var tempBmp = new Bitmap(netStream);
                    return new Bitmap(tempBmp);
                });
                pageImages.Add(bmpCopy);
                var pngBytes = await Task.Run(() => EncodePngBytes(bmpCopy));
                previewImages.Add(BytesToPreviewImage(pngBytes));
            }

            if (pageImages.Count == 0)
                throw new InvalidOperationException("No printable pages were generated.");

            await ShowPreviewAndPrintAsync(docTitle, layout, previewImages, pageImages);
        }
        finally
        {
            foreach (var bmp in pageImages)
                bmp.Dispose();
            try { if (File.Exists(tempPdf)) File.Delete(tempPdf); } catch { }
            _isPrinting = false;
        }
    }

    private static byte[] EncodePngBytes(Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    private static BitmapImage BytesToPreviewImage(byte[] bytes)
    {
        using var ras = new InMemoryRandomAccessStream();
        using var writer = new DataWriter(ras);
        writer.WriteBytes(bytes);
        writer.StoreAsync().AsTask().GetAwaiter().GetResult();
        writer.DetachStream();
        ras.Seek(0);
        var img = new BitmapImage();
        img.SetSource(ras);
        return img;
    }

    private static Task ShowPreviewAndPrintAsync(string docTitle, PrintLayoutMode layout, List<BitmapImage> previewImages, List<Bitmap> pageImages)
    {
        var tcs = new TaskCompletionSource();
        var previewWindow = new Window { Title = $"Print Preview — {docTitle}" };
        previewWindow.AppWindow.SetIcon("Assets/AppIcon.ico");
        if (previewWindow.AppWindow.Presenter is OverlappedPresenter presenter)
            presenter.Maximize();

        var root = new Grid
        {
            Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AppGroupedBackgroundBrush"]
        };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new Border
        {
            Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AppToolbarAcrylicBrush"],
            BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AppSeparatorBrush"],
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(24, 12, 24, 12)
        };
        var headerGrid = new Grid { ColumnSpacing = 16 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        titleStack.Children.Add(new TextBlock { Text = $"Print Preview — {docTitle}", FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        var layoutLabel = layout switch
        {
            PrintLayoutMode.A5Landscape => "A5 Landscape",
            PrintLayoutMode.DualA5OnA4Portrait => "2× A5 on A4 Portrait",
            _ => "A4 Portrait"
        };
        titleStack.Children.Add(new TextBlock { Text = $"{pageImages.Count} page{(pageImages.Count == 1 ? "" : "s")} • {layoutLabel}", Style = (Style)Application.Current.Resources["CaptionLabelStyle"] });

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        var closeBtn = new Button
        {
            Content = "Close",
            Style = (Style)Application.Current.Resources["ApplePillButtonStyle"],
            MinWidth = 96
        };
        var printBtn = new Button
        {
            Content = "Print...",
            Style = (Style)Application.Current.Resources["ApplePrimaryPillButtonStyle"],
            MinHeight = 36,
            Padding = new Thickness(20, 7, 20, 7),
            MinWidth = 120
        };
        actions.Children.Add(closeBtn);
        actions.Children.Add(printBtn);

        Grid.SetColumn(titleStack, 0);
        Grid.SetColumn(actions, 1);
        headerGrid.Children.Add(titleStack);
        headerGrid.Children.Add(actions);
        header.Child = headerGrid;

        var pagesStack = new StackPanel
        {
            Spacing = 18,
            Padding = new Thickness(24),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        for (var i = 0; i < previewImages.Count; i++)
        {
            var pageCard = new Border
            {
                Background = new SolidColorBrush(Microsoft.UI.Colors.White),
                BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AppSeparatorBrush"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                MaxWidth = 780,
                Child = new Microsoft.UI.Xaml.Controls.Image
                {
                    Source = previewImages[i],
                    Stretch = Stretch.Uniform
                }
            };
            pagesStack.Children.Add(pageCard);
        }

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = pagesStack
        };

        Grid.SetRow(header, 0);
        Grid.SetRow(scroll, 1);
        root.Children.Add(header);
        root.Children.Add(scroll);

        previewWindow.Content = root;
        if (App.MainAppWindow.Content is FrameworkElement mainRoot)
            root.RequestedTheme = mainRoot.RequestedTheme;

        Exception? printError = null;
        closeBtn.Click += (_, _) => previewWindow.Close();
        printBtn.Click += (_, _) =>
        {
            printBtn.IsEnabled = false;
            printBtn.Content = "Printing...";
            try
            {
                var hwnd = WindowNative.GetWindowHandle(previewWindow);
                if (PrintBitmapsWithClassicDialog(hwnd, docTitle, pageImages))
                    previewWindow.Close();
            }
            catch (Exception ex)
            {
                printError = ex;
                previewWindow.Close();
            }
            finally
            {
                printBtn.Content = "Print...";
                printBtn.IsEnabled = true;
            }
        };

        previewWindow.Closed += (_, _) =>
        {
            if (printError is not null)
                tcs.TrySetException(printError);
            else
                tcs.TrySetResult();
        };

        previewWindow.Activate();
        return tcs.Task;
    }

    private static bool PrintBitmapsWithClassicDialog(IntPtr hwnd, string documentName, List<Bitmap> pages)
    {
        const int PD_USEDEVMODECOPIESANDCOLLATE = 0x00040000;
        const int PD_RETURNDC = 0x00000100;
        const int PD_NOSELECTION = 0x00000004;
        const int PD_PAGENUMS = 0x00000002;
        const int HORZRES = 8;
        const int VERTRES = 10;

        var pd = new PRINTDLGW
        {
            lStructSize = Marshal.SizeOf<PRINTDLGW>(),
            hwndOwner = hwnd,
            Flags = PD_RETURNDC | PD_NOSELECTION | PD_USEDEVMODECOPIESANDCOLLATE,
            nFromPage = 1,
            nToPage = (ushort)pages.Count,
            nMinPage = 1,
            nMaxPage = (ushort)pages.Count,
            nCopies = 1
        };

        if (!PrintDlgW(ref pd))
            return false;

        try
        {
            if (pd.hDC == IntPtr.Zero)
                throw new InvalidOperationException("Could not acquire printer device context.");

            var startPage = (pd.Flags & PD_PAGENUMS) != 0 ? Math.Max(1, (int)pd.nFromPage) : 1;
            var endPage = (pd.Flags & PD_PAGENUMS) != 0 ? Math.Min(pages.Count, (int)pd.nToPage) : pages.Count;
            if (endPage < startPage)
            {
                startPage = 1;
                endPage = pages.Count;
            }

            var di = new DOCINFOW
            {
                cbSize = Marshal.SizeOf<DOCINFOW>(),
                lpszDocName = documentName
            };

            if (StartDocW(pd.hDC, ref di) <= 0)
                throw new InvalidOperationException("Failed to start print job.");

            try
            {
                var printableW = GetDeviceCaps(pd.hDC, HORZRES);
                var printableH = GetDeviceCaps(pd.hDC, VERTRES);

                for (var idx = startPage - 1; idx < endPage; idx++)
                {
                    if (StartPage(pd.hDC) <= 0)
                        throw new InvalidOperationException("Failed to start print page.");

                    using (var g = Graphics.FromHdc(pd.hDC))
                    {
                        g.PageUnit = GraphicsUnit.Pixel;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                        var bmp = pages[idx];
                        var scale = Math.Min((float)printableW / bmp.Width, (float)printableH / bmp.Height);
                        var drawW = bmp.Width * scale;
                        var drawH = bmp.Height * scale;
                        var drawX = (printableW - drawW) / 2f;
                        var drawY = (printableH - drawH) / 2f;

                        g.DrawImage(bmp, new RectangleF(drawX, drawY, drawW, drawH), new RectangleF(0, 0, bmp.Width, bmp.Height), GraphicsUnit.Pixel);
                    }

                    EndPage(pd.hDC);
                }

                EndDoc(pd.hDC);
                return true;
            }
            catch
            {
                AbortDoc(pd.hDC);
                throw;
            }
        }
        finally
        {
            if (pd.hDC != IntPtr.Zero) DeleteDC(pd.hDC);
            if (pd.hDevMode != IntPtr.Zero) GlobalFree(pd.hDevMode);
            if (pd.hDevNames != IntPtr.Zero) GlobalFree(pd.hDevNames);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PRINTDLGW
    {
        public int lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hDevMode;
        public IntPtr hDevNames;
        public IntPtr hDC;
        public int Flags;
        public ushort nFromPage;
        public ushort nToPage;
        public ushort nMinPage;
        public ushort nMaxPage;
        public ushort nCopies;
        public IntPtr hInstance;
        public IntPtr lCustData;
        public IntPtr lpfnPrintHook;
        public IntPtr lpfnSetupHook;
        public IntPtr lpPrintTemplateName;
        public IntPtr lpSetupTemplateName;
        public IntPtr hPrintTemplate;
        public IntPtr hSetupTemplate;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DOCINFOW
    {
        public int cbSize;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpszDocName;
        public IntPtr lpszOutput;
        public IntPtr lpszDatatype;
        public int fwType;
    }

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PrintDlgW(ref PRINTDLGW lppd);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int StartDocW(IntPtr hdc, ref DOCINFOW lpdi);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int StartPage(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int EndPage(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int EndDoc(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int AbortDoc(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern int GetDeviceCaps(IntPtr hdc, int index);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalFree(IntPtr hMem);
}
