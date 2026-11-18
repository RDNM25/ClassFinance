using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClassFinance.Models;
using ClassFinance.Services;

namespace ClassFinance.Views.Dialogs
{
    public partial class TransactionDetailsDialog : UserControl
    {
        private static readonly CultureInfo IdId = CultureInfo.GetCultureInfo("id-ID");
        private readonly MainWindow _mainWindow;
        private readonly int? _paymentProofTransactionId;
        private readonly string _paymentProofFileName;
        private BitmapImage _paymentProofImage;

        public TransactionDetailsDialog(Transaksi transaction, MainWindow mainWindow)
        {
            InitializeComponent();
            _mainWindow = mainWindow;

            var store = DataStore.Instance;
            var savingsDescriptions = PaymentAccounting.BuildSavingsDescriptionOverrides(store.TransaksiList);
            var displayDescription = savingsDescriptions.TryGetValue(transaction.Id, out var savingsDescription)
                ? savingsDescription
                : transaction.Description;
            var entry = transaction.TagihanSiswaId.HasValue
                ? store.TagihanSiswaList.FirstOrDefault(item => item.Id == transaction.TagihanSiswaId.Value)
                : null;
            var studentId = transaction.SiswaId ?? entry?.SiswaId;
            var student = studentId.HasValue
                ? store.Users.OfType<Siswa>().FirstOrDefault(item => item.Id == studentId.Value)
                : null;
            var bill = entry == null
                ? null
                : store.TagihanList.FirstOrDefault(item => item.Id == entry.TagihanId);

            bool isIncome = transaction.Type == JenisTransaksi.Masuk;
            TypeText.Text = isIncome ? "Pemasukan" : "Pengeluaran";
            TypeText.Foreground = FindBrush(isIncome ? "IncomeColor" : "StatusRed");
            TypeBadge.Background = FindBrush(isIncome ? "CashFlowIncomeFill" : "WarningBadgeBackground");
            var showBillingDetails = isIncome || transaction.TagihanSiswaId.HasValue;
            BillDetailsPanel.Visibility = showBillingDetails ? Visibility.Visible : Visibility.Collapsed;
            PaymentStatusPanel.Visibility = showBillingDetails ? Visibility.Visible : Visibility.Collapsed;
            DetailsGrid.RowDefinitions[3].Height = showBillingDetails ? new GridLength(14) : new GridLength(0);
            AmountText.Text = $"{(isIncome ? "+" : "−")}Rp {transaction.Amount.ToString("N0", IdId)}";
            AmountText.Foreground = FindBrush(isIncome ? "IncomeColor" : "StatusRed");
            DateText.Text = transaction.Date.ToString("dddd, dd MMMM yyyy · HH:mm", IdId);
            MethodText.Text = transaction.Metode.ToDisplayLabel();
            StudentText.Text = student == null
                ? isIncome ? "Tidak terkait siswa" : "Penerima tidak dicatat terpisah"
                : string.IsNullOrWhiteSpace(student.Nis) ? student.Name : $"{student.Name} · NIS {student.Nis}";
            CreatedByText.Text = string.IsNullOrWhiteSpace(transaction.CreatedBy)
                ? "Tidak tersedia"
                : transaction.CreatedBy;
            DescriptionText.Text = string.IsNullOrWhiteSpace(displayDescription)
                ? "Tidak ada keterangan"
                : displayDescription;

            if (!isIncome && TryReadWithdrawalDetails(transaction.Description, out var recipient, out var purpose))
            {
                StudentText.Text = recipient;
                DescriptionText.Text = purpose;
            }

            TransactionIdText.Text = $"ID transaksi · {transaction.Id}";

            _paymentProofFileName = transaction.PaymentProofFileName ?? string.Empty;
            if (transaction.PaymentProofAvailable)
            {
                _paymentProofTransactionId = transaction.Id;
                PaymentProofPanel.Visibility = Visibility.Visible;
                PaymentProofFileNameText.Text = string.IsNullOrWhiteSpace(_paymentProofFileName)
                    ? "Bukti pembayaran terlampir"
                    : _paymentProofFileName;
                var fileType = Path.GetExtension(_paymentProofFileName).TrimStart('.').ToUpperInvariant();
                PaymentProofTypeText.Text = string.IsNullOrWhiteSpace(fileType) ? "IMG" : fileType;
                PaymentProofStatusText.Text = fileType == "PDF"
                    ? "Dokumen bukti pembayaran terlampir."
                    : "Memuat pratinjau bukti pembayaran…";
                PaymentProofFilePlaceholder.Visibility = Visibility.Visible;
                if (fileType != "PDF")
                    Loaded += TransactionDetailsDialog_Loaded;
            }

            if (bill != null)
            {
                BillText.Text = bill.Name;
                if (bill.IsWeeklyOccurrence)
                {
                    var weekNumber = JadwalTagihanMingguanService.GetWeekNumber(bill);
                    BillText.Text = $"{bill.Name} · Minggu ke-{weekNumber}";
                    if (bill.PeriodStart.HasValue && bill.PeriodEnd.HasValue)
                        BillText.Text += $"\n{FormatPeriod(bill.PeriodStart.Value, bill.PeriodEnd.Value)}";
                }

                BillText.Text += $"\nNominal tagihan · Rp {bill.Amount.ToString("N0", IdId)}";
            }
            else
            {
                BillText.Text = transaction.TagihanSiswaId.HasValue
                    ? "Data tagihan tidak tersedia"
                    : "Tidak terkait tagihan";
            }

            var paymentStatus = entry == null
                ? "—"
                : $"{GetStatusLabel(entry.Status)} · Terbayar Rp {entry.JumlahDibayar.ToString("N0", IdId)} · Sisa Rp {entry.AmountDue.ToString("N0", IdId)}";
            if (transaction.IsRefund)
            {
                var refundStatus = transaction.IsPendingRefund ? "Refund · Menunggu pembayaran" : "Refund · Selesai";
                PaymentStatusText.Text = entry == null ? refundStatus : $"{refundStatus}\n{paymentStatus}";
            }
            else
            {
                PaymentStatusText.Text = paymentStatus;
            }
        }

