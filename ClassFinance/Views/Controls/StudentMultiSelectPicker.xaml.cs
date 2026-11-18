using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using ClassFinance.Models;

namespace ClassFinance.Views.Controls
{
    public partial class StudentMultiSelectPicker : UserControl
    {
        private readonly ObservableCollection<StudentPickerItem> _items = new();
        private string _emptyPrompt = "Pilih satu atau lebih siswa";

        public StudentMultiSelectPicker()
        {
            InitializeComponent();
            StudentOptions.ItemsSource = _items;
            UpdateSelectionSummary();
        }

        public IReadOnlyList<Siswa> SelectedStudents => _items
            .Where(item => item.IsSelected)
            .Select(item => item.Student)
            .ToList();

        public bool HasStudents => _items.Count > 0;

        public void SetStudents(IEnumerable<Siswa> students, string emptyPrompt = "Pilih satu atau lebih siswa")
        {
            _emptyPrompt = emptyPrompt;
            foreach (var item in _items)
                item.SelectionChanged -= StudentSelectionChanged;

            _items.Clear();
            foreach (var student in students
                         .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var option = new StudentPickerItem(student);
                option.SelectionChanged += StudentSelectionChanged;
                _items.Add(option);
            }

            UpdateSelectionSummary();
        }

        private void StudentSelectionChanged(object sender, EventArgs e)
        {
            UpdateSelectionSummary();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        private void UpdateSelectionSummary()
        {
            var selected = _items.Where(item => item.IsSelected).ToList();
            PickerToggle.Content = selected.Count switch
            {
                0 => _items.Count == 0 ? "Belum ada siswa tersedia" : _emptyPrompt,
                1 => selected[0].Student.Name,
                2 => string.Join(", ", selected.Select(item => item.Student.Name)),
                _ => $"{selected[0].Student.Name}, {selected[1].Student.Name} +{selected.Count - 2}"
            };
        }

        public event EventHandler SelectionChanged;

        private void PickerToggle_Checked(object sender, RoutedEventArgs e) => StudentPopup.IsOpen = true;

        private void PickerToggle_Unchecked(object sender, RoutedEventArgs e) => StudentPopup.IsOpen = false;

        private void StudentPopup_Closed(object sender, EventArgs e)
        {
            if (PickerToggle.IsChecked == true)
                PickerToggle.IsChecked = false;
        }
    }

    public sealed class StudentPickerItem : INotifyPropertyChanged
    {
        private bool _isSelected;

        public StudentPickerItem(Siswa student) => Student = student;

        public Siswa Student { get; }
        public string NisLabel => string.IsNullOrWhiteSpace(Student.Nis) ? "NIS belum tersedia" : $"NIS {Student.Nis}";

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value)
                    return;

                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        public event EventHandler SelectionChanged;
    }
}
