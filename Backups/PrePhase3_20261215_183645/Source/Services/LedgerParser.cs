using System.Text.RegularExpressions;

namespace InterestCalculatorNative;

public static class LedgerParser
{
    public sealed record ParsedLedger(List<BillInput> Bills, List<PaymentInput> Payments);

    public static ParsedLedger Parse(string rawText)
    {
        var bills = new List<BillInput>();
        var payments = new List<PaymentInput>();
        var lines = rawText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

        for (var i = 0; i < lines.Length; i++)
        {
            var cells = lines[i].Split('\t').Select(c => c.Trim()).ToArray();
            if (cells.Length < 5 || string.IsNullOrEmpty(cells[0]) || cells[0].Equals("Date", StringComparison.OrdinalIgnoreCase))
                continue;

            var dateText = cells[0].Replace('/', '-');
            var ledgerDate = Format.ParseDate(dateText);
            var type = cells[1].ToUpperInvariant();
            var tail = cells.Skip(3).ToList();
            if (tail.Count >= 4 && tail[0] == "")
                tail.RemoveAt(0);

            static decimal ParseAmount(string? value) =>
                Format.ParseMoney((value ?? "").Replace(",", "").Replace("₹", "").Trim(), "ledger amount");

            if (type == "SL")
            {
                var number = Regex.Replace(cells[2], @"^Sales Bill\s*[-:]?\s*", "", RegexOptions.IgnoreCase).Trim();
                var amount = ParseAmount(tail.ElementAtOrDefault(0));
                if (number.Length == 0 || amount <= 0)
                    throw new ArgumentException($"Invalid bill on row {i + 1}.");
                bills.Add(new BillInput(number, ledgerDate, amount));
            }
            else if (type == "BB")
            {
                var amount = ParseAmount(tail.ElementAtOrDefault(1));
                if (amount <= 0)
                    throw new ArgumentException($"Invalid credit on row {i + 1}.");
                payments.Add(new PaymentInput(ledgerDate, amount));
            }
            else if (type == "BC")
            {
                var creditText = tail.ElementAtOrDefault(1) ?? "";
                var debitText = tail.ElementAtOrDefault(0) ?? "";
                if (!string.IsNullOrWhiteSpace(creditText))
                {
                    var creditAmt = ParseAmount(creditText);
                    if (creditAmt <= 0)
                        throw new ArgumentException($"Invalid credit on row {i + 1}.");
                    payments.Add(new PaymentInput(ledgerDate, creditAmt));
                }
                else if (!string.IsNullOrWhiteSpace(debitText))
                {
                    // Debit BC rows (e.g. "Interest Receivable") are interest postings, not sales bills or payments.
                    var debitAmt = ParseAmount(debitText);
                    if (debitAmt <= 0)
                        throw new ArgumentException($"Invalid debit on row {i + 1}.");
                }
                else
                {
                    throw new ArgumentException($"Invalid BC entry on row {i + 1}.");
                }
            }
            else
            {
                throw new ArgumentException($"Unsupported transaction on row {i + 1}: {type}.");
            }
        }

        if (bills.Count == 0 || payments.Count == 0)
            throw new ArgumentException("Import requires both sales bills (SL) and bank receipts (BB).");

        return new ParsedLedger(bills, payments);
    }
}
