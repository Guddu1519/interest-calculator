using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace InterestCalculatorNative;

public sealed partial class CalculatorPage : Page
{
    private sealed class PaymentRowItem(string date, string amount)
    {
        public Guid Id { get; } = Guid.NewGuid();
        public string Date { get; set; } = date;
        public string Amount { get; set; } = amount;
    }

    private sealed class BillRowItem(string number, string date, string amount)
    {
        public Guid Id { get; } = Guid.NewGuid();
        public string Number { get; set; } = number;
        public string Date { get; set; } = date;
        public string Amount { get; set; } = amount;
    }

    private sealed class BreakdownRowItem(string period, string flow, string interest)
    {
        public string Period { get; } = period;
        public string Flow { get; } = flow;
        public string Interest { get; } = interest;
    }

    private ObservableCollection<PaymentRowItem> _payments = [];
    private ObservableCollection<BillRowItem> _bills = [];
    private ObservableCollection<BreakdownRowItem> _breakdowns = [];
    private readonly ConditionalWeakTable<object, object> _wiredElements = new();
    private bool _bindingRow;
    private bool _billsExpanded;
    private bool _paymentsExpanded;
    private bool _breakdownExpanded;
    private const int PreviewRowCap = 10;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _recalcTimer;
    private int _recalcGen;
    private CalculationResult? _calculation;
    private enum NoteMode { New, Issued, Editing }

    private int? _activeId;
    private NoteMode _mode = NoteMode.New;
    private string? _loadedSnapshotJson;
    private bool _isSaving;
    private bool _issuedFromEdit;
    private string _loadedCompanyId = "";
    private bool _isMultiMode;
    private bool _loading;
    private bool _formattingDate;
    private bool _isPdfOrPrintBusy;
    private string _lastStatusMsg = "";
    private DateTime _lastStatusUtc = DateTime.MinValue;

    private DataStore Store => App.Store ?? throw new InvalidOperationException("DataStore is not initialized.");

