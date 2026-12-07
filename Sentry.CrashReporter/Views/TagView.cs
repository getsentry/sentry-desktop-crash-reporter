using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Sentry.CrashReporter.Controls;
using Sentry.CrashReporter.Extensions;

namespace Sentry.CrashReporter.Views;

using JsonGridData = IList<KeyValuePair<string, JsonNode>>;

public class TagView : UserControl
{
    public static readonly DependencyProperty TagsProperty = DependencyProperty.Register(
        nameof(Tags), typeof(JsonGridData), typeof(TagView), new PropertyMetadata(null, OnTagsChanged));

    public JsonGridData? Tags
    {
        get => (JsonGridData?)GetValue(TagsProperty);
        set => SetValue(TagsProperty, value);
    }

    public static readonly DependencyProperty EditedCommandProperty = DependencyProperty.Register(
        nameof(EditedCommand), typeof(ICommand), typeof(TagView), new PropertyMetadata(null));

    public ICommand? EditedCommand
    {
        get => (ICommand?)GetValue(EditedCommandProperty);
        set => SetValue(EditedCommandProperty, value);
    }

    private readonly JsonGrid _grid;
    private readonly PlaceholderView _placeholder;
    private readonly Button _addButton;

    public TagView()
    {
        _grid = new JsonGrid { IsReadOnly = false }
            .Category("tags")
            .OnEdited(() => EditedCommand?.Execute(null));

        _placeholder = new PlaceholderView()
            .Icon(FA.Tags)
            .Title("No tags")
            .Subtitle("Add tags to make the report easier to find and filter.")
            .ActionButtonContent("Add tag")
            .ActionButtonCommand(new RelayCommand(_grid.AddItem))
            .Visibility(Visibility.Collapsed);

        _addButton = new Button()
            .Name("addButton")
            .Content(new FontAwesomeIcon(FA.Plus).FontSize(12))
            .Command(new RelayCommand(_grid.AddItem))
            .IsEnabled(false)
            .HorizontalAlignment(HorizontalAlignment.Right)
            .VerticalAlignment(VerticalAlignment.Top)
            .Margin(4, 4)
            .Padding(8, 4)
            .Opacity(0.6)
            .ToolTip("Add tag");

        this.Content(new Grid()
            .Children(_grid, _placeholder, _addButton));

        // The grid toggles its accelerators by its own Visibility
        RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => _grid.Visibility = Visibility);
    }

    private static void OnTagsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TagView view)
        {
            view._grid.Data = view.Tags;
            view._addButton.IsEnabled = view.Tags is not null;
            if (view._grid.ItemsSource is ObservableCollection<JsonGridItem> items)
            {
                items.CollectionChanged += (_, _) => view.UpdatePlaceholder();
            }
            view.UpdatePlaceholder();
        }
    }

    private void UpdatePlaceholder()
    {
        _placeholder.Visibility = _grid.ItemsSource is ObservableCollection<JsonGridItem> { Count: 0 }
            ? Visibility.Visible
            : Visibility.Collapsed;
    }
}
