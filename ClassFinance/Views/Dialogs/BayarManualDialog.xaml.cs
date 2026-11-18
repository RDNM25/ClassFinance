using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using ClassFinance.Models;
using ClassFinance.Services;

namespace ClassFinance.Views.Dialogs
{
    public partial class BayarManualDialog : UserControl
    {
        private static readonly CultureInfo IdId = CultureInfo.GetCultureInfo("id-ID");
        private readonly Bendahara _bendahara;
        private readonly Siswa _siswa;
        private readonly TagihanSiswa _tagihan;
        private readonly MainWindow _mainWindow;
        private readonly Action _onSaved;
        private string _photoPath;

        public BayarManualDialog(Bendahara bendahara, Siswa siswa, TagihanSiswa tagihan, MainWindow mainWindow, Action onSaved)
        {
            InitializeComponent();
            _bendahara = bendahara;
            _siswa = siswa;
            _tagihan = tagihan;
            _mainWindow = mainWindow;
            _onSaved = onSaved;

            SiswaNameText.Text = $"Siswa: {_siswa.Name}";
            var bill = DataStore.Instance.TagihanList.FirstOrDefault(item => item.Id == _tagihan.TagihanId);
            if (bill?.PeriodStart is DateTime periodStart && bill.PeriodEnd is DateTime periodEnd)
            {
                var weekNumber = JadwalTagihanMingguanService.GetWeekNumber(bill);
                var dateRange = $"{periodStart.ToString("dd MMM", IdId)}–{periodEnd.ToString("dd MMM yyyy", IdId)}";
                PaymentTargetText.Text = $"Dialokasikan ke: Minggu ke-{weekNumber} ({dateRange})";
            }
            else if (bill?.IsIuranKhusus == true)
            {
                PaymentTargetText.Text = $"Dialokasikan ke: Iuran · {bill.Name}";
            }
            else
            {
                PaymentTargetText.Visibility = Visibility.Collapsed;
            }
            AmountDueText.Text = $"Sisa Tagihan: Rp {_tagihan.AmountDue:N0}";
            DatePickerInput.SelectedDate = DateTime.Now;
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (!decimal.TryParse(AmountBox.Text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
            {
                ErrorText.Text = "Masukkan nominal yang valid (> 0).";
                ErrorText.Visibility = Visibility.Visible;
                return;
            }

            var pickedDate = (DatePickerInput.SelectedDate ?? DateTime.Now).Date;
            var paymentDate = pickedDate + DateTime.Now.TimeOfDay;
            var method = SelectedPaymentMethod();

            if (amount > _tagihan.AmountDue)
            {
                _mainWindow.CloseModal();
                var overpaymentDialog = new OpsiKelebihanBayarDialog(
                    _bendahara, _siswa, _tagihan, amount, paymentDate, method, _mainWindow, _onSaved, _photoPath);
                _mainWindow.ShowModal(overpaymentDialog);
            }
            else
            {
                Transaksi transaction;
                try
                {
                    transaction = await _bendahara.CatatPembayaranAsync(_tagihan.Id, amount, method, date: paymentDate);
                }
                catch (Exception exception)
                {
                    ErrorText.Text = exception.Message;
                    ErrorText.Visibility = Visibility.Visible;
                    return;
                }
                await TransactionPhotoHelper.AttachAfterSaveAsync(_mainWindow, transaction, _photoPath);
                _onSaved?.Invoke();
                _mainWindow.CloseModal();
            }
        }

        private void ChoosePhoto_Click(object sender, RoutedEventArgs e)
        {
            var selectedPath = TransactionPhotoHelper.SelectPhoto(_mainWindow);
            if (string.IsNullOrWhiteSpace(selectedPath)) return;
            _photoPath = selectedPath;
            PhotoFileNameText.Text = System.IO.Path.GetFileName(selectedPath);
            RemovePhotoButton.Visibility = Visibility.Visible;
        }

        private void RemovePhoto_Click(object sender, RoutedEventArgs e)
        {
            _photoPath = null;
            PhotoFileNameText.Text = string.Empty;
            RemovePhotoButton.Visibility = Visibility.Collapsed;
        }

        private MetodeTransaksi SelectedPaymentMethod() =>
            PaymentMethodCombo.SelectedItem is ComboBoxItem item &&
            Enum.TryParse(item.Tag?.ToString(), true, out MetodeTransaksi method)
                ? method
                : MetodeTransaksi.Tunai;

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            _mainWindow.CloseModal();
        }
    }
}
