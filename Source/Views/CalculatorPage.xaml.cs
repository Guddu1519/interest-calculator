using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace InterestCalculatorNative;

public sealed partial class CalculatorPage : Page
{
    private sealed record PaymentEditors(TextBox Date, TextBox Amount, Grid Container);
    private sealed record BillEditors(TextBox Number, TextBox Date, TextBox Amount, Grid Container);

    private readonly List<PaymentEditors> _payments = [];
    private readonly List<BillEditors> _bills = [];
    private CalculationResult? _calculation;
    private int? _activeId;
    private string _loadedCompanyId = "";
    private bool _isMultiMode;
    private bool _loading;
    private bool _formattingDate;

    private DataStore Store => App.Store ?? throw new InvalidOperationException("DataStore is not initialized.");

    public CalculatorPage()
    {
        InitializeComponent();
        UiMotion.BindInfoBars(StatusInfoBar);

        var today = Format.Date(DateOnly.FromDateTime(DateTime.Now));
        NoteDateBox.Text = today;
        AsOfBox.Text = today;
        foreach (var box in new[]
        {
            AmountBox, GstBox, BillDateBox, GraceBox, RateBox, AsOfBox,
            BuyerBox, BuyerAddressBox, BuyerCityBox, BuyerGstBox,
            InvoiceNumberBox, NoteDateBox, RemarksBox
        })
        {
            box.TextChanged += (_, _) => Recalculate();
        }

        BillDateBox.TextChanged += FormatDateInput;
        AsOfBox.TextChanged += FormatDateInput;
        NoteDateBox.TextChanged += FormatDateInput;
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
        BuyerBox.LostFocus += (_, _) => AutoPopulateCustomer();

        AddPayment();
        UpdateNoteNumber();
        UpdateSegmentedVisuals();
        Recalculate();
    }

    private void UpdateSegmentedVisuals()
    {
        var activeBg = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AppCellBackgroundBrush"];
        var transparent = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var activeFg = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorPrimaryBrush"];
        var inactiveFg = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];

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
        else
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
        ActivePdnBadge.Text = _activeId is null ? $"New · {prefix}{num}" : $"Editing {prefix}{num}";
        var companyName = Store.Data.Company.Name?.Trim() ?? "";
        ActiveCompanyLabel.Text = companyName;
        ActiveCompanyBadge.Visibility = companyName.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        CancelEditButton.Visibility = _activeId is not null ? Visibility.Visible : Visibility.Collapsed;
        ClearAllButton.Visibility = _activeId is null ? Visibility.Visible : Visibility.Collapsed;
        NewPdnButton.Visibility = _activeId is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddPayment(string date = "", string amount = "")
    {
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var dateBox = new TextBox { Header = "Payment date", PlaceholderText = "dd-mm-yyyy", Text = date };
        var amountBox = new TextBox { Header = "Amount received (₹)", Text = amount, InputScope = new Microsoft.UI.Xaml.Input.InputScope { Names = { new Microsoft.UI.Xaml.Input.InputScopeName(Microsoft.UI.Xaml.Input.InputScopeNameValue.Number) } } };
        var remove = new Button
        {
            Content = new SymbolIcon(Symbol.Delete),
            VerticalAlignment = VerticalAlignment.Bottom,
            Padding = new Thickness(10, 7, 10, 7)
        };
        ToolTipService.SetToolTip(remove, "Remove payment");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(remove, "Remove payment");

        Grid.SetColumn(dateBox, 0);
        Grid.SetColumn(amountBox, 1);
        Grid.SetColumn(remove, 2);
        grid.Children.Add(dateBox);
        grid.Children.Add(amountBox);
        grid.Children.Add(remove);

        var row = new PaymentEditors(dateBox, amountBox, grid);
        remove.Click += (_, _) => { _payments.Remove(row); PaymentRows.Children.Remove(grid); UiMotion.SyncNonEmptyVisibility(PaymentRows); Recalculate(); };
        dateBox.TextChanged += FormatDateInput;
        amountBox.BeforeTextChanging += FilterDecimalInput;
        dateBox.TextChanged += (_, _) => Recalculate();
        amountBox.TextChanged += (_, _) => Recalculate();

        _payments.Add(row);
        PaymentRows.Children.Add(grid);
        UiMotion.SyncNonEmptyVisibility(PaymentRows);
    }

