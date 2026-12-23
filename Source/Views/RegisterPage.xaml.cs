using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace InterestCalculatorNative;

public sealed partial class RegisterPage : Page
{
    private readonly HashSet<int> _selectedIds = [];
    private string _statusFilter = "All";
    private bool _updatingSelectAll;

    private DataStore Store => App.Store ?? throw new InvalidOperationException("DataStore is not initialized.");

    public RegisterPage()
    {
        InitializeComponent();
        UiMotion.BindInfoBars(RegisterStatusBar);
        ActualThemeChanged += (_, _) =>
        {
            UpdateFilterVisuals();
            if (App.Store is not null) Refresh();
        };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        UpdateFilterVisuals();
        Refresh();
    }

    private void UpdateFilterVisuals()
    {
        var activeBg = App.ThemeBrush(this, "AppSegSelectedBgBrush");
        var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var activeFg = App.ThemeBrush(this, "AppSegSelectedFgBrush");
        var inactiveFg = App.ThemeBrush(this, "AppSegUnselectedFgBrush");

        foreach (var btn in new[] { FilterAllBtn, FilterPendingBtn, FilterSettledBtn })
        {
            var selected = (btn.Tag?.ToString() ?? "All") == _statusFilter;
            btn.Background = selected ? activeBg : transparent;
            btn.Foreground = selected ? activeFg : inactiveFg;
        }
    }

    private static decimal DisplayAmount(NoteRecord n) =>
        n.CombinedOutstanding > 0m ? n.CombinedOutstanding : n.EffectiveDebitNoteValue;

    public void Refresh()
    {
        var allNotes = Store.Data.Register.Notes;
        var totalBilled = allNotes.Where(n => !n.IsCancelled).Sum(DisplayAmount);
        var pendingTotal = allNotes.Where(n => !n.IsCancelled && !n.IsSettled).Sum(n => Math.Max(0m, DisplayAmount(n) - n.AmountReceived));
        TotalCountText.Text = allNotes.Count.ToString();
        TotalValueText.Text = Format.Money(pendingTotal);
        TotalBilledCaption.Text = Format.Money(totalBilled);
        RegisterSubtitle.Text = $"Active company: {Store.ActiveProfile.DisplayName} — View, settle, batch print, or export party statements";

        var validIds = allNotes.Select(n => n.Id).ToHashSet();
        _selectedIds.RemoveWhere(id => !validIds.Contains(id));

        var query = SearchBox.Text?.Trim() ?? "";
        var filtered = allNotes
            .OrderByDescending(n => n.Id)
            .Where(n => _statusFilter switch
            {
                "Pending" => !n.IsCancelled && !n.IsSettled,
                "Settled" => n.IsSettled,
                _ => true
            })
            .Where(n => $"{n.Number} {n.Buyer} {n.Date}".Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();

        RegisterRows.Children.Clear();
        EmptyStateText.Text = allNotes.Count == 0
            ? "No debit notes saved yet. Click + New Debit Note to get started."
            : "No saved debit notes match your filter.";
        EmptyStateText.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var isDark = ActualTheme == ElementTheme.Dark;
        var rowSeparatorBrush = App.ThemeBrush(this, "AppSeparatorBrush");
        var altRowBrush = App.ThemeBrush(this, "AppTableAltRowBrush");
        var selectedRowBrush = App.ThemeBrush(this, "AppTableSelectedRowBrush");
        var normalRowBrush = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

        for (var i = 0; i < filtered.Count; i++)
        {
            var note = filtered[i];
            var isSelected = _selectedIds.Contains(note.Id);
            var rowIndex = i;
            var rowBorder = new Border
            {
                Background = isSelected ? selectedRowBrush : (i % 2 == 1 ? altRowBrush : normalRowBrush),
                BorderBrush = rowSeparatorBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(18, 6, 18, 6)
            };

            var grid = new Grid { ColumnSpacing = 12 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 180 });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(124) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(114) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(336) });

