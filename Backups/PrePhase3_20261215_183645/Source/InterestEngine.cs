namespace InterestCalculatorNative;

public static class InterestEngine
{
    private static decimal Round2(decimal n) => Math.Round(n, 2, MidpointRounding.AwayFromZero);
    private static decimal Round0(decimal n) => Math.Round(n, 0, MidpointRounding.AwayFromZero);

    public static CalculationResult Calculate(CalculationInput input) => input.MultipleBills ? Multi(input) : Single(input);

    private static void Validate(CalculationInput x)
    {
        if (x.GstPercent < 0 || x.GraceDays < 0 || x.AnnualRatePercent < 0) throw new ArgumentException("Enter valid non-negative bill details.");
        if (x.Payments.Any(p => p.Amount <= 0)) throw new ArgumentException("Enter a valid payment date and amount.");
    }

    private static CalculationResult Finish(CalculationInput x, CalculationResult r, decimal interest, decimal excess)
    {
        r.InterestBeforeGst = Round2(interest);
        var upToLastRaw = r.Rows.Where(row => row.Payment > 0).Sum(row => row.Interest);
        r.InterestUpToLastPayment = Math.Min(r.InterestBeforeGst, Round2(upToLastRaw));
        r.AdditionalInterestOnPrincipal = Math.Max(0m, Round2(r.InterestBeforeGst - r.InterestUpToLastPayment));
        r.PreviouslyChargedInterest = Math.Min(r.InterestBeforeGst, Round2(Math.Max(0m, x.PreviouslyChargedInterest)));
        var taxableInterest = Math.Max(0m, Round2(r.InterestBeforeGst - r.PreviouslyChargedInterest));

        r.TaxTreatment = x.ApplyInterestGst ? (string.IsNullOrWhiteSpace(x.TaxTreatment) || x.TaxTreatment == TaxTreatments.Auto ? TaxTreatments.CgstSgst : x.TaxTreatment) : TaxTreatments.Exempt;
        r.GstOnInterest = x.ApplyInterestGst && r.TaxTreatment != TaxTreatments.Exempt ? Round2(taxableInterest * x.GstPercent / 100m) : 0m;
        if (r.TaxTreatment == TaxTreatments.Igst && r.GstOnInterest > 0)
        {
            r.IgstRate = x.GstPercent;
            r.IgstAmount = r.GstOnInterest;
            r.CgstRate = r.SgstRate = 0m;
            r.CgstAmount = r.SgstAmount = 0m;
        }
        else if (r.TaxTreatment == TaxTreatments.CgstSgst && r.GstOnInterest > 0)
        {
            r.CgstRate = x.GstPercent / 2m;
            r.SgstRate = x.GstPercent / 2m;
            r.CgstAmount = Round2(r.GstOnInterest / 2m);
            r.SgstAmount = Round2(r.GstOnInterest - r.CgstAmount);
            r.IgstRate = r.IgstAmount = 0m;
        }
        else
        {
            r.CgstRate = r.SgstRate = r.IgstRate = 0m;
            r.CgstAmount = r.SgstAmount = r.IgstAmount = 0m;
        }

        r.InterestIncludingGst = Round0(taxableInterest + r.GstOnInterest);
        r.InterestRoundOff = Round2(r.InterestIncludingGst - taxableInterest - r.GstOnInterest);
        r.ExtraPayment = Round2(Math.Max(0, excess));
        r.InterestReceived = Math.Min(r.ExtraPayment, r.InterestIncludingGst);
        r.InterestDue = Math.Max(0, Round2(r.InterestIncludingGst - r.InterestReceived));
        r.ExcessCredit = Math.Max(0, Round2(r.ExtraPayment - r.InterestReceived));
        r.NetPayable = Round0(r.PrincipalDue + r.InterestDue);
        r.NetRoundOff = Round2(r.NetPayable - r.PrincipalDue - r.InterestDue);
        return r;
    }

