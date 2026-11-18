using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ClassFinance.Models;

namespace ClassFinance.Services
{
    public static class PaymentAccounting
    {
        private static readonly CultureInfo IdId = CultureInfo.GetCultureInfo("id-ID");
        private const string LegacySavingsMarker = "dari simpanan Rp";

        public static decimal CashReceivedForBillEntry(TagihanSiswa entry, IEnumerable<Transaksi> transactions)
        {
            var payments = transactions
                .Where(transaction => transaction.TagihanSiswaId == entry.Id &&
                                      transaction.Type == JenisTransaksi.Masuk &&
                                      transaction.Amount > 0 && !transaction.IsRefund)
                .ToList();

            if (payments.Count == 0)
                return entry.JumlahDibayar;

            return payments
                .Where(transaction => transaction.AffectsKas && !IsSavingsApplication(transaction))
                .Sum(transaction => transaction.Amount);
        }

        public static bool IsSavingsApplication(Transaksi transaction) =>
            transaction.Description?.Contains(LegacySavingsMarker, StringComparison.OrdinalIgnoreCase) == true ||
            transaction.Description?.Contains("sisa simpanan", StringComparison.OrdinalIgnoreCase) == true;

        public static IReadOnlyDictionary<int, string> BuildSavingsDescriptionOverrides(IEnumerable<Transaksi> transactions)
        {
            var legacyEntries = transactions
                .Select(transaction => TryGetLegacySavingsEntry(transaction, out var entry) ? entry : null)
                .Where(entry => entry != null)
                .ToList();
            var descriptions = new Dictionary<int, string>();

            foreach (var batch in legacyEntries.GroupBy(entry => new
                     {
                         entry.StudentKey,
                         entry.Transaction.Date,
                         entry.Transaction.Metode,
                         entry.StartingBalance
                     }))
            {
                var remaining = batch.Key.StartingBalance;
                foreach (var entry in batch.OrderBy(item => item.Transaction.Id))
                {
                    remaining = Math.Max(0, remaining - entry.Transaction.Amount);
                    descriptions[entry.Transaction.Id] =
                        $"{entry.DescriptionPrefix} (sisa simpanan Rp {remaining.ToString("N0", IdId)})";
                }
            }

            return descriptions;
        }

        private static bool TryGetLegacySavingsEntry(Transaksi transaction, out LegacySavingsEntry entry)
        {
            entry = null;
            if (transaction == null || transaction.Type != JenisTransaksi.Masuk || transaction.IsRefund ||
                string.IsNullOrWhiteSpace(transaction.Description))
                return false;

            var markerIndex = transaction.Description.IndexOf(LegacySavingsMarker, StringComparison.OrdinalIgnoreCase);
            if (markerIndex < 0)
                return false;

            var amountStart = markerIndex + LegacySavingsMarker.Length;
            var amountText = new string(transaction.Description
                .Skip(amountStart)
                .SkipWhile(char.IsWhiteSpace)
                .TakeWhile(character => char.IsDigit(character) || character == '.' || character == ',')
                .Where(char.IsDigit)
                .ToArray());
            if (!decimal.TryParse(amountText, NumberStyles.None, CultureInfo.InvariantCulture, out var startingBalance))
                return false;

            var prefixEnd = transaction.Description.LastIndexOf(" (dari simpanan", StringComparison.OrdinalIgnoreCase);
            if (prefixEnd < 0 || prefixEnd > markerIndex)
                prefixEnd = markerIndex;
            var prefix = transaction.Description[..prefixEnd].TrimEnd();
            if (prefix.Length == 0)
                return false;

            entry = new LegacySavingsEntry(
                transaction,
                prefix,
                transaction.SiswaId?.ToString(CultureInfo.InvariantCulture) ?? prefix,
                startingBalance);
            return true;
        }

        private sealed record LegacySavingsEntry(
            Transaksi Transaction,
            string DescriptionPrefix,
            string StudentKey,
            decimal StartingBalance);
    }
}
