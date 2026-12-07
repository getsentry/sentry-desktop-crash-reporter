using CommunityToolkit.Mvvm.Input;

namespace Sentry.CrashReporter.RuntimeTests;

[TestClass]
[RunsOnUIThread]
public class PlaceholderViewTests : RuntimeTestBase
{
    [TestMethod]
    public async Task PlaceholderView_DisplaysContent()
    {
        // Arrange
        var invoked = 0;
        var command = new RelayCommand(() => invoked++);

        // Act
        var view = new PlaceholderView()
            .Title("No items")
            .Subtitle("Add an item.")
            .ActionButtonContent("Add")
            .ActionButtonCommand(command);
        await LoadTestContent(view);

        // Assert
        Assert.IsNotNull(view.FindFirstDescendant<TextBlock>(tb => tb.Text == "No items"));
        Assert.IsNotNull(view.FindFirstDescendant<TextBlock>(tb => tb.Text == "Add an item."));
        var button = view.FindFirstDescendant<Button>();
        Assert.IsNotNull(button);
        Assert.AreEqual("Add", button.Content);
        button.Command.Execute(null);
        Assert.AreEqual(1, invoked);
    }
}
