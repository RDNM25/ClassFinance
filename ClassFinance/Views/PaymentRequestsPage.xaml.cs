using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading;
using System.Threading.Tasks;
using ClassFinance.Models;
using ClassFinance.Services;
using ClassFinance.Views.Dialogs;

namespace ClassFinance.Views
{
    public partial class PaymentRequestsPage : UserControl
    {
        private readonly MainWindow _mainWindow;
        private bool _isReviewing;
        private readonly Dictionary<int, BitmapImage> _proofThumbnailCache = new();
        private readonly HashSet<int> _proofThumbnailLoads = new();
        private readonly SemaphoreSlim _proofThumbnailGate = new(4);

        public PaymentRequestsPage(User currentUser, MainWindow mainWindow)
        {
            InitializeComponent();
            _mainWindow = mainWindow;
            Loaded += Page_Loaded;
            Unloaded += Page_Unloaded;
            RefreshForNavigation();
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            DataStore.Instance.DataChanged += DataStore_DataChanged;
            RefreshForNavigation();
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e) =>
            DataStore.Instance.DataChanged -= DataStore_DataChanged;

        private void DataStore_DataChanged(object sender, EventArgs e)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(RefreshForNavigation));
                return;
            }
            RefreshForNavigation();
        }

        public void RefreshForNavigation()
        {
            if (PaymentRequestItems == null) return;
            var requests = DataStore.Instance.PaymentRequests
                .OrderBy(item => item.CreatedAt)
                .ToList();
            var requestsToLoad = new List<PaymentRequest>();
            foreach (var request in requests)
            {
                if (!request.ProofAvailable || request.ProofFileType is "PDF" or "WEBP") continue;
                if (_proofThumbnailCache.TryGetValue(request.Id, out var thumbnail))
                    request.ProofThumbnail = thumbnail;
                else if (_proofThumbnailLoads.Add(request.Id))
                    requestsToLoad.Add(request);
            }
            PaymentRequestItems.ItemsSource = requests;
            PendingCountText.Text = $"{requests.Count} permintaan menunggu";
            EmptyRequestsText.Visibility = requests.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (IsLoaded && requestsToLoad.Count > 0)
                _ = LoadProofThumbnailsAsync(requestsToLoad);
        }

        private async Task LoadProofThumbnailsAsync(IEnumerable<PaymentRequest> requests)
        {
            var tasks = requests.Select(LoadProofThumbnailAsync);
            await Task.WhenAll(tasks);
        }

        private async Task LoadProofThumbnailAsync(PaymentRequest request)
        {
            await _proofThumbnailGate.WaitAsync();
            try
            {
                var bytes = await KasMateApiClient.Instance.GetPaymentProofAsync(request.Id);
                var thumbnail = new BitmapImage();
                using (var stream = new MemoryStream(bytes))
                {
                    thumbnail.BeginInit();
                    thumbnail.CacheOption = BitmapCacheOption.OnLoad;
                    thumbnail.DecodePixelWidth = 300;
                    thumbnail.StreamSource = stream;
                    thumbnail.EndInit();
                    thumbnail.Freeze();
                }

                _proofThumbnailCache[request.Id] = thumbnail;
                var current = DataStore.Instance.PaymentRequests.FirstOrDefault(item => item.Id == request.Id);
                if (current != null)
                {
                    current.ProofThumbnail = thumbnail;
                    PaymentRequestItems.Items.Refresh();
                }
            }
            catch (Exception exception)
            {
                System.Diagnostics.Debug.WriteLine($"Bukti pembayaran {request.Id} belum dapat dimuat: {exception.Message}");
            }
            finally
            {
                _proofThumbnailLoads.Remove(request.Id);
                _proofThumbnailGate.Release();
            }
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            await _mainWindow.RefreshPaymentRequestsAsync(notifyNewRequests: false);
            RefreshForNavigation();
        }

        private async void ViewProofButton_Click(object sender, RoutedEventArgs e)
        {
            if (!TryGetRequest(sender, out var request)) return;
            try
            {
                var bytes = await KasMateApiClient.Instance.GetPaymentProofAsync(request.Id);
                if (request.ProofFileType == "PDF")
                {
                    var proofPath = Path.Combine(Path.GetTempPath(), $"kasmate-payment-proof-{request.Id}.pdf");
                    await File.WriteAllBytesAsync(proofPath, bytes);
                    Process.Start(new ProcessStartInfo(proofPath) { UseShellExecute = true });
                    return;
                }

                var image = new BitmapImage();
                using (var stream = new MemoryStream(bytes))
                {
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.StreamSource = stream;
                    image.EndInit();
                    image.Freeze();
                }

                ProofPreviewTitleText.Text = $"Bukti pembayaran · {request.StudentName}";
                ProofPreviewFileText.Text = request.ProofFileName;
                ProofPreviewImage.Source = image;
                ProofPreviewOverlay.Visibility = Visibility.Visible;
            }
            catch (Exception exception)
            {
                AppMessageBox.Show(_mainWindow, exception.Message, "Bukti pembayaran tidak dapat dibuka",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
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

        private async void ApproveButton_Click(object sender, RoutedEventArgs e) =>
            await ReviewAsync(sender, approve: true);

        private async void RejectButton_Click(object sender, RoutedEventArgs e) =>
            await ReviewAsync(sender, approve: false);

        private async System.Threading.Tasks.Task ReviewAsync(object sender, bool approve)
        {
            if (_isReviewing || !TryGetRequest(sender, out var request)) return;
            var message = approve
                ? $"Setujui pembayaran {request.StudentName} sebesar Rp {request.Amount:N0}? Nominal ini akan masuk ke kas dan riwayat transaksi."
                : $"Tolak permintaan pembayaran {request.StudentName} untuk '{request.BillName}'? Tagihan tetap belum lunas.";
            if (AppMessageBox.Show(_mainWindow, message, approve ? "Setujui pembayaran" : "Tolak pembayaran",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            _isReviewing = true;
            try
            {
                var note = approve
                    ? "Pembayaran disetujui."
                    : "Pembayaran ditolak. Silakan periksa metode atau bukti, lalu ajukan kembali.";
                await KasMateApiClient.Instance.ReviewPaymentRequestAsync(
                    request.Id, approve ? "approve" : "reject", note);
                await _mainWindow.ReloadAfterPaymentReviewAsync();
                AppMessageBox.Show(_mainWindow,
                    approve
                        ? "Pembayaran disetujui. Tagihan, saldo kas, dan riwayat transaksi telah diperbarui."
                        : "Permintaan ditolak. Tagihan tetap belum lunas dan siswa akan menerima pemberitahuan.",
                    approve ? "Pembayaran disetujui" : "Permintaan ditolak",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception exception)
            {
                await _mainWindow.RefreshPaymentRequestsAsync(notifyNewRequests: false);
                AppMessageBox.Show(_mainWindow, exception.Message,
                    approve ? "Pembayaran tidak dapat disetujui" : "Permintaan tidak dapat ditolak",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _isReviewing = false;
                RefreshForNavigation();
            }
        }

        private bool TryGetRequest(object sender, out PaymentRequest request)
        {
            request = null;
            if (sender is not Button button || !int.TryParse(button.Tag?.ToString(), out var id)) return false;
            request = DataStore.Instance.PaymentRequests.FirstOrDefault(item => item.Id == id);
            return request != null;
        }
    }
}
