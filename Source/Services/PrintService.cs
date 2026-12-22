using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.System;
using Windows.UI.Core;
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
        bool partyOnly = false,
        IProgress<(string Stage, int Percent)>? progress = null)
    {
        var docTitle = kind == DocumentKind.CalculationStatement
            ? $"Interest Calculation Statement - {note.Fields.GetValueOrDefault("buyer", "")}".Trim()
            : $"Interest Debit Note {note.Fields.GetValueOrDefault("noteNo", "")}".Trim();
        var allowCopyChoice = !partyOnly && kind != DocumentKind.CalculationStatement;
        return PrintFromPdfAsync(
            docTitle,
            layout,
            allowCopyChoice,
            (tempPdf, labels, copyOpt) => PdfRenderer.Create(tempPdf, note, result, company, partyOnly, kind, layout, unpaidPreviousNotes, labels, copyOpt),
            progress);
    }

    public Task PrintBatchAsync(Window window, List<(NoteSnapshot Note, CalculationResult Result)> items, CompanyData company, PrintLayoutMode layout = PrintLayoutMode.A4Portrait, IProgress<(string Stage, int Percent)>? progress = null)
    {
        var docTitle = $"{items.Count} Interest Debit Notes";
        return PrintFromPdfAsync(
            docTitle,
            layout,
            allowCopyChoice: true,
            (tempPdf, labels, copyOpt) => PdfRenderer.CreateBatch(tempPdf, items, company, layout, labels, copyOpt),
            progress);
    }

    private async Task PrintFromPdfAsync(
        string docTitle,
        PrintLayoutMode layout,
        bool allowCopyChoice,
        Action<string, IList<string>, PrintCopyOption> buildPdf,
        IProgress<(string Stage, int Percent)>? progress = null)
    {
        if (_isPrinting) return;
        _isPrinting = true;

        var tempPdf = Path.Combine(Path.GetTempPath(), $"InterestNote_{Guid.NewGuid():N}.pdf");

        try
        {
            progress?.Report(("Generating PDF...", 25));
            var pageCopyLabels = new List<string>();
            await Task.Run(() => buildPdf(tempPdf, pageCopyLabels, PrintCopyOption.BothCopies));

            progress?.Report(("Finalising document...", 75));
            var file = await StorageFile.GetFileFromPathAsync(tempPdf);
            var pdfDoc = await PdfDocument.LoadFromFileAsync(file);

            if (pdfDoc.PageCount == 0)
                throw new InvalidOperationException("No printable pages were generated.");

            Func<PrintCopyOption, Task<(PdfDocument Doc, string TempPath)>>? buildSingleCopyDoc =
                allowCopyChoice && layout == PrintLayoutMode.DualA5OnA4Portrait
                    ? async copyOpt =>
                    {
                        var copyTemp = Path.Combine(Path.GetTempPath(), $"InterestNote_copy_{Guid.NewGuid():N}.pdf");
                        var copyLabels = new List<string>();
                        await Task.Run(() => buildPdf(copyTemp, copyLabels, copyOpt));
                        var copyFile = await StorageFile.GetFileFromPathAsync(copyTemp);
                        var copyDoc = await PdfDocument.LoadFromFileAsync(copyFile);
                        return (copyDoc, copyTemp);
                    }
                    : null;

            progress?.Report(("Opening print preview...", 100));
            await ShowPreviewAndPrintAsync(docTitle, layout, pdfDoc, pageCopyLabels, allowCopyChoice, buildSingleCopyDoc);
        }
        finally
        {
            try { if (File.Exists(tempPdf)) File.Delete(tempPdf); } catch { }
            _isPrinting = false;
        }
    }

    private static Task ShowPreviewAndPrintAsync(
        string docTitle,
        PrintLayoutMode layout,
        PdfDocument pdfDoc,
        IReadOnlyList<string> pageCopyLabels,
        bool allowCopyChoice,
        Func<PrintCopyOption, Task<(PdfDocument Doc, string TempPath)>>? buildSingleCopyDoc)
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

        var totalPages = (int)pdfDoc.PageCount;
        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        titleStack.Children.Add(new TextBlock { Text = $"Print Preview — {docTitle}", FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        var layoutLabel = layout switch
        {
            PrintLayoutMode.A5Landscape => "A5 Landscape",
            PrintLayoutMode.DualA5OnA4Portrait => "2× A5 on A4 Portrait",
            _ => "A4 Portrait"
        };
        titleStack.Children.Add(new TextBlock { Text = $"{totalPages} page{(totalPages == 1 ? "" : "s")} • {layoutLabel}", Style = (Style)Application.Current.Resources["CaptionLabelStyle"] });

        var selectedCopyOption = PrintCopyOption.BothCopies;
        string GetPrintButtonLabel(PrintCopyOption opt) => !allowCopyChoice
            ? "Print..."
            : opt switch
            {
                PrintCopyOption.CustomerCopyOnly => "Print Customer Copy",
                PrintCopyOption.OfficeCopyOnly => "Print Office Copy",
                _ => "Print Both Copies"
            };

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        var closeBtn = new Button
        {
            Content = "Close",
            Style = (Style)Application.Current.Resources["ApplePillButtonStyle"],
            MinWidth = 96,
            TabIndex = 1
        };

        var copySelector = new ComboBox
        {
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 175,
            Height = 36,
            CornerRadius = new CornerRadius(18),
            SelectedIndex = 0,
            TabIndex = 2,
            Visibility = allowCopyChoice ? Visibility.Visible : Visibility.Collapsed
        };
        copySelector.Items.Add("Both Copies");
        copySelector.Items.Add("Customer Copy Only");
        copySelector.Items.Add("Office Copy Only");

        var printBtn = new Button
        {
            Content = GetPrintButtonLabel(selectedCopyOption),
            Style = (Style)Application.Current.Resources["ApplePrimaryPillButtonStyle"],
            MinHeight = 36,
            Padding = new Thickness(20, 7, 20, 7),
            MinWidth = 148,
            TabIndex = 3
        };

        copySelector.SelectionChanged += (_, _) =>
        {
            selectedCopyOption = copySelector.SelectedIndex switch
            {
                1 => PrintCopyOption.CustomerCopyOnly,
                2 => PrintCopyOption.OfficeCopyOnly,
                _ => PrintCopyOption.BothCopies
            };
            if (printBtn.IsEnabled)
                printBtn.Content = GetPrintButtonLabel(selectedCopyOption);
        };

        actions.Children.Add(closeBtn);
        if (allowCopyChoice)
            actions.Children.Add(copySelector);
        actions.Children.Add(printBtn);

        Grid.SetColumn(titleStack, 0);
        Grid.SetColumn(actions, 1);
        headerGrid.Children.Add(titleStack);
        headerGrid.Children.Add(actions);
        header.Child = headerGrid;

        double aspectRatio = 1.4142;
        using (var firstPage = pdfDoc.GetPage(0))
        {
            if (firstPage.Size.Width > 0)
                aspectRatio = firstPage.Size.Height / firstPage.Size.Width;
        }
        var cardWidth = 780.0;
        var cardHeight = Math.Round(cardWidth * aspectRatio);

        var renderGate = new SemaphoreSlim(1, 1);
        var windowClosed = false;

        var repeater = new ItemsRepeater
        {
            Margin = new Thickness(24),
            HorizontalAlignment = HorizontalAlignment.Center,
            Layout = new StackLayout { Spacing = 18 },
            ItemsSource = Enumerable.Range(0, totalPages).ToList()
        };

        var cardBorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AppSeparatorBrush"];
        repeater.ElementPrepared += async (_, args) =>
        {
            if (windowClosed || args.Element is not Border card || card.Child is not Microsoft.UI.Xaml.Controls.Image img)
                return;

            card.BorderBrush = cardBorderBrush;
            var pageIdx = args.Index;
            card.Tag = pageIdx;
            img.Source = null;

            try
            {
                await renderGate.WaitAsync();
                try
                {
                    if (windowClosed || card.Tag is not int currentIdx || currentIdx != pageIdx)
                        return;

                    using var page = pdfDoc.GetPage((uint)pageIdx);
                    var opts = new PdfPageRenderOptions
                    {
                        DestinationWidth = (uint)Math.Max(1, Math.Round(page.Size.Width * 120.0 / 96.0)),
                        DestinationHeight = (uint)Math.Max(1, Math.Round(page.Size.Height * 120.0 / 96.0)),
                        BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255)
                    };
                    using var ras = new InMemoryRandomAccessStream();
                    await page.RenderToStreamAsync(ras, opts);
                    ras.Seek(0);

                    if (windowClosed || card.Tag is not int afterIdx || afterIdx != pageIdx)
                        return;

                    var bmpImg = new BitmapImage();
                    await bmpImg.SetSourceAsync(ras);
                    if (!windowClosed && card.Tag is int finalIdx && finalIdx == pageIdx)
                        img.Source = bmpImg;
                }
                finally
                {
                    renderGate.Release();
                }
            }
            catch { }
        };

        repeater.ElementClearing += (_, args) =>
        {
            if (args.Element is Border card && card.Child is Microsoft.UI.Xaml.Controls.Image img)
            {
                card.Tag = -1;
                img.Source = null;
            }
        };

        repeater.ItemTemplate = (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(
            $"<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" +
            $"<Border Background=\"White\" BorderThickness=\"1\" CornerRadius=\"4\" Width=\"{cardWidth}\" Height=\"{cardHeight}\">" +
            $"<Image Stretch=\"Uniform\"/>" +
            $"</Border></DataTemplate>");

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(0, 0, 52, 56),
            Content = repeater
        };

        static Viewbox CreateChevronIcon(bool up)
        {
            var data = up ? "M 18,15 L 12,9 L 6,15" : "M 6,9 L 12,15 L 18,9";
            var icon = (Viewbox)XamlReader.Load(
                $"<Viewbox xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" Width=\"18\" Height=\"18\">" +
                $"<Canvas Width=\"24\" Height=\"24\">" +
                $"<Path Data=\"{data}\" Stroke=\"{{ThemeResource SystemControlForegroundBaseHighBrush}}\" StrokeThickness=\"2.1\" StrokeStartLineCap=\"Round\" StrokeEndLineCap=\"Round\" StrokeLineJoin=\"Round\"/>" +
                $"</Canvas></Viewbox>");
            return icon;
        }

        var prevPageBtn = new Button
        {
            Content = CreateChevronIcon(up: true),
            Style = (Style)Application.Current.Resources["ApplePillButtonStyle"],
            Width = 38,
            Height = 38,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(19),
            IsEnabled = false,
            TabIndex = 4
        };
        ToolTipService.SetToolTip(prevPageBtn, "Previous Page (Page Up)");

        var nextPageBtn = new Button
        {
            Content = CreateChevronIcon(up: false),
            Style = (Style)Application.Current.Resources["ApplePillButtonStyle"],
            Width = 38,
            Height = 38,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(19),
            IsEnabled = totalPages > 1,
            TabIndex = 5
        };
        ToolTipService.SetToolTip(nextPageBtn, "Next Page (Page Down)");

        var navRail = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 22, 0),
            Children = { prevPageBtn, nextPageBtn }
        };

        var pageStatusText = new TextBlock
        {
            FontSize = 13,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        var pageCopyText = new TextBlock
        {
            Style = (Style)Application.Current.Resources["CaptionLabelStyle"],
            VerticalAlignment = VerticalAlignment.Center
        };
        var pageIndicatorContent = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { pageStatusText, pageCopyText }
        };
        var pageIndicatorPill = new Border
        {
            Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AppToolbarAcrylicBrush"],
            BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AppSeparatorBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(16, 7, 16, 7),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 16),
            IsHitTestVisible = false,
            Child = pageIndicatorContent
        };

        var currentPageIndex = 0;
        void UpdatePageIndicator(int pageIdx)
        {
            currentPageIndex = Math.Clamp(pageIdx, 0, Math.Max(0, totalPages - 1));
            pageStatusText.Text = $"Page {currentPageIndex + 1} of {totalPages}";
            var copyLabel = currentPageIndex < pageCopyLabels.Count ? pageCopyLabels[currentPageIndex] : string.Empty;
            if (!string.IsNullOrWhiteSpace(copyLabel))
            {
                pageCopyText.Text = $"•  {copyLabel}";
                pageCopyText.Visibility = Visibility.Visible;
            }
            else
            {
                pageCopyText.Text = string.Empty;
                pageCopyText.Visibility = Visibility.Collapsed;
            }
            prevPageBtn.IsEnabled = currentPageIndex > 0;
            nextPageBtn.IsEnabled = currentPageIndex < totalPages - 1;
        }

        void NavigateToPage(int targetIndex)
        {
            var clamped = Math.Clamp(targetIndex, 0, Math.Max(0, totalPages - 1));
            var targetOffset = clamped == 0 ? 0.0 : 24.0 + clamped * (cardHeight + 18.0);
            var maxScroll = scroll.ScrollableHeight;
            if (maxScroll > 0 && targetOffset > maxScroll)
                targetOffset = maxScroll;
            UpdatePageIndicator(clamped);
            scroll.ChangeView(null, targetOffset, null, disableAnimation: false);
        }

        UpdatePageIndicator(0);

        prevPageBtn.Click += (_, _) => NavigateToPage(currentPageIndex - 1);
        nextPageBtn.Click += (_, _) => NavigateToPage(currentPageIndex + 1);

        scroll.ViewChanged += (_, _) =>
        {
            if (totalPages <= 1) return;
            var stride = cardHeight + 18.0;
            if (stride <= 0) return;

            int detected;
            if (scroll.ScrollableHeight > 0 && scroll.VerticalOffset >= scroll.ScrollableHeight - 4.0)
                detected = totalPages - 1;
            else
            {
                var anchorY = scroll.VerticalOffset + Math.Min(scroll.ViewportHeight * 0.35, cardHeight * 0.5) - 24.0;
                detected = Math.Clamp((int)Math.Floor(Math.Max(0.0, anchorY) / stride), 0, totalPages - 1);
            }

            if (detected != currentPageIndex)
                UpdatePageIndicator(detected);
        };

        root.PreviewKeyDown += (_, e) =>
        {
            var ctrlDown = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
            switch (e.Key)
            {
                case VirtualKey.PageDown:
                    NavigateToPage(currentPageIndex + 1);
                    e.Handled = true;
                    break;
                case VirtualKey.PageUp:
                    NavigateToPage(currentPageIndex - 1);
                    e.Handled = true;
                    break;
                case VirtualKey.Home when ctrlDown:
                    NavigateToPage(0);
                    e.Handled = true;
                    break;
                case VirtualKey.End when ctrlDown:
                    NavigateToPage(totalPages - 1);
                    e.Handled = true;
                    break;
            }
        };

        var previewHost = new Grid();
        previewHost.Children.Add(scroll);
        previewHost.Children.Add(navRail);
        previewHost.Children.Add(pageIndicatorPill);

        Grid.SetRow(header, 0);
        Grid.SetRow(previewHost, 1);
        root.Children.Add(header);
        root.Children.Add(previewHost);

        previewWindow.Content = root;
        if (App.MainAppWindow.Content is FrameworkElement mainRoot)
            root.RequestedTheme = mainRoot.RequestedTheme;

        Exception? printError = null;
        closeBtn.Click += (_, _) => previewWindow.Close();
        printBtn.Click += async (_, _) =>
        {
            if (!printBtn.IsEnabled) return;
            printBtn.IsEnabled = false;
            copySelector.IsEnabled = false;
            printBtn.Content = "Preparing...";
            string? singleCopyTempPath = null;
            try
            {
                var hwnd = WindowNative.GetWindowHandle(previewWindow);
                PdfDocument docToPrint = pdfDoc;
                IReadOnlyList<int> pageIndices;

                if (!allowCopyChoice || selectedCopyOption == PrintCopyOption.BothCopies)
                {
                    pageIndices = Enumerable.Range(0, totalPages).ToList();
                }
                else if (buildSingleCopyDoc is not null)
                {
                    var built = await buildSingleCopyDoc(selectedCopyOption);
                    docToPrint = built.Doc;
                    singleCopyTempPath = built.TempPath;
                    pageIndices = Enumerable.Range(0, (int)docToPrint.PageCount).ToList();
                }
                else
                {
                    var targetLabel = selectedCopyOption == PrintCopyOption.CustomerCopyOnly ? "Customer Copy" : "Office Copy";
                    pageIndices = Enumerable.Range(0, totalPages)
                        .Where(i => i < pageCopyLabels.Count && string.Equals(pageCopyLabels[i], targetLabel, StringComparison.Ordinal))
                        .ToList();
                    if (pageIndices.Count == 0)
                        throw new InvalidOperationException($"No pages matched {targetLabel}.");
                }

                if (await PrintPdfWithClassicDialogAsync(hwnd, docTitle, docToPrint, pageIndices, renderGate, (cur, tot) => printBtn.Content = $"Printing {cur}/{tot}..."))
                    previewWindow.Close();
            }
            catch (Exception ex)
            {
                printError = ex;
                previewWindow.Close();
            }
            finally
            {
                if (singleCopyTempPath is not null)
                    try { if (File.Exists(singleCopyTempPath)) File.Delete(singleCopyTempPath); } catch { }
                printBtn.Content = GetPrintButtonLabel(selectedCopyOption);
                copySelector.IsEnabled = true;
                printBtn.IsEnabled = true;
            }
        };

        previewWindow.Closed += (_, _) =>
        {
            windowClosed = true;
            if (printError is not null)
                tcs.TrySetException(printError);
            else
                tcs.TrySetResult();
        };

        previewWindow.Activate();
        return tcs.Task;
    }

    private static async Task<bool> PrintPdfWithClassicDialogAsync(
        IntPtr hwnd,
        string documentName,
        PdfDocument pdfDoc,
        IReadOnlyList<int> pageIndicesToPrint,
        SemaphoreSlim renderGate,
        Action<int, int>? onPageProgress)
    {
        const int PD_USEDEVMODECOPIESANDCOLLATE = 0x00040000;
        const int PD_RETURNDC = 0x00000100;
        const int PD_NOSELECTION = 0x00000004;
        const int PD_PAGENUMS = 0x00000002;
        const int HORZRES = 8;
        const int VERTRES = 10;

        var totalCount = pageIndicesToPrint.Count;
        if (totalCount == 0)
            throw new InvalidOperationException("No printable pages selected.");

        var pd = new PRINTDLGW
        {
            lStructSize = Marshal.SizeOf<PRINTDLGW>(),
            hwndOwner = hwnd,
            Flags = PD_RETURNDC | PD_NOSELECTION | PD_USEDEVMODECOPIESANDCOLLATE,
            nFromPage = 1,
            nToPage = (ushort)Math.Min(ushort.MaxValue, totalCount),
            nMinPage = 1,
            nMaxPage = (ushort)Math.Min(ushort.MaxValue, totalCount),
            nCopies = 1
        };

        if (!PrintDlgW(ref pd))
            return false;

        try
        {
            if (pd.hDC == IntPtr.Zero)
                throw new InvalidOperationException("Could not acquire printer device context.");

            var startPage = (pd.Flags & PD_PAGENUMS) != 0 ? Math.Max(1, (int)pd.nFromPage) : 1;
            var endPage = (pd.Flags & PD_PAGENUMS) != 0 ? Math.Min(totalCount, (int)pd.nToPage) : totalCount;
            if (endPage < startPage)
            {
                startPage = 1;
                endPage = totalCount;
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
                var pagesToPrint = endPage - startPage + 1;

                for (var pos = startPage - 1; pos < endPage; pos++)
                {
                    var idx = pageIndicesToPrint[pos];
                    onPageProgress?.Invoke(pos - (startPage - 1) + 1, pagesToPrint);

                    Bitmap? pageBmp = null;
                    await renderGate.WaitAsync();
                    try
                    {
                        using var page = pdfDoc.GetPage((uint)idx);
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
                        pageBmp = await Task.Run(() =>
                        {
                            using var tempBmp = new Bitmap(netStream);
                            return new Bitmap(tempBmp);
                        });
                    }
                    finally
                    {
                        renderGate.Release();
                    }

                    using (pageBmp)
                    {
                        if (StartPage(pd.hDC) <= 0)
                            throw new InvalidOperationException("Failed to start print page.");

                        using (var g = Graphics.FromHdc(pd.hDC))
                        {
                            g.PageUnit = GraphicsUnit.Pixel;
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.SmoothingMode = SmoothingMode.HighQuality;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                            var scale = Math.Min((float)printableW / pageBmp.Width, (float)printableH / pageBmp.Height);
                            var drawW = pageBmp.Width * scale;
                            var drawH = pageBmp.Height * scale;
                            var drawX = (printableW - drawW) / 2f;
                            var drawY = (printableH - drawH) / 2f;

                            g.DrawImage(pageBmp, new RectangleF(drawX, drawY, drawW, drawH), new RectangleF(0, 0, pageBmp.Width, pageBmp.Height), GraphicsUnit.Pixel);
                        }

                        EndPage(pd.hDC);
                    }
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