    private void AddBill(string number = "", string date = "", string amount = "")
    {
        var grid = new Grid { ColumnSpacing = 10 };
        for (var i = 0; i < 3; i++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var numberBox = new TextBox { Header = "Bill number", Text = number };
        var dateBox = new TextBox { Header = "Bill date", PlaceholderText = "dd-mm-yyyy", Text = date };
        var amountBox = new TextBox { Header = "Amount incl. GST (₹)", Text = amount };
        var remove = new Button
        {
            Content = new SymbolIcon(Symbol.Delete),
            VerticalAlignment = VerticalAlignment.Bottom,
            Padding = new Thickness(10, 7, 10, 7)
        };
        ToolTipService.SetToolTip(remove, "Remove bill");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(remove, "Remove bill");

        Grid.SetColumn(numberBox, 0);
        Grid.SetColumn(dateBox, 1);
        Grid.SetColumn(amountBox, 2);
        Grid.SetColumn(remove, 3);
        grid.Children.Add(numberBox);
        grid.Children.Add(dateBox);
        grid.Children.Add(amountBox);
        grid.Children.Add(remove);

        var row = new BillEditors(numberBox, dateBox, amountBox, grid);
        remove.Click += (_, _) => { _bills.Remove(row); InvoiceRows.Children.Remove(grid); UiMotion.SyncNonEmptyVisibility(InvoiceRows); Recalculate(); };
        numberBox.TextChanged += (_, _) => Recalculate();
        dateBox.TextChanged += FormatDateInput;
        amountBox.BeforeTextChanging += FilterDecimalInput;
        dateBox.TextChanged += (_, _) => Recalculate();
        amountBox.TextChanged += (_, _) => Recalculate();

        _bills.Add(row);
        InvoiceRows.Children.Add(grid);
        UiMotion.SyncNonEmptyVisibility(InvoiceRows);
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
            .Where(p => !string.IsNullOrWhiteSpace(p.Date.Text) || !string.IsNullOrWhiteSpace(p.Amount.Text))
            .Select(p => new PaymentInput(Format.ParseDate(p.Date.Text), Format.ParseMoney(p.Amount.Text, "payment amount")))
            .ToList();

        var bills = multi
            ? _bills.Select(b => new BillInput(b.Number.Text.Trim(), Format.ParseDate(b.Date.Text), Format.ParseMoney(b.Amount.Text, "bill amount"))).ToList()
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

        var sellerState = Store.Data.Company.StateCode.Trim();
        if (string.IsNullOrEmpty(sellerState) && Store.Data.Company.Gst.Trim().Length >= 2)
            sellerState = Store.Data.Company.Gst.Trim()[..2];

        var customer = Store.FindCustomer(BuyerBox.Text);
        var buyerState = customer?.StateCode.Trim() ?? "";
        if (string.IsNullOrEmpty(buyerState) && BuyerGstBox.Text.Trim().Length >= 2)
            buyerState = BuyerGstBox.Text.Trim()[..2];

        if (!string.IsNullOrEmpty(sellerState) && !string.IsNullOrEmpty(buyerState))
            return string.Equals(sellerState, buyerState, StringComparison.OrdinalIgnoreCase) ? TaxTreatments.CgstSgst : TaxTreatments.Igst;

        return TaxTreatments.CgstSgst;
    }

    private string _lastAutoCustomer = "";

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

        var cityParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(customer.City)) cityParts.Add(customer.City);
        if (!string.IsNullOrWhiteSpace(customer.State))
            cityParts.Add(string.IsNullOrWhiteSpace(customer.StateCode) ? customer.State : $"{customer.State} ({customer.StateCode})");
        if (!string.IsNullOrWhiteSpace(customer.PinCode)) cityParts.Add(customer.PinCode);
        if (switchedCustomer || string.IsNullOrWhiteSpace(BuyerCityBox.Text))
            BuyerCityBox.Text = string.Join(", ", cityParts);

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

