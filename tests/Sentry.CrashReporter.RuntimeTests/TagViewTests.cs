using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI.UI.Controls;

namespace Sentry.CrashReporter.RuntimeTests;

[TestClass]
[RunsOnUIThread]
public class TagViewTests : RuntimeTestBase
{
    [TestMethod]
    public async Task TagView_AddButton_IsDisabledWithoutTags()
    {
        // Act
        var view = new TagView();
        await LoadTestContent(view);

        // Assert
        var addButton = view.FindFirstDescendant<Button>("addButton");
        Assert.IsNotNull(addButton);
        Assert.IsFalse(addButton.IsEnabled);
    }

    [TestMethod]
    public async Task TagView_AddButton_AddsTag()
    {
        // Arrange
        var tags = new JsonObject { ["tag_key"] = "tag_value" };
        var edited = 0;
        var view = new TagView().Tags(tags!).EditedCommand(new RelayCommand(() => edited++));
        await LoadTestContent(view);

        // Act
        var addButton = view.FindFirstDescendant<Button>("addButton");
        Assert.IsNotNull(addButton);
        Assert.IsTrue(addButton.IsEnabled);
        addButton.Command.Execute(null);
        await UnitTestsUIContentHelper.WaitForIdle();
        var editor = view.FindFirstDescendant<TextBox>();
        Assert.IsNotNull(editor);
        editor.Text = "ticket";
        Assert.IsTrue(view.FindFirstDescendant<JsonGrid>()!.CommitEdit());
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.AreEqual("""{"tag_key":"tag_value","ticket":""}""", tags.ToJsonString());
        Assert.AreEqual(1, edited);
    }

    [TestMethod]
    public async Task TagView_TapOtherRow_DropsUnnamedTag()
    {
        // Arrange
        var tags = new JsonObject { ["tag_key"] = "tag_value" };
        var view = new TagView().Tags(tags!);
        await LoadTestContent(view);
        await AddTag(view);

        // Act
        InputInjectorHelper.Current.Tap(view.FindFirstDescendant<TextBlock>(tb => tb.Text == "tag_value")!);
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.IsNull(view.FindFirstDescendant<TextBox>());
        Assert.AreEqual(1, ((IList<JsonGridItem>)view.FindFirstDescendant<JsonGrid>()!.ItemsSource).Count);
        Assert.AreEqual("""{"tag_key":"tag_value"}""", tags.ToJsonString());
    }

    [TestMethod]
    public async Task TagView_TapEmptySpace_AddsTag()
    {
        // Arrange
        var tags = new JsonObject { ["tag_key"] = "tag_value" };
        var view = new TagView().Tags(tags!);
        await LoadTestContent(view);
        var editor = await AddTag(view);
        editor.Text = "ticket";

        // Act
        var bounds = view.TransformToVisual(null).TransformBounds(new(0, 0, view.ActualWidth, view.ActualHeight));
        InputInjectorHelper.Current.TapCoordinates(bounds.X + bounds.Width / 2, bounds.Bottom - 10);
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.IsNull(view.FindFirstDescendant<TextBox>());
        Assert.AreEqual("""{"tag_key":"tag_value","ticket":""}""", tags.ToJsonString());
    }

    [TestMethod]
    public async Task TagView_TapOutside_DropsUnnamedTag()
    {
        // Arrange
        var tags = new JsonObject { ["tag_key"] = "tag_value" };
        var view = new TagView().Tags(tags!);
        var outside = new Border().Height(50).Background(new SolidColorBrush(Colors.Transparent));
        await LoadTestContent(new StackPanel().Children(view.Height(200), outside));
        await AddTag(view);

        // Act
        InputInjectorHelper.Current.Tap(outside);
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.IsNull(view.FindFirstDescendant<TextBox>());
        Assert.AreEqual(1, ((IList<JsonGridItem>)view.FindFirstDescendant<JsonGrid>()!.ItemsSource).Count);
        Assert.AreEqual("""{"tag_key":"tag_value"}""", tags.ToJsonString());
    }

    [TestMethod]
    public async Task TagView_TapOutside_KeepsExistingTagEditing()
    {
        // Arrange
        var tags = new JsonObject { ["tag_key"] = "tag_value" };
        var view = new TagView().Tags(tags!);
        var outside = new Border().Height(50).Background(new SolidColorBrush(Colors.Transparent));
        await LoadTestContent(new StackPanel().Children(view.Height(200), outside));
        var editor = await AddTag(view);
        editor.Text = "tag_key";

        // Act
        InputInjectorHelper.Current.Tap(outside);
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.AreSame(editor, view.FindFirstDescendant<TextBox>());
        Assert.AreEqual(2, ((IList<JsonGridItem>)view.FindFirstDescendant<JsonGrid>()!.ItemsSource).Count);
        Assert.AreEqual("""{"tag_key":"tag_value"}""", tags.ToJsonString());
    }

    [TestMethod]
    public async Task TagView_DisablesKeyboardAcceleratorsWhileCollapsed()
    {
        // Arrange
        var tags = new JsonObject { ["tag_key"] = "tag_value" };
        var view = new TagView().Tags(tags!);
        await LoadTestContent(view);
        var grid = view.FindFirstDescendant<JsonGrid>()!;

        // Act
        view.Visibility = Visibility.Collapsed;

        // Assert
        Assert.IsTrue(grid.KeyboardAccelerators.All(a => !a.IsEnabled));
        view.Visibility = Visibility.Visible;
        Assert.IsTrue(grid.KeyboardAccelerators.All(a => a.IsEnabled));
    }

    [TestMethod]
    public async Task TagView_Placeholder_HidesWhileAddingTag()
    {
        // Arrange
        var tags = new JsonObject();
        var view = new TagView().Tags(tags!);
        await LoadTestContent(view);
        var placeholder = view.FindFirstDescendant<PlaceholderView>();
        Assert.IsNotNull(placeholder);
        Assert.AreEqual(Visibility.Visible, placeholder.Visibility);

        // Act
        placeholder.ActionButtonCommand!.Execute(null);
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.IsNotNull(view.FindFirstDescendant<TextBox>());
        Assert.AreEqual(Visibility.Collapsed, placeholder.Visibility);
        Assert.IsTrue(view.FindFirstDescendant<JsonGrid>()!.CancelEdit(DataGridEditingUnit.Cell));
        await UnitTestsUIContentHelper.WaitForIdle();
        Assert.AreEqual(Visibility.Visible, placeholder.Visibility);
    }

    private static async Task<TextBox> AddTag(TagView view)
    {
        view.FindFirstDescendant<Button>("addButton")!.Command.Execute(null);
        await UnitTestsUIContentHelper.WaitForIdle();
        var editor = view.FindFirstDescendant<TextBox>();
        Assert.IsNotNull(editor);
        return editor;
    }
}
