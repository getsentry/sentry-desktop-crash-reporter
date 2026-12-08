using System.Windows.Input;

namespace Sentry.CrashReporter.Controls;

public sealed class PlaceholderView : UserControl
{
    private readonly FontAwesomeIcon _icon;
    private readonly TextBlock _titleBlock;
    private readonly TextBlock _subtitleBlock;
    private readonly Button _actionButton;

    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon), typeof(string), typeof(PlaceholderView), new PropertyMetadata(null, OnPropertyChanged));

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(PlaceholderView), new PropertyMetadata(null, OnPropertyChanged));

    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(
        nameof(Subtitle), typeof(string), typeof(PlaceholderView), new PropertyMetadata(null, OnPropertyChanged));

    public static readonly DependencyProperty ActionButtonContentProperty = DependencyProperty.Register(
        nameof(ActionButtonContent), typeof(object), typeof(PlaceholderView), new PropertyMetadata(null, OnPropertyChanged));

    public static readonly DependencyProperty ActionButtonCommandProperty = DependencyProperty.Register(
        nameof(ActionButtonCommand), typeof(ICommand), typeof(PlaceholderView), new PropertyMetadata(null, OnPropertyChanged));

    public string? Icon
    {
        get => (string?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public string? Title
    {
        get => (string?)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Subtitle
    {
        get => (string?)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public object? ActionButtonContent
    {
        get => GetValue(ActionButtonContentProperty);
        set => SetValue(ActionButtonContentProperty, value);
    }

    public ICommand? ActionButtonCommand
    {
        get => (ICommand?)GetValue(ActionButtonCommandProperty);
        set => SetValue(ActionButtonCommandProperty, value);
    }

    public PlaceholderView()
    {
        _icon = new FontAwesomeIcon()
            .FontSize(32)
            .Foreground(ThemeResource.Get<Brush>("TextFillColorSecondaryBrush"));

        _titleBlock = new TextBlock()
            .Style(ThemeResource.Get<Style>("BodyStrongTextBlockStyle"))
            .HorizontalAlignment(HorizontalAlignment.Center);

        _subtitleBlock = new TextBlock()
            .Foreground(ThemeResource.Get<Brush>("TextFillColorSecondaryBrush"))
            .HorizontalAlignment(HorizontalAlignment.Center)
            .TextAlignment(TextAlignment.Center)
            .TextWrapping(TextWrapping.Wrap);

        _actionButton = new Button()
            .HorizontalAlignment(HorizontalAlignment.Center)
            .Margin(0, 8, 0, 0);

        Content = new StackPanel()
            .HorizontalAlignment(HorizontalAlignment.Center)
            .VerticalAlignment(VerticalAlignment.Center)
            .Spacing(8)
            .Children(
                _icon,
                _titleBlock,
                _subtitleBlock,
                _actionButton
            );
    }

    private static void OnPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PlaceholderView view)
        {
            view.Update();
        }
    }

    private void Update()
    {
        _icon.Solid = Icon;
        _titleBlock.Text = Title ?? string.Empty;
        _subtitleBlock.Text = Subtitle ?? string.Empty;
        _actionButton.Content = ActionButtonContent;
        _actionButton.Command = ActionButtonCommand;
    }
}