            var rowCheck = new CheckBox
            {
                IsChecked = isSelected,
                MinWidth = 0,
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            rowCheck.Checked += (_, _) =>
            {
                _selectedIds.Add(note.Id);
                rowBorder.Background = selectedRowBrush;
                UpdateBatchBar(filtered);
            };
            rowCheck.Unchecked += (_, _) =>
            {
                _selectedIds.Remove(note.Id);
                rowBorder.Background = rowIndex % 2 == 1 ? altRowBrush : normalRowBrush;
                UpdateBatchBar(filtered);
            };

            var numText = new TextBlock { Text = note.Number, FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            var dateText = new TextBlock { Text = note.Date, FontSize = 12.5, Foreground = App.ThemeBrush(this, "AppSecondaryTextBrush"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(dateText, FontNumeralAlignment.Tabular);
            var buyerText = new TextBlock { Text = note.Buyer, FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.Normal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var displayAmount = DisplayAmount(note);
            var totalText = new TextBlock { Text = Format.Money(displayAmount), FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, TextAlignment = TextAlignment.Right };
            Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(totalText, FontNumeralAlignment.Tabular);
            if (note.PrincipalOutstanding > 0m)
                ToolTipService.SetToolTip(totalText, $"Principal: {Format.Money(note.PrincipalOutstanding)} + Interest DN: {Format.Money(note.EffectiveDebitNoteValue)}");

            var statusText = note.EffectiveStatus;
            var (pillBg, pillFg, pillBorder, dotColor) = statusText switch
            {
                "Cancelled" => isDark
                    ? (Windows.UI.Color.FromArgb(45, 148, 163, 184), Windows.UI.Color.FromArgb(255, 203, 213, 225), Windows.UI.Color.FromArgb(100, 148, 163, 184), Windows.UI.Color.FromArgb(255, 148, 163, 184))
                    : (Windows.UI.Color.FromArgb(255, 244, 246, 249), Windows.UI.Color.FromArgb(255, 78, 93, 108), Windows.UI.Color.FromArgb(255, 208, 215, 222), Windows.UI.Color.FromArgb(255, 91, 107, 122)),
                "Paid" => isDark
                    ? (Windows.UI.Color.FromArgb(45, 34, 197, 94), Windows.UI.Color.FromArgb(255, 134, 239, 172), Windows.UI.Color.FromArgb(110, 74, 222, 128), Windows.UI.Color.FromArgb(255, 74, 222, 128))
                    : (Windows.UI.Color.FromArgb(255, 243, 250, 245), Windows.UI.Color.FromArgb(255, 27, 122, 67), Windows.UI.Color.FromArgb(255, 189, 220, 199), Windows.UI.Color.FromArgb(255, 30, 135, 75)),
                "Partially Paid" => isDark
                    ? (Windows.UI.Color.FromArgb(45, 245, 158, 11), Windows.UI.Color.FromArgb(255, 252, 211, 77), Windows.UI.Color.FromArgb(110, 251, 191, 36), Windows.UI.Color.FromArgb(255, 251, 191, 36))
                    : (Windows.UI.Color.FromArgb(255, 255, 249, 236), Windows.UI.Color.FromArgb(255, 154, 103, 0), Windows.UI.Color.FromArgb(255, 238, 217, 168), Windows.UI.Color.FromArgb(255, 180, 116, 0)),
                _ => isDark // Unpaid — Red
                    ? (Windows.UI.Color.FromArgb(45, 239, 68, 68), Windows.UI.Color.FromArgb(255, 252, 165, 165), Windows.UI.Color.FromArgb(110, 248, 113, 113), Windows.UI.Color.FromArgb(255, 248, 113, 113))
                    : (Windows.UI.Color.FromArgb(255, 255, 245, 245), Windows.UI.Color.FromArgb(255, 185, 28, 28), Windows.UI.Color.FromArgb(255, 241, 198, 198), Windows.UI.Color.FromArgb(255, 200, 40, 40))
            };

            var statusContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                VerticalAlignment = VerticalAlignment.Center
            };
            statusContent.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = new SolidColorBrush(dotColor),
                VerticalAlignment = VerticalAlignment.Center
            });
            statusContent.Children.Add(new TextBlock
            {
                Text = statusText,
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = new SolidColorBrush(pillFg),
                VerticalAlignment = VerticalAlignment.Center
            });

            var transparentBg = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            var hoverBg = new SolidColorBrush(isDark
                ? Windows.UI.Color.FromArgb(28, 255, 255, 255)
                : Windows.UI.Color.FromArgb(14, 15, 23, 42));

            var statusBtn = new Button
            {
                Content = statusContent,
                IsEnabled = !note.IsCancelled,
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 3, 6, 3),
                MinWidth = 0,
                MinHeight = 0,
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = transparentBg,
                Foreground = new SolidColorBrush(pillFg)
            };
            if (!note.IsCancelled)
            {
                statusBtn.PointerEntered += (_, _) => statusBtn.Background = hoverBg;
                statusBtn.PointerExited += (_, _) => { if (statusBtn.FocusState == FocusState.Unfocused) statusBtn.Background = transparentBg; };
                statusBtn.GotFocus += (_, _) => statusBtn.Background = hoverBg;
                statusBtn.LostFocus += (_, _) => statusBtn.Background = transparentBg;
            }
            ToolTipService.SetToolTip(statusBtn, note.IsSettled ? "Click to restore status from recorded payments" : "Click to mark Paid");
            statusBtn.Click += (_, _) =>
            {
                Store.ToggleSettled(note.Id, !note.IsSettled);
                Refresh();
            };

            var pillStyle = (Style)Application.Current.Resources["ApplePillButtonStyle"];
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var openBtn = new Button { Content = "Open", Style = (Style)Application.Current.Resources["ApplePrimaryPillButtonStyle"], MinHeight = 28, FontSize = 12, Padding = new Thickness(11, 3, 11, 3) };
            var printBtn = new Button { Content = "Print", Style = pillStyle, MinHeight = 28, FontSize = 12, Padding = new Thickness(10, 3, 10, 3) };
            var pdfBtn = new Button { Content = "Party PDF", Style = pillStyle, MinHeight = 28, FontSize = 12, Padding = new Thickness(10, 3, 10, 3) };
            var delBtn = new Button { Content = new SymbolIcon(Symbol.Delete), Style = pillStyle, MinHeight = 28, Padding = new Thickness(8, 3, 8, 3) };
            ToolTipService.SetToolTip(delBtn, "Move to Trash");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(delBtn, $"Delete {note.Number}");

            openBtn.Click += (_, _) => App.MainAppWindow.OpenCalculatorForNote(note.Id);
            printBtn.Click += async (_, _) => await ReprintNoteAsync(note, printBtn);
            pdfBtn.Click += async (_, _) => await ExportNotePdfAsync(note, pdfBtn);
            delBtn.Click += async (_, _) => await DeleteNoteAsync(note);

            actions.Children.Add(openBtn);
            actions.Children.Add(printBtn);
            actions.Children.Add(pdfBtn);
            actions.Children.Add(delBtn);

            var flyout = new MenuFlyout();
            if (!note.IsCancelled && note.OutstandingInterestBalance > 0m)
            {
                var payItem = new MenuFlyoutItem { Text = "Record Interest Payment", Icon = new SymbolIcon(Symbol.Add) };
                payItem.Click += async (_, _) => await RecordPaymentAsync(note);
                flyout.Items.Add(payItem);
            }
            if (!note.IsCancelled)
            {
                var managePayItem = new MenuFlyoutItem { Text = "Manage Interest Payments", Icon = new SymbolIcon(Symbol.List) };
                managePayItem.Click += async (_, _) => await ManagePaymentsAsync(note);
                flyout.Items.Add(managePayItem);
            }
            var transferItem = new MenuFlyoutItem { Text = "Transfer to Company...", Icon = new SymbolIcon(Symbol.Switch) };
            transferItem.Click += async (_, _) => await TransferNoteAsync(note);
            flyout.Items.Add(transferItem);
            if (!note.IsCancelled)
            {
                var cancelItem = new MenuFlyoutItem { Text = "Cancel Debit Note", Icon = new SymbolIcon(Symbol.Cancel) };
                cancelItem.Click += async (_, _) => await CancelNoteAsync(note);
                flyout.Items.Add(cancelItem);
            }

            var moreBtn = new Button
            {
                Content = new SymbolIcon(Symbol.More),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                CornerRadius = UiMotion.ConcentricRadius(7, 0, 12, 4),
                Padding = new Thickness(8, 7, 8, 7),
                Flyout = flyout
            };
            ToolTipService.SetToolTip(moreBtn, "More actions (Transfer / Record Payment / Cancel)");
            actions.Children.Add(moreBtn);

            Grid.SetColumn(rowCheck, 0);
            Grid.SetColumn(numText, 1);
            Grid.SetColumn(dateText, 2);
            Grid.SetColumn(buyerText, 3);
            Grid.SetColumn(totalText, 4);
            Grid.SetColumn(statusBtn, 5);
            Grid.SetColumn(actions, 6);

            grid.Children.Add(rowCheck);
            grid.Children.Add(numText);
            grid.Children.Add(dateText);
            grid.Children.Add(buyerText);
            grid.Children.Add(totalText);
            grid.Children.Add(statusBtn);
            grid.Children.Add(actions);

            rowBorder.Child = grid;
            RegisterRows.Children.Add(rowBorder);
        }

