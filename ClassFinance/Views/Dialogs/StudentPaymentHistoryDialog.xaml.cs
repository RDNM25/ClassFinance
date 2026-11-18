using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ClassFinance.Models;
using ClassFinance.Services;

namespace ClassFinance.Views.Dialogs
{
    public sealed class StudentWeekPaymentDisplay
    {
        private static readonly CultureInfo IdId = CultureInfo.GetCultureInfo("id-ID");

        public TagihanSiswa Entry { get; init; }
        public Tagihan Bill { get; init; }
        public string WeekText { get; init; }
        public string PeriodText { get; init; }
        public string StatusText { get; init; }
        public string MethodText { get; init; }
        public decimal AmountPaid { get; init; }
        public decimal AmountReceived { get; init; }
        public decimal AmountDue { get; init; }
        public string AmountText => AmountPaid > 0
            ? $"+Rp {AmountPaid.ToString("N0", IdId)}"
            : $"−Rp {AmountDue.ToString("N0", IdId)}";
        public string RemainingText => AmountDue > 0 ? $"Sisa Rp {AmountDue.ToString("N0", IdId)}" : string.Empty;
        public Brush AmountForeground => FindBrush(AmountPaid > 0 ? "IncomeColor" : "StatusRed", Brushes.Gray);
        public Brush StatusForeground => FindBrush(Entry.Status switch
        {
            StatusTagihan.Lunas => "StatusGreen",
            StatusTagihan.Proses or StatusTagihan.Sebagian => "StatusAmber",
            _ => "StatusRed"
        }, Brushes.Gray);
        public Brush StatusBackground => FindBrush(Entry.Status == StatusTagihan.Lunas ? "CashFlowIncomeFill" : "WarningBadgeBackground", Brushes.Transparent);

        private static Brush FindBrush(string key, Brush fallback) =>
            Application.Current?.TryFindResource(key) as Brush ?? fallback;
    }

    public partial class StudentPaymentHistoryDialog : UserControl
    {
        private static readonly CultureInfo IdId = CultureInfo.GetCultureInfo("id-ID");
        private readonly User _currentUser;
        private readonly MainWindow _mainWindow;
        private readonly Siswa _siswa;
        private readonly Action _onSaved;
        private List<StudentWeekPaymentDisplay> _weeklyPaymentItems = new();
        private List<StudentWeekPaymentDisplay> _iuranPaymentItems = new();
        private bool _showIuran;

        public StudentPaymentHistoryDialog(User currentUser, MainWindow mainWindow, Siswa siswa, Action onSaved = null)
        {
            InitializeComponent();
            _currentUser = currentUser;
            _mainWindow = mainWindow;
            _siswa = siswa;
            _onSaved = onSaved;

            PayButton.Visibility = currentUser is Bendahara ? Visibility.Visible : Visibility.Collapsed;
            Refresh();
        }

