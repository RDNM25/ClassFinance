using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ClassFinance.Models;
using ClassFinance.Converters;
using ClassFinance.Services;
using ClassFinance.Views.Dialogs;

namespace ClassFinance.Views
{
    public class TransaksiDisplayItem
    {
        private static readonly CultureInfo IdId = CultureInfo.GetCultureInfo("id-ID");

        public Transaksi Transaksi { get; set; }
        public string TagihanName { get; set; }
        public string DateText => Transaksi.Date.ToString("dd MMM yyyy", IdId);
        public string TimeText => Transaksi.Date.ToString("HH:mm", IdId);
        public string DescriptionOverride { get; set; }
        public string DescriptionText => !string.IsNullOrWhiteSpace(DescriptionOverride)
            ? DescriptionOverride
            : string.IsNullOrWhiteSpace(Transaksi.Description) ? "Transaksi" : Transaksi.Description;
        public string PaymentMethodText => Transaksi.Metode.ToDisplayLabel();
        public string TypeLabel => Transaksi.Type == JenisTransaksi.Masuk ? "Pemasukan" : "Pengeluaran";
        public bool CanMarkRefundPaid { get; set; }
        public bool CanEditAmount { get; set; }
        public bool CanDelete { get; set; }
        public bool CanShowActions => CanEditAmount || CanDelete;
        public string RefundStatus => Transaksi != null && Transaksi.IsRefund
            ? (Transaksi.IsPendingRefund ? "Proses" : "Lunas")
            : string.Empty;
    }

    public class TagihanPaymentDisplayItem
    {
        private static readonly CultureInfo IdId = CultureInfo.GetCultureInfo("id-ID");

        public Tagihan Tagihan { get; set; }
        public bool HasPaid { get; set; }
        public bool IsLunas { get; set; }
        public decimal AmountPaid { get; set; }
        public decimal AmountDue { get; set; }
        public StatusTagihan Status { get; set; }
        public string AmountPaidDisplay => AmountPaid > 0 ? $"Rp {AmountPaid:N0}" : string.Empty;
        public string CreatedDateText => Tagihan.CreatedDate.ToString("dd MMM yyyy", IdId);
        public string PeriodText => Tagihan.IsWeeklyOccurrence
            ? $"Minggu {Tagihan.PeriodStart.Value.ToString("dd MMM yyyy", IdId)}"
            : "Iuran satu kali";
        public string CategoryText => Tagihan.IsWeeklyOccurrence ? "Tagihan mingguan" : "Iuran khusus";
    }

    public partial class RiwayatTransaksiPage : UserControl
    {
        private readonly User _currentUser;
        private readonly MainWindow _mainWindow;
        private readonly int _kelasId;
        private readonly string _nis;
        private readonly int? _siswaId;
        private bool _dataStoreSubscribed;
        private ContextMenu _openTransactionMenu;
        private Button _pendingTransactionMenuToggle;

        public RiwayatTransaksiPage(User currentUser, MainWindow mainWindow, string nis = null)
        {
            InitializeComponent();
            _currentUser = currentUser;
            _mainWindow = mainWindow;
            _nis = nis;
            _kelasId = currentUser switch
            {
                Siswa s => s.KelasId,
                WaliKelas w => w.KelasId,
                Admin admin => admin.SelectedClassId ?? 0,
                _ => DataStore.Instance.KelasList.First().Id
            };
            _siswaId = string.IsNullOrWhiteSpace(nis) ? null : FindSiswaByNis(nis)?.Id;
            ((HasTransactionDateConverter)FindResource("TransactionDateHighlight")).KelasId = _kelasId;
            Loaded += RiwayatTransaksiPage_Loaded;
            Unloaded += RiwayatTransaksiPage_Unloaded;

            if (!string.IsNullOrEmpty(nis))
            {
                var siswa = FindSiswaByNis(nis);
                TitleText.Text = siswa != null
                    ? $"Status Tagihan — {siswa.Name}"
                    : "Status Tagihan";
                TransactionFilterBar.Visibility = Visibility.Collapsed;
                FilterCombo.Visibility = Visibility.Collapsed;
                DateFilterPanel.Visibility = Visibility.Collapsed;
                TambahButton.Visibility = Visibility.Collapsed;
                SummaryRow.Visibility = Visibility.Collapsed;
                PaymentMethodSummaryPanel.Visibility = Visibility.Collapsed;
            }
            else
            {
                var className = DataStore.Instance.KelasList.FirstOrDefault(item => item.Id == _kelasId)?.Name;
                if (currentUser is Admin && !string.IsNullOrWhiteSpace(className))
                    TitleText.Text = $"Riwayat Transaksi · {className}";
                TambahButton.Visibility = currentUser is Bendahara ? Visibility.Visible : Visibility.Collapsed;
                FilterCombo.SelectionChanged += FilterCombo_SelectionChanged;
                MethodFilterCombo.SelectionChanged += MethodFilterCombo_SelectionChanged;
                SearchTextBox.TextChanged += SearchTextBox_TextChanged;
            }

            Refresh();
        }