    private bool HasMinimumInputsForLiveCalculation()
    {
        if (string.IsNullOrWhiteSpace(GraceBox.Text) || string.IsNullOrWhiteSpace(RateBox.Text))
            return false;

        if (_isMultiMode)
            return _bills.Any(b => !string.IsNullOrWhiteSpace(b.Number.Text) && !string.IsNullOrWhiteSpace(b.Date.Text) && !string.IsNullOrWhiteSpace(b.Amount.Text));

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
        BreakdownRows.Children.Clear();
        UiMotion.SyncNonEmptyVisibility(BreakdownRows);
    }

    private void Recalculate()
    {
        if (_loading || PaymentRows is null || SingleModeButton is null) return;
        if (!HasMinimumInputsForLiveCalculation())
        {
            ResetSummaryMetrics();
            StatusInfoBar.IsOpen = false;
            return;
        }
        try
        {
            var input = ReadInput();
            _calculation = InterestEngine.Calculate(input);
            StatusInfoBar.IsOpen = false;

            MetricAsOf.Text = Format.Date(_calculation.CalculatedUpTo);
            MetricDue.Text = input.MultipleBills ? "See each bill" : Format.Date(_calculation.DueDate);
            MetricPayments.Text = Format.Money(_calculation.TotalPayments);
            MetricPrincipal.Text = Format.Money(_calculation.PrincipalDue);
            MetricInterest.Text = Format.Money(_calculation.InterestBeforeGst);
            MetricInterestGst.Text = Format.Money(_calculation.GstOnInterest);
            MetricInterestRound.Text = Format.Money(_calculation.InterestRoundOff);
            MetricInterestTotal.Text = Format.Money(_calculation.InterestIncludingGst);
            MetricExtra.Text = Format.Money(_calculation.ExtraPayment);
            MetricReceived.Text = Format.Money(_calculation.InterestReceived);
            MetricRemaining.Text = Format.Money(_calculation.InterestDue);
            MetricCredit.Text = Format.Money(_calculation.ExcessCredit);
            MetricNetRound.Text = Format.Money(_calculation.NetRoundOff);
            MetricNet.Text = Format.Money(_calculation.NetPayable);

            RenderBreakdown(_calculation.Rows);
        }
        catch (Exception error)
        {
            ResetSummaryMetrics();
            ShowStatus(error.Message, InfoBarSeverity.Warning);
        }
    }

    private void RenderBreakdown(List<BreakdownRow> rows)
    {
        BreakdownRows.Children.Clear();
        foreach (var row in rows)
        {
            var border = new Border
            {
                Style = (Style)Application.Current.Resources["SubtleCardStyle"],
                Padding = new Thickness(12, 8, 12, 8)
            };
            var grid = new Grid { ColumnSpacing = 12 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var prefix = row.Bill.Length > 0 ? $"[{row.Bill}]  " : "";
            var period = new TextBlock
            {
                Text = $"{prefix}{Format.Date(row.From)} → {Format.Date(row.To)}  ({row.Days} days)",
                VerticalAlignment = VerticalAlignment.Center
            };
            var flow = new TextBlock
            {
                Text = $"{Format.Money(row.Opening)} − {Format.Money(row.Payment)} → {Format.Money(row.Closing)}",
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
            };
            var interest = new TextBlock
            {
                Text = $"Int: {Format.Money(row.Interest)}",
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };

            Grid.SetColumn(period, 0);
            Grid.SetColumn(flow, 1);
            Grid.SetColumn(interest, 2);
            grid.Children.Add(period);
            grid.Children.Add(flow);
            grid.Children.Add(interest);
            border.Child = grid;
            BreakdownRows.Children.Add(border);
        }
        UiMotion.SyncNonEmptyVisibility(BreakdownRows);
    }

    private void ShowStatus(string message, InfoBarSeverity severity)
    {
        var wasOpen = StatusInfoBar.IsOpen;
        StatusInfoBar.Message = message;
        StatusInfoBar.Severity = severity;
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
            ["buyerCityState"] = BuyerCityBox.Text,
            ["buyerGST"] = BuyerGstBox.Text,
            ["invoice"] = InvoiceNumberBox.Text,
            ["noteNo"] = $"{Store.ActiveProfile.Company.NormalizedPrefix}{(string.IsNullOrWhiteSpace(NoteNumberBox.Text) ? (_activeId ?? Store.NextAvailableNumber()).ToString() : NoteNumberBox.Text.Trim())}",
            ["noteDate"] = NoteDateBox.Text,
            ["remarks"] = RemarksBox.Text
        };
        return new NoteSnapshot
        {
            Fields = fields,
            Bills = _bills.Select(b => new List<string> { b.Number.Text, b.Date.Text, b.Amount.Text }).ToList(),
            Payments = _payments.Select(p => new List<string> { p.Date.Text, p.Amount.Text }).ToList()
        };
    }

