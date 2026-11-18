using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using ClassFinance.Models;
using ClassFinance.Services;

namespace ClassFinance.Views.Dialogs
{
    public partial class TarikKasDialog : UserControl
    {
        private readonly Bendahara _bendahara;
        private readonly int _kelasId;
        private readonly MainWindow _mainWindow;
        private readonly Action _onSaved;
        private string _photoPath;

        public TarikKasDialog(Bendahara bendahara, int kelasId, MainWindow mainWindow, Action onSaved)
        {
            InitializeComponent();
            _bendahara = bendahara;
            _kelasId = kelasId;
            _mainWindow = mainWindow;
            _onSaved = onSaved;
            DatePickerInput.SelectedDate = DateTime.Now;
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

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            var description = DescriptionBox.Text.Trim();

            if (string.IsNullOrWhiteSpace(description) ||
                !decimal.TryParse(AmountBox.Text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var amount) ||
                amount <= 0)
            {
                ErrorText.Text = "Isi keterangan dan jumlah yang valid (angka > 0).";
                ErrorText.Visibility = Visibility.Visible;
                return;
            }

            var saldoSekarang = DataStore.Instance.KelasList.First(k => k.Id == _kelasId).HitungSaldo();

            if (amount > saldoSekarang)
            {
                decimal kurangAmount = amount - saldoSekarang;
                ErrorText.Text = $"Uang kas tidak cukup, kurang Rp {kurangAmount:N0}";
                ErrorText.Visibility = Visibility.Visible;
                return;
            }

            var pickedDate = (DatePickerInput.SelectedDate ?? DateTime.Now).Date;
            var dateValue = pickedDate + DateTime.Now.TimeOfDay;
            var method = PaymentMethodCombo.SelectedItem is ComboBoxItem methodItem &&
                         Enum.TryParse(methodItem.Tag?.ToString(), true, out MetodeTransaksi parsedMethod)
                ? parsedMethod
                : MetodeTransaksi.Tunai;

            try
            {
                var transaction = await _bendahara.TambahPengeluaranAsync(_kelasId, description, amount, dateValue, method);
                await TransactionPhotoHelper.AttachAfterSaveAsync(_mainWindow, transaction, _photoPath);
            }
            catch (Exception exception)
            {
                ErrorText.Text = exception.Message;
                ErrorText.Visibility = Visibility.Visible;
                return;
            }

            _onSaved?.Invoke();
            _mainWindow.CloseModal();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            _mainWindow.CloseModal();
        }
    }
}