    public CalculatorPage()
    {
        InitializeComponent();
        // Display Calculator validation & status inline (never overlaying Add Payment, Copy Summary, or Settings!)
        StatusInfoBar.Closed += (_, _) => StatusInfoBar.Visibility = Visibility.Collapsed;
        GstinValidator.AttachLiveValidation(BuyerGstBox, BuyerGstErrorText, allowEmpty: true);
        ActualThemeChanged += (_, _) => { UpdateSegmentedVisuals(); UpdateNoteNumber(); };
        InvoiceRepeater.ItemsSource = _bills;
        PaymentRepeater.ItemsSource = _payments;
        BreakdownRepeater.ItemsSource = _breakdowns;

        var today = Format.Date(DateOnly.FromDateTime(DateTime.Now));
        NoteDateBox.Text = today;
        AsOfBox.Text = today;
        foreach (var box in new[]
        {
            AmountBox, GstBox, BillDateBox, GraceBox, RateBox, AsOfBox,
            BuyerBox, BuyerGstBox, InvoiceNumberBox
        })
        {
            box.TextChanged += (_, _) => ScheduleRecalculate();
        }

        BillDateBox.TextChanged += FormatDateInput;
        AsOfBox.TextChanged += FormatDateInput;
        NoteDateBox.TextChanged += FormatDateInput;
        BillDateBox.LostFocus += ValidateDateBoxOnBlur;
        AsOfBox.LostFocus += ValidateDateBoxOnBlur;
        NoteDateBox.LostFocus += ValidateDateBoxOnBlur;
        NoteNumberBox.TextChanged += (_, _) =>
        {
            if (_loading) return;
            var prefix = Store.ActiveProfile.Company.NormalizedPrefix;
            var num = string.IsNullOrWhiteSpace(NoteNumberBox.Text) ? (_activeId ?? Store.NextAvailableNumber()).ToString() : NoteNumberBox.Text.Trim();
            ActivePdnBadge.Text = _activeId is null ? $"New · {prefix}{num}" : $"Editing {prefix}{num}";
        };
        AmountBox.BeforeTextChanging += FilterDecimalInput;
        GstBox.BeforeTextChanging += FilterDecimalInput;
        RateBox.BeforeTextChanging += FilterDecimalInput;
        GraceBox.BeforeTextChanging += FilterIntegerInput;
        NoteNumberBox.BeforeTextChanging += FilterIntegerInput;
        BasisBox.SelectionChanged += (_, _) => Recalculate();
        TaxBox.SelectionChanged += (_, _) => Recalculate();
        TaxTreatmentBox.SelectionChanged += (_, _) => Recalculate();
        BuyerStateBox.Items.Add("Select STATE");
        foreach (var st in IndianStates.All28States)
            BuyerStateBox.Items.Add(st);
        BuyerStateBox.SelectedIndex = 0;
        BuyerStateBox.SelectionChanged += (_, _) =>
        {
            if (!_loading && TaxTreatmentBox.SelectedIndex is 1 or 2)
                TaxTreatmentBox.SelectedIndex = 0;
            Recalculate();
        };
        CustomerSuggestBorder.PointerEntered += (_, _) => _isPointerOverSuggest = true;
        CustomerSuggestBorder.PointerExited += (_, _) => _isPointerOverSuggest = false;
        CitySuggestBorder.PointerEntered += (_, _) => _isPointerOverCitySuggest = true;
        CitySuggestBorder.PointerExited += (_, _) => _isPointerOverCitySuggest = false;
        BuyerCityBox.TextChanged += BuyerCityBox_TextChanged;
        BuyerCityBox.PreviewKeyDown += BuyerCityBox_PreviewKeyDown;
        BuyerCityBox.LostFocus += (_, _) =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (!BuyerCityBox.FocusState.Equals(FocusState.Unfocused)) return;
                if (CitySuggestPopup.IsOpen && _isPointerOverCitySuggest) return;
                RestoreCityBoxForeground();
                CloseCitySuggest();
            });
        };
        BuyerPinBox.BeforeTextChanging += (_, args) =>
        {
            if (args.NewText.Any(c => !char.IsDigit(c)))
                args.Cancel = true;
        };
        BuyerPinBox.TextChanged += (_, _) =>
        {
            if (_loading || _suppressCitySuggest || BuyerPinBox.IsReadOnly) return;
            if (BuyerPinBox.Text.Trim().Length == 6)
                LookupPartyPin(BuyerPinBox.Text);
        };
        BuyerPinBox.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Windows.System.VirtualKey.Enter && !BuyerPinBox.IsReadOnly)
            {
                args.Handled = true;
                LookupPartyPin(BuyerPinBox.Text);
                BuyerStateBox.Focus(FocusState.Keyboard);
            }
        };
        BuyerBox.TextChanged += BuyerBox_TextChanged;
        BuyerBox.PreviewKeyDown += BuyerBox_PreviewKeyDown;
        BuyerAddressBox.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Windows.System.VirtualKey.Enter && !BuyerAddressBox.IsReadOnly)
            {
                args.Handled = true;
                BuyerCityBox.Focus(FocusState.Keyboard);
            }
        };
        // Explicit Enter-to-next-field chain (identical reliable pattern to BuyerBox -> BuyerAddressBox)
        static void WireEnterNext(Control from, Control to)
        {
            from.PreviewKeyDown += (_, args) =>
            {
                if (args.Handled || args.Key != Windows.System.VirtualKey.Enter) return;
                if (from is TextBox tb && tb.IsReadOnly) return;
                if (from is ComboBox cb && cb.IsDropDownOpen) return;
                args.Handled = true;
                to.Focus(FocusState.Keyboard);
            };
        }

        WireEnterNext(AmountBox, GstBox);
        WireEnterNext(GstBox, BillDateBox);
        WireEnterNext(BillDateBox, GraceBox);
        WireEnterNext(GraceBox, RateBox);
        WireEnterNext(RateBox, AsOfBox);
        WireEnterNext(AsOfBox, BasisBox);
        WireEnterNext(BasisBox, TaxBox);
        WireEnterNext(TaxBox, TaxTreatmentBox);
        WireEnterNext(TaxTreatmentBox, BuyerBox);
        WireEnterNext(BuyerStateBox, BuyerGstBox);
        BuyerGstBox.PreviewKeyDown += (_, args) =>
        {
            if (args.Handled || args.Key != Windows.System.VirtualKey.Enter || BuyerGstBox.IsReadOnly) return;
            args.Handled = true;
            (_isMultiMode ? NoteNumberBox : InvoiceNumberBox).Focus(FocusState.Keyboard);
        };
        WireEnterNext(InvoiceNumberBox, NoteNumberBox);
        WireEnterNext(NoteNumberBox, NoteDateBox);
        WireEnterNext(NoteDateBox, RemarksBox);
        BuyerBox.LostFocus += (_, _) =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (!BuyerBox.FocusState.Equals(FocusState.Unfocused)) return;
                if (CustomerSuggestPopup.IsOpen && _isPointerOverSuggest) return;
                RestoreBuyerBoxForeground();
                CloseCustomerSuggest();
                AutoPopulateCustomer();
            });
        };

        AddPayment();
        UpdateNoteNumber();
        UpdateSegmentedVisuals();
        Recalculate();
    }

    private void UpdateSegmentedVisuals()
    {
        var activeBg = App.ThemeBrush(this, "AppSegSelectedBgBrush");
        var transparent = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var activeFg = App.ThemeBrush(this, "AppSegSelectedFgBrush");
        var inactiveFg = App.ThemeBrush(this, "AppSegUnselectedFgBrush");

        SingleModeButton.Background = _isMultiMode ? transparent : activeBg;
        SingleModeButton.Foreground = _isMultiMode ? inactiveFg : activeFg;
        MultiModeButton.Background = _isMultiMode ? activeBg : transparent;
        MultiModeButton.Foreground = _isMultiMode ? activeFg : inactiveFg;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (!string.IsNullOrEmpty(_loadedCompanyId) && _loadedCompanyId != Store.ActiveProfile.Id)
        {
            _loadedCompanyId = Store.ActiveProfile.Id;
            NewNote();
        }
        _loadedCompanyId = Store.ActiveProfile.Id;

        if (e.Parameter is int noteId)
        {
            LoadNote(noteId);
        }
        else if (_mode == NoteMode.New)
        {
            UpdateNoteNumber();
        }
    }

    private void UpdateNoteNumber(bool preserveCustom = false)
    {
        var prefix = Store.ActiveProfile.Company.NormalizedPrefix;
        NotePrefixLabel.Text = prefix;
        var autoNum = (_activeId ?? Store.NextAvailableNumber()).ToString();
        var num = preserveCustom && !string.IsNullOrWhiteSpace(NoteNumberBox.Text)
            ? NoteNumberBox.Text.Trim()
            : autoNum;
        NoteNumberBox.Text = num;
        ActivePdnBadge.Text = _mode switch
        {
            NoteMode.Issued => $"Issued · {prefix}{num}",
            NoteMode.Editing => $"Editing · {prefix}{num}",
            _ => $"New · {prefix}{num}"
        };
        if (ActivePdnBadgeBorder is not null)
        {
            ActivePdnBadgeBorder.Background = _mode switch
            {
                NoteMode.Issued => App.ThemeBrush(this, "PdnBadgeIssuedBgBrush"),
                NoteMode.Editing => App.ThemeBrush(this, "PdnBadgeEditingBgBrush"),
                _ => App.ThemeBrush(this, "PdnBadgeNewBgBrush")
            };
            ActivePdnBadge.Foreground = _mode switch
            {
                NoteMode.Issued => App.ThemeBrush(this, "PdnBadgeIssuedFgBrush"),
                NoteMode.Editing => App.ThemeBrush(this, "PdnBadgeEditingFgBrush"),
                _ => App.ThemeBrush(this, "PdnBadgeNewFgBrush")
            };
        }
        var companyName = Store.Data.Company.Name?.Trim() ?? "";
        ActiveCompanyLabel.Text = companyName;
        ActiveCompanyBadge.Visibility = companyName.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        CancelEditButton.Visibility = _mode == NoteMode.Editing ? Visibility.Visible : Visibility.Collapsed;
        ClearAllButton.Visibility = _mode == NoteMode.New ? Visibility.Visible : Visibility.Collapsed;
        NewPdnButton.Visibility = _mode != NoteMode.Editing ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SyncRepeaterVisibilities()
    {
        if (_bills.Count <= PreviewRowCap || _billsExpanded)
            InvoiceRepeater.ItemsSource = _bills;
        else
            InvoiceRepeater.ItemsSource = _bills.Take(PreviewRowCap).ToList();

        InvoiceRepeater.Visibility = _bills.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ToggleBillsButton.Visibility = _bills.Count > PreviewRowCap ? Visibility.Visible : Visibility.Collapsed;
        ToggleBillsButton.Content = _billsExpanded ? $"Show Top {PreviewRowCap} Invoices" : $"See All {_bills.Count:N0} Invoices";

        if (_payments.Count <= PreviewRowCap || _paymentsExpanded)
            PaymentRepeater.ItemsSource = _payments;
        else
            PaymentRepeater.ItemsSource = _payments.Take(PreviewRowCap).ToList();

        PaymentRepeater.Visibility = _payments.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        TogglePaymentsButton.Visibility = _payments.Count > PreviewRowCap ? Visibility.Visible : Visibility.Collapsed;
        TogglePaymentsButton.Content = _paymentsExpanded ? $"Show Top {PreviewRowCap} Payments" : $"See All {_payments.Count:N0} Payments";
    }

    private void SyncBreakdownView()
    {
        if (_breakdowns.Count <= PreviewRowCap || _breakdownExpanded)
            BreakdownRepeater.ItemsSource = _breakdowns;
        else
            BreakdownRepeater.ItemsSource = _breakdowns.Take(PreviewRowCap).ToList();

        BreakdownRepeater.Visibility = _breakdowns.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ToggleBreakdownButton.Visibility = _breakdowns.Count > PreviewRowCap ? Visibility.Visible : Visibility.Collapsed;
        ToggleBreakdownButton.Content = _breakdownExpanded ? $"Show Top {PreviewRowCap} Rows" : $"See All {_breakdowns.Count:N0} Transactions";
    }

    private void ToggleBillsClicked(object sender, RoutedEventArgs e)
    {
        _billsExpanded = !_billsExpanded;
        SyncRepeaterVisibilities();
    }

    private void TogglePaymentsClicked(object sender, RoutedEventArgs e)
    {
        _paymentsExpanded = !_paymentsExpanded;
        SyncRepeaterVisibilities();
    }

    private void ToggleBreakdownClicked(object sender, RoutedEventArgs e)
    {
        _breakdownExpanded = !_breakdownExpanded;
        SyncBreakdownView();
    }

    private void AddPayment(string date = "", string amount = "", bool syncVisibility = true)
    {
        _payments.Add(new PaymentRowItem(date, amount));
        if (syncVisibility)
            SyncRepeaterVisibilities();
    }

    private void AddBill(string number = "", string date = "", string amount = "", bool syncVisibility = true)
    {
        _bills.Add(new BillRowItem(number, date, amount));
        if (syncVisibility)
            SyncRepeaterVisibilities();
    }

    private void Repeater_ElementClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs args)
    {
        if (args.Element is FrameworkElement fe)
            fe.Tag = null;
    }

    private void PaymentRepeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is not Grid grid || sender.ItemsSourceView.GetAt(args.Index) is not PaymentRowItem item)
            return;

        var dateBox = (TextBox)grid.Children[0];
        var amountBox = (TextBox)grid.Children[1];
        var removeBtn = (Button)grid.Children[2];

        if (!_wiredElements.TryGetValue(grid, out _))
        {
            _wiredElements.Add(grid, grid);
            dateBox.TextChanged += FormatDateInput;
            dateBox.LostFocus += ValidateDateBoxOnBlur;
            amountBox.BeforeTextChanging += FilterDecimalInput;
            dateBox.TextChanged += (_, _) =>
            {
                if (_bindingRow || _loading || grid.Tag is not PaymentRowItem p) return;
                p.Date = dateBox.Text;
                ScheduleRecalculate();
            };
            amountBox.TextChanged += (_, _) =>
            {
                if (_bindingRow || _loading || grid.Tag is not PaymentRowItem p) return;
                p.Amount = amountBox.Text;
                ScheduleRecalculate();
            };
            removeBtn.Click += (_, _) =>
            {
                if (grid.Tag is not PaymentRowItem p) return;
                _payments.Remove(p);
                SyncRepeaterVisibilities();
                Recalculate();
            };
        }

        _bindingRow = true;
        grid.Tag = item;
        dateBox.Text = item.Date;
        amountBox.Text = item.Amount;
        var isLocked = _mode == NoteMode.Issued;
        dateBox.IsReadOnly = isLocked;
        dateBox.IsTabStop = !isLocked;
        amountBox.IsReadOnly = isLocked;
        amountBox.IsTabStop = !isLocked;
        removeBtn.IsEnabled = !isLocked;
        removeBtn.IsTabStop = !isLocked;
        _bindingRow = false;
    }

    private void InvoiceRepeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is not Grid grid || sender.ItemsSourceView.GetAt(args.Index) is not BillRowItem item)
            return;

        var numberBox = (TextBox)grid.Children[0];
        var dateBox = (TextBox)grid.Children[1];
        var amountBox = (TextBox)grid.Children[2];
        var removeBtn = (Button)grid.Children[3];

        if (!_wiredElements.TryGetValue(grid, out _))
        {
            _wiredElements.Add(grid, grid);
            dateBox.TextChanged += FormatDateInput;
            dateBox.LostFocus += ValidateDateBoxOnBlur;
            amountBox.BeforeTextChanging += FilterDecimalInput;
            numberBox.TextChanged += (_, _) =>
            {
                if (_bindingRow || _loading || grid.Tag is not BillRowItem b) return;
                b.Number = numberBox.Text;
                ScheduleRecalculate();
            };
            dateBox.TextChanged += (_, _) =>
            {
                if (_bindingRow || _loading || grid.Tag is not BillRowItem b) return;
                b.Date = dateBox.Text;
                ScheduleRecalculate();
            };
            amountBox.TextChanged += (_, _) =>
            {
                if (_bindingRow || _loading || grid.Tag is not BillRowItem b) return;
                b.Amount = amountBox.Text;
                ScheduleRecalculate();
            };
            removeBtn.Click += (_, _) =>
            {
                if (grid.Tag is not BillRowItem b) return;
                _bills.Remove(b);
                SyncRepeaterVisibilities();
                Recalculate();
            };
        }

        _bindingRow = true;
        grid.Tag = item;
        numberBox.Text = item.Number;
        dateBox.Text = item.Date;
        amountBox.Text = item.Amount;
        var isLocked = _mode == NoteMode.Issued;
        numberBox.IsReadOnly = isLocked;
        numberBox.IsTabStop = !isLocked;
        dateBox.IsReadOnly = isLocked;
        dateBox.IsTabStop = !isLocked;
        amountBox.IsReadOnly = isLocked;
        amountBox.IsTabStop = !isLocked;
        removeBtn.IsEnabled = !isLocked;
        removeBtn.IsTabStop = !isLocked;
        _bindingRow = false;
    }

    private void BreakdownRepeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is not Border border || border.Child is not Grid grid ||
            sender.ItemsSourceView.GetAt(args.Index) is not BreakdownRowItem item)
            return;

        ((TextBlock)grid.Children[0]).Text = item.Period;
        ((TextBlock)grid.Children[1]).Text = item.Flow;
        ((TextBlock)grid.Children[2]).Text = item.Interest;
    }

    private void FilterIntegerInput(TextBox sender, TextBoxBeforeTextChangingEventArgs args)
    {
        if (_loading) return;
        args.Cancel = args.NewText.Any(c => !char.IsDigit(c));
    }

    private void FilterDecimalInput(TextBox sender, TextBoxBeforeTextChangingEventArgs args)
    {
        if (_loading) return;
        var seenDot = false;
        foreach (var c in args.NewText)
        {
            if (char.IsDigit(c)) continue;
            if (c == '.' && !seenDot) { seenDot = true; continue; }
            args.Cancel = true;
            return;
        }
    }

    private void FormatDateInput(object sender, TextChangedEventArgs e)
    {
        if (_loading || _formattingDate || sender is not TextBox box) return;
        var digits = new string(box.Text.Where(char.IsDigit).Take(8).ToArray());
        var text = digits.Length <= 2 ? digits : digits[..2] + "-" + digits[2..Math.Min(4, digits.Length)];
        if (digits.Length >= 2 && digits.Length <= 4) text += "-";
        if (digits.Length > 4) text += "-" + digits[4..];
        if (box.Text == text) return;
        _formattingDate = true;
        box.Text = text;
        box.SelectionStart = text.Length;
        _formattingDate = false;
    }

    private CalculationInput ReadInput()
    {
        var multi = _isMultiMode;
        var payments = _payments
            .Where(p => !string.IsNullOrWhiteSpace(p.Date) || !string.IsNullOrWhiteSpace(p.Amount))
            .Select(p => new PaymentInput(Format.ParseDate(p.Date), Format.ParseMoney(p.Amount, "payment amount")))
            .ToList();

        var bills = multi
            ? _bills.Select(b => new BillInput(b.Number.Trim(), Format.ParseDate(b.Date), Format.ParseMoney(b.Amount, "bill amount"))).ToList()
            : [];

        var invoiceRefs = multi ? bills.Select(b => b.Number) : [InvoiceNumberBox.Text];
        var prev = Store.GetPreviousChargesForInvoices(BuyerBox.Text, invoiceRefs, _activeId);
        var prevCharged = prev.PreviouslyChargedInterest;

        return new CalculationInput
        {
            MultipleBills = multi,
            Gross = multi ? bills.Sum(b => b.Amount) : Format.ParseMoney(AmountBox.Text, "bill amount"),
            GstPercent = Format.ParseMoney(GstBox.Text, "GST rate"),
            BillDate = multi ? bills.MinBy(b => b.Date)?.Date ?? default : Format.ParseDate(BillDateBox.Text),
            CalculationDate = string.IsNullOrWhiteSpace(AsOfBox.Text) ? DateOnly.FromDateTime(DateTime.Now) : Format.ParseDate(AsOfBox.Text),
            GraceDays = int.TryParse(GraceBox.Text, out var grace) ? grace : throw new ArgumentException("Enter grace days as a whole number."),
            AnnualRatePercent = Format.ParseMoney(RateBox.Text, "annual interest rate"),
            ExcludeInvoiceGst = BasisBox.SelectedIndex == 1,
            ApplyInterestGst = TaxBox.SelectedIndex == 0,
            TaxTreatment = ResolveTaxTreatment(),
            PreviouslyChargedInterest = prevCharged,
            Bills = bills,
            Payments = payments
        };
    }

    private string ResolveTaxTreatment()
    {
        var tag = (TaxTreatmentBox?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? TaxTreatments.Auto;
        if (tag != TaxTreatments.Auto) return tag;

        var sellerState = IndianStates.ResolveStateCode(Store.Data.Company.StateName, Store.Data.Company.StateCode, Store.Data.Company.Gst);
        var selectedState = BuyerStateBox?.SelectedItem as IndianStateInfo;
        var customer = Store.FindCustomer(BuyerBox.Text);
        var buyerState = selectedState is not null
            ? selectedState.Code
            : IndianStates.ResolveStateCode(customer?.State, customer?.StateCode, BuyerGstBox.Text);

        if (!string.IsNullOrEmpty(sellerState) && !string.IsNullOrEmpty(buyerState))
            return string.Equals(sellerState, buyerState, StringComparison.OrdinalIgnoreCase) ? TaxTreatments.CgstSgst : TaxTreatments.Igst;

        return TaxTreatments.CgstSgst;
    }

    private void SelectBuyerState(string? stateOrCode)
    {
        var match = IndianStates.FindByNameOrCode(stateOrCode);
        if (match is null)
        {
            BuyerStateBox.SelectedIndex = 0;
            return;
        }
        for (var i = 1; i < BuyerStateBox.Items.Count; i++)
        {
            if (BuyerStateBox.Items[i] is IndianStateInfo info && info.Code == match.Code)
            {
                BuyerStateBox.SelectedIndex = i;
                return;
            }
        }
        BuyerStateBox.SelectedIndex = 0;
    }

    private string _lastAutoCustomer = "";
    private string _customerTypedQuery = "";
    private bool _suppressCustomerSuggest;
    private bool _isPreviewingCustomer;
    private bool _isPointerOverSuggest;
    private List<CustomerData> _customerMatches = [];

    private string _cityTypedQuery = "";
    private bool _suppressCitySuggest;
    private bool _isPreviewingCity;
    private bool _isPointerOverCitySuggest;
    private List<PartyCityEntry> _cityMatches = [];

    private void RestoreCityBoxForeground()
    {
        if (_isPreviewingCity)
        {
            _isPreviewingCity = false;
            BuyerCityBox.ClearValue(Control.ForegroundProperty);
        }
    }

    private void CloseCitySuggest()
    {
        CitySuggestPopup.IsOpen = false;
        CitySuggestList.SelectedIndex = -1;
    }

    private void OpenCitySuggest(List<PartyCityEntry> matches)
    {
        _cityMatches = matches;
        CitySuggestList.Items.Clear();
        var primaryFg = App.ThemeBrush(this, "AppPrimaryTextBrush");

        foreach (var loc in matches)
        {
            var stack = new StackPanel { Spacing = 1, Padding = new Thickness(4, 2, 4, 2) };
            stack.Children.Add(new TextBlock
            {
                Text = loc.DisplayLabel,
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.Medium,
                Foreground = primaryFg,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            var item = new ListBoxItem { Content = stack, Padding = new Thickness(6, 2, 6, 2), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var captured = loc;
            item.Tapped += (_, args) =>
            {
                args.Handled = true;
                CommitCitySelection(captured);
            };
            CitySuggestList.Items.Add(item);
        }

        CitySuggestBorder.Width = Math.Max(260, BuyerCityBox.ActualWidth + BuyerStateBox.ActualWidth + 8);
        CitySuggestPopup.HorizontalOffset = 0;
        CitySuggestPopup.VerticalOffset = BuyerCityBox.ActualHeight + 2;
        CitySuggestList.SelectedIndex = -1;
        CitySuggestPopup.IsOpen = true;
    }

    private void PreviewCityAt(int index)
    {
        if (index < 0 || index >= _cityMatches.Count) return;
        CitySuggestList.SelectedIndex = index;
        if (CitySuggestList.Items[index] is ListBoxItem li)
            li.StartBringIntoView();

        var loc = _cityMatches[index];
        _suppressCitySuggest = true;
        BuyerCityBox.Text = loc.City;
        BuyerCityBox.SelectionStart = loc.City.Length;
        BuyerCityBox.SelectionLength = 0;
        _suppressCitySuggest = false;

        _isPreviewingCity = true;
        BuyerCityBox.Foreground = App.ThemeBrush(this, "AppSecondaryTextBrush");
    }

    private void CommitCitySelection(PartyCityEntry loc)
    {
        _suppressCitySuggest = true;
        _isPreviewingCity = false;
        BuyerCityBox.ClearValue(Control.ForegroundProperty);
        BuyerCityBox.Text = loc.City;
        BuyerCityBox.SelectionStart = loc.City.Length;
        BuyerCityBox.SelectionLength = 0;
        _cityTypedQuery = loc.City;
        BuyerPinBox.Text = loc.Pincode;
        SelectBuyerState(loc.State);
        _suppressCitySuggest = false;

        CloseCitySuggest();
        BuyerGstBox.Focus(FocusState.Keyboard);
        Recalculate();
    }

    private void LookupPartyPin(string rawPin)
    {
        var match = PartyCityService.LookupByPincode(rawPin);
        if (match is null) return;
        _suppressCitySuggest = true;
        _isPreviewingCity = false;
        BuyerCityBox.ClearValue(Control.ForegroundProperty);
        BuyerCityBox.Text = match.City;
        _cityTypedQuery = match.City;
        SelectBuyerState(match.State);
        _suppressCitySuggest = false;
        CloseCitySuggest();
        Recalculate();
    }

    private void BuyerCityBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || _suppressCitySuggest || BuyerCityBox.IsReadOnly)
        {
            if (BuyerCityBox.IsReadOnly) CloseCitySuggest();
            return;
        }

        RestoreCityBoxForeground();
        _cityTypedQuery = BuyerCityBox.Text;
        var q = _cityTypedQuery.Trim();
        if (q.Length == 0)
        {
            CloseCitySuggest();
            return;
        }

        var matches = PartyCityService.Search(q, 15);
        if (matches.Count == 0)
            CloseCitySuggest();
        else
            OpenCitySuggest(matches);
    }

    private void BuyerCityBox_PreviewKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter && (!CitySuggestPopup.IsOpen || _cityMatches.Count == 0))
        {
            if (!BuyerCityBox.IsReadOnly)
            {
                e.Handled = true;
                BuyerPinBox.Focus(FocusState.Keyboard);
            }
            return;
        }
        if (!CitySuggestPopup.IsOpen || _cityMatches.Count == 0) return;

        if (e.Key == Windows.System.VirtualKey.Down)
        {
            var next = CitySuggestList.SelectedIndex < 0
                ? 0
                : (CitySuggestList.SelectedIndex + 1) % _cityMatches.Count;
            PreviewCityAt(next);
            e.Handled = true;
        }
        else if (e.Key == Windows.System.VirtualKey.Up)
        {
            var prev = CitySuggestList.SelectedIndex <= 0
                ? _cityMatches.Count - 1
                : CitySuggestList.SelectedIndex - 1;
            PreviewCityAt(prev);
            e.Handled = true;
        }
        else if (e.Key == Windows.System.VirtualKey.Enter)
        {
            var idx = CitySuggestList.SelectedIndex >= 0 ? CitySuggestList.SelectedIndex : 0;
            if (idx < _cityMatches.Count)
            {
                CommitCitySelection(_cityMatches[idx]);
                e.Handled = true;
            }
        }
        else if (e.Key == Windows.System.VirtualKey.Escape)
        {
            _suppressCitySuggest = true;
            _isPreviewingCity = false;
            BuyerCityBox.ClearValue(Control.ForegroundProperty);
            BuyerCityBox.Text = _cityTypedQuery;
            BuyerCityBox.SelectionStart = _cityTypedQuery.Length;
            _suppressCitySuggest = false;
            CloseCitySuggest();
            e.Handled = true;
        }
    }

    private void RestoreBuyerBoxForeground()
    {
        if (_isPreviewingCustomer)
        {
            _isPreviewingCustomer = false;
            BuyerBox.ClearValue(Control.ForegroundProperty);
        }
    }

    private void CloseCustomerSuggest()
    {
        CustomerSuggestPopup.IsOpen = false;
        CustomerSuggestList.SelectedIndex = -1;
    }

    private void OpenCustomerSuggest(List<CustomerData> matches)
    {
        _customerMatches = matches;
        CustomerSuggestList.Items.Clear();
        var primaryFg = App.ThemeBrush(this, "AppPrimaryTextBrush");
        var secondaryFg = App.ThemeBrush(this, "AppSecondaryTextBrush");

        foreach (var c in matches)
        {
            var stack = new StackPanel { Spacing = 1, Padding = new Thickness(4, 3, 4, 3) };
            stack.Children.Add(new TextBlock
            {
                Text = c.Name,
                FontSize = 13,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = primaryFg
            });

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(c.City)) parts.Add(c.City.Trim());
            if (!string.IsNullOrWhiteSpace(c.State))
                parts.Add(!string.IsNullOrWhiteSpace(c.StateCode) ? $"{c.State.Trim()} ({c.StateCode.Trim()})" : c.State.Trim());
            if (!string.IsNullOrWhiteSpace(c.Gst)) parts.Add($"GSTIN: {c.Gst.Trim()}");
            if (parts.Count > 0)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = string.Join(" · ", parts),
                    FontSize = 11,
                    Foreground = secondaryFg,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }

            var item = new ListBoxItem { Content = stack, Padding = new Thickness(6, 2, 6, 2), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var captured = c;
            item.Tapped += (_, args) =>
            {
                args.Handled = true;
                CommitCustomerSelection(captured);
            };
            CustomerSuggestList.Items.Add(item);
        }

        CustomerSuggestBorder.Width = Math.Max(220, BuyerBox.ActualWidth);
        CustomerSuggestPopup.HorizontalOffset = 0;
        CustomerSuggestPopup.VerticalOffset = BuyerBox.ActualHeight + 2;
        CustomerSuggestList.SelectedIndex = -1;
        CustomerSuggestPopup.IsOpen = true;
    }

    private void PreviewCustomerAt(int index)
    {
        if (index < 0 || index >= _customerMatches.Count) return;
        CustomerSuggestList.SelectedIndex = index;
        if (CustomerSuggestList.Items[index] is ListBoxItem li)
            li.StartBringIntoView();

        var match = _customerMatches[index];
        _suppressCustomerSuggest = true;
        BuyerBox.Text = match.Name;
        BuyerBox.SelectionStart = match.Name.Length;
        BuyerBox.SelectionLength = 0;
        _suppressCustomerSuggest = false;

        // Slightly softer / less bright text while previewing with arrow keys
        _isPreviewingCustomer = true;
        BuyerBox.Foreground = App.ThemeBrush(this, "AppSecondaryTextBrush");
    }

    private void CommitCustomerSelection(CustomerData customer)
    {
        _suppressCustomerSuggest = true;
        _isPreviewingCustomer = false;
        BuyerBox.ClearValue(Control.ForegroundProperty);
        BuyerBox.Text = customer.Name;
        BuyerBox.SelectionStart = customer.Name.Length;
        BuyerBox.SelectionLength = 0;
        _customerTypedQuery = customer.Name;
        _suppressCustomerSuggest = false;

        CloseCustomerSuggest();
        AutoPopulateCustomer();
        BuyerAddressBox.Focus(FocusState.Keyboard);
    }

    private void BuyerBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || _suppressCustomerSuggest || BuyerBox.IsReadOnly)
        {
            if (BuyerBox.IsReadOnly) CloseCustomerSuggest();
            return;
        }

        RestoreBuyerBoxForeground();
        _customerTypedQuery = BuyerBox.Text;
        var q = _customerTypedQuery.Trim();
        if (q.Length == 0)
        {
            CloseCustomerSuggest();
            return;
        }

        var allCustomers = Store.ActiveProfile.Customers;
        if (allCustomers.Count == 0)
        {
            CloseCustomerSuggest();
            return;
        }

        var startsWith = allCustomers
            .Where(c => c.Name.Trim().StartsWith(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase);
        var contains = allCustomers
            .Where(c => !c.Name.Trim().StartsWith(q, StringComparison.OrdinalIgnoreCase)
                        && c.Name.Trim().Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase);
        var matches = startsWith.Concat(contains).Take(20).ToList();

        if (matches.Count == 0)
            CloseCustomerSuggest();
        else
            OpenCustomerSuggest(matches);
    }

    private void BuyerBox_PreviewKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Tab)
        {
            var isShift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift)
                .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
            if (CustomerSuggestPopup.IsOpen)
            {
                RestoreBuyerBoxForeground();
                CloseCustomerSuggest();
            }
            if (!isShift && !BuyerBox.IsReadOnly)
            {
                AutoPopulateCustomer();
                BuyerAddressBox.Focus(FocusState.Keyboard);
                e.Handled = true;
            }
            return;
        }

        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            if (CustomerSuggestPopup.IsOpen && _customerMatches.Count > 0)
            {
                var idx = CustomerSuggestList.SelectedIndex;
                if (idx >= 0 && idx < _customerMatches.Count)
                {
                    CommitCustomerSelection(_customerMatches[idx]);
                    e.Handled = true;
                    return;
                }
                if (_customerMatches.Count == 1)
                {
                    CommitCustomerSelection(_customerMatches[0]);
                    e.Handled = true;
                    return;
                }
            }
            RestoreBuyerBoxForeground();
            CloseCustomerSuggest();
            AutoPopulateCustomer();
            BuyerAddressBox.Focus(FocusState.Keyboard);
            e.Handled = true;
            return;
        }

        if (!CustomerSuggestPopup.IsOpen || _customerMatches.Count == 0) return;

        if (e.Key == Windows.System.VirtualKey.Down)
        {
            var next = CustomerSuggestList.SelectedIndex < 0
                ? 0
                : (CustomerSuggestList.SelectedIndex + 1) % _customerMatches.Count;
            PreviewCustomerAt(next);
            e.Handled = true;
        }
        else if (e.Key == Windows.System.VirtualKey.Up)
        {
            var prev = CustomerSuggestList.SelectedIndex <= 0
                ? _customerMatches.Count - 1
                : CustomerSuggestList.SelectedIndex - 1;
            PreviewCustomerAt(prev);
            e.Handled = true;
        }
        else if (e.Key == Windows.System.VirtualKey.Escape)
        {
            _suppressCustomerSuggest = true;
            _isPreviewingCustomer = false;
            BuyerBox.ClearValue(Control.ForegroundProperty);
            BuyerBox.Text = _customerTypedQuery;
            BuyerBox.SelectionStart = _customerTypedQuery.Length;
            _suppressCustomerSuggest = false;
            CloseCustomerSuggest();
            e.Handled = true;
        }
    }

    private void AutoPopulateCustomer()
    {
        if (_loading || string.IsNullOrWhiteSpace(BuyerBox.Text)) return;
        var customer = Store.FindCustomer(BuyerBox.Text);
        if (customer is null) return;

        var switchedCustomer = !string.Equals(_lastAutoCustomer, customer.Name.Trim(), StringComparison.OrdinalIgnoreCase);
        _lastAutoCustomer = customer.Name.Trim();

        _loading = true;
        if (switchedCustomer || string.IsNullOrWhiteSpace(BuyerAddressBox.Text))
            BuyerAddressBox.Text = customer.Address;

        if (switchedCustomer || string.IsNullOrWhiteSpace(BuyerCityBox.Text))
            BuyerCityBox.Text = customer.City;
        if (switchedCustomer || BuyerStateBox.SelectedIndex <= 0)
            SelectBuyerState(!string.IsNullOrWhiteSpace(customer.State) ? customer.State : customer.StateCode);

        if (switchedCustomer || string.IsNullOrWhiteSpace(BuyerGstBox.Text))
            BuyerGstBox.Text = customer.Gst;
        if (customer.DefaultCreditDays > 0 && (switchedCustomer || string.IsNullOrWhiteSpace(GraceBox.Text)))
            GraceBox.Text = customer.DefaultCreditDays.ToString();
        if (customer.DefaultInterestRate > 0 && (switchedCustomer || string.IsNullOrWhiteSpace(RateBox.Text)))
            RateBox.Text = customer.DefaultInterestRate.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (customer.DefaultGstPercent >= 0 && (switchedCustomer || string.IsNullOrWhiteSpace(GstBox.Text)))
            GstBox.Text = customer.DefaultGstPercent.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (switchedCustomer && !string.IsNullOrWhiteSpace(customer.TaxTreatment))
        {
            TaxTreatmentBox.SelectedIndex = customer.TaxTreatment switch
            {
                TaxTreatments.CgstSgst => 1,
                TaxTreatments.Igst => 2,
                TaxTreatments.Exempt => 3,
                _ => 0
            };
        }

        _loading = false;
        Recalculate();
    }

    private PrintLayoutMode SelectedPrintLayout()
    {
        var tag = (PrintLayoutBox?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        return tag switch
        {
            "A5Landscape" => PrintLayoutMode.A5Landscape,
            "DualA5OnA4Portrait" => PrintLayoutMode.DualA5OnA4Portrait,
            _ => PrintLayoutMode.A4Portrait
        };
    }

    private void ValidateDateBoxOnBlur(object sender, RoutedEventArgs e)
    {
        if (_loading || _bindingRow || sender is not TextBox box) return;
        var text = box.Text.Trim();
        if (text.Length == 0) return;

        if (Format.TryParseDate(text, out _)) return;

        // If user left an incomplete date (e.g. "12-06"), or tabbed out before debounce ran, show once
        if (Format.IsIncompleteDateInput(text) || (_recalcTimer is not null && _recalcTimer.IsRunning))
        {
            _recalcTimer?.Stop();
            ShowStatus("Enter a real date as dd-mm-yyyy.", InfoBarSeverity.Warning);
        }
    }

    private bool HasInvalidCompleteDateInputs()
    {
        static bool IsBadComplete(string? raw) =>
            !string.IsNullOrWhiteSpace(raw) &&
            !Format.IsIncompleteDateInput(raw) &&
            !Format.TryParseDate(raw, out _);

        if (!_isMultiMode && IsBadComplete(BillDateBox.Text)) return true;
        if (IsBadComplete(AsOfBox.Text)) return true;
        if (IsBadComplete(NoteDateBox.Text)) return true;
        if (_isMultiMode && _bills.Any(b => IsBadComplete(b.Date))) return true;
        if (_payments.Any(p => IsBadComplete(p.Date))) return true;
        return false;
    }

    private bool HasIncompleteDateInputs()
    {
        if (!_isMultiMode && Format.IsIncompleteDateInput(BillDateBox.Text)) return true;
        if (Format.IsIncompleteDateInput(AsOfBox.Text)) return true;
        if (Format.IsIncompleteDateInput(NoteDateBox.Text)) return true;
        if (_isMultiMode && _bills.Any(b => Format.IsIncompleteDateInput(b.Date))) return true;
        if (_payments.Any(p => Format.IsIncompleteDateInput(p.Date))) return true;
        return false;
    }

    private bool HasMinimumInputsForLiveCalculation()
    {
        if (string.IsNullOrWhiteSpace(GraceBox.Text) || string.IsNullOrWhiteSpace(RateBox.Text))
            return false;

        if (_isMultiMode)
            return _bills.Any(b => !string.IsNullOrWhiteSpace(b.Number) && !string.IsNullOrWhiteSpace(b.Date) && !string.IsNullOrWhiteSpace(b.Amount));

        return !string.IsNullOrWhiteSpace(AmountBox.Text) && !string.IsNullOrWhiteSpace(BillDateBox.Text);
    }

    private void ResetSummaryMetrics()
    {
        _calculation = null;
        MetricAsOf.Text = "—";
        MetricDue.Text = "—";
        MetricPayments.Text = "—";
        MetricPrincipal.Text = "—";
        MetricInterest.Text = "—";
        MetricInterestGst.Text = "—";
        MetricInterestRound.Text = "—";
        MetricInterestTotal.Text = "—";
        MetricExtra.Text = "—";
        MetricReceived.Text = "—";
        MetricRemaining.Text = "—";
        MetricCredit.Text = "—";
        MetricNetRound.Text = "—";
        MetricNet.Text = "₹0.00";
        _breakdowns = [];
        _breakdownExpanded = false;
        SyncBreakdownView();
    }

    private void ScheduleRecalculate()
    {
        if (_loading || PaymentRepeater is null || SingleModeButton is null) return;
        ++_recalcGen;
        if (_recalcTimer is null)
        {
            _recalcTimer = DispatcherQueue.CreateTimer();
            _recalcTimer.Interval = TimeSpan.FromMilliseconds(220);
            _recalcTimer.IsRepeating = false;
            _recalcTimer.Tick += async (_, _) => await RunDebouncedRecalculateAsync();
        }
        _recalcTimer.Stop();
        _recalcTimer.Start();
    }

    private async Task RunDebouncedRecalculateAsync()
    {
        if (_loading || PaymentRepeater is null || SingleModeButton is null) return;
        var gen = ++_recalcGen;
        if (HasInvalidCompleteDateInputs())
        {
            ShowStatus("Enter a real date as dd-mm-yyyy.", InfoBarSeverity.Warning);
            return;
        }
        if (HasIncompleteDateInputs())
        {
            StatusInfoBar.IsOpen = false;
            return;
        }
        if (!HasMinimumInputsForLiveCalculation())
        {
            ResetSummaryMetrics();
            StatusInfoBar.IsOpen = false;
            return;
        }

        try
        {
            var input = ReadInput();
            var (calc, breakdownItems) = await Task.Run(() =>
            {
                var c = InterestEngine.Calculate(input);
                var items = BuildBreakdownItems(c.Rows);
                return (c, items);
            });

            if (gen != _recalcGen || _loading) return;
            ApplyCalculationResult(input, calc, breakdownItems);
        }
        catch (Exception error)
        {
            if (gen != _recalcGen || _loading) return;
            ResetSummaryMetrics();
            ShowStatus(error.Message, InfoBarSeverity.Warning);
        }
    }

    private void Recalculate()
    {
        _recalcTimer?.Stop();
        ++_recalcGen;
        if (_loading || PaymentRepeater is null || SingleModeButton is null) return;
        if (!HasMinimumInputsForLiveCalculation())
        {
            ResetSummaryMetrics();
            StatusInfoBar.IsOpen = false;
            return;
        }
        try
        {
            var input = ReadInput();
            var calc = InterestEngine.Calculate(input);
            var items = BuildBreakdownItems(calc.Rows);
            ApplyCalculationResult(input, calc, items);
        }
        catch (Exception error)
        {
            ResetSummaryMetrics();
            ShowStatus(error.Message, InfoBarSeverity.Warning);
        }
    }

    private void ApplyCalculationResult(CalculationInput input, CalculationResult calc, List<BreakdownRowItem> breakdownItems)
    {
        _calculation = calc;
        StatusInfoBar.IsOpen = false;

        MetricAsOf.Text = Format.Date(calc.CalculatedUpTo);
        MetricDue.Text = input.MultipleBills ? "See each bill" : Format.Date(calc.DueDate);
        MetricPayments.Text = Format.Money(calc.TotalPayments);
        MetricPrincipal.Text = Format.Money(calc.PrincipalDue);
        MetricInterest.Text = Format.Money(calc.InterestBeforeGst);
        MetricInterestGst.Text = Format.Money(calc.GstOnInterest);
        MetricInterestRound.Text = Format.Money(calc.InterestRoundOff);
        MetricInterestTotal.Text = Format.Money(calc.InterestIncludingGst);
        MetricExtra.Text = Format.Money(calc.ExtraPayment);
        MetricReceived.Text = Format.Money(calc.InterestReceived);
        MetricRemaining.Text = Format.Money(calc.InterestDue);
        MetricCredit.Text = Format.Money(calc.ExcessCredit);
        MetricNetRound.Text = Format.Money(calc.NetRoundOff);
        MetricNet.Text = Format.Money(calc.NetPayable);

        _breakdowns = new ObservableCollection<BreakdownRowItem>(breakdownItems);
        SyncBreakdownView();
    }

    private static List<BreakdownRowItem> BuildBreakdownItems(List<BreakdownRow> rows)
    {
        if (rows.Count == 0) return [];
        var list = new List<BreakdownRowItem>(rows.Count);
        foreach (var row in rows)
        {
            var prefix = row.Bill.Length > 0 ? $"[{row.Bill}]  " : "";
            list.Add(new BreakdownRowItem(
                $"{prefix}{Format.Date(row.From)} → {Format.Date(row.To)}  ({row.Days} days)",
                $"{Format.Money(row.Opening)} − {Format.Money(row.Payment)} → {Format.Money(row.Closing)}",
                $"Int: {Format.Money(row.Interest)}"));
        }
        return list;
    }

    private void ShowStatus(string message, InfoBarSeverity severity)
    {
        var now = DateTime.UtcNow;
        if (string.Equals(_lastStatusMsg, message, StringComparison.Ordinal) &&
            (now - _lastStatusUtc).TotalSeconds < 2.5)
            return;

        _lastStatusMsg = message;
        _lastStatusUtc = now;
        var wasOpen = StatusInfoBar.IsOpen;
        StatusInfoBar.Message = message;
        StatusInfoBar.Severity = severity;
        StatusInfoBar.Visibility = Visibility.Visible;
        StatusInfoBar.IsOpen = true;
        if (!wasOpen)
            UiMotion.RevealWithMask(StatusInfoBar);
    }

    private NoteSnapshot Snapshot()
    {
        var fields = new Dictionary<string, string>
        {
            ["mode"] = _isMultiMode ? "multi" : "single",
            ["amount"] = AmountBox.Text,
            ["gst"] = GstBox.Text,
            ["bill"] = BillDateBox.Text,
            ["asOf"] = AsOfBox.Text,
            ["grace"] = GraceBox.Text,
            ["rate"] = RateBox.Text,
            ["basis"] = BasisBox.SelectedIndex == 1 ? "net" : "gross",
            ["tax"] = TaxBox.SelectedIndex == 0 ? "yes" : "no",
            ["taxTreatment"] = (TaxTreatmentBox?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? TaxTreatments.Auto,
            ["buyer"] = BuyerBox.Text,
            ["buyerAddress"] = BuyerAddressBox.Text,
            ["buyerCity"] = BuyerCityBox.Text.Trim(),
            ["buyerPin"] = BuyerPinBox.Text.Trim(),
            ["buyerState"] = (BuyerStateBox.SelectedItem as IndianStateInfo)?.Name ?? "",
            ["buyerStateCode"] = (BuyerStateBox.SelectedItem as IndianStateInfo)?.Code ?? "",
            ["buyerCityState"] = FormatBuyerCityState(BuyerCityBox.Text, BuyerStateBox.SelectedItem as IndianStateInfo),
            ["buyerGST"] = BuyerGstBox.Text,
            ["invoice"] = InvoiceNumberBox.Text,
            ["noteNo"] = $"{Store.ActiveProfile.Company.NormalizedPrefix}{(string.IsNullOrWhiteSpace(NoteNumberBox.Text) ? (_activeId ?? Store.NextAvailableNumber()).ToString() : NoteNumberBox.Text.Trim())}",
            ["noteDate"] = NoteDateBox.Text,
            ["remarks"] = RemarksBox.Text
        };
        return new NoteSnapshot
        {
            Fields = fields,
            Bills = _bills.Select(b => new List<string> { b.Number, b.Date, b.Amount }).ToList(),
            Payments = _payments.Select(p => new List<string> { p.Date, p.Amount }).ToList()
        };
    }

    private static string FormatBuyerCityState(string city, IndianStateInfo? state)
    {
        var c = city.Trim();
        if (state is null) return c;
        var s = $"{state.Name} ({state.Code})";
        return string.IsNullOrWhiteSpace(c) ? s : $"{c}, {s}";
    }

    private void RestoreSnapshot(NoteSnapshot snapshot)
    {
        _recalcTimer?.Stop();
        ++_recalcGen;
        _loading = true;
        var f = snapshot.Fields;
        _isMultiMode = f.GetValueOrDefault("mode") == "multi";
        UpdateSegmentedVisuals();
        AmountBox.Text = f.GetValueOrDefault("amount", "");
        GstBox.Text = f.GetValueOrDefault("gst", "5");
        BillDateBox.Text = f.GetValueOrDefault("bill", "");
        AsOfBox.Text = f.GetValueOrDefault("asOf", f.GetValueOrDefault("noteDate", Format.Date(DateOnly.FromDateTime(DateTime.Now))));
        GraceBox.Text = f.GetValueOrDefault("grace", "");
        RateBox.Text = f.GetValueOrDefault("rate", "");
        BasisBox.SelectedIndex = f.GetValueOrDefault("basis") == "net" ? 1 : 0;
        TaxBox.SelectedIndex = f.GetValueOrDefault("tax") == "no" ? 1 : 0;
        var savedTreatment = f.GetValueOrDefault("taxTreatment", TaxTreatments.Auto);
        TaxTreatmentBox.SelectedIndex = savedTreatment switch
        {
            TaxTreatments.CgstSgst => 1,
            TaxTreatments.Igst => 2,
            TaxTreatments.Exempt => 3,
            _ => 0
        };
        BuyerBox.Text = f.GetValueOrDefault("buyer", "");
        BuyerAddressBox.Text = f.GetValueOrDefault("buyerAddress", "");
        var savedCity = f.GetValueOrDefault("buyerCity", "");
        var savedState = f.GetValueOrDefault("buyerState", "");
        var savedStateCode = f.GetValueOrDefault("buyerStateCode", "");
        if (string.IsNullOrWhiteSpace(savedCity) && string.IsNullOrWhiteSpace(savedState))
        {
            var (splitCity, splitState) = IndianStates.SplitCityAndState(f.GetValueOrDefault("buyerCityState", ""));
            BuyerCityBox.Text = splitCity;
            BuyerPinBox.Text = f.GetValueOrDefault("buyerPin", "");
            SelectBuyerState(splitState?.Name ?? savedStateCode);
        }
        else
        {
            BuyerCityBox.Text = savedCity;
            BuyerPinBox.Text = f.GetValueOrDefault("buyerPin", "");
            SelectBuyerState(!string.IsNullOrWhiteSpace(savedState) ? savedState : savedStateCode);
        }
        BuyerGstBox.Text = f.GetValueOrDefault("buyerGST", "");
        InvoiceNumberBox.Text = f.GetValueOrDefault("invoice", "");
        var rawNoteNo = f.GetValueOrDefault("noteNo", "").Trim();
        var prefix = Store.ActiveProfile.Company.NormalizedPrefix;
        if (rawNoteNo.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            NoteNumberBox.Text = rawNoteNo[prefix.Length..];
        else if (rawNoteNo.StartsWith("PDN/", StringComparison.OrdinalIgnoreCase))
            NoteNumberBox.Text = rawNoteNo[4..];
        else
            NoteNumberBox.Text = rawNoteNo;
        NoteDateBox.Text = f.GetValueOrDefault("noteDate", "");
        RemarksBox.Text = f.GetValueOrDefault("remarks", "");

        var billItems = snapshot.Bills
            .Select(b => new BillRowItem(b.ElementAtOrDefault(0) ?? "", b.ElementAtOrDefault(1) ?? "", b.ElementAtOrDefault(2) ?? ""))
            .ToList();
        var payItems = snapshot.Payments
            .Select(p => new PaymentRowItem(p.ElementAtOrDefault(0) ?? "", p.ElementAtOrDefault(1) ?? ""))
            .ToList();
        if (payItems.Count == 0)
            payItems.Add(new PaymentRowItem("", ""));

        _bills = new ObservableCollection<BillRowItem>(billItems);
        _payments = new ObservableCollection<PaymentRowItem>(payItems);
        _billsExpanded = false;
        _paymentsExpanded = false;
        _breakdownExpanded = false;
        SyncRepeaterVisibilities();

        ApplyModeVisibility();
        _loading = false;
        Recalculate();
    }

    private void ApplyModeVisibility()
    {
        var isMulti = _isMultiMode;
        UiMotion.ExpandElement(MultiSection, isMulti);
        ImportLedgerButton.Visibility = Visibility.Visible;
        AmountBox.Visibility = BillDateBox.Visibility = InvoiceNumberBox.Visibility = isMulti ? Visibility.Collapsed : Visibility.Visible;

        if (isMulti)
        {
            // Compact 3x2 + full-width TaxTreatment row for Bill & Interest Parameters without empty gaps
            Grid.SetRow(GstBox, 0); Grid.SetColumn(GstBox, 0);
            Grid.SetRow(GraceBox, 0); Grid.SetColumn(GraceBox, 1);
            Grid.SetRow(RateBox, 0); Grid.SetColumn(RateBox, 2);
            Grid.SetRow(BasisBox, 1); Grid.SetColumn(BasisBox, 0);
            Grid.SetRow(TaxBox, 1); Grid.SetColumn(TaxBox, 1);
            Grid.SetRow(AsOfBox, 1); Grid.SetColumn(AsOfBox, 2);
            Grid.SetRow(TaxTreatmentBox, 2); Grid.SetColumn(TaxTreatmentBox, 0); Grid.SetColumnSpan(TaxTreatmentBox, 3);

            // Compact grid for Debit Note & Party Details without InvoiceNumberBox gap
            Grid.SetRow(NoteNumberField, 1); Grid.SetColumn(NoteNumberField, 1);
            Grid.SetRow(NoteDateBox, 1); Grid.SetColumn(NoteDateBox, 2);
            Grid.SetRow(RemarksBox, 2); Grid.SetColumn(RemarksBox, 0); Grid.SetColumnSpan(RemarksBox, 3);
        }
        else
        {
            Grid.SetRow(AmountBox, 0); Grid.SetColumn(AmountBox, 0);
            Grid.SetRow(GstBox, 0); Grid.SetColumn(GstBox, 1);
            Grid.SetRow(BillDateBox, 0); Grid.SetColumn(BillDateBox, 2);
            Grid.SetRow(GraceBox, 1); Grid.SetColumn(GraceBox, 0);
            Grid.SetRow(RateBox, 1); Grid.SetColumn(RateBox, 1);
            Grid.SetRow(AsOfBox, 1); Grid.SetColumn(AsOfBox, 2);
            Grid.SetRow(BasisBox, 2); Grid.SetColumn(BasisBox, 0);
            Grid.SetRow(TaxBox, 2); Grid.SetColumn(TaxBox, 1);
            Grid.SetRow(TaxTreatmentBox, 2); Grid.SetColumn(TaxTreatmentBox, 2); Grid.SetColumnSpan(TaxTreatmentBox, 1);

            Grid.SetRow(NoteNumberField, 1); Grid.SetColumn(NoteNumberField, 2);
            Grid.SetRow(NoteDateBox, 2); Grid.SetColumn(NoteDateBox, 0);
            Grid.SetRow(RemarksBox, 2); Grid.SetColumn(RemarksBox, 1); Grid.SetColumnSpan(RemarksBox, 2);
        }

        PartyStepLabel.Text = "02";
        PaymentsStepLabel.Text = isMulti ? "04" : "03";
        BreakdownStepLabel.Text = isMulti ? "05" : "04";
    }

    private void SetInputsReadOnly(bool readOnly)
    {
        foreach (var box in new[]
        {
            AmountBox, GstBox, BillDateBox, GraceBox, RateBox, AsOfBox,
            BuyerBox, BuyerAddressBox, BuyerCityBox, BuyerPinBox, BuyerGstBox, InvoiceNumberBox,
            NoteNumberBox, NoteDateBox, RemarksBox
        })
        {
            if (box is null) continue;
            box.IsReadOnly = readOnly;
            box.IsTabStop = !readOnly;
        }

        foreach (var ctrl in new Control?[]
        {
            BasisBox, TaxBox, TaxTreatmentBox, BuyerStateBox,
            SingleModeButton, MultiModeButton, ImportLedgerButton,
            AddBillButton, AddPaymentButton
        })
        {
            if (ctrl is null) continue;
            ctrl.IsHitTestVisible = !readOnly;
            ctrl.IsTabStop = !readOnly;
        }

        if (_bills.Count > 0 || _payments.Count > 0)
            SyncRepeaterVisibilities();
    }

    private string SnapshotSignature() =>
        System.Text.Json.JsonSerializer.Serialize(Snapshot());

    private bool HasUnsavedEditChanges() =>
        _mode == NoteMode.Editing &&
        !string.IsNullOrEmpty(_loadedSnapshotJson) &&
        !string.Equals(_loadedSnapshotJson, SnapshotSignature(), StringComparison.Ordinal);

    public void LoadNote(int id)
    {
        var note = Store.Data.Register.Notes.FirstOrDefault(n => n.Id == id);
        if (note is null) return;
        _activeId = id;
        _mode = NoteMode.Editing;
        _issuedFromEdit = false;
        RestoreSnapshot(note.Data);
        SetInputsReadOnly(false);
        UpdateNoteNumber(preserveCustom: true);
        _loadedSnapshotJson = SnapshotSignature();
        SaveButtonText.Text = "Save Changes";
        SaveButton.IsEnabled = true;
        SaveButton.Visibility = Visibility.Visible;
        PrintButton.Visibility = PostSaveSecondaryRow.Visibility = Visibility.Collapsed;
        ShowStatus($"Loaded {note.Number} for editing.", InfoBarSeverity.Informational);
        (_isMultiMode ? (Control)GstBox : AmountBox).Focus(FocusState.Programmatic);
    }

    private void NewNote()
    {
        _activeId = null;
        _mode = NoteMode.New;
        _issuedFromEdit = false;
        _loadedSnapshotJson = null;
        RestoreSnapshot(new NoteSnapshot
        {
            Fields = new Dictionary<string, string>
            {
                ["gst"] = "5",
                ["noteDate"] = Format.Date(DateOnly.FromDateTime(DateTime.Now)),
                ["asOf"] = Format.Date(DateOnly.FromDateTime(DateTime.Now))
            }
        });
        SetInputsReadOnly(false);
        UpdateNoteNumber();
        SaveButtonText.Text = "Issue Debit Note";
        SaveButton.IsEnabled = true;
        SaveButton.Visibility = Visibility.Visible;
        PrintButtonText.Text = "Print Both Copies";
        PostSaveSecondaryActionText.Text = "New Debit Note";
        PrintButton.Visibility = PostSaveSecondaryRow.Visibility = Visibility.Collapsed;
        StatusInfoBar.IsOpen = false;
        InputScroll.ChangeView(null, 0, null);
        (_isMultiMode ? (Control)GstBox : AmountBox).Focus(FocusState.Programmatic);
    }

    private async void SaveClicked(object sender, RoutedEventArgs e)
    {
        if (_isSaving || _mode == NoteMode.Issued) return;
        _isSaving = true;
        var isUpdate = _mode == NoteMode.Editing && _activeId is not null;
        SaveButton.IsEnabled = false;
        SaveButtonText.Text = isUpdate ? "Saving Changes..." : "Issuing Debit Note...";
        try
        {
            FieldValidation.ClearAll(AmountBox, BillDateBox, RateBox, GraceBox, AsOfBox, BuyerBox, BuyerCityBox, InvoiceNumberBox, NoteDateBox, NoteNumberBox);

            var missing = new List<string>();
            var invalid = new List<string>();
            Control? firstBad = null;
            void Flag(Control ctrl, string label, bool isInvalid, Func<bool> validator)
            {
                FieldValidation.MarkInvalid(ctrl, validator);
                if (isInvalid) invalid.Add(label); else missing.Add(label);
                firstBad ??= ctrl;
            }

            if (!_isMultiMode)
            {
                if (string.IsNullOrWhiteSpace(AmountBox.Text))
                    Flag(AmountBox, "Original Invoice Amount (₹)", false, () => Format.TryParseMoney(AmountBox.Text, out var v) && v > 0m);
                else if (!Format.TryParseMoney(AmountBox.Text, out var amtVal) || amtVal <= 0m)
                    Flag(AmountBox, "Original Invoice Amount (₹) (must be > 0)", true, () => Format.TryParseMoney(AmountBox.Text, out var v) && v > 0m);

                if (string.IsNullOrWhiteSpace(BillDateBox.Text))
                    Flag(BillDateBox, "Invoice Date", false, () => Format.TryParseDate(BillDateBox.Text, out _));
                else if (!Format.TryParseDate(BillDateBox.Text, out _))
                    Flag(BillDateBox, "Invoice Date (use dd-mm-yyyy)", true, () => Format.TryParseDate(BillDateBox.Text, out _));
            }

            if (string.IsNullOrWhiteSpace(RateBox.Text))
                Flag(RateBox, "Annual Interest Rate (%)", false, () => Format.TryParseMoney(RateBox.Text, out var v) && v >= 0m);
            else if (!Format.TryParseMoney(RateBox.Text, out var rateVal) || rateVal < 0m)
                Flag(RateBox, "Annual Interest Rate (%)", true, () => Format.TryParseMoney(RateBox.Text, out var v) && v >= 0m);

            if (!string.IsNullOrWhiteSpace(GraceBox.Text) && (!int.TryParse(GraceBox.Text.Trim(), out var graceVal) || graceVal < 0))
                Flag(GraceBox, "Credit Period (days) (whole number)", true, () => string.IsNullOrWhiteSpace(GraceBox.Text) || (int.TryParse(GraceBox.Text.Trim(), out var g) && g >= 0));

            if (!string.IsNullOrWhiteSpace(AsOfBox.Text) && !Format.TryParseDate(AsOfBox.Text, out _))
                Flag(AsOfBox, "Interest Calculated Through (use dd-mm-yyyy)", true, () => string.IsNullOrWhiteSpace(AsOfBox.Text) || Format.TryParseDate(AsOfBox.Text, out _));

            if (string.IsNullOrWhiteSpace(BuyerBox.Text))
                Flag(BuyerBox, "Customer Name", false, () => !string.IsNullOrWhiteSpace(BuyerBox.Text));
            if (string.IsNullOrWhiteSpace(BuyerCityBox.Text))
                Flag(BuyerCityBox, "City", false, () => !string.IsNullOrWhiteSpace(BuyerCityBox.Text));
            if (!_isMultiMode && string.IsNullOrWhiteSpace(InvoiceNumberBox.Text))
                Flag(InvoiceNumberBox, "Invoice Number", false, () => !string.IsNullOrWhiteSpace(InvoiceNumberBox.Text));

            if (string.IsNullOrWhiteSpace(NoteDateBox.Text))
                Flag(NoteDateBox, "Date of Issue", false, () => Format.TryParseDate(NoteDateBox.Text, out _));
            else if (!Format.TryParseDate(NoteDateBox.Text, out _))
                Flag(NoteDateBox, "Date of Issue (use dd-mm-yyyy)", true, () => Format.TryParseDate(NoteDateBox.Text, out _));

            if (!string.IsNullOrWhiteSpace(NoteNumberBox.Text) && (!int.TryParse(NoteNumberBox.Text.Trim(), out var checkNo) || checkNo <= 0))
                Flag(NoteNumberBox, "Debit Note Number (must be 1, 2, 3...)", true, () => string.IsNullOrWhiteSpace(NoteNumberBox.Text) || (int.TryParse(NoteNumberBox.Text.Trim(), out var n) && n > 0));

            if (!string.IsNullOrWhiteSpace(BuyerGstBox.Text))
            {
                var gstRes = GstinValidator.ValidateForSave(BuyerGstBox.Text, allowEmpty: true);
                if (gstRes.State == GstinValidationState.Invalid)
                    Flag(BuyerGstBox, $"Customer GSTIN ({gstRes.ErrorMessage})", true, () => GstinValidator.ValidateForSave(BuyerGstBox.Text, allowEmpty: true).State != GstinValidationState.Invalid);
            }

            if (missing.Count > 0 || invalid.Count > 0)
            {
                FieldValidation.FocusFirst(firstBad);
                throw new InvalidOperationException(FieldValidation.BuildMessage(missing, invalid));
            }

            var company = Store.Data.Company;
            if (string.IsNullOrWhiteSpace(company.Name))
                throw new InvalidOperationException("Missing: Company Name in Settings → Company Profiles.");

            Recalculate();
            if (_calculation is null)
                throw new InvalidOperationException("Check your bill and payment entries before issuing.");

            var issueDate = Format.ParseDate(NoteDateBox.Text);
            var fy = Format.FinancialYear(issueDate);
            if (string.IsNullOrWhiteSpace(NoteNumberBox.Text))
                NoteNumberBox.Text = (_activeId ?? Store.NextAvailableNumber(fy)).ToString();
            var desiredId = int.Parse(NoteNumberBox.Text.Trim());

            var note = Store.SaveNote(isUpdate ? _activeId : null, Snapshot(), _calculation.InterestIncludingGst, desiredId, _calculation);
            _activeId = note.Id;
            _mode = NoteMode.Issued;
            _issuedFromEdit = isUpdate;
            _loadedSnapshotJson = null;
            UpdateNoteNumber(preserveCustom: true);
            SetInputsReadOnly(true);
            ShowStatus(isUpdate ? $"{note.Number} updated successfully." : $"{note.Number} issued successfully.", InfoBarSeverity.Success);
            await UiMotion.PulseConfirmAsync(SaveButton, isUpdate ? $"{note.Number} Saved" : $"{note.Number} Issued");
            SaveButtonText.Text = "Issue Debit Note";
            SaveButton.IsEnabled = true;
            SaveButton.Visibility = Visibility.Collapsed;
            PrintButtonText.Text = isUpdate ? "Print Updated PDN" : "Print Both Copies";
            PostSaveSecondaryActionText.Text = isUpdate ? "Back to Register" : "New Debit Note";
            PrintButton.Visibility = PostSaveSecondaryRow.Visibility = Visibility.Visible;
            PrintButton.Focus(FocusState.Programmatic);
        }
        catch (Exception error)
        {
            SaveButtonText.Text = isUpdate ? "Save Changes" : "Issue Debit Note";
            SaveButton.IsEnabled = true;
            ShowStatus("Not saved: " + error.Message, InfoBarSeverity.Error);
        }
        finally
        {
            _isSaving = false;
        }
    }

    private void EnsureCalculatedUpToDate()
    {
        if (_calculation is null || (_recalcTimer is not null && _recalcTimer.IsRunning))
            Recalculate();
    }

    private void UpdatePdfProgress(string stage, int percent)
    {
        if (PdfProgressPanel is null) return;
        PdfProgressPanel.Visibility = Visibility.Visible;
        PdfProgressLabel.Text = stage;
        var clamped = Math.Clamp(percent, 0, 100);
        PdfProgressPercent.Text = $"{clamped}%";
        var trackW = Math.Max(220.0, StatementButton.ActualWidth > 0 ? StatementButton.ActualWidth - 4 : 260.0);
        PdfProgressFill.Width = trackW * clamped / 100.0;
    }

    private void HidePdfProgress()
    {
        if (PdfProgressPanel is not null)
            PdfProgressPanel.Visibility = Visibility.Collapsed;
    }

    private async void StatementClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || !btn.IsEnabled || _isPdfOrPrintBusy) return;
        _isPdfOrPrintBusy = true;
        btn.IsEnabled = false;
        btn.Content = "Generating Statement...";
        try
        {
            UpdatePdfProgress("Processing calculations...", 10);
            EnsureCalculatedUpToDate();
            if (_calculation is null)
                throw new InvalidOperationException("Complete valid invoice and calculation details first.");

            var picker = new FileSavePicker { SuggestedFileName = $"{(string.IsNullOrWhiteSpace(BuyerBox.Text) ? "Customer" : BuyerBox.Text.Trim())} - Interest Calculation Statement" };
            picker.FileTypeChoices.Add("PDF document", [".pdf"]);
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
            var file = await picker.PickSaveFileAsync();
            if (file is null) return;

            UpdatePdfProgress("Generating PDF...", 35);
            var snapshot = Snapshot();
            var calc = _calculation;
            var company = Store.Data.Company;
            var layout = SelectedPrintLayout();
            var buyer = BuyerBox.Text;
            var invoiceRefs = _isMultiMode ? _bills.Select(b => b.Number).ToList() : new List<string> { InvoiceNumberBox.Text };
            var activeId = _activeId;
            await Task.Run(() =>
            {
                var prevSt = Store.GetPreviousChargesForInvoices(buyer, invoiceRefs, activeId);
                PdfRenderer.Create(file.Path, snapshot, calc, company, true, DocumentKind.CalculationStatement, layout, prevSt.UnpaidPreviousDebitNotes);
            });
            UpdatePdfProgress("Finalising document...", 100);
            ShowStatus("Non-posting Calculation Statement PDF saved (no debit note number consumed).", InfoBarSeverity.Success);
        }
        catch (Exception error)
        {
            ShowStatus("Could not generate statement: " + error.Message, InfoBarSeverity.Error);
        }
        finally
        {
            HidePdfProgress();
            btn.Content = "Export Calculation Statement (PDF)";
            btn.IsEnabled = true;
            _isPdfOrPrintBusy = false;
        }
    }

    private async void PrintClicked(object sender, RoutedEventArgs e)
    {
        if (!PrintButton.IsEnabled || _isPdfOrPrintBusy) return;
        _isPdfOrPrintBusy = true;
        var returnToRegister = _mode == NoteMode.Issued && _issuedFromEdit;
        var resetToNew = _mode == NoteMode.Issued && !_issuedFromEdit;
        var originalLabel = _issuedFromEdit ? "Print Updated PDN" : "Print Both Copies";
        PrintButton.IsEnabled = false;
        PrintButtonText.Text = "Preparing Print...";
        var printCompleted = false;
        try
        {
            UpdatePdfProgress("Processing calculations...", 10);
            EnsureCalculatedUpToDate();
            if (_calculation is null || _activeId is null)
                throw new InvalidOperationException("Issue a valid debit note before printing.");
            var snapshot = Snapshot();
            var calc = _calculation;
            var company = Store.Data.Company;
            var layout = SelectedPrintLayout();
            var buyer = BuyerBox.Text;
            var invoiceRefs = _isMultiMode ? _bills.Select(b => b.Number).ToList() : new List<string> { InvoiceNumberBox.Text };
            var activeId = _activeId;
            var prevPr = await Task.Run(() => Store.GetPreviousChargesForInvoices(buyer, invoiceRefs, activeId));
            var progress = new Progress<(string Stage, int Percent)>(p => UpdatePdfProgress(p.Stage, p.Percent));
            await App.PrintService.PrintAsync(App.MainAppWindow, snapshot, calc, company, DocumentKind.InterestDebitNote, layout, prevPr.UnpaidPreviousDebitNotes, progress: progress);
            printCompleted = true;
        }
        catch (Exception error)
        {
            ShowStatus("Could not print: " + error.Message, InfoBarSeverity.Error);
        }
        finally
        {
            HidePdfProgress();
            PrintButtonText.Text = originalLabel;
            PrintButton.IsEnabled = true;
            _isPdfOrPrintBusy = false;
        }

        if (printCompleted)
        {
            NewNote();
            if (returnToRegister)
                App.MainAppWindow.OpenRegister();
        }
    }

    private async void PdfClicked(object sender, RoutedEventArgs e)
    {
        var btn = sender as Button;
        if (btn is { IsEnabled: false } || _isPdfOrPrintBusy) return;
        _isPdfOrPrintBusy = true;
        if (btn is not null)
        {
            btn.IsEnabled = false;
            btn.Content = "Saving PDF...";
        }
        try
        {
            UpdatePdfProgress("Processing calculations...", 10);
            EnsureCalculatedUpToDate();
            if (_calculation is null || _activeId is null)
                throw new InvalidOperationException("Issue a valid debit note before exporting PDF.");

            var picker = new FileSavePicker { SuggestedFileName = $"{BuyerBox.Text.Trim()} - DN {_activeId}" };
            picker.FileTypeChoices.Add("PDF document", [".pdf"]);
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
            var file = await picker.PickSaveFileAsync();
            if (file is null) return;

            UpdatePdfProgress("Generating PDF...", 35);
            var snapshot = Snapshot();
            var calc = _calculation;
            var company = Store.Data.Company;
            var layout = SelectedPrintLayout();
            var buyer = BuyerBox.Text;
            var invoiceRefs = _isMultiMode ? _bills.Select(b => b.Number).ToList() : new List<string> { InvoiceNumberBox.Text };
            var activeId = _activeId;
            await Task.Run(() =>
            {
                var prevPdf = Store.GetPreviousChargesForInvoices(buyer, invoiceRefs, activeId);
                PdfRenderer.Create(file.Path, snapshot, calc, company, true, DocumentKind.InterestDebitNote, layout, prevPdf.UnpaidPreviousDebitNotes);
            });
            UpdatePdfProgress("Finalising document...", 100);
            ShowStatus("Customer PDF saved.", InfoBarSeverity.Success);
        }
        catch (Exception error)
        {
            ShowStatus("Could not save PDF: " + error.Message, InfoBarSeverity.Error);
        }
        finally
        {
            HidePdfProgress();
            if (btn is not null)
            {
                btn.Content = "Save Customer PDF";
                btn.IsEnabled = true;
            }
            _isPdfOrPrintBusy = false;
        }
    }

    private async void CopySummaryClicked(object sender, RoutedEventArgs e)
    {
        Recalculate();
        if (_calculation is null)
        {
            ShowStatus("Complete valid bill and payment details first.", InfoBarSeverity.Warning);
            return;
        }
        var company = Store.Data.Company;
        var noteNo = $"{company.NormalizedPrefix}{NoteNumberBox.Text.Trim()}";
        var lines = new List<string>
        {
            $"*Interest Debit Note: {noteNo}*",
            $"Date: {NoteDateBox.Text.Trim()}",
            $"From: {company.Name}",
            $"To: {BuyerBox.Text.Trim()}",
            _isMultiMode
                ? $"Bills: {_bills.Count} sales invoices ({Format.Money(_calculation.Gross)})"
                : $"Invoice No.: {InvoiceNumberBox.Text.Trim()} ({Format.Money(_calculation.Gross)})",
            $"Interest (incl. GST): {Format.Money(_calculation.InterestIncludingGst)}",
            $"*Net Payable: {Format.Money(_calculation.NetPayable)}*"
        };

        if (company.PrintBankDetails && company.BankAccounts is { Count: > 0 })
        {
            lines.Add("");
            lines.Add("Bank Details for Payment:");
            foreach (var b in company.BankAccounts.Take(3))
                lines.Add($"• {b.BankName} | A/C: {b.AccountNumber} | IFSC: {b.IfscCode}");
        }

        var pkg = new Windows.ApplicationModel.DataTransfer.DataPackage();
        pkg.SetText(string.Join(Environment.NewLine, lines));
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(pkg);
        await UiMotion.PulseConfirmAsync(CopySummaryButton, "Copied");
    }

    private void SaveAccelerator_Invoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (SaveButton.Visibility == Visibility.Visible && SaveButton.IsEnabled)
            SaveClicked(SaveButton, new RoutedEventArgs());
    }

    private void PrintAccelerator_Invoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (PrintButton.Visibility == Visibility.Visible && PrintButton.IsEnabled)
            PrintClicked(PrintButton, new RoutedEventArgs());
    }

    private void NewAccelerator_Invoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        NewClicked(NewPdnButton, new RoutedEventArgs());
    }

    private async void OpenLedgerImport_Click(object sender, RoutedEventArgs e)
    {
        var isDark = ActualTheme == ElementTheme.Dark;
        var inputBox = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            MinHeight = 180,
            MaxHeight = 240,
            PlaceholderText = "Paste ledger rows here (Ctrl+V)..."
        };
        ScrollViewer.SetVerticalScrollBarVisibility(inputBox, ScrollBarVisibility.Auto);
        ScrollViewer.SetHorizontalScrollBarVisibility(inputBox, ScrollBarVisibility.Auto);

        var progressLabel = new TextBlock
        {
            Text = "Pasting ledger...",
            FontSize = 12,
            Foreground = App.ThemeBrush(this, "AppSecondaryTextBrush"),
            VerticalAlignment = VerticalAlignment.Center
        };
        var progressPct = new TextBlock
        {
            Text = "0%",
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        var progressHeader = new Grid();
        progressHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        progressHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(progressLabel, 0);
        Grid.SetColumn(progressPct, 1);
        progressHeader.Children.Add(progressLabel);
        progressHeader.Children.Add(progressPct);

        var progressFill = new Border
        {
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 22, 163, 74)),
            CornerRadius = new CornerRadius(3),
            Height = 6,
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 0
        };
        var progressTrack = new Border
        {
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(isDark
                ? Windows.UI.Color.FromArgb(255, 56, 56, 58)
                : Windows.UI.Color.FromArgb(255, 229, 231, 235)),
            CornerRadius = new CornerRadius(3),
            Height = 6,
            Child = progressFill
        };

        var progressPanel = new StackPanel
        {
            Spacing = 5,
            Visibility = Visibility.Collapsed
        };
        progressPanel.Children.Add(progressHeader);
        progressPanel.Children.Add(progressTrack);

        var panel = new StackPanel { Spacing = 8, MinWidth = 480 };
        panel.Children.Add(new TextBlock
        {
            Text = "Rows: Date, SL/BB, Description, Debit, Credit, Balance (optional). This will replace current invoice & payment rows.",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        });
        panel.Children.Add(inputBox);
        panel.Children.Add(progressPanel);

        var dialog = new ContentDialog
        {
            Title = "Import Ledger from Excel",
            Content = panel,
            PrimaryButtonText = "Import",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        var isPasting = false;
        var hasPasted = false;
        var isLargePreview = false;
        var programmaticUpdate = false;
        var pastedRawLedger = "";
        CancellationTokenSource? pasteCts = null;
        Microsoft.UI.Dispatching.DispatcherQueueTimer? hideTimer = null;

        void UpdateProgressBar(int pct, string label)
        {
            var clamped = Math.Clamp(pct, 0, 100);
            progressLabel.Text = label;
            progressPct.Text = $"{clamped}%";
            var trackW = progressTrack.ActualWidth > 0 ? progressTrack.ActualWidth : 460.0;
            progressFill.Width = trackW * (clamped / 100.0);
        }

        async Task RunCustomPasteAsync()
        {
            if (isPasting || hasPasted) return;
            isPasting = true;
            dialog.IsPrimaryButtonEnabled = false;
            hideTimer?.Stop();
            progressPanel.Visibility = Visibility.Visible;
            UpdateProgressBar(0, "Pasting ledger...");

            pasteCts?.Cancel();
            pasteCts = new CancellationTokenSource();
            var ct = pasteCts.Token;

            try
            {
                var dataPackage = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
                if (!dataPackage.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text))
                {
                    isPasting = false;
                    dialog.IsPrimaryButtonEnabled = true;
                    progressPanel.Visibility = Visibility.Collapsed;
                    return;
                }

                var rawText = await dataPackage.GetTextAsync().AsTask(ct);
                if (string.IsNullOrEmpty(rawText))
                {
                    isPasting = false;
                    dialog.IsPrimaryButtonEnabled = true;
                    progressPanel.Visibility = Visibility.Collapsed;
                    return;
                }

                var lastReportedPct = 0;
                var progressReporter = new Progress<(int Pct, string Label)>(u =>
                {
                    if (ct.IsCancellationRequested) return;
                    if (u.Pct != lastReportedPct || u.Pct == 100)
                    {
                        lastReportedPct = u.Pct;
                        UpdateProgressBar(u.Pct, u.Label);
                    }
                });

                var (totalLines, previewText, largeMode) = await Task.Run(() =>
                {
                    const int chunkChars = 16384;
                    var totalLen = rawText.Length;
                    var lineCount = 1;
                    var previewEndIdx = -1;
                    var prevPct = 0;

                    for (var idx = 0; idx < totalLen; idx++)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (rawText[idx] == '\n')
                        {
                            lineCount++;
                            if (lineCount == 101 && previewEndIdx < 0)
                                previewEndIdx = idx;
                        }

                        if ((idx & (chunkChars - 1)) == 0 || idx == totalLen - 1)
                        {
                            var pct = Math.Min(95, (int)((long)(idx + 1) * 95L / totalLen));
                            if (pct > prevPct)
                            {
                                prevPct = pct;
                                ((IProgress<(int, string)>)progressReporter).Report((pct, "Pasting ledger..."));
                            }
                        }
                    }

                    var useLarge = lineCount > 350 || totalLen > 24000;
                    var preview = useLarge && previewEndIdx > 0
                        ? $"{rawText[..previewEndIdx]}\r\n\r\n... [{lineCount:N0} lines ({totalLen / 1024.0:F1} KB) pasted and ready to Import. Press Ctrl+A then Backspace to clear.]"
                        : rawText;

                    return (lineCount, preview, useLarge);
                }, ct);

                ct.ThrowIfCancellationRequested();

                pastedRawLedger = rawText;
                isLargePreview = largeMode;
                hasPasted = true;

                programmaticUpdate = true;
                inputBox.IsReadOnly = largeMode;
                inputBox.Text = previewText;
                programmaticUpdate = false;

                UpdateProgressBar(100, "Ledger pasted successfully");
                isPasting = false;
                dialog.IsPrimaryButtonEnabled = true;

                hideTimer = DispatcherQueue.CreateTimer();
                hideTimer.Interval = TimeSpan.FromMilliseconds(1600);
                hideTimer.IsRepeating = false;
                hideTimer.Tick += (_, _) => progressPanel.Visibility = Visibility.Collapsed;
                hideTimer.Start();
            }
            catch (OperationCanceledException)
            {
                isPasting = false;
                hasPasted = false;
                pastedRawLedger = "";
                dialog.IsPrimaryButtonEnabled = true;
                progressPanel.Visibility = Visibility.Collapsed;
            }
            catch
            {
                isPasting = false;
                hasPasted = false;
                pastedRawLedger = "";
                dialog.IsPrimaryButtonEnabled = true;
                progressPanel.Visibility = Visibility.Collapsed;
            }
        }

        inputBox.Paste += async (_, args) =>
        {
            args.Handled = true;
            if (!isPasting && !hasPasted)
                await RunCustomPasteAsync();
        };

        inputBox.PreviewKeyDown += (_, args) =>
        {
            var ctrlDown = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control) & Windows.UI.Core.CoreVirtualKeyStates.Down) != 0;
            var shiftDown = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift) & Windows.UI.Core.CoreVirtualKeyStates.Down) != 0;
            if ((ctrlDown && args.Key == Windows.System.VirtualKey.V) || (shiftDown && args.Key == Windows.System.VirtualKey.Insert))
            {
                if (isPasting || hasPasted)
                {
                    args.Handled = true;
                }
            }
            else if (isLargePreview && (args.Key == Windows.System.VirtualKey.Back || args.Key == Windows.System.VirtualKey.Delete))
            {
                args.Handled = true;
                programmaticUpdate = true;
                inputBox.IsReadOnly = false;
                inputBox.Text = "";
                programmaticUpdate = false;
                hasPasted = false;
                isLargePreview = false;
                pastedRawLedger = "";
                hideTimer?.Stop();
                progressPanel.Visibility = Visibility.Collapsed;
            }
        };

        inputBox.TextChanged += (_, _) =>
        {
            if (programmaticUpdate) return;
            if (string.IsNullOrEmpty(inputBox.Text))
            {
                hasPasted = false;
                isLargePreview = false;
                pastedRawLedger = "";
                hideTimer?.Stop();
                progressPanel.Visibility = Visibility.Collapsed;
            }
        };

        var isImporting = false;
        var importSucceeded = false;
        var importedBillsCount = 0;
        var importedPaymentsCount = 0;
        Exception? importError = null;

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            if (isPasting || isImporting)
            {
                args.Cancel = true;
                return;
            }
            isImporting = true;
            var deferral = args.GetDeferral();
            dialog.IsPrimaryButtonEnabled = false;
            hideTimer?.Stop();
            progressPanel.Visibility = Visibility.Visible;
            UpdateProgressBar(0, "Importing ledger...");

            var ledgerInputText = (hasPasted && isLargePreview) ? pastedRawLedger : inputBox.Text;

            try
            {
                await Task.Yield();
                UpdateProgressBar(20, "Processing transactions...");
                var (parsed, billItems, payItems) = await Task.Run(() =>
                {
                    var p = LedgerParser.Parse(ledgerInputText);
                    var bList = p.Bills
                        .Select(b => new BillRowItem(b.Number, Format.Date(b.Date), b.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                        .ToList();
                    var pList = p.Payments
                        .Select(pay => new PaymentRowItem(Format.Date(pay.Date), pay.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                        .ToList();
                    return (p, bList, pList);
                });

                UpdateProgressBar(55, "Loading invoices & payments...");
                _loading = true;
                _breakdowns = [];
                BreakdownRepeater.ItemsSource = _breakdowns;
                BreakdownRepeater.Visibility = Visibility.Collapsed;

                if (!_isMultiMode && parsed.Bills.Count == 1)
                {
                    var bill = parsed.Bills[0];
                    AmountBox.Text = bill.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    BillDateBox.Text = Format.Date(bill.Date);
                    InvoiceNumberBox.Text = bill.Number;
                    _bills = [];
                }
                else
                {
                    if (!_isMultiMode && parsed.Bills.Count > 1)
                    {
                        _isMultiMode = true;
                        UpdateSegmentedVisuals();
                    }
                    _bills = new ObservableCollection<BillRowItem>(billItems);
                }

                _billsExpanded = false;
                _paymentsExpanded = false;
                _breakdownExpanded = false;
                _payments = new ObservableCollection<PaymentRowItem>(payItems);
                SyncRepeaterVisibilities();

                UpdateProgressBar(80, "Calculating interest...");
                await Task.Yield();

                _loading = false;
                Recalculate();

                importedBillsCount = parsed.Bills.Count;
                importedPaymentsCount = parsed.Payments.Count;
                importSucceeded = true;
                UpdateProgressBar(100, "Import completed");
            }
            catch (Exception ex)
            {
                _loading = false;
                importError = ex;
            }
            finally
            {
                deferral.Complete();
            }
        };

        dialog.Closed += (_, _) =>
        {
            pasteCts?.Cancel();
            hideTimer?.Stop();
        };

        if (await App.MainAppWindow.ShowModalDialogAsync(dialog) != ContentDialogResult.Primary) return;

        if (importSucceeded)
        {
            ShowStatus($"Imported {importedBillsCount} bills and {importedPaymentsCount} payments.", InfoBarSeverity.Success);
        }
        else if (importError is not null)
        {
            ShowStatus("Import failed: " + importError.Message, InfoBarSeverity.Error);
        }
    }

    private void SingleModeClicked(object sender, RoutedEventArgs e) => SetMode(false);
    private void MultiModeClicked(object sender, RoutedEventArgs e) => SetMode(true);

    private void SetMode(bool multi)
    {
        if (_isMultiMode == multi) return;
        _isMultiMode = multi;
        UpdateSegmentedVisuals();
        // Clear obsolete validation when switching calculation modes or leaving the page
        FieldValidation.ClearAll(AmountBox, BillDateBox, RateBox, GraceBox, AsOfBox, BuyerBox, BuyerCityBox, InvoiceNumberBox, NoteDateBox, NoteNumberBox);
        StatusInfoBar.IsOpen = false;
        StatusInfoBar.Visibility = Visibility.Collapsed;
        _lastStatusMsg = "";
        App.MainAppWindow?.ClearToasts();
        ApplyModeVisibility();
        if (_isMultiMode && _bills.Count == 0)
            AddBill();
        Recalculate();
    }

    private void AddPaymentClicked(object sender, RoutedEventArgs e)
    {
        if (_payments.Count >= PreviewRowCap) _paymentsExpanded = true;
        AddPayment();
    }

    private void OpenLayoutDesignerClicked(object sender, RoutedEventArgs e)
    {
        var startA5 = SelectedPrintLayout() != PrintLayoutMode.A4Portrait;
        var win = new PrintLayoutDesignerWindow(Store, Snapshot(), _calculation, startA5);
        win.Activate();
    }
    private void AddInvoiceClicked(object sender, RoutedEventArgs e)
    {
        if (_bills.Count >= PreviewRowCap) _billsExpanded = true;
        AddBill();
    }
    private void PostSaveSecondaryActionClicked(object sender, RoutedEventArgs e)
    {
        var goRegister = _mode == NoteMode.Issued && _issuedFromEdit;
        NewNote();
        if (goRegister)
            App.MainAppWindow.OpenRegister();
    }

    private async void NewClicked(object sender, RoutedEventArgs e)
    {
        if (HasUnsavedEditChanges())
        {
            var dialog = new ContentDialog
            {
                Title = "Discard unsaved changes?",
                Content = "You have unsaved changes to this debit note. Discard them and start a new debit note?",
                PrimaryButtonText = "Discard & Start New",
                CloseButtonText = "Keep Editing",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot
            };
            if (await App.MainAppWindow.ShowModalDialogAsync(dialog) != ContentDialogResult.Primary)
                return;
        }
        NewNote();
    }

    private async void CancelEditClicked(object sender, RoutedEventArgs e)
    {
        if (HasUnsavedEditChanges())
        {
            var dialog = new ContentDialog
            {
                Title = "Discard unsaved changes?",
                Content = "You have unsaved changes to this debit note. Discard them and return to the Register?",
                PrimaryButtonText = "Discard Changes",
                CloseButtonText = "Keep Editing",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot
            };
            if (await App.MainAppWindow.ShowModalDialogAsync(dialog) != ContentDialogResult.Primary)
                return;
        }
        NewNote();
        App.MainAppWindow.OpenRegister();
    }

    private async void ClearAllClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            Title = "Clear everything?",
            Content = "This will clear all fields, bills, and payments currently entered. Any saved PDNs in your register will not be affected.",
            PrimaryButtonText = "Clear All",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (await App.MainAppWindow.ShowModalDialogAsync(dialog) == ContentDialogResult.Primary)
        {
            NewNote();
        }
    }
}