        private void Refresh()
        {
            var store = DataStore.Instance;
            var studentBills = store.TagihanList
                .Where(bill => bill.KelasId == _siswa.KelasId &&
                    (bill.IsWeeklyOccurrence || bill.IsIuranKhusus))
                .ToDictionary(bill => bill.Id);
            var entries = store.TagihanSiswaList
                .Where(entry => entry.SiswaId == _siswa.Id && studentBills.ContainsKey(entry.TagihanId))
                .Select(entry => new { Entry = entry, Bill = studentBills[entry.TagihanId] })
                .OrderByDescending(item => item.Bill.PeriodStart ?? item.Bill.CreatedDate)
                .ThenByDescending(item => item.Bill.Id)
                .ToList();

            StudentNameText.Text = _siswa.Name;
            AvatarText.Text = GetInitials(_siswa.Name);
            var kelas = store.KelasList.FirstOrDefault(item => item.Id == _siswa.KelasId);
            StudentDetailsText.Text = $"NIS {_siswa.Nis} · {kelas?.Name ?? "Kelas tidak tersedia"}";

            var displayItems = entries.Select(item =>
            {
                var paymentTransactions = store.TransaksiList
                    .Where(transaction => transaction.TagihanSiswaId == item.Entry.Id &&
                                          transaction.Type == JenisTransaksi.Masuk && transaction.Amount > 0 && !transaction.IsRefund)
                    .OrderByDescending(transaction => transaction.Date)
                    .ToList();
                var methods = paymentTransactions
                    .Select(transaction => transaction.Metode.ToDisplayLabel())
                    .Distinct()
                    .ToList();
                var amountReceived = PaymentAccounting.CashReceivedForBillEntry(item.Entry, paymentTransactions);
                var status = item.Entry.Status switch
                {
                    StatusTagihan.Lunas => "Lunas",
                    StatusTagihan.Proses => "Proses",
                    StatusTagihan.Sebagian => "Sebagian",
                    _ => "Belum lunas"
                };

                return new StudentWeekPaymentDisplay
                {
                    Entry = item.Entry,
                    Bill = item.Bill,
                    WeekText = item.Bill.IsWeeklyOccurrence
                        ? $"Minggu ke-{JadwalTagihanMingguanService.GetWeekNumber(item.Bill)}"
                        : item.Bill.Name,
                    PeriodText = item.Bill.IsWeeklyOccurrence
                        ? FormatPeriod(item.Bill.PeriodStart, item.Bill.PeriodEnd)
                        : $"Dibuat {item.Bill.CreatedDate.ToString("dd MMM yyyy", IdId)}",
                    StatusText = status,
                    MethodText = methods.Count > 0 ? string.Join(", ", methods) : "—",
                    AmountPaid = item.Entry.JumlahDibayar,
                    AmountReceived = amountReceived,
                    AmountDue = item.Entry.AmountDue
                };
            }).ToList();

            _weeklyPaymentItems = displayItems.Where(item => item.Bill.IsWeeklyOccurrence).ToList();
            _iuranPaymentItems = displayItems.Where(item => item.Bill.IsIuranKhusus).ToList();
            ApplyPaymentView();
        }

        private void ApplyPaymentView()
        {
            var items = _showIuran ? _iuranPaymentItems : _weeklyPaymentItems;
            PaymentHistoryItems.ItemsSource = items;
            EmptyHistoryText.Text = _showIuran
                ? "Belum ada iuran untuk siswa ini."
                : "Belum ada tagihan mingguan untuk siswa ini.";
            EmptyHistoryText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            TotalPaidText.Text = $"Rp {items.Sum(item => item.AmountReceived).ToString("N0", IdId)}";
            TotalPaidLabel.Text = "TOTAL PEMBAYARAN DITERIMA";
            PeriodColumnHeader.Text = _showIuran ? "IURAN" : "MINGGU / PERIODE";
            DateColumnHeader.Text = _showIuran ? "TANGGAL DIBUAT" : "TANGGAL";
            PayButton.Content = _showIuran ? "+  Bayar iuran" : "+  Bayar tagihan";
            WeeklyPaymentsButton.IsChecked = !_showIuran;
            IuranPaymentsButton.IsChecked = _showIuran;

            var dueItems = items
                .Where(item => item.Entry.Status != StatusTagihan.Proses && item.AmountDue > 0)
                .ToList();
            var outstanding = dueItems.Sum(item => item.AmountDue);
            var refundInProgress = items.Any(item => item.Entry.Status == StatusTagihan.Proses);
            var statusLabel = dueItems.Count > 0
                ? $"{dueItems.Count} belum lunas · Rp {outstanding.ToString("N0", IdId)}"
                : refundInProgress
                    ? "Refund diproses"
                    : items.Count > 0
                        ? _showIuran
                            ? "Semua iuran lunas"
                            : $"Lunas s/d Minggu ke-{items.Max(item => JadwalTagihanMingguanService.GetWeekNumber(item.Bill))}"
                        : _showIuran ? "Belum ada iuran" : "Belum ada tagihan mingguan";

            StatusText.Text = statusLabel;
            StatusBadge.Background = FindResource(dueItems.Count > 0 || refundInProgress ? "WarningBadgeBackground" : "CashFlowIncomeFill");
            StatusText.Foreground = FindResource(dueItems.Count > 0
                ? "StatusRed"
                : refundInProgress ? "StatusAmber" : "StatusGreen");
        }

