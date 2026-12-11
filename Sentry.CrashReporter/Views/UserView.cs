using System.Text.Json.Nodes;
using System.Windows.Input;
using Sentry.CrashReporter.Controls;

namespace Sentry.CrashReporter.Views;

using JsonGridData = IList<KeyValuePair<string, JsonNode>>;

public class UserView : UserControl
{
    // https://develop.sentry.dev/sdk/foundations/envelopes/event-payloads/user/
    private static readonly string[] Keys = ["id", "username", "email", "ip_address"];

    public static readonly DependencyProperty UserProperty = DependencyProperty.Register(
        nameof(User), typeof(JsonGridData), typeof(UserView), new PropertyMetadata(null, OnUserChanged));

    public JsonGridData? User
    {
        get => (JsonGridData?)GetValue(UserProperty);
        set => SetValue(UserProperty, value);
    }

    public static readonly DependencyProperty EditedCommandProperty = DependencyProperty.Register(
        nameof(EditedCommand), typeof(ICommand), typeof(UserView), new PropertyMetadata(null));

    public ICommand? EditedCommand
    {
        get => (ICommand?)GetValue(EditedCommandProperty);
        set => SetValue(EditedCommandProperty, value);
    }

    private readonly JsonGrid _grid;

    public UserView()
    {
        _grid = new JsonGrid { IsReadOnly = false }
            .EditableKeys(Keys)
            .OnEdited(() => EditedCommand?.Execute(null));

        this.Content(_grid);

        // The grid toggles its accelerators by its own Visibility
        RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => _grid.Visibility = Visibility);
    }

    private static void OnUserChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is UserView view)
        {
            view._grid.Data = view.User;
        }
    }
}
