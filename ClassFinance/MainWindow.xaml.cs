using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ClassFinance.Models;
using ClassFinance.Services;
using ClassFinance.Views;
using ClassFinance.Views.Dialogs;
using ClassFinance.Behaviors;

namespace ClassFinance
{
    internal sealed class GridLengthAnimation : AnimationTimeline
    {
        public static readonly DependencyProperty FromProperty = DependencyProperty.Register(
            nameof(From), typeof(GridLength), typeof(GridLengthAnimation),
            new PropertyMetadata(new GridLength(0)));
        public static readonly DependencyProperty ToProperty = DependencyProperty.Register(
            nameof(To), typeof(GridLength), typeof(GridLengthAnimation),
            new PropertyMetadata(new GridLength(0)));
        public static readonly DependencyProperty EasingFunctionProperty = DependencyProperty.Register(
            nameof(EasingFunction), typeof(IEasingFunction), typeof(GridLengthAnimation));

        public GridLength From
        {
            get => (GridLength)GetValue(FromProperty);
            set => SetValue(FromProperty, value);
        }

        public GridLength To
        {
            get => (GridLength)GetValue(ToProperty);
            set => SetValue(ToProperty, value);
        }

        public IEasingFunction EasingFunction
        {
            get => (IEasingFunction)GetValue(EasingFunctionProperty);
            set => SetValue(EasingFunctionProperty, value);
        }

        public override Type TargetPropertyType => typeof(GridLength);

        protected override Freezable CreateInstanceCore() => new GridLengthAnimation();

        public override object GetCurrentValue(object defaultOriginValue, object defaultDestinationValue,
            AnimationClock animationClock)
        {
            var progress = animationClock.CurrentProgress ?? 1d;
            progress = EasingFunction?.Ease(progress) ?? progress;
            var value = From.Value + (To.Value - From.Value) * progress;
            return new GridLength(value, GridUnitType.Pixel);
        }
    }

    public sealed class TopBarNotificationDisplay
    {
        public string Title { get; init; }
        public string StudentName { get; init; }
        public string Message { get; init; }
        public string DateText { get; init; }
        public int? PaymentRequestId { get; init; }
        public Visibility ReviewButtonVisibility { get; init; } = Visibility.Collapsed;
    }

    public partial class MainWindow : Window
    {
        private UserControl _currentPage;
        private readonly Dictionary<string, UserControl> _pageCache = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _pageCacheRevisions = new(StringComparer.Ordinal);
        private User _currentUser;
        private bool _isDarkMode;
        private bool _isSidebarCollapsed;
        private bool _sidebarExpandedContentPending;
        private int _sidebarTransitionVersion;
        private bool _suppressNotificationToggle;
        private bool _suppressProfileToggle;
        private bool _suppressDateCalendarToggle;
        private readonly DispatcherTimer _weeklyBillingTimer = new() { Interval = TimeSpan.FromMinutes(1) };
        private readonly DispatcherTimer _topBarDateTimer = new();
        private DateTime? _weeklyBillsCheckedForWeek;
        private DateTime? _weeklyRemindersCheckedForWeek;
        private DateTime _lastWeeklyReminderAttemptAt = DateTime.MinValue;
        private bool _isCheckingWeeklyBills;
        private bool _isCheckingWeeklyReminders;
        private bool _isRefreshingPaymentRequests;
        private readonly HashSet<int> _knownPendingPaymentRequestIds = new();
        private readonly DispatcherTimer _paymentRequestTimer = new() { Interval = TimeSpan.FromSeconds(15) };
        private readonly DispatcherTimer _paymentToastTimer = new() { Interval = TimeSpan.FromSeconds(8) };
        private readonly Queue<PaymentRequest> _paymentToastQueue = new();
        private int? _activePaymentToastRequestId;
        private CancellationTokenSource _pageNavigationCts;
        private DateTime _pageLoadingStartedAt;
        private static readonly CultureInfo IdId = CultureInfo.GetCultureInfo("id-ID");
        private static readonly TimeSpan WeeklyReminderTime = TimeSpan.FromHours(18);
        private static readonly TimeSpan WeeklyReminderRetryInterval = TimeSpan.FromMinutes(5);

        public MainWindow()
        {
            ButtonHoverAnimationBehavior.Register();
            InitializeComponent();
            _weeklyBillingTimer.Tick += WeeklyBillingTimer_Tick;
            _paymentRequestTimer.Tick += PaymentRequestTimer_Tick;
            _paymentToastTimer.Tick += PaymentRequestToastTimer_Tick;
            _topBarDateTimer.Tick += TopBarDateTimer_Tick;
            UpdateTopBarDate();
            ScheduleNextTopBarDateRefresh();
            Deactivated += MainWindow_Deactivated;
            DateCalendarPopup.CustomPopupPlacementCallback = PlaceDateCalendarPopup;
            NotificationPopup.CustomPopupPlacementCallback = PlacePopupAlignedRight;
            ProfilePopup.CustomPopupPlacementCallback = PlaceProfilePopup;
            _isDarkMode = LoadDarkModePreference();
            ApplyTheme();
            Loaded += MainWindow_Loaded;
        }

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            Loaded -= MainWindow_Loaded;
            Closed += MainWindow_Closed;
            try
            {
                await Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                await KasMateApiClient.Instance.CheckHealthAsync();
            }
            catch (Exception exception)
            {
                StartupLoadingOverlay.Visibility = Visibility.Collapsed;
                AppMessageBox.Show(this,
                    $"Tidak dapat terhubung ke backend KasMate. Pastikan Apache dan MySQL/MariaDB XAMPP aktif, lalu periksa URL API dan migrasi database.\n\n{exception.Message}",
                    "Koneksi Database Gagal", MessageBoxButton.OK, MessageBoxImage.Error, AppMessageIcon.Database);
                Close();
                return;
            }

            DataStore.Instance.DataChanged += DataStore_DataChanged;
            StartupLoadingOverlay.Visibility = Visibility.Collapsed;
            ShowLogin();
        }

        private static string ThemePreferencePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClassFinance", "dark-mode.pref");

        private static string ProfileImagePath(int userId) => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClassFinance", "ProfileImages", $"user-{userId}.png");

        internal bool IsDarkMode => _isDarkMode;
        internal string CurrentProfileImagePath => _currentUser == null ? null : ProfileImagePath(_currentUser.Id);

