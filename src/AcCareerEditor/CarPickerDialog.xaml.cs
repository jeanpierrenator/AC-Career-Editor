using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace AcCareerEditor;

public partial class CarPickerDialog : Window
{
    private readonly IReadOnlyList<CarPickerItem> _allItems;

    public IReadOnlyList<string> SelectedCarIds { get; private set; } = Array.Empty<string>();

    public CarPickerDialog(string title, IReadOnlyList<CarPickerItem> items, bool onlyCareerDefault = true)
    {
        InitializeComponent();
        Title = title;
        _allItems = items;
        OnlyCareerCarsCheck.IsChecked = onlyCareerDefault;
        ApplyFilter();
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var query = SearchBox.Text.Trim();
        var onlyCareer = OnlyCareerCarsCheck.IsChecked == true;

        var filtered = _allItems.Where(item =>
            (!onlyCareer || item.InCareer)
            && (string.IsNullOrEmpty(query)
                || item.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
                || item.CarId.Contains(query, StringComparison.OrdinalIgnoreCase)
                || item.Subtitle.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        CarList.ItemsSource = filtered;
    }

    private void CarList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        ConfirmSelection();
    }

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        ConfirmSelection();
    }

    private void ConfirmSelection()
    {
        var ids = CarList.SelectedItems
            .OfType<CarPickerItem>()
            .Select(i => i.CarId)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (ids.Count == 0)
        {
            return;
        }

        SelectedCarIds = ids;
        DialogResult = true;
    }

    public sealed class CarPickerItem
    {
        public required string CarId { get; init; }
        public required string DisplayName { get; init; }
        public required string Subtitle { get; init; }
        public required bool InCareer { get; init; }
        public BitmapImage? Thumbnail { get; init; }
    }
}