        private void Refresh()
        {
            var siswa = _siswaId.HasValue
                ? DataStore.Instance.Users.OfType<Siswa>().FirstOrDefault(item => item.Id == _siswaId.Value)
                : FindSiswaByNis(_nis);

            if (siswa != null)
            {
                if (!string.IsNullOrWhiteSpace(_nis))
                    TitleText.Text = $"Status Tagihan — {siswa.Name}";
                RefreshTagihanStatus(siswa);
                _mainWindow.MarkPageDataCurrent(this);
                return;
            }

            RefreshTransaksi();
            _mainWindow.MarkPageDataCurrent(this);
        }

        private void RiwayatTransaksiPage_Loaded(object sender, RoutedEventArgs e)
        {
            if (_dataStoreSubscribed)
                return;

            DataStore.Instance.DataChanged += DataStore_DataChanged;
            _dataStoreSubscribed = true;
        }

        public void RefreshForNavigation() => Refresh();

        private void RiwayatTransaksiPage_Unloaded(object sender, RoutedEventArgs e)
        {
            if (!_dataStoreSubscribed)
                return;

            DataStore.Instance.DataChanged -= DataStore_DataChanged;
            _dataStoreSubscribed = false;
        }

        private void DataStore_DataChanged(object sender, EventArgs e)
        {
            if (!IsLoaded)
                return;

            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    Refresh();
                    _mainWindow.MarkPageDataCurrent(this);
                }));
                return;
            }

            Refresh();
            _mainWindow.MarkPageDataCurrent(this);
        }

        private void RefreshTransaksi()
        {
            var store = DataStore.Instance;
            var all = store.KelasList.First(k => k.Id == _kelasId).GetRiwayatTransaksi();

            var dateFiltered = all.Where(t =>
                (!DateFilterPicker.SelectedDate.HasValue || t.Date.Date == DateFilterPicker.SelectedDate.Value.Date)).ToList();

            var incomeByMethod = dateFiltered
                .Where(transaction => transaction.Type == JenisTransaksi.Masuk && transaction.AffectsKas)
                .GroupBy(transaction => transaction.Metode)
                .ToDictionary(group => group.Key, group => group.Sum(transaction => transaction.Amount));
            decimal TotalFor(MetodeTransaksi method) => incomeByMethod.TryGetValue(method, out var total) ? total : 0;
            CashMethodTotalText.Text = $"Rp {TotalFor(MetodeTransaksi.Tunai).ToString("N0", CultureInfo.GetCultureInfo("id-ID"))}";
            QrisMethodTotalText.Text = $"Rp {TotalFor(MetodeTransaksi.Qris).ToString("N0", CultureInfo.GetCultureInfo("id-ID"))}";
            TransferMethodTotalText.Text = $"Rp {TotalFor(MetodeTransaksi.Tf).ToString("N0", CultureInfo.GetCultureInfo("id-ID"))}";

            IEnumerable<Transaksi> typeFiltered = FilterCombo.SelectedIndex switch
            {
                1 => dateFiltered.Where(t => t.Type == JenisTransaksi.Masuk).ToList(),
                2 => dateFiltered.Where(t => t.Type == JenisTransaksi.Keluar).ToList(),
                _ => dateFiltered
            };

            IEnumerable<Transaksi> methodFiltered = MethodFilterCombo.SelectedIndex switch
            {
                1 => typeFiltered.Where(t => t.Metode == MetodeTransaksi.Tunai),
                2 => typeFiltered.Where(t => t.Metode == MetodeTransaksi.Qris),
                3 => typeFiltered.Where(t => t.Metode == MetodeTransaksi.Tf),
                _ => typeFiltered
            };

            var studentsById = store.Users.OfType<Siswa>().ToDictionary(student => student.Id);
            var studentIdsByBillEntry = store.TagihanSiswaList
                .GroupBy(entry => entry.Id)
                .ToDictionary(group => group.Key, group => group.First().SiswaId);
            var searchText = SearchTextBox.Text?.Trim();
            if (!string.IsNullOrEmpty(searchText))
            {
                var idId = CultureInfo.GetCultureInfo("id-ID");
                var invariant = CultureInfo.InvariantCulture;
                methodFiltered = methodFiltered.Where(transaction =>
                {
                    int? studentId = transaction.SiswaId;
                    if (!studentId.HasValue && transaction.TagihanSiswaId.HasValue &&
                        studentIdsByBillEntry.TryGetValue(transaction.TagihanSiswaId.Value, out var linkedStudentId))
                        studentId = linkedStudentId;

                    var studentText = studentId.HasValue && studentsById.TryGetValue(studentId.Value, out var student)
                        ? $"{student.Name} {student.Nis}"
                        : string.Empty;
                    var searchableText = string.Join(" ",
                        transaction.Description,
                        transaction.Type == JenisTransaksi.Masuk ? "Kas masuk pemasukan" : "Kas keluar pengeluaran",
                        transaction.Metode.ToDisplayLabel(),
                        $"Rp {transaction.Amount.ToString("N0", idId)}",
                        transaction.Amount.ToString("0.##", invariant),
                        studentText);
                    return searchableText.IndexOf(searchText, StringComparison.CurrentCultureIgnoreCase) >= 0;
                });
            }

            var filtered = methodFiltered.ToList();

            var totalEarned = filtered.Where(t => t.Type == JenisTransaksi.Masuk && t.AffectsKas).Sum(t => t.Amount);
            var totalSpent = filtered.Where(t => t.Type == JenisTransaksi.Keluar && t.AffectsKas).Sum(t => t.Amount);
            var earnedCount = filtered.Count(t => t.Type == JenisTransaksi.Masuk && t.AffectsKas);
            var spentCount = filtered.Count(t => t.Type == JenisTransaksi.Keluar && t.AffectsKas);
            var currentKas = all.Where(t => t.AffectsKas)
                .Sum(t => t.Type == JenisTransaksi.Masuk ? t.Amount : -t.Amount);

            var paymentFacts = store.TransaksiList
                .Where(transaction => transaction.TagihanSiswaId.HasValue)
                .GroupBy(transaction => transaction.TagihanSiswaId.Value)
                .ToDictionary(group => group.Key, group => new
                {
                    HasRefund = group.Any(transaction => transaction.IsRefund),
                    TotalPaid = group.Where(transaction => transaction.Type == JenisTransaksi.Masuk)
                        .Sum(transaction => transaction.Amount)
                });
            var billAmountsByEntry = store.TagihanSiswaList
                .Join(store.TagihanList, entry => entry.TagihanId, bill => bill.Id,
                    (entry, bill) => new { entry.Id, bill.Amount })
                .ToDictionary(item => item.Id, item => item.Amount);
            bool canManage = _currentUser is Bendahara;

            bool CanEditAmount(Transaksi transaction)
            {
                if (!canManage || transaction.IsRefund || transaction.Type != JenisTransaksi.Masuk)
                    return false;
                if (!transaction.TagihanSiswaId.HasValue)
                    return true;
                return paymentFacts.TryGetValue(transaction.TagihanSiswaId.Value, out var facts) &&
                    billAmountsByEntry.TryGetValue(transaction.TagihanSiswaId.Value, out var billAmount) &&
                    !facts.HasRefund && facts.TotalPaid <= billAmount;
            }

            bool CanDelete(Transaksi transaction)
            {
                if (!canManage)
                    return false;
                if (transaction.Type != JenisTransaksi.Masuk || !transaction.TagihanSiswaId.HasValue)
                    return true;
                return paymentFacts.TryGetValue(transaction.TagihanSiswaId.Value, out var facts) &&
                    billAmountsByEntry.TryGetValue(transaction.TagihanSiswaId.Value, out var billAmount) &&
                    !facts.HasRefund && facts.TotalPaid <= billAmount;
            }

            TotalKasText.Text = $"Rp {currentKas:N0}";
            TotalEarnedText.Text = $"Rp {totalEarned:N0}";
            TotalSpentText.Text = $"Rp {totalSpent:N0}";
            TotalEarnedCaptionText.Text = $"{earnedCount} transaksi dalam filter";
            TotalSpentCaptionText.Text = $"{spentCount} transaksi dalam filter";

            var savingsDescriptions = PaymentAccounting.BuildSavingsDescriptionOverrides(store.TransaksiList);
            TransaksiItems.ItemsSource = filtered.Select(t => new TransaksiDisplayItem
            {
                Transaksi = t,
                TagihanName = null,
                DescriptionOverride = savingsDescriptions.TryGetValue(t.Id, out var description) ? description : null,
                CanMarkRefundPaid = _currentUser is Bendahara && t.IsPendingRefund,
                CanEditAmount = CanEditAmount(t),
                CanDelete = CanDelete(t)
            }).ToList();
            TransactionListHeader.Visibility = Visibility.Visible;
            TransactionHeaderSeparator.Visibility = Visibility.Visible;
            TagihanPaymentHeader.Visibility = Visibility.Collapsed;
            TagihanPaymentHeaderSeparator.Visibility = Visibility.Collapsed;
            TransaksiItems.Visibility = Visibility.Visible;
            TagihanPaymentItems.Visibility = Visibility.Collapsed;
            StudentBillTotals.Visibility = Visibility.Collapsed;

            EmptyText.Text = "Belum ada transaksi.";
            EmptyText.Visibility = filtered.Any() ? Visibility.Collapsed : Visibility.Visible;
            _mainWindow.MarkPageDataCurrent(this);
        }

        private void RefreshTagihanStatus(Siswa siswa)
        {
            var tagihanList = DataStore.Instance.TagihanSiswaList
                .Where(entry => entry.SiswaId == siswa.Id)
                .Join(
                    DataStore.Instance.TagihanList.Where(tagihan => tagihan.KelasId == _kelasId &&
                        (tagihan.IsWeeklyOccurrence || tagihan.IsIuranKhusus)),
                    entry => entry.TagihanId,
                    tagihan => tagihan.Id,
                    (entry, tagihan) => new { Entry = entry, Tagihan = tagihan })
                .OrderByDescending(item => item.Tagihan.PeriodStart ?? item.Tagihan.CreatedDate)
                .ThenByDescending(item => item.Tagihan.Id)
                .Select(item =>
                {
                    return new TagihanPaymentDisplayItem
                    {
                        Tagihan = item.Tagihan,
                        HasPaid = item.Entry.JumlahDibayar > 0,
                        IsLunas = item.Entry.Status == StatusTagihan.Lunas,
                        AmountPaid = item.Entry.JumlahDibayar,
                        AmountDue = item.Entry.AmountDue,
                        Status = item.Entry.Status
                    };
                })
                .ToList();

            TagihanPaymentItems.ItemsSource = tagihanList;
            TagihanPaymentItems.Visibility = Visibility.Visible;
            TransactionListHeader.Visibility = Visibility.Collapsed;
            TransactionHeaderSeparator.Visibility = Visibility.Collapsed;
            TagihanPaymentHeader.Visibility = tagihanList.Any() ? Visibility.Visible : Visibility.Collapsed;
            TagihanPaymentHeaderSeparator.Visibility = tagihanList.Any() ? Visibility.Visible : Visibility.Collapsed;
            TransaksiItems.Visibility = Visibility.Collapsed;

            var totalOwed = tagihanList.Sum(x => x.AmountDue);
            TotalOwedText.Text = $"Rp {totalOwed:N0}";
            TotalPaidText.Text = $"Rp {tagihanList.Sum(x => x.AmountPaid):N0}";
            StudentBillTotals.Visibility = Visibility.Visible;

            EmptyText.Text = "Belum ada tagihan.";
            EmptyText.Visibility = tagihanList.Any() ? Visibility.Collapsed : Visibility.Visible;
            _mainWindow.MarkPageDataCurrent(this);
        }

        private Siswa FindSiswaByNis(string nis) =>
            string.IsNullOrEmpty(nis)
                ? null
                : DataStore.Instance.Users.OfType<Siswa>()
                    .FirstOrDefault(s => s.KelasId == _kelasId && s.Nis == nis);

        private void FilterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => Refresh();

        private void MethodFilterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshTransaksi();

        private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshTransaksi();

        private void DateFilter_Changed(object sender, SelectionChangedEventArgs e) => RefreshTransaksi();

        private void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var sheets = new List<ExcelExportSheet>();
                if (_siswaId.HasValue && TagihanPaymentItems.Visibility == Visibility.Visible)
                {
                    var billRows = (TagihanPaymentItems.ItemsSource as IEnumerable<TagihanPaymentDisplayItem> ?? Enumerable.Empty<TagihanPaymentDisplayItem>())
                        .Select(item => ExcelExportService.Row(
                            item.Tagihan.Name,
                            item.CategoryText,
                            item.PeriodText,
                            item.Status switch
                            {
                                StatusTagihan.Lunas => "Lunas",
                                StatusTagihan.Sebagian => "Sebagian",
                                StatusTagihan.Proses => "Proses",
                                _ => "Belum bayar"
                            },
                            item.AmountPaid,
                            item.AmountDue,
                            item.Tagihan.CreatedDate))
                        .ToList();
                    sheets.Add(new ExcelExportSheet("Status Tagihan",
                        new[] { "Tagihan", "Jenis", "Periode", "Status", "Total dibayar", "Sisa", "Tanggal dibuat" }, billRows));
                }
                else
                {
                    var store = DataStore.Instance;
                    var entriesById = store.TagihanSiswaList.ToDictionary(entry => entry.Id);
                    var studentsById = store.Users.OfType<Siswa>().ToDictionary(student => student.Id);
                    var billsById = store.TagihanList.ToDictionary(bill => bill.Id);
                    var transactions = store.TransaksiList
                        .Where(transaction => transaction.KelasId == _kelasId)
                        .OrderByDescending(transaction => transaction.Date)
                        .ThenByDescending(transaction => transaction.Id)
                        .ToList();
                    var savingsDescriptions = PaymentAccounting.BuildSavingsDescriptionOverrides(store.TransaksiList);
                    var rows = transactions.Select(transaction =>
                    {
                        TagihanSiswa entry = transaction.TagihanSiswaId.HasValue &&
                            entriesById.TryGetValue(transaction.TagihanSiswaId.Value, out var matchedEntry)
                                ? matchedEntry
                                : null;
                        var studentId = transaction.SiswaId ?? entry?.SiswaId;
                        var studentName = studentId.HasValue && studentsById.TryGetValue(studentId.Value, out var student)
                            ? student.Name
                            : "";
                        var billName = entry != null && billsById.TryGetValue(entry.TagihanId, out var bill)
                            ? bill.Name
                            : transaction.TagihanSiswaId.HasValue ? "Tagihan tidak tersedia" : "Tidak terkait tagihan";
                        var refundStatus = !transaction.IsRefund
                            ? "—"
                            : transaction.IsPendingRefund ? "Menunggu dibayar" : "Sudah dibayar";
                        return ExcelExportService.Row(
                            transaction.Id,
                            transaction.Date,
                            transaction.Type == JenisTransaksi.Masuk ? "Pemasukan" : "Pengeluaran",
                            savingsDescriptions.TryGetValue(transaction.Id, out var savingsDescription)
                                ? savingsDescription
                                : string.IsNullOrWhiteSpace(transaction.Description) ? "Transaksi" : transaction.Description,
                            transaction.Metode.ToDisplayLabel(),
                            transaction.Amount,
                            studentName,
                            billName,
                            transaction.AffectsKas ? "Ya" : "Tidak",
                            refundStatus,
                            transaction.CreatedBy ?? "");
                    }).ToList();

                    var summaryRows = new List<IReadOnlyList<object>>
                    {
                        ExcelExportService.Row("Total transaksi kelas", transactions.Count),
                        ExcelExportService.Row("Total pemasukan", transactions
                            .Where(transaction => transaction.Type == JenisTransaksi.Masuk && transaction.AffectsKas)
                            .Sum(transaction => transaction.Amount)),
                        ExcelExportService.Row("Total pengeluaran", transactions
                            .Where(transaction => transaction.Type == JenisTransaksi.Keluar && transaction.AffectsKas)
                            .Sum(transaction => transaction.Amount))
                    };
                    sheets.Add(new ExcelExportSheet("Ringkasan", new[] { "Informasi", "Nilai" }, summaryRows));
                    sheets.Add(new ExcelExportSheet("Riwayat Transaksi",
                        new[] { "ID", "Tanggal dan waktu", "Jenis", "Keterangan", "Metode", "Nominal", "Siswa", "Tagihan", "Memengaruhi kas", "Status refund", "Dicatat oleh" }, rows));
                }

                var savedPath = ExcelExportService.SaveWorkbook(_mainWindow, "KasMate_Riwayat.xlsx", sheets);
                if (savedPath != null)
                    AppMessageBox.Show(_mainWindow, $"Data berhasil diekspor ke:\n{savedPath}", "Ekspor Excel berhasil",
                        MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception exception)
            {
                AppMessageBox.Show(_mainWindow, exception.Message, "Ekspor Excel gagal",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ClearDateFilter_Click(object sender, RoutedEventArgs e)
        {
            DateFilterPicker.SelectedDate = null;
            RefreshTransaksi();
        }

        private void TambahButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new TambahTransaksiDialog((Bendahara)_currentUser, _kelasId, _mainWindow, Refresh);
            _mainWindow.ShowModal(dialog);
        }

        private async void MarkRefundPaid_Click(object sender, RoutedEventArgs e)
        {
            if (_currentUser is Bendahara && sender is FrameworkElement element && element.Tag is Transaksi transaksi)
            {
                if (AppMessageBox.Show(_mainWindow,
                        $"Selesaikan refund sebesar Rp {transaksi.Amount:N0}?\n\nSaldo kas akan berkurang sebesar nominal ini dan status refund berubah menjadi Lunas.",
                        "Konfirmasi penyelesaian refund", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                    return;

                try
                {
                    await ((Bendahara)_currentUser).TandaiRefundDibayarAsync(transaksi.Id);
                    RefreshTransaksi();
                }
                catch (Exception exception)
                {
                    AppMessageBox.Show(_mainWindow, exception.Message, "Refund tidak dapat diselesaikan", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private bool CanEditTransactionAmount(Transaksi transaksi)
        {
            if (_currentUser is not Bendahara || transaksi.IsRefund)
                return false;

            if (transaksi.Type == JenisTransaksi.Keluar) return true;
            if (transaksi.Type != JenisTransaksi.Masuk) return false;

            if (!transaksi.TagihanSiswaId.HasValue) return true;

            var tagihanSiswaId = transaksi.TagihanSiswaId.Value;
            if (DataStore.Instance.TransaksiList.Any(t => t.IsRefund && t.TagihanSiswaId == tagihanSiswaId))
                return false;

            var entry = DataStore.Instance.TagihanSiswaList.FirstOrDefault(ts => ts.Id == tagihanSiswaId);
            var tagihan = entry == null ? null : DataStore.Instance.TagihanList.FirstOrDefault(t => t.Id == entry.TagihanId);
            return tagihan != null && DataStore.Instance.TransaksiList
                .Where(t => t.TagihanSiswaId == tagihanSiswaId && t.Type == JenisTransaksi.Masuk)
                .Sum(t => t.Amount) <= tagihan.Amount;
        }

        private bool CanDeleteTransaction(Transaksi transaksi)
        {
            if (_currentUser is not Bendahara) return false;
            if (transaksi.Type != JenisTransaksi.Masuk || !transaksi.TagihanSiswaId.HasValue) return true;

            var tagihanSiswaId = transaksi.TagihanSiswaId.Value;
            if (DataStore.Instance.TransaksiList.Any(t => t.IsRefund && t.TagihanSiswaId == tagihanSiswaId))
                return false;

            var entry = DataStore.Instance.TagihanSiswaList.FirstOrDefault(ts => ts.Id == tagihanSiswaId);
            var tagihan = entry == null ? null : DataStore.Instance.TagihanList.FirstOrDefault(t => t.Id == entry.TagihanId);
            return tagihan != null && DataStore.Instance.TransaksiList
                .Where(t => t.TagihanSiswaId == tagihanSiswaId && t.Type == JenisTransaksi.Masuk)
                .Sum(t => t.Amount) <= tagihan.Amount;
        }

        private void EditTransactionAmount_Click(object sender, RoutedEventArgs e)
        {
            if (_currentUser is Bendahara bendahara && sender is FrameworkElement element && element.Tag is Transaksi transaksi)
            {
                _mainWindow.ShowModal(new EditPembayaranDialog(bendahara, transaksi, _mainWindow, Refresh));
            }
        }

        private async void DeleteTransaction_Click(object sender, RoutedEventArgs e)
        {
            if (_currentUser is not Bendahara bendahara || sender is not FrameworkElement element || element.Tag is not Transaksi transaksi)
                return;

            var result = AppMessageBox.Show(_mainWindow,
                $"Hapus transaksi ini sebesar Rp {transaksi.Amount:N0}? Total kas akan disesuaikan.",
                "Hapus transaksi",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes) return;

            try
            {
                await bendahara.HapusTransaksiAsync(transaksi.Id);
                Refresh();
            }
            catch (Exception exception)
            {
                AppMessageBox.Show(_mainWindow, exception.Message, "Transaksi tidak dapat dihapus", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void ShowTransactionActions_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button || button.DataContext is not TransaksiDisplayItem item)
                return;

            bool togglingCurrent = ReferenceEquals(_pendingTransactionMenuToggle, button) ||
                ReferenceEquals(_openTransactionMenu?.PlacementTarget, button);
            _pendingTransactionMenuToggle = null;
            if (togglingCurrent)
            {
                if (_openTransactionMenu != null)
                    _openTransactionMenu.IsOpen = false;
                _openTransactionMenu = null;
                return;
            }

            if (_openTransactionMenu?.IsOpen == true)
                _openTransactionMenu.IsOpen = false;

            var menu = new ContextMenu
            {
                Style = (Style)FindResource("PopupActionMenu"),
                Placement = PlacementMode.Bottom
            };
            if (item.CanEditAmount)
                menu.Items.Add(CreateTransactionMenuItem("Ubah nominal", item.Transaksi, EditTransactionAmount_Click));
            if (item.CanDelete)
                menu.Items.Add(CreateTransactionMenuItem("Hapus", item.Transaksi, DeleteTransaction_Click));

            menu.PlacementTarget = button;
            menu.Closed += (_, _) =>
            {
                if (ReferenceEquals(_pendingTransactionMenuToggle, button)) return;
                if (ReferenceEquals(_openTransactionMenu, menu))
                    _openTransactionMenu = null;
            };
            _openTransactionMenu = menu;
            menu.IsOpen = menu.Items.Count > 0;
        }

        private void TransactionMenuButton_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            _pendingTransactionMenuToggle = sender is Button button &&
                ReferenceEquals(_openTransactionMenu?.PlacementTarget, button) ? button : null;
        }

        private void TransactionRow_Click(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject source && FindAncestor<ButtonBase>(source) != null)
                return;

            if (sender is FrameworkElement element && element.DataContext is TransaksiDisplayItem item)
                _mainWindow.ShowModal(new TransactionDetailsDialog(item.Transaksi, _mainWindow));
        }

        private void TransactionRow_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key is not (Key.Enter or Key.Space) || sender is not FrameworkElement element ||
                element.DataContext is not TransaksiDisplayItem item)
                return;

            _mainWindow.ShowModal(new TransactionDetailsDialog(item.Transaksi, _mainWindow));
            e.Handled = true;
        }

        private static T FindAncestor<T>(DependencyObject source) where T : DependencyObject
        {
            var current = source;
            while (current != null)
            {
                if (current is T match)
                    return match;

                current = current is Visual or System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(current)
                    : LogicalTreeHelper.GetParent(current);
            }

            return null;
        }

        private static MenuItem CreateTransactionMenuItem(string header, Transaksi transaksi, RoutedEventHandler onClick)
        {
            var item = new MenuItem { Header = header, Tag = transaksi };
            item.Click += onClick;
            return item;
        }

        private void TagihanPaymentRow_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag is Tagihan tagihan)
            {
                _mainWindow.NavigateTo(() => new TagihanPage(_currentUser, _mainWindow, tagihan.Id));
            }
        }
    }
}