        private async void TransactionDetailsDialog_Loaded(object sender, RoutedEventArgs e)
        {
            Loaded -= TransactionDetailsDialog_Loaded;
            if (!_paymentProofTransactionId.HasValue) return;

            try
            {
                var bytes = await KasMateApiClient.Instance.GetTransactionPaymentProofAsync(
                    _paymentProofTransactionId.Value);
                var image = new BitmapImage();
                using (var stream = new MemoryStream(bytes))
                {
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.StreamSource = stream;
                    image.EndInit();
                    image.Freeze();
                }

                _paymentProofImage = image;
                PaymentProofThumbnailImage.Source = image;
                PaymentProofImageButton.Visibility = Visibility.Visible;
                PaymentProofFilePlaceholder.Visibility = Visibility.Collapsed;
            }
            catch (Exception exception)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"Bukti pembayaran transaksi {_paymentProofTransactionId} belum dapat dimuat: {exception.Message}");
                PaymentProofStatusText.Text = "Pratinjau bukti tidak dapat dimuat.";
            }
        }

        private void PaymentProofImageButton_Click(object sender, RoutedEventArgs e)
        {
            if (_paymentProofImage == null) return;
            ProofPreviewFileText.Text = string.IsNullOrWhiteSpace(_paymentProofFileName)
                ? "Bukti pembayaran"
                : _paymentProofFileName;
            ProofPreviewImage.Source = _paymentProofImage;
            ProofPreviewOverlay.Visibility = Visibility.Visible;
        }

        private void CloseProofPreview_Click(object sender, RoutedEventArgs e) => CloseProofPreview();

        private void ProofPreviewOverlay_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (ReferenceEquals(e.OriginalSource, ProofPreviewOverlay))
                CloseProofPreview();
        }

        private void CloseProofPreview()
        {
            ProofPreviewOverlay.Visibility = Visibility.Collapsed;
            ProofPreviewImage.Source = null;
        }

        private static Brush FindBrush(string key) =>
            Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;

        private static string GetStatusLabel(StatusTagihan status) => status switch
        {
            StatusTagihan.Lunas => "Lunas",
            StatusTagihan.Sebagian => "Sebagian",
            StatusTagihan.Proses => "Proses",
            _ => "Belum bayar"
        };

        private static bool TryReadWithdrawalDetails(string description, out string recipient, out string purpose)
        {
            recipient = null;
            purpose = null;
            const string purposeSeparator = " | Keperluan: ";
            if (string.IsNullOrWhiteSpace(description))
                return false;

            const string partyPrefix = "Pihak terlibat: ";
            const string legacyPartyPrefix = "Pihak terkait: ";
            var matchedPrefix = description.StartsWith(partyPrefix, StringComparison.Ordinal)
                ? partyPrefix
                : description.StartsWith(legacyPartyPrefix, StringComparison.Ordinal)
                    ? legacyPartyPrefix
                    : null;
            if (matchedPrefix == null)
                return false;

            var separatorIndex = description.IndexOf(purposeSeparator, matchedPrefix.Length, StringComparison.Ordinal);
            if (separatorIndex < 0)
                return false;

            recipient = description.Substring(matchedPrefix.Length, separatorIndex - matchedPrefix.Length).Trim();
            purpose = description.Substring(separatorIndex + purposeSeparator.Length).Trim();
            return recipient.Length > 0 && purpose.Length > 0;
        }

        private static string FormatPeriod(DateTime start, DateTime end) =>
            start.Year == end.Year && start.Month == end.Month
                ? $"{start.Day}–{end.Day} {end.ToString("MMM yyyy", IdId)}"
                : $"{start.ToString("dd MMM", IdId)}–{end.ToString("dd MMM yyyy", IdId)}";

        private void Close_Click(object sender, RoutedEventArgs e) => _mainWindow.CloseModal();
    }
}
