namespace InterestCalculatorNative;

public static class InterestEngine
{
    private static decimal Round2(decimal n) => Math.Round(n, 2, MidpointRounding.AwayFromZero);
    private static decimal Round0(decimal n) => Math.Round(n, 0, MidpointRounding.AwayFromZero);

    public static CalculationResult Calculate(CalculationInput input) => input.MultipleBills ? Multi(input) : Single(input);

    private static void Validate(CalculationInput x)
    {
        if (x.GstPercent < 0 || x.GraceDays < 0 || x.AnnualRatePercent < 0) throw new ArgumentException("Enter valid non-negative bill details.");
        if (x.Payments.Count == 0 || x.Payments.Any(p => p.Amount <= 0)) throw new ArgumentException("Enter a valid payment date and amount.");
    }

    private static CalculationResult Finish(CalculationInput x, CalculationResult r, decimal interest, decimal excess)
    {
        r.InterestBeforeGst = Round2(interest);
        r.GstOnInterest = x.ApplyInterestGst ? Round2(r.InterestBeforeGst * x.GstPercent / 100m) : 0;
        r.InterestIncludingGst = Round0(r.InterestBeforeGst + r.GstOnInterest);
        r.InterestRoundOff = Round2(r.InterestIncludingGst - r.InterestBeforeGst - r.GstOnInterest);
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
        var end = payments[^1].Date;
        if (end < x.BillDate || payments.Any(p => p.Date < x.BillDate)) throw new ArgumentException("A payment cannot predate the bill.");
        var due = x.BillDate.AddDays(x.GraceDays);
        var rate = x.AnnualRatePercent / 100m;
        var factor = x.ExcludeInvoiceGst ? 1m / (1m + x.GstPercent / 100m) : 1m;
        var r = new CalculationResult { Gross = x.Gross, GstPercent = x.GstPercent, GraceDays = x.GraceDays,
            AnnualRatePercent = x.AnnualRatePercent, CalculatedUpTo = end, DueDate = due,
            TotalPayments = payments.Sum(p => p.Amount) };
        var balance = x.Gross;
        var previous = x.BillDate;
        var interest = 0m;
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
        }
        r.PrincipalDue = balance;
        decimal cumulative = 0;
        foreach (var payment in payments)
        {
            cumulative += payment.Amount;
            if (cumulative >= x.Gross && r.ClearedOn is null)
            {
                r.ClearedOn = payment.Date;
                r.TotalDays = payment.Date.DayNumber - x.BillDate.DayNumber;
                r.InterestDays = Math.Max(0, payment.Date.DayNumber - due.DayNumber);
            }
        }
        return Finish(x, r, interest, r.TotalPayments - x.Gross);
    }

    private static CalculationResult Multi(CalculationInput x)
    {
        Validate(x);
        if (x.Bills.Count == 0 || x.Bills.Any(b => b.Amount <= 0 || string.IsNullOrWhiteSpace(b.Number))) throw new ArgumentException("Complete all invoice rows.");
        var payments = x.Payments.OrderBy(p => p.Date).ToList();
        var bills = x.Bills.OrderBy(b => b.Date).Select(b => new BillResult { Number = b.Number, Date = b.Date,
            Due = b.Date.AddDays(x.GraceDays), LastPayment = b.Date, Amount = b.Amount, PrincipalDue = b.Amount }).ToList();
        if (payments[0].Date < bills[0].Date || bills.Any(b => b.Date > payments[^1].Date)) throw new ArgumentException("Check invoice and payment dates.");
        var r = new CalculationResult { Bills = bills, CalculatedUpTo = payments[^1].Date, DueDate = bills[0].Due,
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
            }
            if (left > 0 && bills.Any(b => b.Date > payment.Date)) throw new ArgumentException("Advance payments require manual allocation.");
            extra += left;
        }
        r.PrincipalDue = bills.Sum(b => b.PrincipalDue);
        return Finish(x, r, bills.Sum(b => b.Interest), extra);
    }
}