        private bool LoadDarkModePreference()
        {
            try
            {
                return File.Exists(ThemePreferencePath)
                    && bool.TryParse(File.ReadAllText(ThemePreferencePath), out var enabled)
                    && enabled;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        private void SaveDarkModePreference()
        {
            try
            {
                var directory = Path.GetDirectoryName(ThemePreferencePath);
                Directory.CreateDirectory(directory);
                File.WriteAllText(ThemePreferencePath, _isDarkMode.ToString());
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private void ThemeToggleButton_Click(object sender, RoutedEventArgs e)
        {
            SetThemeMode(!_isDarkMode);
        }

        internal void SetThemeMode(bool darkMode)
        {
            _isDarkMode = darkMode;
            ApplyTheme();
            SaveDarkModePreference();
        }

        private void TopBarThemeButton_Click(object sender, RoutedEventArgs e)
        {
            ProfilePopup.IsOpen = false;
            ThemeToggleButton_Click(sender, e);
        }

        private void ApplyTheme()
        {
            var primary = Color.FromRgb(0xE3, 0x1E, 0x24);
            var primarySoft = Color.FromRgb(0xFF, 0x6B, 0x70);
            var primaryPressed = Color.FromRgb(0xB5, 0x12, 0x1B);
            var primaryDeep = Color.FromRgb(0xA9, 0x10, 0x18);
            var textAccent = _isDarkMode ? primarySoft : primary;
            var green = _isDarkMode ? Color.FromRgb(0x81, 0xC7, 0x84) : Color.FromRgb(0x16, 0x8A, 0x62);
            var amber = _isDarkMode ? Color.FromRgb(0xF5, 0xB7, 0x00) : Color.FromRgb(0xE1, 0x9A, 0x1A);
            var info = _isDarkMode ? Color.FromRgb(0x72, 0xF2, 0xFF) : Color.FromRgb(0x35, 0xD7, 0xEE);
            var background = _isDarkMode ? Color.FromRgb(0x11, 0x12, 0x16) : Color.FromRgb(0xF7, 0xF8, 0xFA);
            var surface = _isDarkMode ? Color.FromRgb(0x19, 0x1A, 0x20) : Color.FromRgb(0xFF, 0xFF, 0xFF);
            var elevatedSurface = _isDarkMode ? Color.FromRgb(0x24, 0x25, 0x2C) : Color.FromRgb(0xF0, 0xF3, 0xF7);
            var outline = _isDarkMode ? Color.FromRgb(0x34, 0x35, 0x3C) : Color.FromRgb(0xEE, 0xEE, 0xF0);
            var text = _isDarkMode ? Color.FromRgb(0xF4, 0xF4, 0xF5) : Color.FromRgb(0x17, 0x17, 0x17);
            var secondaryText = _isDarkMode ? Color.FromRgb(0xB3, 0xB3, 0xBA) : Color.FromRgb(0x85, 0x85, 0x85);
            var redTint = _isDarkMode ? Color.FromRgb(0x2A, 0x15, 0x18) : Color.FromRgb(0xFF, 0xF4, 0xF4);
            var redSurface = _isDarkMode ? Color.FromRgb(0x2A, 0x15, 0x18) : Color.FromRgb(0xFF, 0xE0, 0xE0);

            SetThemeBrush("AppBackground", background);
            SetThemeBrush("PageBackground", background);
            SetThemeBrush("SurfaceBackground", surface);
            SetThemeBrush("SubtleBackground", elevatedSurface);
            SetThemeBrush("CardBackground", surface);
            SetThemeBrush("ElevatedCardBackground", elevatedSurface);
            SetThemeColor("CardShadowColor", Color.FromRgb(0, 0, 0));
            SetThemeBrush("SidebarBackground", surface);
            SetThemeBrush("SidebarHoverBackground", elevatedSurface);
            SetThemeBrush("TextDark", text);
            SetThemeBrush("TextGray", secondaryText);
            SetThemeBrush("BorderColor", outline);
            SetThemeBrush("PrimaryRed", primary);
            SetThemeBrush("PrimaryRedDark", primaryPressed);
            SetThemeBrush("PrimaryRedSoft", primarySoft);
            SetThemeBrush("PrimaryRedDeep", primaryDeep);
            SetThemeBrush("PrimaryRedLight", redTint);
            SetThemeBrush("RedSurface", redSurface);
            SetThemeBrush("AccentText", textAccent);
            SetThemeBrush("TagihanActionForeground", textAccent);
            SetThemeBrush("StatusGreen", green);
            SetThemeBrush("StatusAmber", amber);
            SetThemeBrush("StatusInfo", info);
            SetThemeBrush("StatusRed", textAccent);
            SetThemeBrush("WarningBadgeBackground", redSurface);
            SetThemeBrush("WarningBadgeForeground", textAccent);
            SetThemeBrush("WarningBadgeBorder", textAccent);
            SetThemeBrush("IncomeColor", green);
            SetThemeBrush("ExpenseColor", textAccent);
            SetThemeBrush("ErrorColor", textAccent);
            SetThemeBrush("CashFlowPrimaryColor", green);
            SetThemeBrush("CashFlowSecondaryColor", amber);
            SetThemeBrush("CashFlowIncomeFill", _isDarkMode ? Color.FromArgb(48, 129, 199, 132) : Color.FromArgb(36, 22, 138, 98));
            SetThemeBrush("CashFlowExpenseFill", _isDarkMode ? Color.FromArgb(42, 245, 183, 0) : Color.FromArgb(36, 225, 154, 26));
            SetThemeBrush("DisabledButtonBackground", elevatedSurface);
            SetThemeBrush("DisabledButtonText", secondaryText);
            SetThemeBrush("DisabledText", secondaryText);
            SetThemeBrush("TransactionDateBackground", redSurface);
            SetThemeBrush("TransactionDateForeground", textAccent);
            SetThemeBrush("TransactionDateBorder", textAccent);
            SetThemeBrush("ActionButtonBackground", elevatedSurface);
            SetThemeBrush("ActionButtonForeground", textAccent);
            SetThemeBrush("ActionButtonBorder", outline);
            var hoverTint = _isDarkMode
                ? Color.FromArgb(18, 255, 255, 255)
                : Color.FromArgb(12, 23, 23, 23);
            SetThemeBrush("ButtonHoverBackground", hoverTint);
            SetThemeBrush("ActionButtonHoverBackground", hoverTint);
            SetThemeBrush("ActionButtonPressedBackground", redSurface);
            SetThemeBrush("CalendarNavBackground", elevatedSurface);
            SetThemeBrush("CalendarNavForeground", text);
            SetThemeBrush("CalendarNavBorder", outline);
            SetThemeBrush("CalendarNavHoverBackground", hoverTint);
            SetThemeBrush("CalendarNavHoverForeground", text);
            SetThemeBrush("CalendarNavPressedBackground", redSurface);
            SetThemeBrush("CalendarCurrentMonthBackground", redSurface);
            SetThemeBrush("CalendarCurrentMonthBorder", textAccent);
            SetThemeBrush("CalendarSelectedMonthBackground", primary);
            SetThemeBrush("CalendarSelectedMonthForeground", Color.FromRgb(255, 255, 255));
            SetThemeBrush("CalendarSelectedMonthBorder", primaryPressed);
            SetThemeBrush("CalendarNavFocusBorder", textAccent);
            SetThemeBrush("CalendarNavArrowBackground", surface);
            SetThemeBrush("CalendarNavArrowForeground", text);
            SetThemeBrush("CalendarNavArrowBorder", outline);
            SetThemeBrush("CalendarNavArrowHoverBackground", hoverTint);
            SetThemeBrush("CalendarNavArrowPressedBackground", redSurface);
            SetThemeBrush("StudentAddBackground", primary);
            SetThemeBrush("StudentAddForeground", Color.FromRgb(255, 255, 255));
            SetThemeBrush("StudentAddBorder", primary);
            SetThemeBrush("StudentAddHoverBackground", hoverTint);
            SetThemeBrush("StudentAddPressedBackground", primaryPressed);
            TopBarThemeIcon.Text = _isDarkMode ? "\uE706" : "\uE708";
            TopBarThemeText.Text = _isDarkMode ? "Mode Terang" : "Mode Gelap";
        }

        private static void SetThemeBrush(string resourceKey, Color color)
        {
            if (Application.Current.Resources[resourceKey] is SolidColorBrush brush && !brush.IsFrozen)
            {
                brush.Color = color;
                return;
            }

            Application.Current.Resources[resourceKey] = new SolidColorBrush(color);
        }

        private static void SetThemeColor(string resourceKey, Color color)
        {
            Application.Current.Resources[resourceKey] = color;
        }

        public void ShowLogin()
        {
            CancelPageNavigation();
            _pageCache.Clear();
            _pageCacheRevisions.Clear();
            _weeklyBillingTimer.Stop();
            _paymentRequestTimer.Stop();
            _paymentToastTimer.Stop();
            _paymentToastQueue.Clear();
            _activePaymentToastRequestId = null;
            PaymentRequestToast.Visibility = Visibility.Collapsed;
            _knownPendingPaymentRequestIds.Clear();
            _weeklyBillsCheckedForWeek = null;
            _weeklyRemindersCheckedForWeek = null;
            _lastWeeklyReminderAttemptAt = DateTime.MinValue;
            _sidebarTransitionVersion++;
            _sidebarExpandedContentPending = false;
            SidebarColumn.BeginAnimation(ColumnDefinition.WidthProperty, null);
            ProfileButton.BeginAnimation(FrameworkElement.WidthProperty, null);
            ResetSidebarContentOpacity();
            _isSidebarCollapsed = false;
            SidebarColumn.Width = new GridLength(0);
            SidebarBorder.Visibility = Visibility.Collapsed;
            TopBarBorder.Visibility = Visibility.Collapsed;
            NotificationPopup.IsOpen = false;
            ProfilePopup.IsOpen = false;

            _currentUser = null;
            _currentPage = new LoginPage(this);
            PresentPage(_currentPage);
        }

        public async Task ShowShellAsync(User user)
        {
            _currentUser = user;
            if (user is Admin admin)
                admin.SelectedClassId = null;

            SidebarBorder.Visibility = Visibility.Visible;
            TopBarBorder.Visibility = Visibility.Visible;
            SetSidebarCollapsed(false);
            SidebarUserText.Text = GetSidebarClassLabel(user);
            UpdateTopBar();
            BuildNav(user);

            await NavigateToPageAsync(() => new DashboardPage(user, this), typeof(DashboardPage), "dashboard");

            await EnsureCurrentWeekBillsAsync(showError: true);
            _weeklyBillingTimer.Start();
            if (user is Bendahara)
            {
                await RefreshPaymentRequestsAsync(notifyNewRequests: false);
                _paymentRequestTimer.Start();
            }
            _ = CheckEndOfWeekRemindersAsync();
        }

        private async void WeeklyBillingTimer_Tick(object sender, EventArgs e)
        {
            await EnsureCurrentWeekBillsAsync(showError: false);
            await CheckEndOfWeekRemindersAsync();
        }

        private async void PaymentRequestTimer_Tick(object sender, EventArgs e) =>
            await RefreshPaymentRequestsAsync(notifyNewRequests: true);

        public async Task RefreshPaymentRequestsAsync(bool notifyNewRequests = false)
        {
            if (_currentUser is not Bendahara || _isRefreshingPaymentRequests) return;

            _isRefreshingPaymentRequests = true;
            try
            {
                var requests = await KasMateApiClient.Instance.GetPendingPaymentRequestsAsync();
                var incomingIds = requests.Select(request => request.Id).ToHashSet();
                var newRequests = requests
                    .Where(request => !_knownPendingPaymentRequestIds.Contains(request.Id))
                    .ToList();
                _knownPendingPaymentRequestIds.IntersectWith(incomingIds);
                _knownPendingPaymentRequestIds.UnionWith(incomingIds);
                DataStore.Instance.UpdatePaymentRequests(requests);

                if (notifyNewRequests && newRequests.Count > 0)
                {
                    RefreshTopBarNotifications();
                    QueuePaymentRequestToasts(newRequests);
                }
            }
            catch (Exception exception)
            {
                System.Diagnostics.Debug.WriteLine($"Permintaan pembayaran belum dapat diperbarui: {exception}");
            }
            finally
            {
                _isRefreshingPaymentRequests = false;
            }
        }

        private void QueuePaymentRequestToasts(IEnumerable<PaymentRequest> requests)
        {
            foreach (var request in requests)
                _paymentToastQueue.Enqueue(request);
            ShowNextPaymentRequestToast();
        }

        private void ShowNextPaymentRequestToast()
        {
            if (PaymentRequestToast.Visibility == Visibility.Visible || _paymentToastQueue.Count == 0)
                return;

            var request = _paymentToastQueue.Dequeue();
            if (!DataStore.Instance.PaymentRequests.Any(item => item.Id == request.Id))
            {
                ShowNextPaymentRequestToast();
                return;
            }

            _activePaymentToastRequestId = request.Id;
            PaymentToastStudentText.Text = string.IsNullOrWhiteSpace(request.ClassName)
                ? request.StudentName
                : $"{request.StudentName} · {request.ClassName}";
            PaymentToastBillText.Text = request.BillName;
            var proofLabel = request.ProofAvailable
                ? string.IsNullOrWhiteSpace(request.ProofFileName) ? "Bukti terlampir" : request.ProofFileName
                : "Tanpa bukti";
            PaymentToastDetailsText.Text = $"Rp {request.Amount.ToString("N0", IdId)} · {PaymentMethodLabel(request.Method)} · {proofLabel}";
            PaymentRequestToast.Visibility = Visibility.Visible;
            PaymentRequestToast.Opacity = 0;
            PaymentRequestToast.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1,
                TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            _paymentToastTimer.Stop();
            _paymentToastTimer.Start();
        }

        private void PaymentRequestToastTimer_Tick(object sender, EventArgs e) =>
            DismissPaymentRequestToast(showNext: true);

        private void PaymentRequestToastDismiss_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            DismissPaymentRequestToast(showNext: true);
        }

        private void DismissPaymentRequestToast(bool showNext)
        {
            _paymentToastTimer.Stop();
            PaymentRequestToast.BeginAnimation(UIElement.OpacityProperty, null);
            PaymentRequestToast.Opacity = 0;
            PaymentRequestToast.Visibility = Visibility.Collapsed;
            _activePaymentToastRequestId = null;
            if (showNext) ShowNextPaymentRequestToast();
        }

        private void PaymentRequestToast_Click(object sender, MouseButtonEventArgs e)
        {
            if (_currentUser is not Bendahara || _activePaymentToastRequestId == null) return;
            DismissPaymentRequestToast(showNext: false);
            NavigateTo(() => new PaymentRequestsPage(_currentUser, this), "payment-requests");
            ShowNextPaymentRequestToast();
        }

        public async Task ReloadAfterPaymentReviewAsync()
        {
            await DataStore.Instance.ReloadAsync();
            await RefreshPaymentRequestsAsync(notifyNewRequests: false);
            if (_currentPage != null) RefreshCachedPage(_currentPage);
        }

        private async Task CheckEndOfWeekRemindersAsync()
        {
            if (_currentUser is not Bendahara || _isCheckingWeeklyReminders)
                return;

            var now = DateTime.Now;
            var currentWeekStart = JadwalTagihanMingguanService.MondayOf(now);
            var completedWeekEnd = now.DayOfWeek == DayOfWeek.Sunday && now.TimeOfDay >= WeeklyReminderTime
                ? now.Date
                : currentWeekStart.AddDays(-1);

            if (_weeklyRemindersCheckedForWeek == completedWeekEnd ||
                now - _lastWeeklyReminderAttemptAt < WeeklyReminderRetryInterval)
                return;

            _isCheckingWeeklyReminders = true;
            _lastWeeklyReminderAttemptAt = now;
            try
            {
                var createdCount = await Notifikasi.KirimPengingatAkhirMingguAsync(completedWeekEnd);
                _weeklyRemindersCheckedForWeek = completedWeekEnd;
                if (createdCount > 0)
                    RefreshTopBarNotifications();
            }
            catch (Exception exception)
            {
                System.Diagnostics.Debug.WriteLine($"Pengingat akhir minggu belum dapat dikirim: {exception}");
            }
            finally
            {
                _isCheckingWeeklyReminders = false;
            }
        }

        private async Task EnsureCurrentWeekBillsAsync(bool showError)
        {
            var currentWeek = JadwalTagihanMingguanService.MondayOf(DateTime.Today);
            if (_weeklyBillsCheckedForWeek == currentWeek || _isCheckingWeeklyBills)
                return;

            _isCheckingWeeklyBills = true;
            try
            {
                var createdCount = 0;
                foreach (var schedule in DataStore.Instance.JadwalTagihanMingguanList
                             .Where(item => item.IsActive).ToList())
                {
                    var createdBills = await JadwalTagihanMingguanService
                        .PastikanMingguTerbuatAsync(schedule.KelasId, DateTime.Today);
                    createdCount += createdBills.Count;
                }

                _weeklyBillsCheckedForWeek = currentWeek;
                if (createdCount == 0)
                    return;

                RefreshTopBarNotifications();
                switch (_currentPage)
                {
                    case DashboardPage dashboardPage:
                        dashboardPage.RefreshAfterWeeklyBillingUpdate();
                        break;
                    case SiswaPage siswaPage:
                        siswaPage.RefreshAfterWeeklyBillingUpdate();
                        break;
                    case TagihanPage tagihanPage:
                        tagihanPage.RefreshAfterWeeklyBillingUpdate();
                        break;
                }

                if (ModalHost.Content is StudentPaymentHistoryDialog paymentHistoryDialog)
                    paymentHistoryDialog.RefreshAfterWeeklyBillingUpdate();
            }
            catch (Exception exception)
            {
                if (showError)
                {
                    AppMessageBox.Show(this,
                        $"Jadwal tagihan mingguan tidak dapat diperbarui. Data yang sudah tersimpan tetap tersedia.\n\n{exception.Message}",
                        "Jadwal Mingguan", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"Jadwal mingguan belum dapat diperbarui: {exception}");
                }
            }
            finally
            {
                _isCheckingWeeklyBills = false;
            }
        }

        public void NavigateTo<TControl>(Func<TControl> pageFactory, string cacheKey = null) where TControl : UserControl
        {
            _ = NavigateToPageAsync(() => pageFactory(), typeof(TControl), cacheKey);
        }

        private async Task NavigateToPageAsync(Func<UserControl> pageFactory, Type pageType, string cacheKey)
        {
            _pageNavigationCts?.Cancel();
            var navigationCts = new CancellationTokenSource();
            _pageNavigationCts = navigationCts;
            var canReuseImmediately = !string.IsNullOrWhiteSpace(cacheKey) &&
                _pageCache.ContainsKey(cacheKey) &&
                _pageCacheRevisions.TryGetValue(cacheKey, out var currentRevision) &&
                currentRevision == DataStore.Instance.DataRevision;
            if (canReuseImmediately)
                HidePageSkeleton();
            else
                ShowPageSkeleton(pageType);

            try
            {
                await Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                navigationCts.Token.ThrowIfCancellationRequested();
                SetPageLoadingProgress(24);

                UserControl page = null;
                var isCached = !string.IsNullOrWhiteSpace(cacheKey) && _pageCache.TryGetValue(cacheKey, out page);
                if (!isCached)
                {
                    page = pageFactory();
                    if (!string.IsNullOrWhiteSpace(cacheKey))
                    {
                        _pageCache[cacheKey] = page;
                        _pageCacheRevisions[cacheKey] = DataStore.Instance.DataRevision;
                    }
                }

                if (page == null)
                    throw new InvalidOperationException("Halaman tidak tersedia.");

                if (ReferenceEquals(_currentPage, page) && page.IsLoaded)
                {
                    SetPageLoadingProgress(100);
                    return;
                }

                if (isCached && (!_pageCacheRevisions.TryGetValue(cacheKey, out var cachedRevision) ||
                                 cachedRevision != DataStore.Instance.DataRevision))
                {
                    RefreshCachedPage(page);
                    _pageCacheRevisions[cacheKey] = DataStore.Instance.DataRevision;
                }
                SetPageLoadingProgress(52);

                var pageLoaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                RoutedEventHandler loadedHandler = null;
                loadedHandler = (_, _) =>
                {
                    page.Loaded -= loadedHandler;
                    pageLoaded.TrySetResult(true);
                };
                page.Loaded += loadedHandler;

                _currentPage = page;
                PresentPage(page);
                UpdateNavHighlight();
                SetPageLoadingProgress(76);

                await pageLoaded.Task.WaitAsync(navigationCts.Token);
                SetPageLoadingProgress(100);
            }
            catch (OperationCanceledException) when (navigationCts.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                if (ReferenceEquals(_pageNavigationCts, navigationCts))
                    AppMessageBox.Show(this, exception.Message, "Halaman tidak dapat dimuat",
                        MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                if (ReferenceEquals(_pageNavigationCts, navigationCts))
                {
                    if (!canReuseImmediately)
                    {
                        var minimumVisibleTime = TimeSpan.FromMilliseconds(300);
                        var elapsed = DateTime.UtcNow - _pageLoadingStartedAt;
                        if (elapsed < minimumVisibleTime)
                            await Task.Delay(minimumVisibleTime - elapsed);
                    }

                    if (ReferenceEquals(_pageNavigationCts, navigationCts))
                    {
                        HidePageSkeleton();
                        _pageNavigationCts = null;
                    }
                }
                navigationCts.Dispose();
            }
        }

        private void ShowPageSkeleton(Type pageType)
        {
            _pageLoadingStartedAt = DateTime.UtcNow;
            PageLoadingOverlay.BeginAnimation(OpacityProperty, null);
            PageLoadingOverlay.Opacity = 1;
            PageSkeletonContent.ContentTemplate = pageType == typeof(SiswaPage)
                ? (DataTemplate)FindResource("StudentsSkeletonTemplate")
                : pageType == typeof(RiwayatTransaksiPage)
                    ? (DataTemplate)FindResource("HistorySkeletonTemplate")
                    : pageType == typeof(TagihanPage)
                        ? (DataTemplate)FindResource("TagihanSkeletonTemplate")
                        : (DataTemplate)FindResource("DashboardSkeletonTemplate");
            PageLoadingOverlay.Visibility = Visibility.Visible;
            PageLoadingBar.Value = 6;
            PageLoadingBar.Visibility = Visibility.Visible;
            StartSkeletonPulse(PageSkeletonContent);
        }

        private void SetPageLoadingProgress(double progress)
        {
            if (PageLoadingBar.Visibility == Visibility.Visible)
                PageLoadingBar.Value = Math.Clamp(progress, PageLoadingBar.Minimum, PageLoadingBar.Maximum);
        }

        private void HidePageSkeleton()
        {
            StopSkeletonPulse(PageSkeletonContent);
            PageLoadingOverlay.Visibility = Visibility.Collapsed;
            PageLoadingBar.Visibility = Visibility.Collapsed;
        }

        private static void StartSkeletonPulse(UIElement skeletonContent)
        {
            var pulse = new DoubleAnimation(0.68, 0.96, TimeSpan.FromMilliseconds(900))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            };
            skeletonContent.BeginAnimation(OpacityProperty, pulse);
        }

        private static void StopSkeletonPulse(UIElement skeletonContent)
        {
            skeletonContent.BeginAnimation(OpacityProperty, null);
            skeletonContent.Opacity = 1;
        }

        private void CancelPageNavigation()
        {
            var pending = _pageNavigationCts;
            _pageNavigationCts = null;
            pending?.Cancel();
            HidePageSkeleton();
        }

        private void PresentPage(UserControl page)
        {
            page.BeginAnimation(UIElement.OpacityProperty, null);
            page.Opacity = 0;
            ContentHost.Content = page;
            var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            page.BeginAnimation(UIElement.OpacityProperty, fadeIn);
        }

        public void MarkPageDataCurrent(UserControl page)
        {
            if (page == null || !ReferenceEquals(_currentPage, page))
                return;

            foreach (var cachedPage in _pageCache)
            {
                if (!ReferenceEquals(cachedPage.Value, page))
                    continue;

                _pageCacheRevisions[cachedPage.Key] = DataStore.Instance.DataRevision;
                return;
            }
        }


        private void UpdateTopBar()
        {
            if (_currentUser == null)
                return;

            UpdateTopBarDate();
            TopBarProfileNameText.Text = string.IsNullOrWhiteSpace(_currentUser.Name)
                ? _currentUser.Username
                : _currentUser.Name;
            TopBarProfileRoleText.Text = GetRoleLabel(_currentUser.Role);
            NotificationButton.Visibility = _currentUser is Siswa or Bendahara or Admin
                ? Visibility.Visible
                : Visibility.Collapsed;
            AllClassesButton.Visibility = _currentUser is Admin admin && admin.SelectedClassId.HasValue
                ? Visibility.Visible
                : Visibility.Collapsed;
            ProfileMenuNameText.Text = TopBarProfileNameText.Text;
            var username = string.IsNullOrWhiteSpace(_currentUser.Username) ? string.Empty : _currentUser.Username;
            ProfileMenuUsernameText.Text = string.IsNullOrEmpty(username)
                ? GetRoleLabel(_currentUser.Role)
                : $"{username} · {GetRoleLabel(_currentUser.Role)}";
            TopBarProfileInitialsText.Text = GetProfileInitials(_currentUser.Name, _currentUser.Role);
            ProfileMenuInitialsText.Text = TopBarProfileInitialsText.Text;
            RefreshProfileAvatar();
            RefreshTopBarNotifications();
        }

        private void UpdateTopBarDate() =>
            TopBarDateText.Text = DateTime.Today.ToString("dddd, d MMM yyyy", IdId);

        private void ScheduleNextTopBarDateRefresh()
        {
            var now = DateTime.Now;
            _topBarDateTimer.Stop();
            _topBarDateTimer.Interval = now.Date.AddDays(1) - now;
            _topBarDateTimer.Start();
        }

        private void TopBarDateTimer_Tick(object sender, EventArgs e)
        {
            UpdateTopBarDate();
            ScheduleNextTopBarDateRefresh();
        }

        private static string GetRoleLabel(Role role) => role switch
        {
            Role.Admin => "Admin",
            Role.Bendahara => "Bendahara",
            Role.WaliKelas => "Wali Kelas",
            _ => "Siswa"
        };

        private static string GetSidebarClassLabel(User user)
        {
            if (user is Admin admin && !admin.SelectedClassId.HasValue)
                return $"{DataStore.Instance.KelasList.Count} kelas terdaftar\nPilih kelas dari ringkasan";

            var classId = user switch
            {
                Siswa student => student.KelasId,
                WaliKelas waliKelas => waliKelas.KelasId,
                Admin selectedAdmin => selectedAdmin.SelectedClassId ?? 0,
                _ => DataStore.Instance.KelasList.FirstOrDefault()?.Id ?? 0
            };
            var kelas = DataStore.Instance.KelasList.FirstOrDefault(item => item.Id == classId);
            return kelas == null
                ? "Data kelas tidak tersedia"
                : $"Kelas {kelas.Name}\nTahun ajaran {kelas.AcademicYear}";
        }

        internal static string GetProfileInitials(string name, Role role)
        {
            var parts = (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 1)
                return $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[^1][0])}";
            if (parts.Length == 1 && role == Role.Admin)
                return $"{char.ToUpperInvariant(parts[0][0])}A";
            if (parts.Length == 1 && role == Role.Bendahara)
                return $"{char.ToUpperInvariant(parts[0][0])}B";
            if (parts.Length == 1)
                return parts[0].Substring(0, Math.Min(2, parts[0].Length)).ToUpperInvariant();
            return "CF";
        }

        internal void ApplyProfileUsername(string username)
        {
            if (_currentUser == null || string.IsNullOrWhiteSpace(username))
                return;

            _currentUser.Username = username;
            var storedUser = DataStore.Instance.Users.FirstOrDefault(user =>
                user.Id == _currentUser.Id && user.Role == _currentUser.Role);
            if (storedUser != null)
                storedUser.Username = username;

            UpdateTopBar();
        }

        internal void SaveProfilePicture(string sourcePath)
        {
            if (_currentUser == null)
                throw new InvalidOperationException("Sign in before changing the profile photo.");
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
                throw new FileNotFoundException("The selected profile photo could not be found.", sourcePath);

            var image = LoadProfileBitmap(sourcePath, 512);
            var longestSide = Math.Max(image.PixelWidth, image.PixelHeight);
            BitmapSource imageToSave = image;
            if (longestSide > 256)
            {
                var scale = 256d / longestSide;
                var resized = new TransformedBitmap(image, new ScaleTransform(scale, scale));
                resized.Freeze();
                imageToSave = resized;
            }

            var destination = ProfileImagePath(_currentUser.Id);
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(imageToSave));
            using (var stream = File.Create(destination))
                encoder.Save(stream);

            RefreshProfileAvatar();
        }

