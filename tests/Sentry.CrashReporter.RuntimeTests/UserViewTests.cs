using CommunityToolkit.Mvvm.Input;

namespace Sentry.CrashReporter.RuntimeTests;

[TestClass]
[RunsOnUIThread]
public class UserViewTests : RuntimeTestBase
{
    [TestMethod]
    public async Task UserView_ListsKnownKeys()
    {
        // Arrange
        var user = new JsonObject { ["username"] = "nobody", ["segment"] = "beta" };

        // Act
        var view = new UserView().User(user!);
        await LoadTestContent(view);

        // Assert
        var items = (IList<JsonGridItem>)view.FindFirstDescendant<JsonGrid>()!.ItemsSource;
        CollectionAssert.AreEqual(new[] { "id", "username", "email", "ip_address", "segment" },
            items.Select(x => x.Key).ToArray());
    }

    [TestMethod]
    public async Task UserView_EditsUser()
    {
        // Arrange
        var user = new JsonObject { ["username"] = "nobody" };
        var edited = 0;
        var view = new UserView().User(user!).EditedCommand(new RelayCommand(() => edited++));
        await LoadTestContent(view);
        var grid = view.FindFirstDescendant<JsonGrid>()!;

        // Act
        grid.SelectedIndex = 2;
        grid.CurrentColumn = grid.Columns[1];
        Assert.IsTrue(grid.BeginEdit());
        await UnitTestsUIContentHelper.WaitForIdle();
        var editor = view.FindFirstDescendant<TextBox>();
        Assert.IsNotNull(editor);
        editor.Text = "nobody@example.com";
        Assert.IsTrue(grid.CommitEdit());
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.AreEqual("""{"username":"nobody","email":"nobody@example.com"}""", user.ToJsonString());
        Assert.AreEqual(1, edited);
    }
}
