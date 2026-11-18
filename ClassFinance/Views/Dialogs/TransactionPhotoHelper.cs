using System;
using System.Threading.Tasks;
using System.Windows;
using ClassFinance.Models;
using ClassFinance.Services;
using Microsoft.Win32;

namespace ClassFinance.Views.Dialogs
{
    internal static class TransactionPhotoHelper
    {
        public static string SelectPhoto(Window owner)
        {
            var picker = new OpenFileDialog
            {
                Title = "Pilih foto bukti transaksi",
                Filter = "Foto (JPG, PNG, WebP)|*.jpg;*.jpeg;*.png;*.webp",
                CheckFileExists = true,
                Multiselect = false
            };
            return picker.ShowDialog(owner) == true ? picker.FileName : null;
        }

        public static async Task AttachAfterSaveAsync(Window owner, Transaksi transaction, string photoPath)
        {
            if (transaction == null || string.IsNullOrWhiteSpace(photoPath)) return;

            try
            {
                transaction.PaymentProofFileName = await KasMateApiClient.Instance.UploadTransactionProofAsync(
                    transaction.Id, photoPath);
                transaction.PaymentProofAvailable = true;
            }
            catch (Exception exception)
            {
                AppMessageBox.Show(owner,
                    $"Transaksi berhasil dicatat, tetapi foto belum terunggah.\n\n{exception.Message}",
                    "Foto bukti belum terlampir", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
