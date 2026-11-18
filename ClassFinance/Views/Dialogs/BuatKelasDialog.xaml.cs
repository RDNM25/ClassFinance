using System;
using System.Windows;
using System.Windows.Controls;
using ClassFinance.Services;

namespace ClassFinance.Views.Dialogs
{
    public partial class BuatKelasDialog : UserControl
    {
        private readonly MainWindow _mainWindow;
        private readonly Action _onSaved;
        private bool _isSaving;

        public BuatKelasDialog(MainWindow mainWindow, Action onSaved)
        {
            InitializeComponent();
            _mainWindow = mainWindow;
            _onSaved = onSaved;

            var today = DateTime.Today;
            var startYear = today.Month >= 7 ? today.Year : today.Year - 1;
            AcademicYearBox.Text = $"{startYear}/{startYear + 1}";
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (_isSaving)
                return;

            var name = NameBox.Text.Trim();
            var schoolName = SchoolNameBox.Text.Trim();
            var academicYear = AcademicYearBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(academicYear))
            {
                ShowError("Nama kelas dan tahun ajaran wajib diisi.");
                return;
            }

            _isSaving = true;
            SaveButton.IsEnabled = false;
            CancelButton.IsEnabled = false;
            ErrorText.Visibility = Visibility.Collapsed;
            try
            {
                await KasMateApiClient.Instance.CreateClassAsync(name, schoolName, academicYear);
                await DataStore.Instance.ReloadAsync();
                _onSaved?.Invoke();
                _mainWindow.CloseModal();
            }
            catch (Exception exception)
            {
                ShowError(exception.Message);
                _isSaving = false;
                SaveButton.IsEnabled = true;
                CancelButton.IsEnabled = true;
            }
        }

        private void ShowError(string message)
        {
            ErrorText.Text = message;
            ErrorText.Visibility = Visibility.Visible;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (!_isSaving)
                _mainWindow.CloseModal();
        }
    }
}