        UpdateBatchBar(filtered);
    }

    private void UpdateBatchBar(List<NoteRecord> visible)
    {
        _updatingSelectAll = true;
        SelectAllCheckBox.IsChecked = visible.Count > 0 && visible.All(n => _selectedIds.Contains(n.Id));
        _updatingSelectAll = false;

        BatchCountText.Text = $"{_selectedIds.Count} debit note{(_selectedIds.Count == 1 ? "" : "s")} selected";
        BatchActionBar.Visibility = _selectedIds.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SelectAll_Changed(object sender, RoutedEventArgs e)
    {
        if (_updatingSelectAll) return;
        var select = SelectAllCheckBox.IsChecked == true;
        var query = SearchBox.Text?.Trim() ?? "";
        var visible = Store.Data.Register.Notes
            .Where(n => _statusFilter switch { "Pending" => !n.IsCancelled && !n.IsSettled, "Settled" => n.IsSettled, _ => true })
            .Where(n => $"{n.Number} {n.Buyer} {n.Date}".Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var n in visible)
        {
            if (select) _selectedIds.Add(n.Id);
            else _selectedIds.Remove(n.Id);
        }
        Refresh();
    }

    private void ShowNotice(string message, InfoBarSeverity severity)
    {
        RegisterStatusBar.Message = message;
        RegisterStatusBar.Severity = severity;
        RegisterStatusBar.IsOpen = true;
    }

    private async void ExportRegisterPdf_Click(object sender, RoutedEventArgs e)
    {
        var query = SearchBox.Text?.Trim() ?? "";
        var filtered = Store.Data.Register.Notes
            .Where(n => _statusFilter switch { "Pending" => !n.IsCancelled && !n.IsSettled, "Settled" => n.IsSettled, _ => true })
            .Where(n => $"{n.Number} {n.Buyer} {n.Date}".Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (filtered.Count == 0)
        {
            ShowNotice("No debit notes match the current filter.", InfoBarSeverity.Warning);
            return;
        }

        var picker = new FileSavePicker { SuggestedFileName = $"Interest Register - {DateTime.Now:yyyy-MM-dd}" };
        picker.FileTypeChoices.Add("PDF document", [".pdf"]);
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
        var file = await picker.PickSaveFileAsync();
        if (file is null) return;

        var company = Store.Data.Company;
        var filterLabel = $"{_statusFilter}{(string.IsNullOrWhiteSpace(query) ? "" : $" • \"{query}\"")}";
        await Task.Run(() => PdfRenderer.CreateRegisterReport(file.Path, filtered, company, filterLabel));
        ShowNotice("Interest Register PDF saved.", InfoBarSeverity.Success);
    }

    private async Task RecordPaymentAsync(NoteRecord note)
    {
        var dateBox = new TextBox { Header = "Payment Date (dd-mm-yyyy)", Text = Format.Date(DateOnly.FromDateTime(DateTime.Now)), PlaceholderText = "dd-mm-yyyy" };
        var formattingDate = false;
        dateBox.TextChanged += (_, _) =>
        {
            if (formattingDate) return;
            var digits = new string(dateBox.Text.Where(char.IsDigit).Take(8).ToArray());
            var formatted = digits.Length <= 2 ? digits : digits[..2] + "-" + digits[2..Math.Min(4, digits.Length)];
            if (digits.Length >= 2 && digits.Length <= 4) formatted += "-";
            if (digits.Length > 4) formatted += "-" + digits[4..];
            if (dateBox.Text == formatted) return;
            formattingDate = true;
            dateBox.Text = formatted;
            dateBox.SelectionStart = formatted.Length;
            formattingDate = false;
        };
        var amtBox = new TextBox { Header = $"Interest Payment Amount (Balance: {Format.Money(note.OutstandingInterestBalance)})", Text = note.OutstandingInterestBalance.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) };
        var modeBox = new ComboBox { Header = "Payment Mode", HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var m in new[] { "NEFT / RTGS", "UPI", "Cheque", "Cash", "Bank Transfer" }) modeBox.Items.Add(m);
        modeBox.SelectedIndex = 0;
        var refBox = new TextBox { Header = "Reference / UTR / Cheque No.", PlaceholderText = "Optional reference" };

        var errBar = new InfoBar { Severity = InfoBarSeverity.Error, IsClosable = true, IsOpen = false, Visibility = Visibility.Collapsed };
        var dialog = new ContentDialog
        {
            Title = $"Record Interest Payment — {note.Number}",
            Content = new StackPanel { Spacing = 8, Width = 380, Children = { errBar, dateBox, amtBox, modeBox, refBox } },
            PrimaryButtonText = "Record Receipt",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = ActualTheme,
            XamlRoot = XamlRoot
        };
        dialog.PrimaryButtonClick += (s, args) =>
        {
            FieldValidation.ClearAll(dateBox, amtBox);
            var missing = new List<string>();
            var invalid = new List<string>();
            Control? firstBad = null;

            if (string.IsNullOrWhiteSpace(dateBox.Text))
            {
                FieldValidation.MarkInvalid(dateBox, () => Format.TryParseDate(dateBox.Text, out _)); missing.Add("Payment Date"); firstBad ??= dateBox;
            }
            else if (!Format.TryParseDate(dateBox.Text, out _))
            {
                FieldValidation.MarkInvalid(dateBox, () => Format.TryParseDate(dateBox.Text, out _)); invalid.Add("Payment Date (use dd-mm-yyyy)"); firstBad ??= dateBox;
            }

            if (string.IsNullOrWhiteSpace(amtBox.Text))
            {
                FieldValidation.MarkInvalid(amtBox, () => Format.TryParseMoney(amtBox.Text, out var v) && v > 0m && v <= note.OutstandingInterestBalance); missing.Add("Interest Payment Amount"); firstBad ??= amtBox;
            }
            else if (!Format.TryParseMoney(amtBox.Text, out var parsedAmt) || parsedAmt <= 0m)
            {
                FieldValidation.MarkInvalid(amtBox, () => Format.TryParseMoney(amtBox.Text, out var v) && v > 0m && v <= note.OutstandingInterestBalance); invalid.Add("Interest Payment Amount (must be > 0)"); firstBad ??= amtBox;
            }
            else if (parsedAmt > note.OutstandingInterestBalance)
            {
                FieldValidation.MarkInvalid(amtBox, () => Format.TryParseMoney(amtBox.Text, out var v) && v > 0m && v <= note.OutstandingInterestBalance); invalid.Add($"Interest Payment Amount (max {Format.Money(note.OutstandingInterestBalance)})"); firstBad ??= amtBox;
            }

            if (missing.Count > 0 || invalid.Count > 0)
            {
                args.Cancel = true;
                errBar.Message = FieldValidation.BuildMessage(missing, invalid);
                errBar.Visibility = Visibility.Visible;
                errBar.IsOpen = true;
                FieldValidation.FocusFirst(firstBad);
            }
        };
        if (await App.MainAppWindow.ShowModalDialogAsync(dialog) != ContentDialogResult.Primary) return;

        try
        {
            var dt = Format.ParseDate(dateBox.Text);
            var amt = Format.ParseMoney(amtBox.Text, "payment amount");
            Store.RecordInterestPayment(note.Id, dt, amt, refBox.Text, modeBox.SelectedItem?.ToString() ?? "");
            ShowNotice($"Recorded {Format.Money(amt)} against {note.Number}. Remaining balance: {Format.Money(note.OutstandingInterestBalance)}.", InfoBarSeverity.Success);
            Refresh();
        }
        catch (Exception ex)
        {
            ShowNotice(ex.Message, InfoBarSeverity.Error);
        }
    }

    private async Task ManagePaymentsAsync(NoteRecord note)
    {
        while (true)
        {
            var currentNote = Store.Data.Register.Notes.FirstOrDefault(n => n.Id == note.Id);
            if (currentNote is null) return;

            var activeReceipts = (currentNote.InterestPayments ?? []).Where(r => !r.IsReversed).ToList();
            var contentPanel = new StackPanel { Spacing = 10, MinWidth = 460 };
            contentPanel.Children.Add(new TextBlock
            {
                Text = $"Total Interest: {Format.Money(currentNote.EffectiveDebitNoteValue)}   |   Received: {Format.Money(currentNote.AmountReceived)}   |   Remaining: {Format.Money(currentNote.OutstandingInterestBalance)}",
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            });
            contentPanel.Children.Add(new TextBlock
            {
                Text = $"Current Status: {currentNote.EffectiveStatus}",
                Foreground = App.ThemeBrush(this, "AppSecondaryTextBrush")
            });

            InterestPaymentReceipt? toDelete = null;
            ContentDialog? manageDialog = null;

            if (activeReceipts.Count == 0)
            {
                contentPanel.Children.Add(new Border
                {
                    Padding = new Thickness(12),
                    CornerRadius = new CornerRadius(8),
                    Background = App.ThemeBrush(this, "AppTintedFillBrush"),
                    Child = new TextBlock
                    {
                        Text = "No interest payment transactions recorded for this debit note.",
                        Foreground = App.ThemeBrush(this, "AppSecondaryTextBrush")
                    }
                });
            }
            else
            {
                var listPanel = new StackPanel { Spacing = 8 };
                foreach (var r in activeReceipts)
                {
                    var rowGrid = new Grid { ColumnSpacing = 10 };
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var remarks = string.Join(" · ", new[] { r.Mode, r.Reference }.Where(s => !string.IsNullOrWhiteSpace(s)));
                    var details = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
                    details.Children.Add(new TextBlock
                    {
                        Text = $"{r.Date}   —   {Format.Money(r.Amount)}",
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
                    });
                    if (!string.IsNullOrWhiteSpace(remarks))
                    {
                        details.Children.Add(new TextBlock
                        {
                            Text = remarks,
                            FontSize = 12,
                            Foreground = App.ThemeBrush(this, "AppSecondaryTextBrush")
                        });
                    }

                    var delPayBtn = new Button
                    {
                        Content = new SymbolIcon(Symbol.Delete),
                        Style = (Style)Application.Current.Resources["ApplePillButtonStyle"],
                        Padding = new Thickness(10, 6, 10, 6),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    ToolTipService.SetToolTip(delPayBtn, "Delete interest payment");
                    var captured = r;
                    delPayBtn.Click += (_, _) =>
                    {
                        toDelete = captured;
                        manageDialog?.Hide();
                    };

                    Grid.SetColumn(details, 0);
                    Grid.SetColumn(delPayBtn, 1);
                    rowGrid.Children.Add(details);
                    rowGrid.Children.Add(delPayBtn);

                    listPanel.Children.Add(new Border
                    {
                        Style = (Style)Application.Current.Resources["SubtleCardStyle"],
                        Padding = new Thickness(12, 8, 12, 8),
                        Child = rowGrid
                    });
                }

                contentPanel.Children.Add(new ScrollViewer { MaxHeight = 280, Content = listPanel });
            }

            manageDialog = new ContentDialog
            {
                Title = $"Manage Interest Payments — {currentNote.Number}",
                Content = contentPanel,
                CloseButtonText = "Close",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot
            };

            await App.MainAppWindow.ShowModalDialogAsync(manageDialog);
            if (toDelete is null) return;

            var confirmDialog = new ContentDialog
            {
                Title = $"Delete Interest Payment from {currentNote.Number}?",
                Content = $"Are you sure you want to delete this interest payment?\n\nDebit Note: {currentNote.Number}\nPayment Date: {toDelete.Date}\nPayment Amount: {Format.Money(toDelete.Amount)}\n\nThis will recalculate total interest received, remaining balance, and payment status.",
                PrimaryButtonText = "Delete Payment",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot
            };

            if (await App.MainAppWindow.ShowModalDialogAsync(confirmDialog) == ContentDialogResult.Primary)
            {
                try
                {
                    Store.DeleteInterestPayment(currentNote.Id, toDelete.Id);
                    Refresh();
                    ShowNotice($"Deleted {Format.Money(toDelete.Amount)} ({toDelete.Date}) from {currentNote.Number}. Remaining balance: {Format.Money(currentNote.OutstandingInterestBalance)} ({currentNote.EffectiveStatus}).", InfoBarSeverity.Success);
                }
                catch (Exception ex)
                {
                    ShowNotice(ex.Message, InfoBarSeverity.Error);
                    return;
                }
            }
        }
    }

    private async Task CancelNoteAsync(NoteRecord note)
    {
        var reasonBox = new TextBox { Header = "Cancellation Reason", PlaceholderText = "e.g. Revised calculation / Duplicate entry" };
        var dialog = new ContentDialog
        {
            Title = $"Cancel {note.Number}?",
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = "The debit note number will be retained in the audit trail and cannot be reused.", TextWrapping = TextWrapping.Wrap },
                    reasonBox
                }
            },
            PrimaryButtonText = "Cancel Debit Note",
            CloseButtonText = "Keep",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        Store.CancelNote(note.Id, string.IsNullOrWhiteSpace(reasonBox.Text) ? "Cancelled by user" : reasonBox.Text.Trim());
        ShowNotice($"{note.Number} marked Cancelled (audit trail preserved).", InfoBarSeverity.Informational);
        Refresh();
    }

    private void StatusFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        _statusFilter = btn.Tag?.ToString() ?? "All";
        UpdateFilterVisuals();
        Refresh();
    }

    private static CalculationResult ComputeResultForNote(NoteRecord note)
    {
        var f = note.Data.Fields;
        var multi = f.GetValueOrDefault("mode") == "multi";
        var payments = note.Data.Payments
            .Where(p => p.Count >= 2 && (!string.IsNullOrWhiteSpace(p[0]) || !string.IsNullOrWhiteSpace(p[1])))
            .Select(p => new PaymentInput(Format.ParseDate(p[0]), Format.ParseMoney(p[1], "payment amount")))
            .ToList();
        var bills = multi
            ? note.Data.Bills.Select(b => new BillInput(b.ElementAtOrDefault(0)?.Trim() ?? "", Format.ParseDate(b.ElementAtOrDefault(1)), Format.ParseMoney(b.ElementAtOrDefault(2), "bill amount"))).ToList()
            : [];

        var rawTreatment = f.GetValueOrDefault("taxTreatment", TaxTreatments.Auto);
        var resolvedTreatment = rawTreatment;
        if (string.IsNullOrWhiteSpace(resolvedTreatment) || resolvedTreatment == TaxTreatments.Auto)
        {
            var company = App.Store?.Data.Company;
            var sellerState = IndianStates.ResolveStateCode(company?.StateName, company?.StateCode, company?.Gst);
            var buyerState = IndianStates.ResolveStateCode(f.GetValueOrDefault("buyerState"), f.GetValueOrDefault("buyerStateCode"), f.GetValueOrDefault("buyerGST"));
            if (string.IsNullOrEmpty(buyerState))
            {
                var (_, splitState) = IndianStates.SplitCityAndState(f.GetValueOrDefault("buyerCityState"));
                buyerState = splitState?.Code ?? "";
            }
            resolvedTreatment = !string.IsNullOrEmpty(sellerState) && !string.IsNullOrEmpty(buyerState) && !string.Equals(sellerState, buyerState, StringComparison.OrdinalIgnoreCase)
                ? TaxTreatments.Igst
                : TaxTreatments.CgstSgst;
        }

        var input = new CalculationInput
        {
            MultipleBills = multi,
            Gross = multi ? bills.Sum(b => b.Amount) : Format.ParseMoney(f.GetValueOrDefault("amount"), "bill amount"),
            GstPercent = Format.ParseMoney(f.GetValueOrDefault("gst", "5"), "GST rate"),
            BillDate = multi ? bills.MinBy(b => b.Date)?.Date ?? default : Format.ParseDate(f.GetValueOrDefault("bill")),
            CalculationDate = !string.IsNullOrWhiteSpace(f.GetValueOrDefault("asOf")) ? Format.ParseDate(f["asOf"]) : null,
            GraceDays = int.TryParse(f.GetValueOrDefault("grace"), out var grace) ? grace : 0,
            AnnualRatePercent = Format.ParseMoney(f.GetValueOrDefault("rate"), "annual interest rate"),
            ExcludeInvoiceGst = f.GetValueOrDefault("basis") == "net",
            ApplyInterestGst = f.GetValueOrDefault("tax", "yes") != "no",
            TaxTreatment = resolvedTreatment,
            Bills = bills,
            Payments = payments
        };

        return InterestEngine.Calculate(input);
    }

    private static NoteSnapshot EnsureNoteNo(NoteRecord note)
    {
        var fields = new Dictionary<string, string>(note.Data.Fields);
        fields["noteNo"] = note.Number;
        return new NoteSnapshot { Fields = fields, Bills = note.Data.Bills, Payments = note.Data.Payments };
    }

    private static string SafeFileName(string name) =>
        string.Join("-", name.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));

    private bool _isActionBusy;

    private async Task ReprintNoteAsync(NoteRecord note, Button printBtn)
    {
        if (!printBtn.IsEnabled || _isActionBusy) return;
        _isActionBusy = true;
        printBtn.IsEnabled = false;
        printBtn.Content = "Preparing...";
        try
        {
            var result = await Task.Run(() => ComputeResultForNote(note));
            await App.PrintService.PrintAsync(App.MainAppWindow, EnsureNoteNo(note), result, Store.Data.Company);
        }
        catch (Exception ex)
        {
            RegisterStatusBar.Message = "Could not print: " + ex.Message;
            RegisterStatusBar.Severity = InfoBarSeverity.Error;
            RegisterStatusBar.IsOpen = true;
        }
        finally
        {
            printBtn.Content = "Print";
            printBtn.IsEnabled = true;
            _isActionBusy = false;
        }
    }

    private async Task ExportNotePdfAsync(NoteRecord note, Button pdfBtn)
    {
        if (!pdfBtn.IsEnabled || _isActionBusy) return;
        _isActionBusy = true;
        pdfBtn.IsEnabled = false;
        pdfBtn.Content = "Preparing...";
        try
        {
            var picker = new FileSavePicker { SuggestedFileName = SafeFileName($"{note.Buyer.Trim()} - {note.Number}") };
            picker.FileTypeChoices.Add("PDF document", [".pdf"]);
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
            var file = await picker.PickSaveFileAsync();
            if (file is null) return;

            pdfBtn.Content = "Saving...";
            var snapshot = EnsureNoteNo(note);
            var company = Store.Data.Company;
            await Task.Run(() =>
            {
                var result = ComputeResultForNote(note);
                PdfRenderer.Create(file.Path, snapshot, result, company, true);
            });
            RegisterStatusBar.Message = $"Saved Party PDF for {note.Number}.";
            RegisterStatusBar.Severity = InfoBarSeverity.Success;
            RegisterStatusBar.IsOpen = true;
        }
        catch (Exception ex)
        {
            RegisterStatusBar.Message = "Could not save PDF: " + ex.Message;
            RegisterStatusBar.Severity = InfoBarSeverity.Error;
            RegisterStatusBar.IsOpen = true;
        }
        finally
        {
            pdfBtn.Content = "Party PDF";
            pdfBtn.IsEnabled = true;
            _isActionBusy = false;
        }
    }

    private async void BatchPrint_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedIds.Count == 0 || !BatchPrintBtn.IsEnabled || _isActionBusy) return;
        _isActionBusy = true;
        BatchPrintBtn.IsEnabled = false;
        BatchPrintBtn.Content = "Preparing...";
        try
        {
            var selected = Store.Data.Register.Notes.Where(n => _selectedIds.Contains(n.Id)).OrderBy(n => n.Id).ToList();
            var items = await Task.Run(() => selected.Select(n => (EnsureNoteNo(n), ComputeResultForNote(n))).ToList());
            await App.PrintService.PrintBatchAsync(App.MainAppWindow, items, Store.Data.Company);
        }
        catch (Exception ex)
        {
            RegisterStatusBar.Message = "Batch print failed: " + ex.Message;
            RegisterStatusBar.Severity = InfoBarSeverity.Error;
            RegisterStatusBar.IsOpen = true;
        }
        finally
        {
            BatchPrintBtn.Content = "Print Selected";
            BatchPrintBtn.IsEnabled = true;
            _isActionBusy = false;
        }
    }

    private async void BatchPdf_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedIds.Count == 0 || !BatchPdfBtn.IsEnabled) return;
        BatchPdfBtn.IsEnabled = false;
        BatchPdfBtn.Content = "Exporting...";
        try
        {
            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
            var folder = await picker.PickSingleFolderAsync();
            if (folder is null) return;

            var selected = Store.Data.Register.Notes.Where(n => _selectedIds.Contains(n.Id)).OrderBy(n => n.Id).ToList();
            var company = Store.Data.Company;
            await Task.Run(() =>
            {
                foreach (var n in selected)
                {
                    var res = ComputeResultForNote(n);
                    var path = Path.Combine(folder.Path, SafeFileName($"{n.Buyer.Trim()} - {n.Number}.pdf"));
                    PdfRenderer.Create(path, EnsureNoteNo(n), res, company, true);
                }
            });

            RegisterStatusBar.Message = $"Exported {selected.Count} Party PDF(s) to {folder.Path}";
            RegisterStatusBar.Severity = InfoBarSeverity.Success;
            RegisterStatusBar.IsOpen = true;
        }
        catch (Exception ex)
        {
            RegisterStatusBar.Message = "Bulk export failed: " + ex.Message;
            RegisterStatusBar.Severity = InfoBarSeverity.Error;
            RegisterStatusBar.IsOpen = true;
        }
        finally
        {
            BatchPdfBtn.Content = "Export Selected PDFs...";
            BatchPdfBtn.IsEnabled = true;
        }
    }

    private void BatchSettle_Click(object sender, RoutedEventArgs e)
    {
        foreach (var id in _selectedIds.ToList())
            Store.ToggleSettled(id, true);
        _selectedIds.Clear();
        Refresh();
    }

    private void BatchClear_Click(object sender, RoutedEventArgs e)
    {
        _selectedIds.Clear();
        Refresh();
    }

    private async void PartyStatement_Click(object sender, RoutedEventArgs e)
    {
        var groups = Store.Data.Register.Notes
            .Where(n => !string.IsNullOrWhiteSpace(n.Buyer))
            .GroupBy(n => n.Buyer.Trim(), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key)
            .ToList();

        if (groups.Count == 0)
        {
            RegisterStatusBar.Message = "Save at least one debit note to generate a party statement.";
            RegisterStatusBar.Severity = InfoBarSeverity.Informational;
            RegisterStatusBar.IsOpen = true;
            return;
        }

        var buyerBox = new ComboBox
        {
            Header = "Select buyer / party",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = groups.Select(g => g.Key).ToList(),
            SelectedIndex = 0
        };
        var summaryText = new TextBlock { TextWrapping = TextWrapping.Wrap };

        void UpdateSummary()
        {
            var idx = buyerBox.SelectedIndex;
            if (idx < 0 || idx >= groups.Count) return;
            var g = groups[idx];
            var total = g.Sum(n => n.Total);
            var settled = g.Where(n => n.IsSettled).Sum(n => n.Total);
            var pending = total - settled;
            summaryText.Text = $"Notes: {g.Count()}  |  Total Billed: {Format.Money(total)}\nSettled: {Format.Money(settled)}  |  Pending: {Format.Money(pending)}";
        }
        buyerBox.SelectionChanged += (_, _) => UpdateSummary();
        UpdateSummary();

        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(buyerBox);
        stack.Children.Add(summaryText);

        var dialog = new ContentDialog
        {
            Title = "Party-wise Statement",
            Content = stack,
            PrimaryButtonText = "Export Statement PDF",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await App.MainAppWindow.ShowModalDialogAsync(dialog) != ContentDialogResult.Primary) return;

        var chosenGroup = groups[Math.Max(0, buyerBox.SelectedIndex)];
        var picker = new FileSavePicker { SuggestedFileName = SafeFileName($"{chosenGroup.Key} - Party Statement") };
        picker.FileTypeChoices.Add("PDF document", [".pdf"]);
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
        var file = await picker.PickSaveFileAsync();
        if (file is null) return;

        var notes = chosenGroup.ToList();
        var company = Store.Data.Company;
        await Task.Run(() => PdfRenderer.CreatePartyStatement(file.Path, chosenGroup.Key, notes, company));
        RegisterStatusBar.Message = $"Saved Party Statement PDF for {chosenGroup.Key}.";
        RegisterStatusBar.Severity = InfoBarSeverity.Success;
        RegisterStatusBar.IsOpen = true;
    }

    private async Task DeleteNoteAsync(NoteRecord note)
    {
        var dialog = new ContentDialog
        {
            Title = $"Delete {note.Number}?",
            Content = $"Are you sure you want to delete Debit Note {note.Number} ({note.Buyer})? It will be moved to Trash and can be restored from Settings.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (await App.MainAppWindow.ShowModalDialogAsync(dialog) != ContentDialogResult.Primary) return;

        try
        {
            Store.Delete(note.Id);
            _selectedIds.Remove(note.Id);
            RegisterStatusBar.Message = $"Moved {note.Number} to Trash (recoverable in Settings).";
            RegisterStatusBar.Severity = InfoBarSeverity.Informational;
            RegisterStatusBar.IsOpen = true;
            Refresh();
        }
        catch (Exception ex)
        {
            RegisterStatusBar.Message = ex.Message;
            RegisterStatusBar.Severity = InfoBarSeverity.Error;
            RegisterStatusBar.IsOpen = true;
        }
    }

    private async Task TransferNoteAsync(NoteRecord note)
    {
        var others = Store.Data.Companies.Where(c => c.Id != Store.ActiveProfile.Id).ToList();
        if (others.Count == 0)
        {
            RegisterStatusBar.Message = "Add another company in Settings before transferring a debit note.";
            RegisterStatusBar.Severity = InfoBarSeverity.Warning;
            RegisterStatusBar.IsOpen = true;
            return;
        }

        var list = new ListView
        {
            SelectionMode = ListViewSelectionMode.Single,
            MaxHeight = 260,
            Margin = new Thickness(0, 8, 0, 0)
        };
        foreach (var comp in others)
        {
            var (_, _, nextNo) = DataStore.PreviewNextNumberFor(comp, note.FinancialYear, note.Data);
            var rowPanel = new StackPanel { Spacing = 2, Padding = new Thickness(4, 6, 4, 6) };
            rowPanel.Children.Add(new TextBlock
            {
                Text = comp.DisplayName,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                FontSize = 14
            });
            var gstin = string.IsNullOrWhiteSpace(comp.Company.Gst) ? "" : $"GSTIN: {comp.Company.Gst} · ";
            rowPanel.Children.Add(new TextBlock
            {
                Text = $"{gstin}Will be assigned: {nextNo}",
                FontSize = 12,
                Foreground = App.ThemeBrush(this, "AppSecondaryTextBrush")
            });
            list.Items.Add(new ListViewItem { Content = rowPanel, Tag = comp });
        }
        list.SelectedIndex = 0;

        var content = new StackPanel { Spacing = 8, MinWidth = 380 };
        content.Children.Add(new TextBlock
        {
            Text = $"Move {note.Number} ({note.Buyer}, {Format.Money(note.EffectiveDebitNoteValue)}) from {Store.ActiveProfile.DisplayName} to:",
            TextWrapping = TextWrapping.Wrap
        });
        content.Children.Add(list);

        var dialog = new ContentDialog
        {
            Title = $"Transfer {note.Number}",
            Content = content,
            PrimaryButtonText = "Transfer",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };
        list.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = list.SelectedItem is ListViewItem;

        if (await App.MainAppWindow.ShowModalDialogAsync(dialog) != ContentDialogResult.Primary) return;
        if (list.SelectedItem is not ListViewItem { Tag: CompanyProfile target }) return;

        try
        {
            var (oldNo, newNo, targetName) = Store.TransferNoteToCompany(note.Id, target.Id);
            _selectedIds.Remove(note.Id);
            RegisterStatusBar.Message = $"Transferred {oldNo} to {targetName} as {newNo}.";
            RegisterStatusBar.Severity = InfoBarSeverity.Success;
            RegisterStatusBar.IsOpen = true;
            Refresh();
        }
        catch (Exception ex)
        {
            RegisterStatusBar.Message = ex.Message;
            RegisterStatusBar.Severity = InfoBarSeverity.Error;
            RegisterStatusBar.IsOpen = true;
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => Refresh();
    private void NewNote_Click(object sender, RoutedEventArgs e) => App.MainAppWindow.OpenCalculatorForNote(null);

    private void SearchAccelerator_Invoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        SearchBox.Focus(FocusState.Programmatic);
    }

    private void NewAccelerator_Invoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        App.MainAppWindow.OpenCalculatorForNote(null);
    }
}