        public void RefreshAfterWeeklyBillingUpdate() => RefreshAfterChanges();

        private void RefreshAfterChanges()
        {
            Refresh();
            _onSaved?.Invoke();
        }

        private static string FormatPeriod(DateTime? start, DateTime? end)
        {
            if (!start.HasValue || !end.HasValue)
                return "Tanggal tidak tersedia";
            if (start.Value.Year == end.Value.Year && start.Value.Month == end.Value.Month)
                return $"{start.Value.Day}–{end.Value.Day} {end.Value.ToString("MMM yyyy", IdId)}";
            return $"{start.Value.ToString("dd MMM", IdId)}–{end.Value.ToString("dd MMM yyyy", IdId)}";
        }

        private static string GetInitials(string name)
        {
            var parts = (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length switch
            {
                0 => "S",
                1 => parts[0].Substring(0, Math.Min(2, parts[0].Length)).ToUpperInvariant(),
                _ => $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[^1][0])}"
            };
        }

        private static Brush FindResource(string key) =>
            Application.Current?.TryFindResource(key) as Brush ?? Brushes.Transparent;

        private void WeeklyPaymentsButton_Click(object sender, RoutedEventArgs e)
        {
            _showIuran = false;
            ApplyPaymentView();
        }

        private void IuranPaymentsButton_Click(object sender, RoutedEventArgs e)
        {
            _showIuran = true;
            ApplyPaymentView();
        }

        private void PayButton_Click(object sender, RoutedEventArgs e)
        {
            if (_currentUser is not Bendahara bendahara)
                return;

            var store = DataStore.Instance;
            var entriesByBill = store.TagihanSiswaList
                .Where(entry => entry.SiswaId == _siswa.Id)
                .ToDictionary(entry => entry.TagihanId);

            TagihanSiswa selectedEntry;
            if (_showIuran)
            {
                selectedEntry = store.TagihanList
                    .Where(bill => bill.KelasId == _siswa.KelasId && bill.IsIuranKhusus)
                    .OrderBy(bill => bill.CreatedDate)
                    .Where(bill => entriesByBill.ContainsKey(bill.Id))
                    .Select(bill => entriesByBill[bill.Id])
                    .FirstOrDefault(entry => entry.Status != StatusTagihan.Proses && entry.AmountDue > 0);

                if (selectedEntry == null)
                {
                    ShowPaymentStatus("Tidak ada iuran yang masih perlu dibayar.");
                    return;
                }
            }
            else
            {
                var weeklyBills = store.TagihanList
                    .Where(bill => bill.KelasId == _siswa.KelasId && bill.IsWeeklyOccurrence && bill.PeriodStart.HasValue)
                    .OrderByDescending(bill => bill.PeriodStart)
                    .ToList();
                var currentWeek = JadwalTagihanMingguanService.MondayOf(DateTime.Today);
                selectedEntry = weeklyBills
                    .Where(bill => entriesByBill.ContainsKey(bill.Id) &&
                                   JadwalTagihanMingguanService.MondayOf(bill.PeriodStart.Value) < currentWeek)
                    .OrderBy(bill => bill.PeriodStart)
                    .Select(bill => entriesByBill[bill.Id])
                    .FirstOrDefault(entry => entry.Status != StatusTagihan.Proses && entry.AmountDue > 0);

                if (selectedEntry == null)
                {
                    ShowPaymentStatus("Tidak ada tagihan mingguan sebelumnya yang masih perlu dibayar.");
                    return;
                }
            }

            _mainWindow.ShowModal(new BayarManualDialog(bendahara, _siswa, selectedEntry, _mainWindow, RefreshAfterChanges));
        }

        private void ShowPaymentStatus(string message)
        {
            PaymentActionStatusText.Text = message;
            PaymentActionStatusText.Visibility = Visibility.Visible;
        }

        private void Close_Click(object sender, RoutedEventArgs e) => _mainWindow.CloseModal();
    }
}