    private static CalculationResult Single(CalculationInput x)
    {
        Validate(x);
        if (x.Gross < 0) throw new ArgumentException("Enter a valid bill amount.");
        var payments = x.Payments.OrderBy(p => p.Date).ToList();
        var end = x.CalculationDate ?? (payments.Count > 0 ? payments[^1].Date : DateOnly.FromDateTime(DateTime.Now));
        if (end < x.BillDate) throw new ArgumentException("Calculation date cannot predate the bill.");
        if (payments.Any(p => p.Date < x.BillDate)) throw new ArgumentException("A payment cannot predate the bill.");
        if (payments.Any(p => p.Date > end)) throw new ArgumentException("Calculation date cannot be earlier than the last payment date.");
        var due = x.BillDate.AddDays(x.GraceDays);
        var rate = x.AnnualRatePercent / 100m;
        var factor = x.ExcludeInvoiceGst ? 1m / (1m + x.GstPercent / 100m) : 1m;
        var r = new CalculationResult { Gross = x.Gross, GstPercent = x.GstPercent, GraceDays = x.GraceDays,
            AnnualRatePercent = x.AnnualRatePercent, CalculatedUpTo = end, DueDate = due,
            TotalPayments = payments.Sum(p => p.Amount) };
        var balance = x.Gross;
        var previous = x.BillDate;
        var interest = 0m;
        decimal cumulative = 0;
        foreach (var payment in payments)
        {
            var from = previous > due ? previous : due;
            var days = Math.Max(0, payment.Date.DayNumber - from.DayNumber);
            var charge = balance * factor * rate * days / 365m;
            var closing = Math.Max(0, balance - payment.Amount);
            interest += charge;
            r.Rows.Add(new BreakdownRow(days > 0 ? from : previous, payment.Date, days, balance, payment.Amount, charge, closing));
            balance = closing;
            previous = payment.Date;
            cumulative += payment.Amount;
            if (cumulative >= x.Gross && r.ClearedOn is null)
            {
                r.ClearedOn = payment.Date;
                r.TotalDays = payment.Date.DayNumber - x.BillDate.DayNumber;
                r.InterestDays = Math.Max(0, payment.Date.DayNumber - due.DayNumber);
            }
        }
        if (balance > 0)
        {
            var from = previous > due ? previous : due;
            var days = Math.Max(0, end.DayNumber - from.DayNumber);
            if (days > 0 || payments.Count == 0)
            {
                var charge = balance * factor * rate * days / 365m;
                interest += charge;
                r.Rows.Add(new BreakdownRow(days > 0 ? from : previous, end, days, balance, 0m, charge, balance));
            }
            r.TotalDays = end.DayNumber - x.BillDate.DayNumber;
            r.InterestDays = Math.Max(0, end.DayNumber - due.DayNumber);
        }
        r.PrincipalDue = balance;
        return Finish(x, r, interest, r.TotalPayments - x.Gross);
    }

    private static CalculationResult Multi(CalculationInput x)
    {
        Validate(x);
        if (x.Bills.Count == 0 || x.Bills.Any(b => b.Amount <= 0 || string.IsNullOrWhiteSpace(b.Number))) throw new ArgumentException("Complete all invoice rows.");
        var payments = x.Payments.OrderBy(p => p.Date).ToList();
        var bills = x.Bills.OrderBy(b => b.Date).Select(b => new BillResult { Number = b.Number, Date = b.Date,
            Due = b.Date.AddDays(x.GraceDays), LastPayment = b.Date, Amount = b.Amount, PrincipalDue = b.Amount }).ToList();
        var end = x.CalculationDate ?? (payments.Count > 0 ? payments[^1].Date : DateOnly.FromDateTime(DateTime.Now));
        if (end < bills[0].Date || bills.Any(b => b.Date > end)) throw new ArgumentException("Calculation date cannot predate any bill.");
        if (payments.Count > 0 && (payments[0].Date < bills[0].Date || payments[^1].Date > end)) throw new ArgumentException("Check invoice and payment dates.");
        var r = new CalculationResult { Bills = bills, CalculatedUpTo = end, DueDate = bills[0].Due,
            Gross = bills.Sum(b => b.Amount), TotalPayments = payments.Sum(p => p.Amount), GstPercent = x.GstPercent,
            GraceDays = x.GraceDays, AnnualRatePercent = x.AnnualRatePercent };
        var factor = x.ExcludeInvoiceGst ? 1m / (1m + x.GstPercent / 100m) : 1m;
        var rate = x.AnnualRatePercent / 100m;
        var extra = 0m;
        foreach (var payment in payments)
        {
            var left = payment.Amount;
            foreach (var bill in bills)
            {
                if (bill.Date > payment.Date || bill.PrincipalDue <= 0) continue;
                var from = bill.LastPayment > bill.Due ? bill.LastPayment : bill.Due;
                var days = Math.Max(0, payment.Date.DayNumber - from.DayNumber);
                var charge = bill.PrincipalDue * factor * rate * days / 365m;
                var applied = Math.Min(left, bill.PrincipalDue);
                var opening = bill.PrincipalDue;
                bill.Interest += charge;
                bill.PrincipalDue = Round2(bill.PrincipalDue - applied);
                bill.LastPayment = payment.Date;
                r.Rows.Add(new BreakdownRow(from, payment.Date, days, opening, applied, charge, bill.PrincipalDue, bill.Number));
                left = Round2(left - applied);
                if (left <= 0) break;
            }
            if (left > 0 && bills.Any(b => b.Date > payment.Date)) throw new ArgumentException("Advance payments require manual allocation.");
            extra += left;
        }
        foreach (var bill in bills)
        {
            if (bill.PrincipalDue <= 0) continue;
            var from = bill.LastPayment > bill.Due ? bill.LastPayment : bill.Due;
            var days = Math.Max(0, end.DayNumber - from.DayNumber);
            if (days > 0 || payments.Count == 0)
            {
                var charge = bill.PrincipalDue * factor * rate * days / 365m;
                bill.Interest += charge;
                r.Rows.Add(new BreakdownRow(from, end, days, bill.PrincipalDue, 0m, charge, bill.PrincipalDue, bill.Number));
            }
            bill.LastPayment = end;
        }
        r.PrincipalDue = bills.Sum(b => b.PrincipalDue);
        r.InterestDays = r.Rows.Sum(row => row.Days);
        return Finish(x, r, bills.Sum(b => b.Interest), extra);
    }
}
