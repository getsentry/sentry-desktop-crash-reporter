using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.Input;
using Sentry.CrashReporter.Converters;
using Sentry.CrashReporter.Extensions;
using Sentry.CrashReporter.Services;

namespace Sentry.CrashReporter.Controls;

using JsonGridData = IList<KeyValuePair<string, JsonNode>>;

public sealed class JsonGridItem(string key, JsonNode? value)
{
    public string Key { get; set; } = key;
    public JsonNode? Value { get; set; } = value;
}

public sealed class JsonGrid : DataGrid
{
    public static readonly DependencyProperty CategoryProperty = DependencyProperty.Register(
        nameof(Category), typeof(string), typeof(JsonGrid), new PropertyMetadata("properties"));

    public string Category
    {
        get => (string)GetValue(CategoryProperty);
        set => SetValue(CategoryProperty, value);
    }

    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data), typeof(JsonGridData), typeof(JsonGrid), new PropertyMetadata(null, OnDataChanged));

    public JsonGridData? Data
    {
        get => (JsonGridData?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    private static void OnDataChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is JsonGrid grid)
        {
            grid.ItemsSource = grid.Data is { } data
                ? new ObservableCollection<JsonGridItem>(grid.CreateItems(data))
                : null;
        }
    }

    private IEnumerable<JsonGridItem> CreateItems(JsonGridData data)
    {
        var keys = EditableKeys?.ToArray() ?? [];
        return keys.Select(key => new JsonGridItem(key, data.FirstOrDefault(x => x.Key == key).Value))
            .Concat(data.Where(x => !keys.Contains(x.Key)).Select(x => new JsonGridItem(x.Key, x.Value)));
    }

    public static readonly DependencyProperty SizeKeysProperty = DependencyProperty.Register(
        nameof(SizeKeys), typeof(IEnumerable<string>), typeof(JsonGrid), new PropertyMetadata(null));

    public IEnumerable<string>? SizeKeys
    {
        get => (IEnumerable<string>?)GetValue(SizeKeysProperty);
        set => SetValue(SizeKeysProperty, value);
    }

    public static readonly DependencyProperty EditableKeysProperty = DependencyProperty.Register(
        nameof(EditableKeys), typeof(IEnumerable<string>), typeof(JsonGrid), new PropertyMetadata(null, OnDataChanged));

    // Keys listed first, also when missing from Data, with the only editable values
    public IEnumerable<string>? EditableKeys
    {
        get => (IEnumerable<string>?)GetValue(EditableKeysProperty);
        set => SetValue(EditableKeysProperty, value);
    }

    public event Action? Edited;

    public JsonGrid OnEdited(Action handler)
    {
        Edited += handler;
        return this;
    }

    private JsonGridItem? _newItem;

    private TextBox? _editor;
    private UIElement? _editorRoot;

    private readonly MenuFlyoutItem _removeItem;
    private readonly KeyboardAccelerator[] _removeAccelerators;

    public JsonGrid()
    {
        DataContextChanged += (_, _) => TryAutoBind();
        RightTapped += OnRightTapped;
        DoubleTapped += OnDoubleTapped;
        BeginningEdit += OnBeginningEdit;
        PreparingCellForEdit += OnPreparingCellForEdit;
        CellEditEnding += OnCellEditEnding;
        CellEditEnded += OnCellEditEnded;

        this.AsDataTable(
            new DataAction("Copy", VirtualKey.C, CopySelection),
            new DataAction("Select All", VirtualKey.A, DoSelectAll));
        ItemsSource = Data;
        // Background for hit-testing clicks outside the rows to end edits
        Background = new SolidColorBrush(Colors.Transparent);

        _removeItem = new MenuFlyoutItem
        {
            Text = "Remove",
            Command = new RelayCommand(RemoveSelected)
        };
        ((MenuFlyout)ContextFlyout).Items.Add(_removeItem);

        _removeAccelerators = [CreateRemoveAccelerator(VirtualKey.Delete), CreateRemoveAccelerator(VirtualKey.Back)];
        foreach (var accelerator in _removeAccelerators)
        {
            KeyboardAccelerators.Add(accelerator);
        }

        RegisterPropertyChangedCallback(IsReadOnlyProperty, (_, _) => UpdateRemoveAction());
        RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => UpdateRemoveAction());
        UpdateRemoveAction();

        Columns.Add(new DataGridTemplateColumn
        {
            Header = "Key",
            MinWidth = 200,
            Width = DataGridLength.Auto,
            CellTemplate = DataTemplateHelpers.DataTemplate(() =>
                new TextBlock()
                    .WithSourceCodePro()
                    .Margin(new Thickness(8, 0))
                    .VerticalAlignment(VerticalAlignment.Center)
                    .Text(x => x.Binding("Key"))),
            CellEditingTemplate = DataTemplateHelpers.DataTemplate(() =>
                CreateEditor()
                    .Text(x => x.Binding("Key")))
        });

        Columns.Add(new DataGridTemplateColumn
        {
            Header = "Value",
            Width = new DataGridLength(1, DataGridLengthUnitType.Star),
            CellTemplate = DataTemplateHelpers.DataTemplate(() =>
                new TextBlock()
                    .WithSourceCodePro()
                    .Margin(new Thickness(8, 0))
                    .VerticalAlignment(VerticalAlignment.Center)
                    .Text(x => x.Binding<JsonGridItem>().Convert(FormatValue))),
            CellEditingTemplate = DataTemplateHelpers.DataTemplate(() =>
                CreateEditor()
                    .Text(x => x.Binding<JsonGridItem>().Convert(item => item.Value?.ToString() ?? string.Empty)))
        });
    }

    private static TextBox CreateEditor() =>
        new TextBox()
            .WithSourceCodePro()
            .MinHeight(0)
            // 8px cell margin minus the 1px border
            .Padding(new Thickness(7, 0))
            .VerticalAlignment(VerticalAlignment.Center);

    private string FormatValue(JsonGridItem item)
    {
        if (SizeKeys?.Contains(item.Key) == true &&
            item.Value is JsonValue value && value.TryGetValue<long>(out var size))
        {
            return FileSizeConverter.Format(size);
        }

        return item.Value?.ToString() ?? string.Empty;
    }

    private void TryAutoBind()
    {
        if (ReadLocalValue(DataProperty) == DependencyProperty.UnsetValue &&
            DataContext is JsonGridData json)
        {
            Data = json;
        }
    }

    private void OnRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: JsonGridItem item } &&
            !SelectedItems.Contains(item))
        {
            SelectedItem = item;
            CurrentColumn = Columns[e.GetPosition(this).X < Columns[0].ActualWidth ? 0 : 1];
        }
    }

    internal void AddItem()
    {
        if (IsReadOnly || ItemsSource is not ObservableCollection<JsonGridItem> items || !CommitEdit())
        {
            return;
        }

        var item = new JsonGridItem(string.Empty, JsonValue.Create(string.Empty));
        items.Add(item);
        _newItem = item;
        SelectedItem = item;
        CurrentColumn = Columns[0];
        ScrollIntoView(item, Columns[0]);
        BeginEdit();
    }

    private void OnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: JsonGridItem })
        {
            BeginEdit(e);
        }
    }

    private void OnBeginningEdit(object? sender, DataGridBeginningEditEventArgs e)
    {
        e.Cancel = e.EditingEventArgs is TappedRoutedEventArgs ||
                   EditableKeys is { } keys && (e.Column == Columns[0] ||
                       e.Row.DataContext is not JsonGridItem item || !keys.Contains(item.Key));
    }

    private void OnPreparingCellForEdit(object? sender, DataGridPreparingCellForEditEventArgs e)
    {
        if (e.EditingElement is TextBox editor)
        {
            _editor = editor;
            UpdateRemoveAction();
            _editorRoot = XamlRoot?.Content;
            _editorRoot?.AddHandler(PointerPressedEvent, new PointerEventHandler(OnRootPointerPressed), true);
            editor.LostFocus += OnEditorLostFocus;
            editor.KeyDown += OnEditorKeyDown;
            editor.Focus(FocusState.Programmatic);
            editor.SelectAll();
        }
    }

    // DataGrid does not commit template columns on focus loss
    private void OnEditorLostFocus(object sender, RoutedEventArgs e)
    {
        if (IsFocusElsewhere())
        {
            CommitEdit();
        }
    }

    private void OnEditorKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter || CurrentColumn != Columns[0] ||
            sender is not TextBox { DataContext: JsonGridItem item } editor ||
            !string.IsNullOrEmpty(item.Value?.ToString()))
        {
            return;
        }

        e.Handled = true;
        var key = editor.Text;
        if (CommitEdit() && key.Length > 0 && item.Key == key)
        {
            CurrentColumn = Columns[1];
            BeginEdit();
        }
    }

    private bool IsFocusElsewhere()
    {
        if (XamlRoot is not { } root)
        {
            return false;
        }

        var focused = FocusManager.GetFocusedElement(root) as DependencyObject;
        // Popups are outside root.Content
        return !IsDescendant(focused, this) && IsDescendant(focused, root.Content);
    }

    private void OnRootPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!IsDescendant(e.OriginalSource as DependencyObject, _editor))
        {
            CommitEdit();
        }
    }

    private static bool IsDescendant(DependencyObject? element, DependencyObject? ancestor)
    {
        for (; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            if (element == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    private void OnCellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction != DataGridEditAction.Commit ||
            e.EditingElement is not TextBox editor ||
            e.Row.DataContext is not JsonGridItem item ||
            Data is not { } data ||
            ItemsSource is not IList<JsonGridItem> items)
        {
            return;
        }

        var text = editor.Text;
        if (e.Column == Columns[0])
        {
            if (text.Length == 0 || text == item.Key)
            {
                return;
            }

            if (data.Any(x => x.Key == text))
            {
                e.Cancel = true;
                _ = Toast.Show(this, "Key already exists", text);
                return;
            }

            item.Key = text;
        }
        else
        {
            if (text == (item.Value?.ToString() ?? string.Empty))
            {
                return;
            }

            // Editable keys without a value are left out of Data
            item.Value = text.Length == 0 && EditableKeys is not null ? null : JsonValue.Create(text);
        }

        if (EditableKeys is not null)
        {
            SetEditableValue(data, item.Key, item.Value);
        }
        else if (item == _newItem)
        {
            data.Add(new(item.Key, item.Value!));
            _newItem = null;
        }
        else
        {
            data[items.IndexOf(item)] = new(item.Key, item.Value!);
        }

        Edited?.Invoke();
    }

    private void OnCellEditEnded(object? sender, DataGridCellEditEndedEventArgs e)
    {
        _editorRoot?.RemoveHandler(PointerPressedEvent, new PointerEventHandler(OnRootPointerPressed));
        _editorRoot = null;
        _editor = null;
        UpdateRemoveAction();

        if (_newItem is not { } item || e.Row.DataContext != item ||
            ItemsSource is not ObservableCollection<JsonGridItem> items)
        {
            return;
        }

        _newItem = null;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_newItem is null)
            {
                // CancelEdit requires IEditableObject rows
                CommitEdit();
            }

            items.Remove(item);
        });
    }

    private void UpdateRemoveAction()
    {
        _removeItem.Visibility = IsReadOnly ? Visibility.Collapsed : Visibility.Visible;
        foreach (var accelerator in _removeAccelerators)
        {
            accelerator.IsEnabled = !IsReadOnly && _editor is null && Visibility == Visibility.Visible;
        }
    }

    private KeyboardAccelerator CreateRemoveAccelerator(VirtualKey key)
    {
        var accelerator = new KeyboardAccelerator { Key = key };
        accelerator.Invoked += (_, e) =>
        {
            if (SelectedItems.Count > 0)
            {
                e.Handled = true;
                RemoveSelected();
            }
        };
        return accelerator;
    }

    private void RemoveSelected()
    {
        if (IsReadOnly || SelectedItems.Count == 0 || !CommitEdit() || Data is not { } data ||
            ItemsSource is not ObservableCollection<JsonGridItem> items)
        {
            return;
        }

        if (EditableKeys is { } keys)
        {
            var selected = SelectedItems.OfType<JsonGridItem>().ToList();
            // Editable keys stay listed without a value
            for (var i = 0; i < selected.Count; i++)
            {
                if (!keys.Contains(selected[i].Key))
                {
                    continue;
                }

                SetEditableValue(data, selected[i].Key, null);
                // DataGrid does not support replacing items
                var index = items.IndexOf(selected[i]);
                items.RemoveAt(index);
                selected[i] = new JsonGridItem(selected[i].Key, null);
                items.Insert(index, selected[i]);
            }

            // Reinserted rows lose their selection
            SelectedItems.Clear();
            foreach (var item in selected)
            {
                SelectedItems.Add(item);
            }
        }
        else
        {
            foreach (var index in SelectedItems.OfType<JsonGridItem>().Select(items.IndexOf).OrderDescending().ToList())
            {
                items.RemoveAt(index);
                // Uncommitted added rows are not in Data
                if (index < data.Count)
                {
                    data.RemoveAt(index);
                }
            }
        }

        Edited?.Invoke();
    }

    private static void SetEditableValue(JsonGridData data, string key, JsonNode? value)
    {
        var index = data.Select(x => x.Key).ToList().IndexOf(key);
        if (value is null)
        {
            if (index >= 0)
            {
                data.RemoveAt(index);
            }
        }
        else if (index < 0)
        {
            data.Add(new(key, value));
        }
        else
        {
            data[index] = new(key, value);
        }
    }

    internal string? GetSelectedText()
    {
        if (SelectedItems.Count > 1)
        {
            return string.Join("\n", SelectedItems.OfType<JsonGridItem>().Select(x => $"{x.Key}\t{x.Value}"));
        }

        if (SelectedItem is JsonGridItem item)
        {
            return $"{item.Key}\t{item.Value}";
        }

        return null;
    }
    
    private void DoSelectAll()
    {
        if (ItemsSource is not IList<JsonGridItem> items) return;
        SelectedItems.Clear();
        foreach (var item in items)
            SelectedItems.Add(item);
    }

    private void CopySelection()
    {
        var text = GetSelectedText();
        if (!string.IsNullOrEmpty(text))
        {
            App.Services.GetRequiredService<IClipboardService>().SetText(text);
            var subtitle = SelectedItems.Count == 1
                ? text.Replace("\t", "  ")
                : $"{SelectedItems.Count} {Category}";
            _ = Toast.Show(this, "Copied to clipboard", subtitle);
        }
    }
}