    private void RestoreSnapshot(NoteSnapshot snapshot)
    {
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
        BuyerCityBox.Text = f.GetValueOrDefault("buyerCityState", "");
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

        PaymentRows.Children.Clear();
        _payments.Clear();
        UiMotion.SyncNonEmptyVisibility(PaymentRows);
        InvoiceRows.Children.Clear();
        _bills.Clear();
        UiMotion.SyncNonEmptyVisibility(InvoiceRows);

        foreach (var bill in snapshot.Bills)
            AddBill(bill.ElementAtOrDefault(0) ?? "", bill.ElementAtOrDefault(1) ?? "", bill.ElementAtOrDefault(2) ?? "");
        foreach (var payment in snapshot.Payments)
            AddPayment(payment.ElementAtOrDefault(0) ?? "", payment.ElementAtOrDefault(1) ?? "");
        if (_payments.Count == 0)
            AddPayment();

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
            // Compact 3x2 grid for 01 Bill & Interest Parameters without empty gaps
            Grid.SetRow(GstBox, 0); Grid.SetColumn(GstBox, 0);
            Grid.SetRow(GraceBox, 0); Grid.SetColumn(GraceBox, 1);
            Grid.SetRow(RateBox, 0); Grid.SetColumn(RateBox, 2);
            Grid.SetRow(BasisBox, 1); Grid.SetColumn(BasisBox, 0);
            Grid.SetRow(TaxBox, 1); Grid.SetColumn(TaxBox, 1);
            Grid.SetRow(AsOfBox, 1); Grid.SetColumn(AsOfBox, 2);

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

            Grid.SetRow(NoteNumberField, 1); Grid.SetColumn(NoteNumberField, 2);
            Grid.SetRow(NoteDateBox, 2); Grid.SetColumn(NoteDateBox, 0);
            Grid.SetRow(RemarksBox, 2); Grid.SetColumn(RemarksBox, 1); Grid.SetColumnSpan(RemarksBox, 2);
        }

