using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using ClassFinance.Models;
using ClassFinance.Services;

namespace ClassFinance.Views.Dialogs
{
    public partial class BuatIuranKhususDialog : UserControl
    {
        private readonly int _kelasId;
        private readonly MainWindow _mainWindow;
        private readonly Action _onSaved;
        private Tagihan _pendingBill;

        public BuatIuranKhususDialog(Bendahara bendahara, int kelasId, MainWindow mainWindow, Action onSaved)
        {
            ArgumentNullException.ThrowIfNull(bendahara);
            InitializeComponent();
            _kelasId = kelasId;
            _mainWindow = mainWindow;
            _onSaved = onSaved;
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (_pendingBill == null)
            {
                var name = NameBox.Text.Trim();
                if (string.IsNullOrWhiteSpace(name) ||
                    !decimal.TryParse(AmountBox.Text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
                {
                    ErrorText.Text = "Isi nama iuran dan nominal yang valid (lebih dari 0).";
                    ErrorText.Visibility = Visibility.Visible;
                    return;
                }

                _pendingBill = new Tagihan
                {
                    Id = DataStore.Instance.NextTagihanId(),
                    KelasId = _kelasId,
                    Name = name,
                    Amount = amount,
                    CreatedDate = DateTime.Now,
                    IsArchived = false
                };
                DataStore.Instance.TagihanList.Add(_pendingBill);
                _pendingBill.GenerateTagihanSiswa(DataStore.Instance);
                Notifikasi.TambahkanUntukTagihanBaru(_kelasId, _pendingBill.Id);
            }

            try
            {
                await DataStore.Instance.SaveChangesAsync();
                _onSaved?.Invoke();
                _mainWindow.CloseModal();
            }
            catch (Exception exception)
            {
                ErrorText.Text = exception.Message;
                ErrorText.Visibility = Visibility.Visible;
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => _mainWindow.CloseModal();
    }
}