        private static BitmapImage LoadProfileBitmap(string path, int decodePixelWidth)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = decodePixelWidth;
            image.UriSource = new Uri(path, UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            return image;
        }

        private void RefreshProfileAvatar()
        {
            BitmapImage image = null;
            var path = CurrentProfileImagePath;
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                try
                {
                    image = LoadProfileBitmap(path, 256);
                }
                catch (Exception exception) when (exception is IOException or NotSupportedException or FormatException)
                {
                    image = null;
                }
            }

            var hasImage = image != null;
            TopBarProfileImage.Source = image;
            TopBarProfileImage.Visibility = hasImage ? Visibility.Visible : Visibility.Collapsed;
            TopBarProfileInitialsText.Visibility = hasImage ? Visibility.Collapsed : Visibility.Visible;
            ProfileMenuImage.Source = image;
            ProfileMenuImage.Visibility = hasImage ? Visibility.Visible : Visibility.Collapsed;
            ProfileMenuInitialsText.Visibility = hasImage ? Visibility.Collapsed : Visibility.Visible;
        }

        private void RefreshTopBarNotifications()
        {
            if (_currentUser is Siswa student)
            {
                NotificationTitleText.Text = "Notifikasi siswa";
                NotificationEmptyText.Text = "Belum ada notifikasi siswa.";
                NotificationButton.ToolTip = "Notifikasi siswa";
                NotificationBadge.Visibility = Visibility.Collapsed;
                var notifications = DataStore.Instance.NotifikasiList
                    .Where(item => item.UserId == student.Id)
                    .OrderByDescending(item => item.CreatedAt)
                    .ToList();
                var studentItems = notifications.Take(8).Select(item => new TopBarNotificationDisplay
                {
                    Title = item.Title ?? "Notifikasi",
                    StudentName = student.Name ?? "Siswa",
                    Message = item.Message ?? string.Empty,
                    DateText = item.CreatedAt.ToString("dd MMM yyyy · HH:mm", IdId),
                    ReviewButtonVisibility = Visibility.Collapsed
                }).ToList();
                TopBarNotificationItems.ItemsSource = studentItems;
                NotificationEmptyText.Visibility = studentItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                return;
            }

            if (_currentUser is Bendahara)
            {
                NotificationTitleText.Text = "Permintaan pembayaran";
                NotificationEmptyText.Text = "Belum ada permintaan pembayaran.";
                NotificationButton.ToolTip = "Permintaan pembayaran siswa";
                NotificationButton.Visibility = Visibility.Visible;
                var requests = DataStore.Instance.PaymentRequests
                    .OrderByDescending(item => item.CreatedAt)
                    .ToList();
                NotificationBadgeText.Text = requests.Count > 9 ? "9+" : requests.Count.ToString(CultureInfo.InvariantCulture);
                NotificationBadge.Visibility = requests.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                var requestItems = requests.Take(8).Select(item => new TopBarNotificationDisplay
                {
                    Title = $"Pembayaran · {item.BillName}",
                    StudentName = string.IsNullOrWhiteSpace(item.ClassName)
                        ? item.StudentName
                        : $"{item.StudentName} · {item.ClassName}",
                    Message = $"Rp {item.Amount.ToString("N0", IdId)} · {PaymentMethodLabel(item.Method)}" +
                              (item.ProofAvailable ? " · bukti terlampir" : " · tanpa bukti"),
                    DateText = item.CreatedAt.ToLocalTime().ToString("dd MMM yyyy · HH:mm", IdId),
                    PaymentRequestId = item.Id,
                    ReviewButtonVisibility = Visibility.Visible
                }).ToList();
                TopBarNotificationItems.ItemsSource = requestItems;
                NotificationEmptyText.Visibility = requestItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                return;
            }

            if (_currentUser is Admin)
            {
                NotificationTitleText.Text = "Notifikasi";
                NotificationEmptyText.Text = "Belum ada notifikasi.";
                NotificationButton.ToolTip = "Notifikasi";
                NotificationButton.Visibility = Visibility.Visible;
                NotificationBadge.Visibility = Visibility.Collapsed;
                TopBarNotificationItems.ItemsSource = null;
                NotificationEmptyText.Visibility = Visibility.Visible;
                return;
            }

            NotificationPopup.IsOpen = false;
            NotificationButton.Visibility = Visibility.Collapsed;
            NotificationBadge.Visibility = Visibility.Collapsed;
            TopBarNotificationItems.ItemsSource = null;
        }

        private static string PaymentMethodLabel(string method) => method?.ToUpperInvariant() switch
        {
            "QRIS" => "QRIS",
            "TF" => "Transfer / e-wallet",
            _ => "Tunai"
        };

        private void NotificationButton_Click(object sender, RoutedEventArgs e)
        {
            if (_suppressNotificationToggle)
            {
                _suppressNotificationToggle = false;
                e.Handled = true;
                return;
            }

            DateCalendarPopup.IsOpen = false;
            ProfilePopup.IsOpen = false;
            RefreshTopBarNotifications();
            NotificationPopup.IsOpen = !NotificationPopup.IsOpen;
        }

        private void AllClassesButton_Click(object sender, RoutedEventArgs e)
        {
            if (_currentUser is Admin)
                SelectAdminClass(null);
        }

        private void PaymentRequestNotification_Click(object sender, RoutedEventArgs e)
        {
            if (_currentUser is not Bendahara) return;
            NotificationPopup.IsOpen = false;
            NavigateTo(() => new PaymentRequestsPage(_currentUser, this), "payment-requests");
        }

        private void ProfileButton_Click(object sender, RoutedEventArgs e)
        {
            if (_suppressProfileToggle)
            {
                _suppressProfileToggle = false;
                e.Handled = true;
                return;
            }

            DateCalendarPopup.IsOpen = false;
            NotificationPopup.IsOpen = false;
            ProfilePopup.IsOpen = !ProfilePopup.IsOpen;
        }

        private void TopBarDateButton_Click(object sender, RoutedEventArgs e)
        {
            if (_suppressDateCalendarToggle)
            {
                _suppressDateCalendarToggle = false;
                e.Handled = true;
                return;
            }

            NotificationPopup.IsOpen = false;
            ProfilePopup.IsOpen = false;
            TopBarCalendar.DisplayDate = DateTime.Today;
            TopBarCalendar.DisplayMode = CalendarMode.Month;
            DateCalendarPopup.IsOpen = !DateCalendarPopup.IsOpen;
        }

        private void ProfileSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            ProfilePopup.IsOpen = false;
            if (_currentUser != null)
                ShowModal(new ProfileSettingsDialog(_currentUser, this));
        }

        private void ProfilePopup_Opened(object sender, EventArgs e) => AnimateProfileChevron(180);

        private void ProfilePopup_Closed(object sender, EventArgs e) => AnimateProfileChevron(0);

        private void AnimateProfileChevron(double angle)
        {
            if (ProfileChevron.RenderTransform is not RotateTransform rotation)
                return;

            var animation = new DoubleAnimation(rotation.Angle, angle, TimeSpan.FromMilliseconds(150))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            rotation.BeginAnimation(RotateTransform.AngleProperty, animation);
        }

        private void MainWindow_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left)
                return;

            var source = e.OriginalSource as DependencyObject;
            var onDateCalendarPopup = IsWithin(source, DateCalendarPopup.Child);
            var onNotificationPopup = IsWithin(source, NotificationPopup.Child);
            var onProfilePopup = IsWithin(source, ProfilePopup.Child);
            if (onDateCalendarPopup || onNotificationPopup || onProfilePopup)
                return;

            var onDateButton = IsWithin(source, TopBarDateButton);
            var onNotificationButton = IsWithin(source, NotificationButton);
            var onProfileButton = IsWithin(source, ProfileButton);

            if (DateCalendarPopup.IsOpen && onDateButton)
            {
                DateCalendarPopup.IsOpen = false;
                SuppressNextDateCalendarToggle();
                e.Handled = true;
                return;
            }

            if (NotificationPopup.IsOpen && onNotificationButton)
            {
                NotificationPopup.IsOpen = false;
                SuppressNextNotificationToggle();
                e.Handled = true;
                return;
            }

            if (ProfilePopup.IsOpen && onProfileButton)
            {
                ProfilePopup.IsOpen = false;
                SuppressNextProfileToggle();
                e.Handled = true;
                return;
            }

            if (!onDateButton)
                DateCalendarPopup.IsOpen = false;
            if (!onNotificationButton)
                NotificationPopup.IsOpen = false;
            if (!onProfileButton)
                ProfilePopup.IsOpen = false;
        }

        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape || (!DateCalendarPopup.IsOpen && !NotificationPopup.IsOpen && !ProfilePopup.IsOpen))
                return;

            DateCalendarPopup.IsOpen = false;
            NotificationPopup.IsOpen = false;
            ProfilePopup.IsOpen = false;
            e.Handled = true;
        }

        private void MainWindow_Deactivated(object sender, EventArgs e)
        {
            DateCalendarPopup.IsOpen = false;
            NotificationPopup.IsOpen = false;
            ProfilePopup.IsOpen = false;
        }

        private void SuppressNextNotificationToggle()
        {
            _suppressNotificationToggle = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => _suppressNotificationToggle = false));
        }

        private void SuppressNextProfileToggle()
        {
            _suppressProfileToggle = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => _suppressProfileToggle = false));
        }

        private void SuppressNextDateCalendarToggle()
        {
            _suppressDateCalendarToggle = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => _suppressDateCalendarToggle = false));
        }

        private static bool IsWithin(DependencyObject element, DependencyObject ancestor)
        {
            while (element != null)
            {
                if (ReferenceEquals(element, ancestor))
                    return true;

                element = element is Visual || element is Visual3D
                    ? VisualTreeHelper.GetParent(element)
                    : LogicalTreeHelper.GetParent(element);
            }

            return false;
        }

        private static CustomPopupPlacement[] PlacePopupAlignedRight(Size popupSize, Size targetSize, Point offset) =>
        [
            new CustomPopupPlacement(
                new Point(targetSize.Width - popupSize.Width, targetSize.Height + 7),
                PopupPrimaryAxis.Vertical)
        ];

        private static CustomPopupPlacement[] PlaceDateCalendarPopup(Size popupSize, Size targetSize, Point offset) =>
        [
            new CustomPopupPlacement(
                new Point(0, targetSize.Height + 7),
                PopupPrimaryAxis.Vertical)
        ];

        private static CustomPopupPlacement[] PlaceProfilePopup(Size popupSize, Size targetSize, Point offset) =>
        [
            new CustomPopupPlacement(
                new Point(-10, -popupSize.Height - 7),
                PopupPrimaryAxis.Vertical)
        ];

        private void DataStore_DataChanged(object sender, EventArgs e)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(RefreshTopBarNotifications));
                return;
            }

            RefreshTopBarNotifications();
        }

        private void MainWindow_Closed(object sender, EventArgs e)
        {
            _weeklyBillingTimer.Stop();
            _paymentRequestTimer.Stop();
            _paymentToastTimer.Stop();
            _topBarDateTimer.Stop();
            DataStore.Instance.DataChanged -= DataStore_DataChanged;
        }

        private static void RefreshCachedPage(UserControl page)
        {
            switch (page)
            {
                case DashboardPage dashboard:
                    dashboard.RefreshForNavigation();
                    break;
                case SiswaPage students:
                    students.RefreshForNavigation();
                    break;
                case TagihanPage bills:
                    bills.RefreshForNavigation();
                    break;
                case RiwayatTransaksiPage history:
                    history.RefreshForNavigation();
                    break;
                case PaymentRequestsPage paymentRequests:
                    paymentRequests.RefreshForNavigation();
                    break;
            }
        }

        private void BuildNav(User user)
        {
            NavPanel.Children.Clear();
            bool hasSelectedClass = user is not Admin admin || admin.SelectedClassId.HasValue;

            AddNavButton("\uE80F", "Ringkasan", typeof(DashboardPage), () => NavigateTo(() => new DashboardPage(user, this), "dashboard"));
            AddNavButton("\uE716", "Data Siswa", typeof(SiswaPage), () => NavigateTo(() => new SiswaPage(user, this), "students"), hasSelectedClass);
            AddNavButton("\uE81C", "Riwayat Transaksi", typeof(RiwayatTransaksiPage), () => NavigateTo(() => new RiwayatTransaksiPage(user, this), "history"), hasSelectedClass);
            AddNavButton("\uE8A5", "Tagihan Mingguan", typeof(TagihanPage), () => NavigateTo(() => new TagihanPage(user, this), "bills"), hasSelectedClass);
            if (user is Bendahara)
                AddNavButton("\uE8D7", "Pembayaran", typeof(PaymentRequestsPage), () => NavigateTo(() => new PaymentRequestsPage(user, this), "payment-requests"));

            UpdateNavHighlight();
        }

        internal void SelectAdminClass(int? classId)
        {
            if (_currentUser is not Admin admin ||
                classId.HasValue && !DataStore.Instance.KelasList.Any(item => item.Id == classId.Value))
                return;

            admin.SelectedClassId = classId;
            _pageCache.Clear();
            _pageCacheRevisions.Clear();
            SidebarUserText.Text = GetSidebarClassLabel(admin);
            UpdateTopBar();
            BuildNav(admin);
            NavigateTo(() => new DashboardPage(admin, this), "dashboard");
        }

        private void AddNavButton(string icon, string text, System.Type pageType, System.Action onClick, bool isEnabled = true)
        {
            var button = new Button
            {
                Content = new string[] { icon, text },
                Tag = pageType,
                Style = (Style)FindResource("SidebarButton"),
                IsEnabled = isEnabled
            };
            button.Click += (s, e) => onClick();
            NavPanel.Children.Add(button);
        }

        private void UpdateNavHighlight()
        {
            foreach (var child in NavPanel.Children)
            {
                if (child is Button button && button.Tag is System.Type pageType)
                {
                    bool isActive = _currentPage != null && _currentPage.GetType() == pageType;
                    button.Style = (Style)FindResource(isActive ? "SidebarButtonActive" : "SidebarButton");
                    if (_isSidebarCollapsed || _sidebarExpandedContentPending)
                    {
                        button.ContentTemplate = (DataTemplate)FindResource("SidebarIconOnlyTemplate");
                        button.HorizontalContentAlignment = HorizontalAlignment.Center;
                        button.Padding = new Thickness(0);
                        button.MinHeight = 44;
                        if (button.Content is string[] labels && labels.Length > 1)
                            button.ToolTip = labels[1];
                    }
                    else
                    {
                        button.ClearValue(ContentControl.ContentTemplateProperty);
                        button.ClearValue(Control.HorizontalContentAlignmentProperty);
                        button.ClearValue(Control.PaddingProperty);
                        button.ClearValue(Control.MinHeightProperty);
                        button.ClearValue(FrameworkElement.ToolTipProperty);
                    }
                }
            }
        }

        private void SidebarLogo_Click(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left)
                return;

            SetSidebarCollapsed(!_isSidebarCollapsed);
            e.Handled = true;
        }

        private void SidebarLogo_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key is not (Key.Enter or Key.Space))
                return;

            SetSidebarCollapsed(!_isSidebarCollapsed);
            e.Handled = true;
        }

        private void SetSidebarCollapsed(bool collapsed)
        {
            var currentSidebarWidth = SidebarColumn.ActualWidth;
            var currentProfileWidth = ProfileButton.ActualWidth;
            var targetSidebarWidth = collapsed ? 76d : 230d;
            var animateSidebar = SidebarBorder.IsVisible && Math.Abs(currentSidebarWidth - targetSidebarWidth) > 0.5;
            var deferExpandedContent = !collapsed && animateSidebar;
            var transitionVersion = ++_sidebarTransitionVersion;

            _isSidebarCollapsed = collapsed;
            _sidebarExpandedContentPending = deferExpandedContent;
            ResetSidebarContentOpacity();
            SidebarColumn.Width = new GridLength(targetSidebarWidth);
            if (animateSidebar)
            {
                var sidebarAnimation = new GridLengthAnimation
                {
                    From = new GridLength(currentSidebarWidth),
                    To = new GridLength(targetSidebarWidth),
                    Duration = TimeSpan.FromMilliseconds(220),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                if (deferExpandedContent)
                    sidebarAnimation.Completed += (_, _) => CompleteSidebarExpand(transitionVersion);
                SidebarColumn.BeginAnimation(ColumnDefinition.WidthProperty, sidebarAnimation);
            }
            else
            {
                SidebarColumn.BeginAnimation(ColumnDefinition.WidthProperty, null);
            }

            var logoSize = collapsed ? 48 : 64;
            SidebarBrandHeader.Margin = collapsed ? new Thickness(0, 0, 0, 14) : new Thickness(16, 0, 12, 18);
            SidebarLogoColumn.Width = collapsed
                ? new GridLength(1, GridUnitType.Star)
                : new GridLength(64);
            SidebarLabelColumn.Width = collapsed
                ? new GridLength(0)
                : new GridLength(1, GridUnitType.Star);
            SidebarLogoBorder.Width = logoSize;
            SidebarLogoBorder.Height = logoSize;
            SidebarLogoBorder.Margin = new Thickness(0);
            SidebarLogoBorder.HorizontalAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            SidebarLogoClip.Rect = new Rect(0, 0, logoSize, logoSize);
            SidebarLogoClip.RadiusX = collapsed ? 13 : 16;
            SidebarLogoClip.RadiusY = collapsed ? 13 : 16;
            SidebarLogoImage.Width = collapsed ? 68 : 90;
            SidebarLogoImage.Height = collapsed ? 68 : 90;
            SidebarBrandText.Visibility = collapsed || deferExpandedContent ? Visibility.Collapsed : Visibility.Visible;
            SidebarUserText.Visibility = collapsed || deferExpandedContent ? Visibility.Collapsed : Visibility.Visible;

            var targetProfileWidth = collapsed ? 48d : targetSidebarWidth - 20d;
            ProfileButton.Width = collapsed ? targetProfileWidth : double.NaN;
            if (SidebarBorder.IsVisible && currentProfileWidth > 0 &&
                Math.Abs(currentProfileWidth - targetProfileWidth) > 0.5)
            {
                ProfileButton.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(
                    currentProfileWidth, targetProfileWidth, TimeSpan.FromMilliseconds(200))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                });
            }
            else
            {
                ProfileButton.BeginAnimation(FrameworkElement.WidthProperty, null);
            }
            ProfileButton.HorizontalAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            ProfileButton.HorizontalContentAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            ProfileButton.Margin = collapsed ? new Thickness(14, 12, 14, 8) : new Thickness(10, 12, 10, 8);
            ProfileButton.Padding = collapsed ? new Thickness(0) : new Thickness(10, 6, 10, 6);
            ProfileAvatarColumn.Width = new GridLength(collapsed ? 48 : 34);
            ProfileTextColumn.Width = collapsed ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            ProfileChevronColumn.Width = new GridLength(collapsed ? 0 : 14);
            ProfileAvatarBorder.HorizontalAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            TopBarProfileNameText.Visibility = collapsed || deferExpandedContent ? Visibility.Collapsed : Visibility.Visible;
            TopBarProfileRoleText.Visibility = collapsed || deferExpandedContent ? Visibility.Collapsed : Visibility.Visible;
            ProfileChevron.Visibility = collapsed || deferExpandedContent ? Visibility.Collapsed : Visibility.Visible;

            var toggleLabel = collapsed ? "Luaskan sidebar" : "Ciutkan sidebar";
            SidebarLogoBorder.ToolTip = toggleLabel;
            UpdateNavHighlight();
        }

        private void CompleteSidebarExpand(int transitionVersion)
        {
            if (transitionVersion != _sidebarTransitionVersion || _isSidebarCollapsed || !SidebarBorder.IsVisible)
                return;

            _sidebarExpandedContentPending = false;
            SidebarBrandText.Visibility = Visibility.Visible;
            SidebarUserText.Visibility = Visibility.Visible;
            TopBarProfileNameText.Visibility = Visibility.Visible;
            TopBarProfileRoleText.Visibility = Visibility.Visible;
            ProfileChevron.Visibility = Visibility.Visible;
            UpdateNavHighlight();
            FadeInSidebarContent();
        }

        private void ResetSidebarContentOpacity()
        {
            UIElement[] elements =
            {
                SidebarBrandText, SidebarUserText, NavPanel,
                TopBarProfileNameText, TopBarProfileRoleText, ProfileChevron
            };

            foreach (var element in elements)
            {
                element.BeginAnimation(UIElement.OpacityProperty, null);
                element.Opacity = 1;
            }
        }

        private void FadeInSidebarContent()
        {
            UIElement[] elements =
            {
                SidebarBrandText, SidebarUserText, NavPanel,
                TopBarProfileNameText, TopBarProfileRoleText, ProfileChevron
            };

            foreach (var element in elements)
            {
                element.BeginAnimation(UIElement.OpacityProperty, null);
                element.Opacity = 0;
                element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation
                {
                    To = 1,
                    Duration = TimeSpan.FromMilliseconds(260),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.HoldEnd
                });
            }
        }

        private void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            AuthService.Logout();
            ShowLogin();
        }

        public void ShowModal(UIElement content)
        {
            ModalHost.Content = content;
            ModalOverlay.Visibility = Visibility.Visible;
        }

        public void CloseModal()
        {
            ModalOverlay.Visibility = Visibility.Collapsed;
            ModalHost.Content = null;
        }

        private void ModalOverlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource == ModalOverlay)
                CloseModal();
        }
    }
}
