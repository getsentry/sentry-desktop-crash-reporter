using CommunityToolkit.WinUI.UI.Controls;
using Windows.System;

namespace Sentry.CrashReporter.RuntimeTests;

[TestClass]
[RunsOnUIThread]
public class JsonGridTests : RuntimeTestBase
{
    [TestMethod]
    public void JsonGrid_CanBeCreated()
    {
        // Act
        var grid = new JsonGrid();

        // Assert
        Assert.IsNotNull(grid);
        Assert.AreEqual(2, grid.Columns.Count);
    }

    [TestMethod]
    public async Task JsonGrid_UpdatesWithData()
    {
        // Arrange
        var json = JsonNode.Parse("""{"key":"value","another_key":123}""")!.AsObject();

        // Act
        var grid = new JsonGrid().Data(json!);
        await LoadTestContent(grid);

        // Assert
        Assert.IsNotNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "key"));
        Assert.IsNotNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "value"));
        Assert.IsNotNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "another_key"));
        Assert.IsNotNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "123"));
    }

    [TestMethod]
    public async Task JsonGrid_HandlesNullJsonValue()
    {
        // Arrange
        var json = JsonNode.Parse("""{"key":null}""")!.AsObject();

        // Act
        var grid = new JsonGrid().Data(json!);
        await LoadTestContent(grid);

        // Assert
        Assert.IsNotNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "key"));
        Assert.IsNotNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == string.Empty));
    }

    [TestMethod]
    public async Task JsonGrid_ClearsWithNullData()
    {
        // Arrange
        var json = JsonNode.Parse("""{"key":"value"}""")!.AsObject();

        // Act
        var grid = new JsonGrid().Data(json!);
        await LoadTestContent(grid);
        grid.Data = null;
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.IsNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "key"));
        Assert.IsNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "value"));
    }

    [TestMethod]
    public async Task JsonGrid_BindsToDataContext()
    {
        // Arrange
        var json = JsonNode.Parse("""{"key":"value","another_key":123}""")!.AsObject();

        // Act
        var grid = new JsonGrid().DataContext(json);
        await LoadTestContent(grid);

        // Assert
        Assert.AreSame(json!, grid.Data);
        Assert.IsNotNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "key"));
        Assert.IsNotNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "value"));
        Assert.IsNotNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "another_key"));
        Assert.IsNotNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "123"));
    }

    [TestMethod]
    public async Task JsonGrid_SelectsItemOnSelection()
    {
        // Arrange
        var json = JsonNode.Parse("""{"first":"value1","second":"value2"}""")!.AsObject();

        // Act
        var grid = new JsonGrid().Data(json!);
        await LoadTestContent(grid);
        grid.SelectedIndex = 1;
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.IsNotNull(grid.SelectedItem);
        var selectedItem = (JsonGridItem)grid.SelectedItem;
        Assert.AreEqual("second", selectedItem.Key);
        Assert.AreEqual("value2", selectedItem.Value?.ToString());
    }

    [TestMethod]
    public async Task JsonGrid_HasContextMenu()
    {
        // Arrange
        var json = JsonNode.Parse("""{"key":"value"}""")!.AsObject();

        // Act
        var grid = new JsonGrid().Data(json!);
        await LoadTestContent(grid);

        // Assert
        Assert.IsNotNull(grid.ContextFlyout);
        Assert.IsInstanceOfType<MenuFlyout>(grid.ContextFlyout);
        var menu = (MenuFlyout)grid.ContextFlyout;
        Assert.HasCount(3, menu.Items);
        Assert.AreEqual("Copy", ((MenuFlyoutItem)menu.Items[0]).Text);
        Assert.AreEqual("Select All", ((MenuFlyoutItem)menu.Items[1]).Text);
        Assert.AreEqual("Remove", ((MenuFlyoutItem)menu.Items[2]).Text);
    }

    [TestMethod]
    public async Task JsonGrid_GetSelectedText_ReturnsRow()
    {
        // Arrange
        var json = JsonNode.Parse("""{"mykey":"myvalue"}""")!.AsObject();

        // Act
        var grid = new JsonGrid().Data(json!);
        await LoadTestContent(grid);
        grid.SelectedIndex = 0;
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        var selectedText = grid.GetSelectedText();
        Assert.AreEqual("mykey\tmyvalue", selectedText);
    }

    [TestMethod]
    public async Task JsonGrid_HasKeyboardAccelerators()
    {
        // Act
        var grid = new JsonGrid();
        await LoadTestContent(grid);

        // Assert
        var accelerators = grid.KeyboardAccelerators;
        Assert.AreEqual(5, accelerators.Count);
        Assert.IsNotNull(accelerators.FirstOrDefault(a => a.Key == Windows.System.VirtualKey.C));
        Assert.IsNotNull(accelerators.FirstOrDefault(a => a.Key == Windows.System.VirtualKey.A));
        Assert.IsNotNull(accelerators.FirstOrDefault(a => a.Key == Windows.System.VirtualKey.Escape));
        Assert.IsNotNull(accelerators.FirstOrDefault(a => a.Key == Windows.System.VirtualKey.Delete));
        Assert.IsNotNull(accelerators.FirstOrDefault(a => a.Key == Windows.System.VirtualKey.Back));
    }

    [TestMethod]
    public async Task JsonGrid_GetSelectedText_ReturnsNull_WhenNoSelection()
    {
        // Arrange
        var json = JsonNode.Parse("""{"mykey":"myvalue"}""")!.AsObject();

        // Act
        var grid = new JsonGrid().Data(json!);
        await LoadTestContent(grid);

        // Assert
        var selectedText = grid.GetSelectedText();
        Assert.IsNull(selectedText);
    }

    [TestMethod]
    public async Task JsonGrid_GetSelectedText_ReturnsMultipleRows()
    {
        // Arrange
        var json = JsonNode.Parse("""{"first":"value1","second":"value2","third":"value3"}""")!.AsObject();

        // Act
        var grid = new JsonGrid().Data(json!);
        await LoadTestContent(grid);
        var items = (IList<JsonGridItem>)grid.ItemsSource;
        grid.SelectedItems.Add(items[0]);
        grid.SelectedItems.Add(items[1]);
        grid.SelectedItems.Add(items[2]);
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        var selectedText = grid.GetSelectedText();
        Assert.AreEqual("first\tvalue1\nsecond\tvalue2\nthird\tvalue3", selectedText);
    }

    [TestMethod]
    public async Task JsonGrid_CopySelection_CopiesToClipboard()
    {
        // Arrange
        var json = JsonNode.Parse("""{"testkey":"testvalue"}""")!.AsObject();
        var mockRuntime = MockRuntime();

        // Act
        var grid = new JsonGrid().Data(json!);
        await LoadTestContent(grid);
        grid.SelectedIndex = 0;
        await UnitTestsUIContentHelper.WaitForIdle();

        var menu = (MenuFlyout)grid.ContextFlyout!;
        var copyItem = (MenuFlyoutItem)menu.Items[0];
        copyItem.Command?.Execute(null);
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        mockRuntime.Clipboard.Verify(c => c.SetText("testkey\ttestvalue"), Times.Once);
    }

    [TestMethod]
    public async Task JsonGrid_FormatsSizeKeys()
    {
        // Arrange
        var json = JsonNode.Parse("""{"size":1536,"other":1536}""")!.AsObject();

        // Act
        var grid = new JsonGrid().SizeKeys(["size"]).Data(json!);
        await LoadTestContent(grid);

        // Assert
        Assert.IsNotNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "1.5 KiB"));
        Assert.IsNotNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "1536"));
    }

    [TestMethod]
    public async Task JsonGrid_GetSelectedText_ReturnsRawSize()
    {
        // Arrange
        var json = JsonNode.Parse("""{"size":1536}""")!.AsObject();

        // Act
        var grid = new JsonGrid().SizeKeys(["size"]).Data(json!);
        await LoadTestContent(grid);
        grid.SelectedIndex = 0;
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        var selectedText = grid.GetSelectedText();
        Assert.AreEqual("size\t1536", selectedText);
    }

    [TestMethod]
    public async Task JsonGrid_IsReadOnlyByDefault()
    {
        // Arrange
        var json = JsonNode.Parse("""{"key":"value"}""")!.AsObject();

        // Act
        var grid = new JsonGrid().Data(json!);
        await LoadTestContent(grid);
        grid.SelectedIndex = 0;
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.IsTrue(grid.IsReadOnly);
        Assert.IsFalse(grid.BeginEdit());
    }

    [TestMethod]
    public async Task JsonGrid_EditsValue()
    {
        // Arrange
        var json = JsonNode.Parse("""{"key":"value"}""")!.AsObject();
        var edited = 0;
        var grid = new JsonGrid { IsReadOnly = false }.Data(json!).OnEdited(() => edited++);
        await LoadTestContent(grid);

        // Act
        var editor = await BeginEdit(grid, row: 0, column: 1);
        editor.Text = "edited";
        Assert.IsTrue(grid.CommitEdit());
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.AreEqual("""{"key":"edited"}""", json.ToJsonString());
        Assert.AreEqual(1, edited);
        Assert.IsNotNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "edited"));
    }

    [TestMethod]
    public async Task JsonGrid_EditsKey()
    {
        // Arrange
        var json = JsonNode.Parse("""{"first":"value1","second":"value2"}""")!.AsObject();
        var grid = new JsonGrid { IsReadOnly = false }.Data(json!);
        await LoadTestContent(grid);

        // Act
        var editor = await BeginEdit(grid, row: 0, column: 0);
        editor.Text = "renamed";
        Assert.IsTrue(grid.CommitEdit());
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.AreEqual("""{"renamed":"value1","second":"value2"}""", json.ToJsonString());
        Assert.IsNotNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "renamed"));
    }

    [TestMethod]
    public async Task JsonGrid_DiscardsEmptyKey()
    {
        // Arrange
        var json = JsonNode.Parse("""{"first":"value1","second":"value2"}""")!.AsObject();
        var edited = 0;
        var grid = new JsonGrid { IsReadOnly = false }.Data(json!).OnEdited(() => edited++);
        await LoadTestContent(grid);

        // Act
        var editor = await BeginEdit(grid, row: 0, column: 0);
        editor.Text = string.Empty;

        // Assert
        Assert.IsTrue(grid.CommitEdit());
        await UnitTestsUIContentHelper.WaitForIdle();
        Assert.AreEqual("""{"first":"value1","second":"value2"}""", json.ToJsonString());
        Assert.AreEqual(0, edited);
        Assert.IsNotNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "first"));
    }

    [TestMethod]
    public async Task JsonGrid_KeepsEditingExistingKey()
    {
        // Arrange
        var json = JsonNode.Parse("""{"first":"value1","second":"value2"}""")!.AsObject();
        var edited = 0;
        var grid = new JsonGrid { IsReadOnly = false }.Data(json!).OnEdited(() => edited++);
        await LoadTestContent(grid);

        // Act
        var editor = await BeginEdit(grid, row: 0, column: 0);
        editor.Text = "second";

        // Assert
        Assert.IsFalse(grid.CommitEdit());
        await UnitTestsUIContentHelper.WaitForIdle();
        Assert.AreSame(editor, grid.FindFirstDescendant<TextBox>());
        Assert.AreEqual("""{"first":"value1","second":"value2"}""", json.ToJsonString());
        Assert.AreEqual(0, edited);
    }

    [TestMethod]
    public async Task JsonGrid_AddItem()
    {
        // Arrange
        var json = JsonNode.Parse("""{"key":"value"}""")!.AsObject();
        var edited = 0;
        var grid = new JsonGrid { IsReadOnly = false }.Data(json!).OnEdited(() => edited++);
        await LoadTestContent(grid);

        // Act
        grid.AddItem();
        await UnitTestsUIContentHelper.WaitForIdle();
        var editor = grid.FindFirstDescendant<TextBox>();
        Assert.IsNotNull(editor);
        editor.Text = "added";
        Assert.IsTrue(grid.CommitEdit());
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.AreEqual("""{"key":"value","added":""}""", json.ToJsonString());
        Assert.AreEqual(1, edited);
        Assert.IsNotNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "added"));
    }

    [TestMethod]
    public async Task JsonGrid_AddItem_Cancel()
    {
        // Arrange
        var json = JsonNode.Parse("""{"key":"value"}""")!.AsObject();
        var grid = new JsonGrid { IsReadOnly = false }.Data(json!);
        await LoadTestContent(grid);

        // Act
        grid.AddItem();
        await UnitTestsUIContentHelper.WaitForIdle();
        Assert.AreEqual(2, ((IList<JsonGridItem>)grid.ItemsSource).Count);
        Assert.IsTrue(grid.CancelEdit(DataGridEditingUnit.Cell));
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.AreEqual(1, ((IList<JsonGridItem>)grid.ItemsSource).Count);
        Assert.AreEqual("""{"key":"value"}""", json.ToJsonString());
    }

    [TestMethod]
    public async Task JsonGrid_AddItem_WhileDroppingEmptyKey()
    {
        // Arrange
        var json = JsonNode.Parse("""{"key":"value"}""")!.AsObject();
        var grid = new JsonGrid { IsReadOnly = false }.Data(json!);
        await LoadTestContent(grid);
        var items = (IList<JsonGridItem>)grid.ItemsSource;

        // Act
        grid.AddItem();
        await UnitTestsUIContentHelper.WaitForIdle();
        var dropped = items[1];
        Assert.IsTrue(grid.CommitEdit());
        grid.AddItem();
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.AreEqual(2, items.Count);
        Assert.IsFalse(items.Contains(dropped));
        var editor = grid.FindFirstDescendant<TextBox>();
        Assert.IsNotNull(editor);
        Assert.AreEqual(items[1], editor.DataContext);
    }

    [TestMethod]
    public async Task JsonGrid_DisablesKeyboardAcceleratorsWhileEditing()
    {
        // Arrange
        var json = JsonNode.Parse("""{"key":"value"}""")!.AsObject();
        var grid = new JsonGrid { IsReadOnly = false }.Data(json!);
        await LoadTestContent(grid);

        // Act
        await BeginEdit(grid, row: 0, column: 1);

        // Assert
        Assert.IsTrue(grid.KeyboardAccelerators.All(a => !a.IsEnabled));
        Assert.IsTrue(grid.CancelEdit(DataGridEditingUnit.Cell));
        await UnitTestsUIContentHelper.WaitForIdle();
        Assert.IsTrue(grid.KeyboardAccelerators.All(a => a.IsEnabled));
    }

    [TestMethod]
    public async Task JsonGrid_ReadOnly_HidesRemove()
    {
        // Act
        var grid = new JsonGrid();
        await LoadTestContent(grid);

        // Assert
        Assert.AreEqual(Visibility.Collapsed, GetRemoveItem(grid).Visibility);
        Assert.IsTrue(grid.KeyboardAccelerators.Where(a => a.Key is VirtualKey.Delete or VirtualKey.Back).All(a => !a.IsEnabled));
    }

    [TestMethod]
    public async Task JsonGrid_RemovesSelected()
    {
        // Arrange
        var json = JsonNode.Parse("""{"first":"value1","second":"value2","third":"value3"}""")!.AsObject();
        var edited = 0;
        var grid = new JsonGrid { IsReadOnly = false }.Data(json!).OnEdited(() => edited++);
        await LoadTestContent(grid);
        var items = (IList<JsonGridItem>)grid.ItemsSource;
        grid.SelectedItems.Add(items[0]);
        grid.SelectedItems.Add(items[2]);

        // Act
        var removeItem = GetRemoveItem(grid);
        Assert.AreEqual(Visibility.Visible, removeItem.Visibility);
        removeItem.Command.Execute(null);
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.AreEqual("""{"second":"value2"}""", json.ToJsonString());
        Assert.AreEqual(1, items.Count);
        Assert.AreEqual(1, edited);
    }

    [TestMethod]
    public async Task JsonGrid_KeepsUnchangedNullValue()
    {
        // Arrange
        var json = JsonNode.Parse("""{"key":null}""")!.AsObject();
        var edited = 0;
        var grid = new JsonGrid { IsReadOnly = false }.Data(json!).OnEdited(() => edited++);
        await LoadTestContent(grid);

        // Act
        await BeginEdit(grid, row: 0, column: 1);
        Assert.IsTrue(grid.CommitEdit());
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.AreEqual("""{"key":null}""", json.ToJsonString());
        Assert.AreEqual(0, edited);
    }

    [TestMethod]
    public async Task JsonGrid_EditableKeys_ListsMissingKeys()
    {
        // Arrange
        var json = JsonNode.Parse("""{"other":"value","second":"value2"}""")!.AsObject();

        // Act
        var grid = new JsonGrid().EditableKeys(["first", "second"]).Data(json!);
        await LoadTestContent(grid);

        // Assert
        var items = (IList<JsonGridItem>)grid.ItemsSource;
        CollectionAssert.AreEqual(new[] { "first", "second", "other" }, items.Select(x => x.Key).ToArray());
        Assert.IsNull(items[0].Value);
    }

    [TestMethod]
    public async Task JsonGrid_EditableKeys_EditsValues()
    {
        // Arrange
        var json = JsonNode.Parse("""{"second":"value2"}""")!.AsObject();
        var edited = 0;
        var grid = new JsonGrid { IsReadOnly = false }.EditableKeys(["first", "second"]).Data(json!).OnEdited(() => edited++);
        await LoadTestContent(grid);

        // Act
        var editor = await BeginEdit(grid, row: 0, column: 1);
        editor.Text = "value1";
        Assert.IsTrue(grid.CommitEdit());
        await UnitTestsUIContentHelper.WaitForIdle();
        editor = await BeginEdit(grid, row: 1, column: 1);
        editor.Text = string.Empty;
        Assert.IsTrue(grid.CommitEdit());
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.AreEqual("""{"first":"value1"}""", json.ToJsonString());
        Assert.AreEqual(2, edited);
        Assert.AreEqual(2, ((IList<JsonGridItem>)grid.ItemsSource).Count);
    }

    [TestMethod]
    public async Task JsonGrid_EditableKeys_KeepsOtherCellsReadOnly()
    {
        // Arrange
        var json = JsonNode.Parse("""{"first":"value1","other":"value"}""")!.AsObject();
        var grid = new JsonGrid { IsReadOnly = false }.EditableKeys(["first"]).Data(json!);
        await LoadTestContent(grid);

        // Act & Assert
        grid.SelectedIndex = 0;
        grid.CurrentColumn = grid.Columns[0];
        Assert.IsFalse(grid.BeginEdit());
        grid.SelectedIndex = 1;
        grid.CurrentColumn = grid.Columns[1];
        Assert.IsFalse(grid.BeginEdit());
    }

    [TestMethod]
    public async Task JsonGrid_EditableKeys_RemovesSelectedValues()
    {
        // Arrange
        var json = JsonNode.Parse("""{"first":"value1","other":"value"}""")!.AsObject();
        var grid = new JsonGrid { IsReadOnly = false }.EditableKeys(["first"]).Data(json!);
        await LoadTestContent(grid);
        var items = (IList<JsonGridItem>)grid.ItemsSource;
        grid.SelectedItems.Add(items[0]);
        grid.SelectedItems.Add(items[1]);

        // Act
        GetRemoveItem(grid).Command.Execute(null);
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.AreEqual("""{"other":"value"}""", json.ToJsonString());
        Assert.AreEqual(2, items.Count);
        Assert.AreEqual("first", items[0].Key);
        Assert.IsNull(items[0].Value);
        Assert.IsNull(grid.FindFirstDescendant<TextBlock>(tb => tb.Text == "value1"));
        CollectionAssert.AreEquivalent(items.ToArray(), grid.SelectedItems.Cast<JsonGridItem>().ToArray());
    }

    private static MenuFlyoutItem GetRemoveItem(JsonGrid grid) =>
        ((MenuFlyout)grid.ContextFlyout).Items.OfType<MenuFlyoutItem>().Single(i => i.Text == "Remove");

    private static async Task<TextBox> BeginEdit(JsonGrid grid, int row, int column)
    {
        grid.SelectedIndex = row;
        grid.CurrentColumn = grid.Columns[column];
        Assert.IsTrue(grid.BeginEdit());
        await UnitTestsUIContentHelper.WaitForIdle();
        var editor = grid.FindFirstDescendant<TextBox>();
        Assert.IsNotNull(editor);
        return editor;
    }
}
