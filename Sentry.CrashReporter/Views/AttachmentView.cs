using CommunityToolkit.Mvvm.Input;
using Sentry.CrashReporter.Controls;
using Sentry.CrashReporter.Converters;
using Sentry.CrashReporter.Extensions;
using Sentry.CrashReporter.ViewModels;

namespace Sentry.CrashReporter.Views;

public class AttachmentView : ReactiveUserControl<AttachmentViewModel>
{
    public static readonly DependencyProperty EnvelopeProperty = DependencyProperty.Register(
        nameof(Envelope), typeof(Envelope), typeof(AttachmentView), new PropertyMetadata(null));

    public Envelope? Envelope
    {
        get => (Envelope)GetValue(EnvelopeProperty);
        set => SetValue(EnvelopeProperty, value);
    }

    private readonly AttachmentGrid _grid;

    public AttachmentView()
    {
        ViewModel = new AttachmentViewModel();
        this.WhenActivated(d =>
        {
            this.WhenAnyValue(v => v.Envelope)
                .BindTo(ViewModel, vm => vm.Envelope)
                .DisposeWith(d);
        });

        _grid = new AttachmentGrid()
            .OnLaunch(a => _ = ViewModel?.Launch(a))
            .OnRemove(a => ViewModel?.Remove(a));

        this.Content(new UserControl()
            .DataContext(ViewModel, (view, vm) => view
                .Content(new Grid()
                    .Children(
                        _grid.Data(x => x.Binding(() => vm.Attachments)),
                        new PlaceholderView()
                            .Icon(FA.Paperclip)
                            .Title("No attachments")
                            .Subtitle("Add logs, screenshots, or other files to the report.")
                            .ActionButtonContent("Add attachment")
                            .ActionButtonCommand(x => x.Binding(() => vm.AddCommand))
                            .Visibility(x => x.Binding(() => vm.Attachments)
                                .Convert(a => a is { Count: 0 } ? Visibility.Visible : Visibility.Collapsed)),
                        new Button()
                            .Name("addButton")
                            .Content(new FontAwesomeIcon(FA.Plus).FontSize(12))
                            .Command(x => x.Binding(() => vm.AddCommand))
                            .HorizontalAlignment(HorizontalAlignment.Right)
                            .VerticalAlignment(VerticalAlignment.Top)
                            .Margin(4, 4)
                            .Padding(8, 4)
                            .Opacity(0.6)
                            .ToolTip("Add attachment")))));

        // The grid's keyboard accelerators are enabled only while the grid itself is visible
        RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => _grid.Visibility = Visibility);
    }
}

internal class AttachmentGrid : DataGrid
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data), typeof(List<Attachment>), typeof(AttachmentGrid), new PropertyMetadata(null, OnDataChanged));

    public List<Attachment>? Data
    {
        get => (List<Attachment>?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public event Action<Attachment>? Launch;
    public event Action<Attachment>? Remove;

    public AttachmentGrid OnLaunch(Action<Attachment> handler)
    {
        Launch += handler;
        return this;
    }

    public AttachmentGrid OnRemove(Action<Attachment> handler)
    {
        Remove += handler;
        return this;
    }

    private static void OnDataChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AttachmentGrid grid)
        {
            grid.ItemsSource = e.NewValue as List<Attachment>;
        }
    }

    private readonly MenuFlyoutItem _removeItem;

    public AttachmentGrid()
    {
        DataContextChanged += (_, _) => TryAutoBind();
        DoubleTapped += OnDoubleTapped;
        RightTapped += OnRightTapped;

        this.AsDataTable();
        SelectionMode = DataGridSelectionMode.Single;
        ItemsSource = Data;

        _removeItem = new MenuFlyoutItem
        {
            Text = "Remove",
            Command = new RelayCommand(RemoveSelected)
        };

        ContextFlyout = new MenuFlyout
        {
            Items =
            {
                new MenuFlyoutItem
                {
                    Text = "Open",
                    Command = new RelayCommand(LaunchSelected)
                },
                _removeItem
            }
        };

        KeyboardAccelerators.Add(CreateRemoveAccelerator(VirtualKey.Delete));
        KeyboardAccelerators.Add(CreateRemoveAccelerator(VirtualKey.Back));

        RegisterPropertyChangedCallback(VisibilityProperty, (_, _) =>
        {
            foreach (var accelerator in KeyboardAccelerators)
            {
                accelerator.IsEnabled = Visibility == Visibility.Visible;
            }
        });

        Columns.Add(new DataGridTemplateColumn
        {
            Header = "Filename",
            Width = new DataGridLength(1, DataGridLengthUnitType.Star),
            CellTemplate = DataTemplateHelpers.DataTemplate(() => CreateCell(() =>
                new TextBlock()
                    .WithSourceCodePro()
                    .Margin(new Thickness(8, 0))
                    .VerticalAlignment(VerticalAlignment.Center)
                    .Text(x => x.Binding("Filename"))))
        });

        Columns.Add(new DataGridTemplateColumn
        {
            Header = "Size",
            MinWidth = 120,
            Width = DataGridLength.Auto,
            CellTemplate = DataTemplateHelpers.DataTemplate(() => CreateCell(() =>
                new TextBlock()
                    .WithSourceCodePro()
                    .Margin(new Thickness(8, 0))
                    .VerticalAlignment(VerticalAlignment.Center)
                    .Text(x => x.Binding("Size").Converter(new FileSizeConverter()))))
        });
    }

    // An attachment that failed to upload is shown in the error color, with the error as a tooltip
    private static Grid CreateCell(Func<TextBlock> text) =>
        new Grid().Children(
            text().Visibility(x => x.Binding("UploadError")
                .Convert<string?>(e => e is null ? Visibility.Visible : Visibility.Collapsed)),
            text().Foreground(ThemeResource.Get<Brush>("SystemErrorTextColor"))
                .ToolTipService(x => x.ToolTip(t => t.Binding("UploadError")))
                .Visibility(x => x.Binding("UploadError")
                    .Convert<string?>(e => e is null ? Visibility.Collapsed : Visibility.Visible)));

    private void TryAutoBind()
    {
        if (ReadLocalValue(DataProperty) == DependencyProperty.UnsetValue &&
            DataContext is List<Attachment> data)
        {
            Data = data;
        }
    }

    private void OnRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: Attachment item } && ItemsSource is List<Attachment> items)
        {
            SelectedIndex = items.IndexOf(item);
            _removeItem.IsEnabled = !item.IsMinidump;
        }
    }

    private void OnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        LaunchSelected();
    }

    private void LaunchSelected()
    {
        if (SelectedItem is Attachment attachment)
        {
            Launch?.Invoke(attachment);
        }
    }

    private void RemoveSelected()
    {
        if (SelectedItem is Attachment attachment)
        {
            Remove?.Invoke(attachment);
        }
    }

    private KeyboardAccelerator CreateRemoveAccelerator(VirtualKey key)
    {
        var accelerator = new KeyboardAccelerator { Key = key };
        accelerator.Invoked += (_, e) =>
        {
            if (SelectedItem is Attachment attachment && !attachment.IsMinidump)
            {
                e.Handled = true;
                Remove?.Invoke(attachment);
            }
        };
        return accelerator;
    }
}