        PaymentsStepLabel.Text = isMulti ? "03" : "02";
        PartyStepLabel.Text = isMulti ? "04" : "03";
        BreakdownStepLabel.Text = isMulti ? "05" : "04";
    }

    public void LoadNote(int id)
    {
        var note = Store.Data.Register.Notes.FirstOrDefault(n => n.Id == id);
        if (note is null) return;
        _activeId = id;
        RestoreSnapshot(note.Data);
        UpdateNoteNumber(preserveCustom: true);
        SaveButton.Content = "Update Debit Note";
        SaveButton.IsEnabled = true;
        SaveButton.Visibility = Visibility.Visible;
        PrintButton.Visibility = PostSaveSecondaryRow.Visibility = Visibility.Visible;
        ShowStatus($"Loaded {note.Number} for editing.", InfoBarSeverity.Informational);
    }

    private void NewNote()
    {
        _activeId = null;
        RestoreSnapshot(new NoteSnapshot
        {
            Fields = new Dictionary<string, string>
            {
                ["gst"] = "5",
                ["noteDate"] = Format.Date(DateOnly.FromDateTime(DateTime.Now)),
                ["asOf"] = Format.Date(DateOnly.FromDateTime(DateTime.Now))
            }
        });
        UpdateNoteNumber();
        SaveButton.Content = "Issue Debit Note";
        SaveButton.IsEnabled = true;
        SaveButton.Visibility = Visibility.Visible;
        PrintButton.Visibility = PostSaveSecondaryRow.Visibility = Visibility.Collapsed;
        StatusInfoBar.IsOpen = false;
        InputScroll.ChangeView(null, 0, null);
    }

    private async void SaveClicked(object sender, RoutedEventArgs e)
    {
        var isUpdate = _activeId is not null;
        SaveButton.IsEnabled = false;
        SaveButton.Content = isUpdate ? "Updating Debit Note..." : "Issuing Debit Note...";
        try
        {
            Recalculate();
            if (_calculation is null)
                throw new InvalidOperationException("Complete valid bill and payment details first.");
            if (string.IsNullOrWhiteSpace(BuyerBox.Text) || string.IsNullOrWhiteSpace(NoteDateBox.Text) ||
                (!_isMultiMode && string.IsNullOrWhiteSpace(InvoiceNumberBox.Text)))
                throw new InvalidOperationException("Complete buyer name, debit note date, and invoice reference.");

            var issueDate = Format.ParseDate(NoteDateBox.Text);
            var company = Store.Data.Company;
            if (string.IsNullOrWhiteSpace(company.Name))
                throw new InvalidOperationException("Complete registered Company Name in Settings before issuing a formal Debit Note.");
            if (string.IsNullOrWhiteSpace(BuyerAddressBox.Text) || string.IsNullOrWhiteSpace(BuyerCityBox.Text))
                throw new InvalidOperationException("Enter Customer Billing Address and City/State/PIN before issuing a formal Debit Note (or export a Calculation Statement instead).");

            var customer = Store.FindCustomer(BuyerBox.Text);
            var isUnregistered = string.Equals(customer?.RegistrationStatus, "Unregistered", StringComparison.OrdinalIgnoreCase);
            if (!isUnregistered && _calculation.GstOnInterest > 0m && string.IsNullOrWhiteSpace(BuyerGstBox.Text))
                throw new InvalidOperationException("Enter Customer GSTIN (or mark customer Unregistered in Customer Master) before issuing a taxable Debit Note.");

            var fy = Format.FinancialYear(issueDate);
            if (string.IsNullOrWhiteSpace(NoteNumberBox.Text))
                NoteNumberBox.Text = (_activeId ?? Store.NextAvailableNumber(fy)).ToString();
            if (!int.TryParse(NoteNumberBox.Text.Trim(), out var desiredId) || desiredId <= 0)
                throw new InvalidOperationException("Enter a valid numeric debit note number (1, 2, 3...).");
            var note = Store.SaveNote(_activeId, Snapshot(), _calculation.InterestIncludingGst, desiredId, _calculation);
            _activeId = note.Id;
            UpdateNoteNumber(preserveCustom: true);
            ShowStatus(isUpdate ? $"{note.Number} updated." : $"{note.Number} issued.", InfoBarSeverity.Success);
            await UiMotion.PulseConfirmAsync(SaveButton, isUpdate ? $"{note.Number} Updated" : $"{note.Number} Issued");
            SaveButton.Content = "Update Debit Note";
            SaveButton.IsEnabled = true;
            SaveButton.Visibility = Visibility.Collapsed;
            PrintButton.Visibility = PostSaveSecondaryRow.Visibility = Visibility.Visible;
        }
        catch (Exception error)
        {
            SaveButton.Content = _activeId is not null ? "Update Debit Note" : "Issue Debit Note";
            SaveButton.IsEnabled = true;
            ShowStatus("Not saved: " + error.Message, InfoBarSeverity.Error);
        }
    }

    private async void StatementClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || !btn.IsEnabled) return;
        btn.IsEnabled = false;
        btn.Content = "Generating Statement...";
        try
        {
            Recalculate();
            if (_calculation is null)
                throw new InvalidOperationException("Complete valid invoice and calculation details first.");

            var picker = new FileSavePicker { SuggestedFileName = $"{(string.IsNullOrWhiteSpace(BuyerBox.Text) ? "Customer" : BuyerBox.Text.Trim())} - Interest Calculation Statement" };
            picker.FileTypeChoices.Add("PDF document", [".pdf"]);
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
            var file = await picker.PickSaveFileAsync();
            if (file is null) return;

            var snapshot = Snapshot();
            var calc = _calculation;
            var company = Store.Data.Company;
            var layout = SelectedPrintLayout();
            var invoiceRefs = _isMultiMode ? _bills.Select(b => b.Number.Text) : [InvoiceNumberBox.Text];
            var prevSt = Store.GetPreviousChargesForInvoices(BuyerBox.Text, invoiceRefs, _activeId);
            await Task.Run(() => PdfRenderer.Create(file.Path, snapshot, calc, company, true, DocumentKind.CalculationStatement, layout, prevSt.UnpaidPreviousDebitNotes));
            ShowStatus("Non-posting Calculation Statement PDF saved (no debit note number consumed).", InfoBarSeverity.Success);
        }
        catch (Exception error)
        {
            ShowStatus("Could not generate statement: " + error.Message, InfoBarSeverity.Error);
        }
        finally
        {
            btn.Content = "Export Calculation Statement (PDF)";
            btn.IsEnabled = true;
        }
    }

    private async void PrintClicked(object sender, RoutedEventArgs e)
    {
        if (!PrintButton.IsEnabled) return;
        PrintButton.IsEnabled = false;
        PrintButton.Content = "Preparing Print...";
        try
        {
            Recalculate();
            if (_calculation is null || _activeId is null)
                throw new InvalidOperationException("Issue a valid debit note before printing.");
            var invoiceRefs = _isMultiMode ? _bills.Select(b => b.Number.Text) : [InvoiceNumberBox.Text];
            var prevPr = Store.GetPreviousChargesForInvoices(BuyerBox.Text, invoiceRefs, _activeId);
            await App.PrintService.PrintAsync(App.MainAppWindow, Snapshot(), _calculation, Store.Data.Company, DocumentKind.InterestDebitNote, SelectedPrintLayout(), prevPr.UnpaidPreviousDebitNotes);
        }
        catch (Exception error)
        {
            ShowStatus("Could not print: " + error.Message, InfoBarSeverity.Error);
        }
        finally
        {
            PrintButton.Content = "Print Both Copies";
            PrintButton.IsEnabled = true;
        }
    }

    private async void PdfClicked(object sender, RoutedEventArgs e)
    {
        var btn = sender as Button;
        if (btn is { IsEnabled: false }) return;
        if (btn is not null)
        {
            btn.IsEnabled = false;
            btn.Content = "Saving PDF...";
        }
        try
        {
            Recalculate();
            if (_calculation is null || _activeId is null)
                throw new InvalidOperationException("Issue a valid debit note before exporting PDF.");

            var picker = new FileSavePicker { SuggestedFileName = $"{BuyerBox.Text.Trim()} - DN {_activeId}" };
            picker.FileTypeChoices.Add("PDF document", [".pdf"]);
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
            var file = await picker.PickSaveFileAsync();
            if (file is null) return;

            var snapshot = Snapshot();
            var calc = _calculation;
            var company = Store.Data.Company;
            var layout = SelectedPrintLayout();
            var invoiceRefs = _isMultiMode ? _bills.Select(b => b.Number.Text) : [InvoiceNumberBox.Text];
            var prevPdf = Store.GetPreviousChargesForInvoices(BuyerBox.Text, invoiceRefs, _activeId);
            await Task.Run(() => PdfRenderer.Create(file.Path, snapshot, calc, company, true, DocumentKind.InterestDebitNote, layout, prevPdf.UnpaidPreviousDebitNotes));
            ShowStatus("Customer PDF saved.", InfoBarSeverity.Success);
        }
        catch (Exception error)
        {
            ShowStatus("Could not save PDF: " + error.Message, InfoBarSeverity.Error);
        }
        finally
        {
            if (btn is not null)
            {
                btn.Content = "Save Customer PDF";
                btn.IsEnabled = true;
            }
        }
    }

    private async void CopySummaryClicked(object sender, RoutedEventArgs e)
    {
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
        NewNote();
    }

    private async void OpenLedgerImport_Click(object sender, RoutedEventArgs e)
    {
        var inputBox = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 180,
            PlaceholderText = "Paste tab-separated rows from Excel: Date, SL/BB, Description, Debit, Credit, Balance"
        };

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock
        {
            Text = "Rows: Date, SL/BB, Description, Debit, Credit, Balance (optional). This will replace current invoice & payment rows.",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        });
        panel.Children.Add(inputBox);

        var dialog = new ContentDialog
        {
            Title = "Import Ledger from Excel",
            Content = panel,
            PrimaryButtonText = "Import",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await App.MainAppWindow.ShowModalDialogAsync(dialog) != ContentDialogResult.Primary) return;

        try
        {
            var parsed = LedgerParser.Parse(inputBox.Text);
            _loading = true;
            InvoiceRows.Children.Clear();
            _bills.Clear();
            PaymentRows.Children.Clear();
            _payments.Clear();

            if (!_isMultiMode && parsed.Bills.Count == 1)
            {
                var bill = parsed.Bills[0];
                AmountBox.Text = bill.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture);
                BillDateBox.Text = Format.Date(bill.Date);
                InvoiceNumberBox.Text = bill.Number;
            }
            else
            {
                if (!_isMultiMode && parsed.Bills.Count > 1)
                {
                    _isMultiMode = true;
                    UpdateSegmentedVisuals();
                }
                foreach (var bill in parsed.Bills)
                    AddBill(bill.Number, Format.Date(bill.Date), bill.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            foreach (var payment in parsed.Payments)
                AddPayment(Format.Date(payment.Date), payment.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));

            UiMotion.SyncNonEmptyVisibility(InvoiceRows);
            UiMotion.SyncNonEmptyVisibility(PaymentRows);

            _loading = false;
            Recalculate();
            ShowStatus($"Imported {parsed.Bills.Count} bills and {parsed.Payments.Count} payments.", InfoBarSeverity.Success);
        }
        catch (Exception error)
        {
            _loading = false;
            ShowStatus("Import failed: " + error.Message, InfoBarSeverity.Error);
        }
    }

    private void SingleModeClicked(object sender, RoutedEventArgs e) => SetMode(false);
    private void MultiModeClicked(object sender, RoutedEventArgs e) => SetMode(true);

    private void SetMode(bool multi)
    {
        if (_isMultiMode == multi) return;
        _isMultiMode = multi;
        UpdateSegmentedVisuals();
        ApplyModeVisibility();
        if (_isMultiMode && _bills.Count == 0)
            AddBill();
        Recalculate();
    }

    private void AddPaymentClicked(object sender, RoutedEventArgs e) => AddPayment();

    private void OpenLayoutDesignerClicked(object sender, RoutedEventArgs e)
    {
        var startA5 = SelectedPrintLayout() != PrintLayoutMode.A4Portrait;
        var win = new PrintLayoutDesignerWindow(Store, Snapshot(), _calculation, startA5);
        win.Activate();
    }
    private void AddInvoiceClicked(object sender, RoutedEventArgs e) => AddBill();
    private void NewClicked(object sender, RoutedEventArgs e) => NewNote();

    private void CancelEditClicked(object sender, RoutedEventArgs e)
    {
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
