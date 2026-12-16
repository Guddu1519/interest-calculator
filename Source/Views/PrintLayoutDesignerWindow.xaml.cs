using System.Globalization;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.Data.Pdf;
using Windows.Foundation;
using Windows.Storage.Streams;
using Windows.System;
using Windows.UI;

namespace InterestCalculatorNative;

public sealed partial class PrintLayoutDesignerWindow : Window
{
    private const double PtPerMm = PdfRenderer.PtPerMm;

    private readonly DataStore _store;
    private readonly NoteSnapshot _previewNote;
    private readonly CalculationResult _previewCalc;

    private PrintLayoutTemplate _a4Draft = null!;
    private PrintLayoutTemplate _a5Draft = null!;
    private bool _isA5;
    private double _zoom = 1.0;
    private int _currentPage;
    private bool _syncingProps;

    private readonly List<string> _selectedIds = [];
    private string? _selectedParentId;
    private string? _selectedSubId;

    private MeasuredLayoutResult? _measured;
    private Windows.Data.Pdf.PdfDocument? _pdfDoc;
    private CancellationTokenSource? _previewCts;
    private DateTime _lastClickAt = DateTime.MinValue;
    private string? _lastClickId;

    private sealed record UndoSnapshot(string TemplateJson, List<string> SelectedIds, string? ParentId, string? SubId);
    private readonly Stack<UndoSnapshot> _undoA4 = new();
    private readonly Stack<UndoSnapshot> _redoA4 = new();
    private readonly Stack<UndoSnapshot> _undoA5 = new();
    private readonly Stack<UndoSnapshot> _redoA5 = new();

    private enum DragMode { None, Move, NW, N, NE, E, SE, S, SW, W }
    private DragMode _dragMode = DragMode.None;
    private Point _dragStartCanvas;
    private readonly Dictionary<string, (double X, double Y, double W, double H)> _dragStartRects = new();
    private bool _dragDirty;

    private PrintLayoutTemplate ActiveTemplate => _isA5 ? _a5Draft : _a4Draft;
    private Stack<UndoSnapshot> ActiveUndo => _isA5 ? _undoA5 : _undoA4;
    private Stack<UndoSnapshot> ActiveRedo => _isA5 ? _redoA5 : _redoA4;

    public PrintLayoutDesignerWindow(DataStore store, NoteSnapshot? previewNote = null, CalculationResult? previewCalc = null, bool startInA5 = false)
    {
        _store = store;
        (_previewNote, _previewCalc) = BuildPreviewData(previewNote, previewCalc);
        _isA5 = startInA5;

        InitializeComponent();
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1340, 880));

        LoadDrafts();
        _syncingProps = true;
        LayoutModeBox.SelectedIndex = _isA5 ? 1 : 0;
        ZoomBox.SelectedIndex = 1;
        _syncingProps = false;

        if (Content is FrameworkElement root)
            root.KeyDown += Root_KeyDown;

        UpdateRestorePrevButton();
        RefreshElementPicker();
        SyncPropsPanel();
        SchedulePreviewRefresh(immediate: true);
    }

    private static (NoteSnapshot, CalculationResult) BuildPreviewData(NoteSnapshot? note, CalculationResult? calc)
    {
        if (note is not null && calc is not null)
            return (note, calc);

        var sampleCalc = InterestEngine.Calculate(new CalculationInput
        {
            Gross = 323963m,
            GstPercent = 5m,
            BillDate = new(2024, 7, 19),
            CalculationDate = new(2026, 12, 15),
            GraceDays = 7,
            AnnualRatePercent = 18m,
            ApplyInterestGst = true,
            TaxTreatment = TaxTreatments.Igst,
            Payments = [new(new(2024, 8, 7), 99500m), new(new(2024, 8, 10), 75000m), new(new(2025, 2, 21), 25000m), new(new(2025, 5, 31), 25000m)]
        });
        var sampleNote = new NoteSnapshot
        {
            Fields = new()
            {
                ["mode"] = "single",
                ["buyer"] = "HI COLOUR CREATIONS",
                ["buyerAddress"] = "42 Textile Market, Ring Road",
                ["buyerCityState"] = "Surat, Gujarat (24) - 395002",
                ["buyerGST"] = "24AABCH1234F1Z5",
                ["invoice"] = "2186",
                ["bill"] = "19-07-2024",
                ["noteNo"] = "PDN/2026-27/1",
                ["noteDate"] = "15-12-2026",
                ["placeOfSupply"] = "Gujarat (24)"
            }
        };
        return (sampleNote, sampleCalc);
    }

    private void LoadDrafts()
    {
        var c = _store.Data.Company;
        _a4Draft = CloneTemplate(c.CustomA4Layout) ?? PdfRenderer.CreateDefaultTemplate(isA5: false);
        _a5Draft = CloneTemplate(c.CustomA5Layout) ?? PdfRenderer.CreateDefaultTemplate(isA5: true);
        PdfRenderer.EnsureTemplateDefaults(_a4Draft, false);
        PdfRenderer.EnsureTemplateDefaults(_a5Draft, true);
    }

    private static PrintLayoutTemplate? CloneTemplate(PrintLayoutTemplate? src)
    {
        if (src is null || src.Elements.Count == 0) return null;
        return JsonSerializer.Deserialize<PrintLayoutTemplate>(JsonSerializer.Serialize(src));
    }

    private void UpdateRestorePrevButton()
    {
        var c = _store.Data.Company;
        var hasBackup = _isA5 ? c.CustomA5LayoutBackup is not null : c.CustomA4LayoutBackup is not null;
        if (RestorePrevBtn is not null) RestorePrevBtn.IsEnabled = hasBackup;
    }

    private void PushUndo()
    {
        if (_a4Draft is null) return;
        ActiveUndo.Push(new(JsonSerializer.Serialize(ActiveTemplate), [.. _selectedIds], _selectedParentId, _selectedSubId));
        ActiveRedo.Clear();
        UpdateUndoRedoButtons();
    }

    private void UpdateUndoRedoButtons()
    {
        if (UndoBtn is not null) UndoBtn.IsEnabled = ActiveUndo.Count > 0;
        if (RedoBtn is not null) RedoBtn.IsEnabled = ActiveRedo.Count > 0;
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (ActiveUndo.Count == 0) return;
        ActiveRedo.Push(new(JsonSerializer.Serialize(ActiveTemplate), [.. _selectedIds], _selectedParentId, _selectedSubId));
        var snap = ActiveUndo.Pop();
        RestoreUndoSnapshot(snap);
    }

    private void Redo_Click(object sender, RoutedEventArgs e)
    {
        if (ActiveRedo.Count == 0) return;
        ActiveUndo.Push(new(JsonSerializer.Serialize(ActiveTemplate), [.. _selectedIds], _selectedParentId, _selectedSubId));
        var snap = ActiveRedo.Pop();
        RestoreUndoSnapshot(snap);
    }

    private void RestoreUndoSnapshot(UndoSnapshot snap)
    {
        var tpl = JsonSerializer.Deserialize<PrintLayoutTemplate>(snap.TemplateJson)!;
        PdfRenderer.EnsureTemplateDefaults(tpl, _isA5);
        if (_isA5) _a5Draft = tpl; else _a4Draft = tpl;
        _selectedIds.Clear();
        _selectedIds.AddRange(snap.SelectedIds);
        _selectedParentId = snap.ParentId;
        _selectedSubId = snap.SubId;
        UpdateUndoRedoButtons();
        RefreshElementPicker();
        SyncPropsPanel();
        SchedulePreviewRefresh(immediate: true);
    }

    private PrintLayoutElement? GetPrimarySelected(out PrintLayoutElement? parent)
    {
        parent = null;
        if (!string.IsNullOrWhiteSpace(_selectedParentId) && !string.IsNullOrWhiteSpace(_selectedSubId))
        {
            parent = ActiveTemplate.Elements.FirstOrDefault(e => e.Id == _selectedParentId);
            var sub = parent?.SubElements.FirstOrDefault(s => s.Id == _selectedSubId);
            if (sub is not null) return sub;
        }
        if (_selectedIds.Count == 0) return null;
        return ActiveTemplate.Elements.FirstOrDefault(e => e.Id == _selectedIds[0]);
    }

    private async void SchedulePreviewRefresh(bool immediate = false)
    {
        _previewCts?.Cancel();
        var cts = new CancellationTokenSource();
        _previewCts = cts;
        var token = cts.Token;

        try
        {
            if (!immediate) await Task.Delay(75, token);
            if (token.IsCancellationRequested) return;

            var tplSnapshot = CloneTemplate(ActiveTemplate)!;
            var layout = _isA5 ? PrintLayoutMode.A5Landscape : PrintLayoutMode.A4Portrait;
            var (pdfBytes, measured) = await Task.Run(() =>
                PdfRenderer.RenderCustomPreviewBytes(tplSnapshot, _previewNote, _previewCalc, _store.Data.Company, layout), token);

            if (token.IsCancellationRequested) return;

            _measured = measured;
            using var ras = new InMemoryRandomAccessStream();
            await ras.WriteAsync(pdfBytes.AsBuffer());
            ras.Seek(0);
            _pdfDoc = await Windows.Data.Pdf.PdfDocument.LoadFromStreamAsync(ras);

            if (token.IsCancellationRequested) return;

            if (_currentPage >= (int)_pdfDoc.PageCount)
                _currentPage = Math.Max(0, (int)_pdfDoc.PageCount - 1);

            await RenderCurrentPdfPageAsync(token);
            UpdateValidationBanner();
            RenderSelectionOverlay();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            DesignerStatusText.Text = "Preview error: " + ex.Message;
        }
    }

    private async Task RenderCurrentPdfPageAsync(CancellationToken token)
    {
        if (_pdfDoc is null || _measured is null) return;

        var pageW = _measured.PageWidth;
        var pageH = _measured.PageHeight;
        var dipW = pageW * _zoom;
        var dipH = pageH * _zoom;

        PageContainer.Width = dipW;
        PageContainer.Height = dipH;
        ZoomedRoot.Width = dipW;
        ZoomedRoot.Height = dipH;
        OverlayCanvas.Width = dipW;
        OverlayCanvas.Height = dipH;

        var scale = PageContainer.XamlRoot?.RasterizationScale ?? 1.0;
        var pxW = Math.Max(1u, (uint)Math.Round(dipW * scale));
        var pxH = Math.Max(1u, (uint)Math.Round(dipH * scale));

        using var page = _pdfDoc.GetPage((uint)_currentPage);
        using var imgStream = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(imgStream, new PdfPageRenderOptions
        {
            DestinationWidth = pxW,
            DestinationHeight = pxH,
            BackgroundColor = Colors.White
        });
        if (token.IsCancellationRequested) return;

        imgStream.Seek(0);
        var bmp = new BitmapImage();
        await bmp.SetSourceAsync(imgStream);
        PdfPreviewImage.Source = bmp;

        var total = (int)_pdfDoc.PageCount;
        PageIndicatorText.Text = $"Page {_currentPage + 1} of {total}";
        PrevPageBtn.IsEnabled = _currentPage > 0;
        NextPageBtn.IsEnabled = _currentPage < total - 1;
    }

    private void UpdateValidationBanner()
    {
        if (_measured is null || _measured.IsValid)
        {
            ValidationBanner.IsOpen = false;
            return;
        }
        var first = _measured.Issues[0];
        ValidationBanner.Title = $"Layout warning in {first.SectionName} ({_measured.Issues.Count} issue(s))";
        ValidationBanner.Message = $"{first.Message} Fix: {first.HowToFix}";
        ValidationBanner.IsOpen = true;
    }

    private void RenderSelectionOverlay(List<(bool IsVertical, double Pos)>? guides = null)
    {
        OverlayCanvas.Children.Clear();
        _syncingProps = true;
        EnableCustomToggle.IsOn = ActiveTemplate.IsEnabled;
        _syncingProps = false;

        if (guides is not null)
        {
            foreach (var (isV, pos) in guides)
            {
                var p = pos * _zoom;
                var line = new Line
                {
                    X1 = isV ? p : 0,
                    Y1 = isV ? 0 : p,
                    X2 = isV ? p : OverlayCanvas.Width,
                    Y2 = isV ? OverlayCanvas.Height : p,
                    Stroke = new SolidColorBrush(Color.FromArgb(200, 219, 39, 119)),
                    StrokeThickness = 1,
                    StrokeDashArray = [3, 2],
                    IsHitTestVisible = false
                };
                OverlayCanvas.Children.Add(line);
            }
        }

        var selectedEl = GetPrimarySelected(out var parent);
        if (selectedEl is null) return;

        if (parent is not null)
        {
            var pBounds = GetOverlayBounds(parent.Id, null);
            var sBounds = GetOverlayBounds(selectedEl.Id, parent.Id);
            DrawBoxOverlay(pBounds, Color.FromArgb(140, 100, 116, 139), dashed: true, withHandles: false);
            DrawBoxOverlay(sBounds, Color.FromArgb(255, 2, 132, 199), dashed: false, withHandles: true);
            return;
        }

        foreach (var id in _selectedIds)
        {
            var el = ActiveTemplate.Elements.FirstOrDefault(e => e.Id == id);
            if (el is null) continue;
            var b = GetOverlayBounds(id, null);
            var col = el.IsLocked ? Color.FromArgb(255, 217, 119, 6) : Color.FromArgb(255, 10, 46, 92);
            DrawBoxOverlay(b, col, dashed: true, withHandles: id == _selectedIds[0] && !el.IsLocked);
        }
    }

    private (double X, double Y, double W, double H) GetOverlayBounds(string id, string? parentId)
    {
        if (_dragMode != DragMode.None && _dragStartRects.ContainsKey(id))
        {
            var el = parentId is not null
                ? ActiveTemplate.Elements.FirstOrDefault(e => e.Id == parentId)?.SubElements.FirstOrDefault(s => s.Id == id)
                : ActiveTemplate.Elements.FirstOrDefault(e => e.Id == id);
            if (el is not null)
            {
                if (parentId is not null)
                {
                    var pb = GetOverlayBounds(parentId, null);
                    return (pb.X + el.X, pb.Y + el.Y, Math.Max(4, el.Width), Math.Max(4, el.Height));
                }
                return (el.X, el.Y, Math.Max(4, el.Width), Math.Max(4, el.Height));
            }
        }

        var m = _measured?.Bounds.FirstOrDefault(b => b.PageIndex == _currentPage && b.ElementId == id && (parentId is null ? !b.IsSubElement : b.ParentId == parentId));
        if (m is not null)
            return (m.X, m.Y, Math.Max(4, m.Width), Math.Max(4, m.Height));

        if (parentId is not null)
        {
            var p = ActiveTemplate.Elements.FirstOrDefault(e => e.Id == parentId);
            var s = p?.SubElements.FirstOrDefault(x => x.Id == id);
            if (p is not null && s is not null)
                return (p.X + s.X, p.Y + s.Y, Math.Max(4, s.Width), Math.Max(4, s.Height));
        }
        var raw = ActiveTemplate.Elements.FirstOrDefault(e => e.Id == id);
        return raw is null ? (0, 0, 20, 20) : (raw.X, raw.Y, Math.Max(4, raw.Width), Math.Max(4, raw.Height));
    }

    private void DrawBoxOverlay((double X, double Y, double W, double H) b, Color stroke, bool dashed, bool withHandles)
    {
        var sx = b.X * _zoom;
        var sy = b.Y * _zoom;
        var sw = Math.Max(4, b.W * _zoom);
        var sh = Math.Max(4, b.H * _zoom);

        var rect = new Rectangle
        {
            Width = sw,
            Height = sh,
            Stroke = new SolidColorBrush(stroke),
            StrokeThickness = 1.5,
            IsHitTestVisible = false
        };
        if (dashed) rect.StrokeDashArray = [4, 3];
        Canvas.SetLeft(rect, sx);
        Canvas.SetTop(rect, sy);
        OverlayCanvas.Children.Add(rect);

        if (!withHandles) return;

        var handles = new (DragMode Mode, double X, double Y)[]
        {
            (DragMode.NW, sx, sy), (DragMode.N, sx + sw / 2, sy), (DragMode.NE, sx + sw, sy),
            (DragMode.E, sx + sw, sy + sh / 2), (DragMode.SE, sx + sw, sy + sh),
            (DragMode.S, sx + sw / 2, sy + sh), (DragMode.SW, sx, sy + sh), (DragMode.W, sx, sy + sh / 2)
        };
        foreach (var (mode, hx, hy) in handles)
        {
            var handle = new Border
            {
                Width = 9,
                Height = 9,
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(Colors.White),
                BorderBrush = new SolidColorBrush(stroke),
                BorderThickness = new Thickness(1.5),
                Tag = mode
            };
            Canvas.SetLeft(handle, hx - 4.5);
            Canvas.SetTop(handle, hy - 4.5);
            handle.PointerPressed += Handle_PointerPressed;
            handle.PointerMoved += Handle_PointerMoved;
            handle.PointerReleased += Handle_PointerReleased;
            OverlayCanvas.Children.Add(handle);
        }
    }

    private void OverlayCanvas_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var ptZoomed = e.GetCurrentPoint(OverlayCanvas).Position;
        var pt = new Point(ptZoomed.X / _zoom, ptZoomed.Y / _zoom);
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

        // Hit-test top-level elements on current page (reverse Z-order)
        var hitParent = HitTestTopLevel(pt);
        if (hitParent is null)
        {
            _selectedIds.Clear();
            _selectedParentId = _selectedSubId = null;
            RefreshElementPicker();
            RenderSelectionOverlay();
            SyncPropsPanel();
            return;
        }

        var now = DateTime.UtcNow;
        var isDouble = _lastClickId == hitParent.Id && (now - _lastClickAt).TotalMilliseconds <= 400;
        _lastClickAt = now;
        _lastClickId = hitParent.Id;

        if (isDouble && hitParent.SubElements.Count > 0)
        {
            var hitSub = HitTestSubElement(hitParent.Id, pt);
            if (hitSub is not null)
            {
                _selectedIds.Clear();
                _selectedIds.Add(hitParent.Id);
                _selectedParentId = hitParent.Id;
                _selectedSubId = hitSub.Id;
                BeginDrag(DragMode.Move, pt, hitSub);
                RefreshElementPicker();
                RenderSelectionOverlay();
                SyncPropsPanel();
                e.Handled = true;
                return;
            }
        }

        _selectedParentId = _selectedSubId = null;
        if (ctrl)
        {
            if (_selectedIds.Contains(hitParent.Id)) _selectedIds.Remove(hitParent.Id);
            else _selectedIds.Add(hitParent.Id);
        }
        else if (!_selectedIds.Contains(hitParent.Id))
        {
            _selectedIds.Clear();
            _selectedIds.Add(hitParent.Id);
            if (!string.IsNullOrWhiteSpace(hitParent.GroupId))
            {
                foreach (var peer in ActiveTemplate.Elements.Where(x => x.GroupId == hitParent.GroupId && x.Id != hitParent.Id))
                    _selectedIds.Add(peer.Id);
            }
        }

        if (!hitParent.IsLocked && _selectedIds.Count > 0)
        {
            BeginDrag(DragMode.Move, pt, null);
            OverlayCanvas.CapturePointer(e.Pointer);
            OverlayCanvas.PointerMoved += OverlayCanvas_PointerMoved;
            OverlayCanvas.PointerReleased += OverlayCanvas_PointerReleased;
        }

        RefreshElementPicker();
        RenderSelectionOverlay();
        SyncPropsPanel();
        e.Handled = true;
    }

    private PrintLayoutElement? HitTestTopLevel(Point pt)
    {
        for (var i = ActiveTemplate.Elements.Count - 1; i >= 0; i--)
        {
            var el = ActiveTemplate.Elements[i];
            if (!el.IsVisible) continue;
            var b = GetOverlayBounds(el.Id, null);
            var pad = el.Kind == "Line" ? 5.0 : 2.0;
            if (pt.X >= b.X - pad && pt.X <= b.X + b.W + pad && pt.Y >= b.Y - pad && pt.Y <= b.Y + b.H + pad)
                return el;
        }
        return null;
    }

    private PrintLayoutElement? HitTestSubElement(string parentId, Point pt)
    {
        var parent = ActiveTemplate.Elements.FirstOrDefault(e => e.Id == parentId);
        if (parent is null) return null;
        foreach (var sub in parent.SubElements.Where(s => s.IsVisible))
        {
            var b = GetOverlayBounds(sub.Id, parentId);
            if (pt.X >= b.X - 3 && pt.X <= b.X + b.W + 3 && pt.Y >= b.Y - 3 && pt.Y <= b.Y + b.H + 3)
                return sub;
        }
        return parent.SubElements.FirstOrDefault(s => s.IsVisible);
    }

    private void BeginDrag(DragMode mode, Point pt, PrintLayoutElement? sub)
    {
        _dragMode = mode;
        _dragDirty = false;
        _dragStartCanvas = pt;
        _dragStartRects.Clear();
        if (sub is not null)
        {
            _dragStartRects[sub.Id] = (sub.X, sub.Y, sub.Width, sub.Height);
            return;
        }
        foreach (var id in _selectedIds)
        {
            var el = ActiveTemplate.Elements.FirstOrDefault(e => e.Id == id);
            if (el is not null && !el.IsLocked)
                _dragStartRects[id] = (el.X, el.Y, el.Width, el.Height);
        }
    }

    private void OverlayCanvas_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_dragMode != DragMode.Move) return;
        var ptZ = e.GetCurrentPoint(OverlayCanvas).Position;
        var pt = new Point(ptZ.X / _zoom, ptZ.Y / _zoom);
        var dx = pt.X - _dragStartCanvas.X;
        var dy = pt.Y - _dragStartCanvas.Y;
        if (!_dragDirty && (Math.Abs(dx) > 0.5 || Math.Abs(dy) > 0.5))
        {
            PushUndo();
            _dragDirty = true;
        }

        var guides = new List<(bool, double)>();
        if (_selectedParentId is not null && _selectedSubId is not null)
        {
            var sub = GetPrimarySelected(out _);
            if (sub is not null && _dragStartRects.TryGetValue(sub.Id, out var sr))
            {
                sub.X = Snap(sr.X + dx);
                sub.Y = Snap(sr.Y + dy);
            }
        }
        else
        {
            foreach (var (id, sr) in _dragStartRects)
            {
                var el = ActiveTemplate.Elements.FirstOrDefault(x => x.Id == id);
                if (el is null) continue;
                var nx = Snap(sr.X + dx);
                var ny = Snap(sr.Y + dy);
                if (id == _selectedIds.FirstOrDefault() && SnapToggle.IsChecked == true)
                    (nx, ny, guides) = SnapToSiblings(id, nx, ny, sr.W, sr.H);
                el.X = nx;
                el.Y = ny;
            }
        }

        RenderSelectionOverlay(guides);
        SyncPropsPanel();
    }

    private void OverlayCanvas_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        OverlayCanvas.ReleasePointerCapture(e.Pointer);
        OverlayCanvas.PointerMoved -= OverlayCanvas_PointerMoved;
        OverlayCanvas.PointerReleased -= OverlayCanvas_PointerReleased;
        _dragMode = DragMode.None;
        if (_dragDirty) SchedulePreviewRefresh(immediate: true);
    }

    private void Handle_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not DragMode mode) return;
        var sel = GetPrimarySelected(out _);
        if (sel is null || sel.IsLocked) return;
        var ptZ = e.GetCurrentPoint(OverlayCanvas).Position;
        BeginDrag(mode, new Point(ptZ.X / _zoom, ptZ.Y / _zoom), _selectedParentId is not null ? sel : null);
        fe.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void Handle_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_dragMode is DragMode.None or DragMode.Move) return;
        var sel = GetPrimarySelected(out _);
        if (sel is null || !_dragStartRects.TryGetValue(sel.Id, out var sr)) return;

        var ptZ = e.GetCurrentPoint(OverlayCanvas).Position;
        var dx = ptZ.X / _zoom - _dragStartCanvas.X;
        var dy = ptZ.Y / _zoom - _dragStartCanvas.Y;
        if (!_dragDirty && (Math.Abs(dx) > 0.5 || Math.Abs(dy) > 0.5))
        {
            PushUndo();
            _dragDirty = true;
        }

        var (x, y, w, h) = sr;
        var minW = sel.Kind == "Line" ? 4.0 : 12.0;
        var minH = sel.Kind == "Line" ? 0.8 : 10.0;

        if (_dragMode is DragMode.NW or DragMode.W or DragMode.SW)
        {
            var nx = Snap(Math.Min(x + w - minW, x + dx));
            w = Math.Max(minW, w - (nx - x));
            x = nx;
        }
        if (_dragMode is DragMode.NE or DragMode.E or DragMode.SE)
            w = Math.Max(minW, Snap(w + dx));
        if (_dragMode is DragMode.NW or DragMode.N or DragMode.NE)
        {
            var ny = Snap(Math.Min(y + h - minH, y + dy));
            h = Math.Max(minH, h - (ny - y));
            y = ny;
        }
        if (_dragMode is DragMode.SW or DragMode.S or DragMode.SE)
            h = Math.Max(minH, Snap(h + dy));

        sel.X = x; sel.Y = y; sel.Width = w; sel.Height = h;
        RenderSelectionOverlay();
        SyncPropsPanel();
    }

    private void Handle_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (sender is FrameworkElement fe) fe.ReleasePointerCapture(e.Pointer);
        _dragMode = DragMode.None;
        if (_dragDirty) SchedulePreviewRefresh(immediate: true);
    }

    private double Snap(double v) => SnapToggle.IsChecked == true ? Math.Round(v / 4.0) * 4.0 : Math.Round(v, 2);

    private (double X, double Y, List<(bool, double)> Guides) SnapToSiblings(string selfId, double x, double y, double w, double h)
    {
        var guides = new List<(bool, double)>();
        const double tol = 3.0;
        foreach (var other in ActiveTemplate.Elements.Where(e => e.IsVisible && e.Id != selfId))
        {
            if (Math.Abs(x - other.X) <= tol) { x = other.X; guides.Add((true, other.X)); }
            else if (Math.Abs((x + w) - (other.X + other.Width)) <= tol) { x = other.X + other.Width - w; guides.Add((true, other.X + other.Width)); }
            if (Math.Abs(y - other.Y) <= tol) { y = other.Y; guides.Add((false, other.Y)); }
        }
        return (x, y, guides);
    }

    private void RefreshElementPicker()
    {
        _syncingProps = true;
        ElementPickerBox.Items.Clear();
        var selIdx = -1;
        var idx = 0;
        foreach (var el in ActiveTemplate.Elements)
        {
            var prefix = el.IsVisible ? "" : "[Hidden] ";
            var lockTag = el.IsLocked ? "[Locked] " : "";
            var label = string.IsNullOrWhiteSpace(el.Label) ? el.BindingKey : el.Label;
            ElementPickerBox.Items.Add(new ComboBoxItem { Content = $"{prefix}{lockTag}{label}", Tag = (el.Id, (string?)null) });
            if (_selectedParentId is null && _selectedIds.FirstOrDefault() == el.Id) selIdx = idx;
            idx++;

            foreach (var sub in el.SubElements)
            {
                var sPrefix = sub.IsVisible ? "   ↳ " : "   ↳ [Hidden] ";
                ElementPickerBox.Items.Add(new ComboBoxItem { Content = $"{sPrefix}{sub.BindingKey}: {sub.Label}", Tag = (sub.Id, (string?)el.Id) });
                if (_selectedParentId == el.Id && _selectedSubId == sub.Id) selIdx = idx;
                idx++;
            }
        }
        if (selIdx >= 0) ElementPickerBox.SelectedIndex = selIdx;
        _syncingProps = false;
    }

    private void SyncPropsPanel()
    {
        var sel = GetPrimarySelected(out var parent);
        BackToParentBtn.Visibility = parent is not null ? Visibility.Visible : Visibility.Collapsed;
        if (sel is null)
        {
            PropsPanel.Visibility = Visibility.Collapsed;
            return;
        }
        PropsPanel.Visibility = Visibility.Visible;
        _syncingProps = true;

        PropVisibleCheck.IsChecked = sel.IsVisible;
        PropModeBadge.Text = parent is not null ? $"Inside {parent.BindingKey}" : sel.IsLocked ? "Locked" : sel.Kind;
        LockBtn.Content = sel.IsLocked ? "Unlock" : "Lock";

        AnchorGrid.Visibility = parent is null ? Visibility.Visible : Visibility.Collapsed;
        PropAnchorBox.SelectedIndex = sel.AnchorMode == "Flow" ? 1 : 0;
        PropFlowGapBox.Value = Math.Round(sel.FlowGap / PtPerMm, 2);
        PropFlowGapBox.IsEnabled = sel.AnchorMode == "Flow";

        PropTextBox.Visibility = sel.Kind == "Text" || parent is not null ? Visibility.Visible : Visibility.Collapsed;
        PropTextBox.Text = sel.Label ?? "";

        PropXMmBox.Value = Math.Round(sel.X / PtPerMm, 2);
        PropYMmBox.Value = Math.Round(sel.Y / PtPerMm, 2);
        PropWMmBox.Value = Math.Round(sel.Width / PtPerMm, 2);
        PropHMmBox.Value = Math.Round(sel.Height / PtPerMm, 2);
        PropFontSizeBox.Value = Math.Round(sel.FontSize, 2);
        PropBoldBtn.IsChecked = sel.IsBold;
        PropItalicBtn.IsChecked = sel.IsItalic;
        PropPaddingBox.Value = Math.Round(sel.Padding, 1);
        PropRowSpacingBox.Value = Math.Round(sel.RowSpacing, 1);
        PropTextColorBox.Text = sel.TextColorHex ?? "#141C26";
        PropBorderColorBox.Text = sel.BorderColorHex ?? "#D0D5DB";
        PropFillColorBox.Text = sel.FillColorHex ?? "Transparent";
        PropThicknessBox.Value = Math.Round(sel.BorderThickness, 2);

        for (var i = 0; i < PropFontBox.Items.Count; i++)
            if ((PropFontBox.Items[i] as ComboBoxItem)?.Content?.ToString() == sel.FontFamily) { PropFontBox.SelectedIndex = i; break; }
        for (var i = 0; i < PropAlignBox.Items.Count; i++)
            if ((PropAlignBox.Items[i] as ComboBoxItem)?.Content?.ToString() == sel.TextAlign) { PropAlignBox.SelectedIndex = i; break; }

        SyncTableEditor(parent is null ? sel : null);
        _syncingProps = false;
    }

    private void SyncTableEditor(PrintLayoutElement? el)
    {
        if (el is null || el.BindingKey is not ("InvoiceDetails" or "PaymentDetails"))
        {
            TableEditorPanel.Visibility = Visibility.Collapsed;
            return;
        }
        TableEditorPanel.Visibility = Visibility.Visible;
        TblHeadSizeBox.Value = Math.Round(el.HeaderStyle?.FontSize ?? el.FontSize, 1);
        TblBodySizeBox.Value = Math.Round(el.BodyStyle?.FontSize ?? el.FontSize, 1);
        TblHeadBoldCheck.IsChecked = el.HeaderStyle?.IsBold ?? true;

        TableColumnsList.Children.Clear();
        for (var i = 0; i < el.Columns.Count; i++)
        {
            var col = el.Columns[i];
            var idx = i;
            var row = new Grid { ColumnSpacing = 4 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var chk = new CheckBox { IsChecked = col.IsVisible, MinWidth = 0, Padding = new Thickness(0) };
            chk.Checked += (_, _) => { PushUndo(); col.IsVisible = true; SchedulePreviewRefresh(true); };
            chk.Unchecked += (_, _) => { PushUndo(); col.IsVisible = false; SchedulePreviewRefresh(true); };

            var hdr = new TextBox { Text = col.Header, FontSize = 11.5 };
            hdr.LostFocus += (_, _) => { if (hdr.Text != col.Header) { PushUndo(); col.Header = hdr.Text; SchedulePreviewRefresh(true); } };

            var wid = new NumberBox { Value = Math.Round(col.Width, 1), Minimum = 16, Maximum = 350, FontSize = 11.5 };
            wid.ValueChanged += (_, args) => { if (!_syncingProps && !double.IsNaN(args.NewValue) && Math.Abs(col.Width - args.NewValue) > 0.1) { PushUndo(); col.Width = args.NewValue; SchedulePreviewRefresh(); } };

            var upBtn = new Button { Content = "↑", Padding = new Thickness(6, 2, 6, 2), FontSize = 11, IsEnabled = idx > 0 };
            upBtn.Click += (_, _) => { PushUndo(); (el.Columns[idx - 1], el.Columns[idx]) = (el.Columns[idx], el.Columns[idx - 1]); SyncPropsPanel(); SchedulePreviewRefresh(true); };

            Grid.SetColumn(chk, 0); Grid.SetColumn(hdr, 1); Grid.SetColumn(wid, 2); Grid.SetColumn(upBtn, 3);
            row.Children.Add(chk); row.Children.Add(hdr); row.Children.Add(wid); row.Children.Add(upBtn);
            TableColumnsList.Children.Add(row);
        }
    }

    private void ElementPickerBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingProps || ElementPickerBox.SelectedItem is not ComboBoxItem item || item.Tag is not ValueTuple<string, string?> tag) return;
        _selectedIds.Clear();
        if (tag.Item2 is not null)
        {
            _selectedIds.Add(tag.Item2);
            _selectedParentId = tag.Item2;
            _selectedSubId = tag.Item1;
        }
        else
        {
            _selectedIds.Add(tag.Item1);
            _selectedParentId = _selectedSubId = null;
        }
        RenderSelectionOverlay();
        SyncPropsPanel();
    }

    private void BackToParent_Click(object sender, RoutedEventArgs e)
    {
        _selectedParentId = _selectedSubId = null;
        RefreshElementPicker();
        RenderSelectionOverlay();
        SyncPropsPanel();
    }

    private void PropCheck_Changed(object sender, RoutedEventArgs e)
    {
        var sel = GetPrimarySelected(out _);
        if (_syncingProps || sel is null) return;
        PushUndo();
        sel.IsVisible = PropVisibleCheck.IsChecked == true;
        sel.IsBold = PropBoldBtn.IsChecked == true;
        sel.IsItalic = PropItalicBtn.IsChecked == true;
        RefreshElementPicker();
        RenderSelectionOverlay();
        SchedulePreviewRefresh(true);
    }

    private void PropAnchor_Changed(object sender, SelectionChangedEventArgs e)
    {
        var sel = GetPrimarySelected(out _);
        if (_syncingProps || sel is null || PropAnchorBox.SelectedItem is not ComboBoxItem item) return;
        PushUndo();
        sel.AnchorMode = item.Tag?.ToString() ?? "Fixed";
        PropFlowGapBox.IsEnabled = sel.AnchorMode == "Flow";
        SchedulePreviewRefresh(true);
    }

    private void PropText_LostFocus(object sender, RoutedEventArgs e)
    {
        var sel = GetPrimarySelected(out _);
        if (_syncingProps || sel is null || sel.Label == PropTextBox.Text) return;
        PushUndo();
        sel.Label = PropTextBox.Text;
        RefreshElementPicker();
        SchedulePreviewRefresh(true);
    }

    private void PropMm_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        var sel = GetPrimarySelected(out _);
        if (_syncingProps || sel is null || double.IsNaN(args.NewValue)) return;
        PushUndo();
        sel.X = PropXMmBox.Value * PtPerMm;
        sel.Y = PropYMmBox.Value * PtPerMm;
        sel.Width = Math.Max(4, PropWMmBox.Value * PtPerMm);
        sel.Height = Math.Max(0.8, PropHMmBox.Value * PtPerMm);
        sel.FlowGap = PropFlowGapBox.Value * PtPerMm;
        sel.Padding = Math.Max(0, PropPaddingBox.Value);
        sel.RowSpacing = Math.Max(0, PropRowSpacingBox.Value);
        sel.BorderThickness = Math.Max(0, PropThicknessBox.Value);
        RenderSelectionOverlay();
        SchedulePreviewRefresh();
    }

    private void PropFont_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        var sel = GetPrimarySelected(out _);
        if (_syncingProps || sel is null || double.IsNaN(args.NewValue)) return;
        PushUndo();
        sel.FontSize = Math.Clamp(PropFontSizeBox.Value, 5.0, 48.0);
        SchedulePreviewRefresh();
    }

    private void PropCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        var sel = GetPrimarySelected(out _);
        if (_syncingProps || sel is null) return;
        PushUndo();
        if (PropFontBox.SelectedItem is ComboBoxItem fItem && fItem.Content is string fam) sel.FontFamily = fam;
        if (PropAlignBox.SelectedItem is ComboBoxItem aItem && aItem.Content is string al) sel.TextAlign = al;
        SchedulePreviewRefresh(true);
    }

    private void PropColor_LostFocus(object sender, RoutedEventArgs e)
    {
        var sel = GetPrimarySelected(out _);
        if (_syncingProps || sel is null) return;
        if (sel.TextColorHex == PropTextColorBox.Text.Trim() && sel.BorderColorHex == PropBorderColorBox.Text.Trim() && sel.FillColorHex == PropFillColorBox.Text.Trim()) return;
        PushUndo();
        sel.TextColorHex = PropTextColorBox.Text.Trim();
        sel.BorderColorHex = PropBorderColorBox.Text.Trim();
        sel.FillColorHex = PropFillColorBox.Text.Trim();
        SchedulePreviewRefresh(true);
    }

    private void TableStyle_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        var sel = GetPrimarySelected(out var parent);
        if (_syncingProps || parent is not null || sel is null || double.IsNaN(args.NewValue)) return;
        PushUndo();
        sel.HeaderStyle ??= new PrintTextStyle();
        sel.BodyStyle ??= new PrintTextStyle();
        sel.HeaderStyle.FontSize = Math.Clamp(TblHeadSizeBox.Value, 5, 24);
        sel.BodyStyle.FontSize = Math.Clamp(TblBodySizeBox.Value, 5, 24);
        SchedulePreviewRefresh();
    }

    private void TableStyleCheck_Changed(object sender, RoutedEventArgs e)
    {
        var sel = GetPrimarySelected(out var parent);
        if (_syncingProps || parent is not null || sel is null) return;
        PushUndo();
        sel.HeaderStyle ??= new PrintTextStyle();
        sel.HeaderStyle.IsBold = TblHeadBoldCheck.IsChecked == true;
        SchedulePreviewRefresh(true);
    }

    private void PickTextColor_Click(object sender, RoutedEventArgs e) => ShowColorFlyout((Button)sender, PropTextColorBox);
    private void PickBorderColor_Click(object sender, RoutedEventArgs e) => ShowColorFlyout((Button)sender, PropBorderColorBox);
    private void PickFillColor_Click(object sender, RoutedEventArgs e) => ShowColorFlyout((Button)sender, PropFillColorBox);

    private void ShowColorFlyout(Button anchor, TextBox targetBox)
    {
        var picker = new ColorPicker { IsAlphaEnabled = false, Color = ParseColor(targetBox.Text, Color.FromArgb(255, 20, 28, 38)) };
        var applyBtn = new Button { Content = "Apply Color", HorizontalAlignment = HorizontalAlignment.Stretch, Style = (Style)Application.Current.Resources["ApplePrimaryPillButtonStyle"] };
        var stack = new StackPanel { Spacing = 8, Children = { picker, applyBtn } };
        var flyout = new Flyout { Content = stack };
        applyBtn.Click += (_, _) =>
        {
            var c = picker.Color;
            targetBox.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            PropColor_LostFocus(targetBox, new RoutedEventArgs());
            flyout.Hide();
        };
        flyout.ShowAt(anchor);
    }

    private void LayoutModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingProps || _a4Draft is null || LayoutModeBox.SelectedItem is not ComboBoxItem item) return;
        _isA5 = item.Tag?.ToString() == "A5";
        _selectedIds.Clear();
        _selectedParentId = _selectedSubId = null;
        _currentPage = 0;
        UpdateUndoRedoButtons();
        UpdateRestorePrevButton();
        RefreshElementPicker();
        SyncPropsPanel();
        SchedulePreviewRefresh(true);
    }

    private void EnableCustomToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_syncingProps || _a4Draft is null) return;
        PushUndo();
        ActiveTemplate.IsEnabled = EnableCustomToggle.IsOn;
    }

    private async void ZoomBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingProps || _measured is null || ZoomBox.SelectedItem is not ComboBoxItem item) return;
        if (double.TryParse(item.Tag?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var z))
        {
            _zoom = z;
            await RenderCurrentPdfPageAsync(CancellationToken.None);
            RenderSelectionOverlay();
        }
    }

    private async void FitPage_Click(object sender, RoutedEventArgs e)
    {
        if (_measured is null || DeskScroll.ViewportWidth <= 40) return;
        var fitW = (DeskScroll.ViewportWidth - 64) / _measured.PageWidth;
        var fitH = (DeskScroll.ViewportHeight - 64) / _measured.PageHeight;
        _zoom = Math.Clamp(Math.Min(fitW, fitH), 0.45, 2.0);
        await RenderCurrentPdfPageAsync(CancellationToken.None);
        RenderSelectionOverlay();
    }

    private async void PrevPage_Click(object sender, RoutedEventArgs e)
    {
        if (_currentPage <= 0) return;
        _currentPage--;
        await RenderCurrentPdfPageAsync(CancellationToken.None);
        RenderSelectionOverlay();
    }

    private async void NextPage_Click(object sender, RoutedEventArgs e)
    {
        if (_pdfDoc is null || _currentPage >= (int)_pdfDoc.PageCount - 1) return;
        _currentPage++;
        await RenderCurrentPdfPageAsync(CancellationToken.None);
        RenderSelectionOverlay();
    }

    private void AddElement(PrintLayoutElement el)
    {
        PushUndo();
        ActiveTemplate.Elements.Add(el);
        ActiveTemplate.IsEnabled = true;
        _selectedIds.Clear();
        _selectedIds.Add(el.Id);
        _selectedParentId = _selectedSubId = null;
        RefreshElementPicker();
        SyncPropsPanel();
        SchedulePreviewRefresh(true);
    }

    private void AddText_Click(object sender, RoutedEventArgs e) => AddElement(new PrintLayoutElement { Kind = "Text", Label = "Custom Note", X = 40, Y = 120, Width = 180, Height = 20, FontSize = 10.5 });
    private void AddHLine_Click(object sender, RoutedEventArgs e) => AddElement(new PrintLayoutElement { Kind = "Line", Label = "Horizontal Line", X = 28, Y = 220, Width = 260, Height = 1.5, BorderThickness = 1.0, BorderColorHex = "#2D3A4B" });
    private void AddVLine_Click(object sender, RoutedEventArgs e) => AddElement(new PrintLayoutElement { Kind = "Line", Label = "Vertical Line", X = 295, Y = 120, Width = 1.5, Height = 160, BorderThickness = 1.0, BorderColorHex = "#2D3A4B" });
    private void AddBox_Click(object sender, RoutedEventArgs e) => AddElement(new PrintLayoutElement { Kind = "Box", Label = "Box", X = 28, Y = 200, Width = 220, Height = 80, BorderThickness = 1.0, BorderColorHex = "#94A3B8" });

    private void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        var sel = GetPrimarySelected(out var parent);
        if (sel is null || parent is not null) return;
        var copy = JsonSerializer.Deserialize<PrintLayoutElement>(JsonSerializer.Serialize(sel))!;
        copy.Id = Guid.NewGuid().ToString("N")[..8];
        copy.X += 12; copy.Y += 12;
        if (copy.Kind == "Block") copy.Kind = "Text";
        AddElement(copy);
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var sel = GetPrimarySelected(out var parent);
        if (sel is null) return;
        PushUndo();
        if (parent is not null || sel.Kind == "Block")
            sel.IsVisible = false;
        else
            ActiveTemplate.Elements.Remove(sel);
        _selectedIds.Clear();
        _selectedParentId = _selectedSubId = null;
        RefreshElementPicker();
        SyncPropsPanel();
        SchedulePreviewRefresh(true);
    }

    private void ToggleLock_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedIds.Count == 0) return;
        PushUndo();
        var next = !ActiveTemplate.Elements.Where(x => _selectedIds.Contains(x.Id)).All(x => x.IsLocked);
        foreach (var el in ActiveTemplate.Elements.Where(x => _selectedIds.Contains(x.Id)))
            el.IsLocked = next;
        RefreshElementPicker();
        RenderSelectionOverlay();
        SyncPropsPanel();
    }

    private void Group_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedIds.Count < 2) return;
        PushUndo();
        var gid = Guid.NewGuid().ToString("N")[..6];
        foreach (var el in ActiveTemplate.Elements.Where(x => _selectedIds.Contains(x.Id)))
            el.GroupId = gid;
        DesignerStatusText.Text = "Grouped selected elements.";
    }

    private void Ungroup_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedIds.Count == 0) return;
        PushUndo();
        foreach (var el in ActiveTemplate.Elements.Where(x => _selectedIds.Contains(x.Id)))
            el.GroupId = "";
        DesignerStatusText.Text = "Ungrouped.";
    }

    private void AlignLeft_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedIds.Count < 2) return;
        PushUndo();
        var minX = ActiveTemplate.Elements.Where(x => _selectedIds.Contains(x.Id)).Min(x => x.X);
        foreach (var el in ActiveTemplate.Elements.Where(x => _selectedIds.Contains(x.Id) && !x.IsLocked))
            el.X = minX;
        RenderSelectionOverlay();
        SchedulePreviewRefresh(true);
    }

    private void SpaceEvenly_Click(object sender, RoutedEventArgs e)
    {
        var items = ActiveTemplate.Elements.Where(x => _selectedIds.Contains(x.Id) && !x.IsLocked).OrderBy(x => x.Y).ToList();
        if (items.Count < 3) return;
        PushUndo();
        var span = items[^1].Y - items[0].Y;
        var step = span / (items.Count - 1);
        for (var i = 1; i < items.Count - 1; i++)
            items[i].Y = Math.Round(items[0].Y + i * step, 1);
        RenderSelectionOverlay();
        SchedulePreviewRefresh(true);
    }

    private void BringForward_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedIds.Count != 1) return;
        var idx = ActiveTemplate.Elements.FindIndex(x => x.Id == _selectedIds[0]);
        if (idx < 0 || idx >= ActiveTemplate.Elements.Count - 1) return;
        PushUndo();
        (ActiveTemplate.Elements[idx], ActiveTemplate.Elements[idx + 1]) = (ActiveTemplate.Elements[idx + 1], ActiveTemplate.Elements[idx]);
        RefreshElementPicker();
        SchedulePreviewRefresh(true);
    }

    private void SendBackward_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedIds.Count != 1) return;
        var idx = ActiveTemplate.Elements.FindIndex(x => x.Id == _selectedIds[0]);
        if (idx <= 0) return;
        PushUndo();
        (ActiveTemplate.Elements[idx], ActiveTemplate.Elements[idx - 1]) = (ActiveTemplate.Elements[idx - 1], ActiveTemplate.Elements[idx]);
        RefreshElementPicker();
        SchedulePreviewRefresh(true);
    }

    private void RestorePrevious_Click(object sender, RoutedEventArgs e)
    {
        var c = _store.Data.Company;
        var backup = _isA5 ? c.CustomA5LayoutBackup : c.CustomA4LayoutBackup;
        if (backup is null) return;
        PushUndo();
        var restored = CloneTemplate(backup)!;
        PdfRenderer.EnsureTemplateDefaults(restored, _isA5);
        if (_isA5) _a5Draft = restored; else _a4Draft = restored;
        _selectedIds.Clear();
        _selectedParentId = _selectedSubId = null;
        RefreshElementPicker();
        SyncPropsPanel();
        SchedulePreviewRefresh(true);
        DesignerStatusText.Text = "Restored previous backup (unsaved).";
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        PushUndo();
        var fresh = PdfRenderer.CreateDefaultTemplate(_isA5);
        fresh.IsEnabled = EnableCustomToggle.IsOn;
        if (_isA5) _a5Draft = fresh; else _a4Draft = fresh;
        _selectedIds.Clear();
        _selectedParentId = _selectedSubId = null;
        RefreshElementPicker();
        SyncPropsPanel();
        SchedulePreviewRefresh(true);
        DesignerStatusText.Text = "Reset to original layout (unsaved).";
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_measured is not null && !_measured.IsValid)
        {
            DesignerStatusText.Text = $"Fix {_measured.Issues.Count} layout issue(s) first.";
            return;
        }
        var c = _store.Data.Company;
        if (c.CustomA4Layout is not null) c.CustomA4LayoutBackup = CloneTemplate(c.CustomA4Layout);
        if (c.CustomA5Layout is not null) c.CustomA5LayoutBackup = CloneTemplate(c.CustomA5Layout);
        c.CustomA4Layout = CloneTemplate(_a4Draft);
        c.CustomA5Layout = CloneTemplate(_a5Draft);
        _store.Save();
        UpdateRestorePrevButton();
        DesignerStatusText.Text = "Saved as default for all future Debit Notes!";
    }

    private void Root_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (ctrl && e.Key == VirtualKey.Z) { Undo_Click(this, new RoutedEventArgs()); e.Handled = true; return; }
        if (ctrl && e.Key == VirtualKey.Y) { Redo_Click(this, new RoutedEventArgs()); e.Handled = true; return; }

        if (e.OriginalSource is TextBox or NumberBox) return;
        var sel = GetPrimarySelected(out _);
        if (sel is null || sel.IsLocked) return;

        var step = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down) ? 8.0 : 1.0;
        switch (e.Key)
        {
            case VirtualKey.Left: PushUndo(); sel.X -= step; RenderSelectionOverlay(); SyncPropsPanel(); SchedulePreviewRefresh(); e.Handled = true; break;
            case VirtualKey.Right: PushUndo(); sel.X += step; RenderSelectionOverlay(); SyncPropsPanel(); SchedulePreviewRefresh(); e.Handled = true; break;
            case VirtualKey.Up: PushUndo(); sel.Y -= step; RenderSelectionOverlay(); SyncPropsPanel(); SchedulePreviewRefresh(); e.Handled = true; break;
            case VirtualKey.Down: PushUndo(); sel.Y += step; RenderSelectionOverlay(); SyncPropsPanel(); SchedulePreviewRefresh(); e.Handled = true; break;
            case VirtualKey.Delete: Delete_Click(this, new RoutedEventArgs()); e.Handled = true; break;
        }
    }

    private static Color ParseColor(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex) || hex.Equals("Transparent", StringComparison.OrdinalIgnoreCase)) return fallback;
        var h = hex.Trim().TrimStart('#');
        try
        {
            if (h.Length == 6) return Color.FromArgb(255, byte.Parse(h[..2], NumberStyles.HexNumber), byte.Parse(h[2..4], NumberStyles.HexNumber), byte.Parse(h[4..6], NumberStyles.HexNumber));
            if (h.Length == 8) return Color.FromArgb(byte.Parse(h[..2], NumberStyles.HexNumber), byte.Parse(h[2..4], NumberStyles.HexNumber), byte.Parse(h[4..6], NumberStyles.HexNumber), byte.Parse(h[6..8], NumberStyles.HexNumber));
        }
        catch { }
        return fallback;
    }
}
