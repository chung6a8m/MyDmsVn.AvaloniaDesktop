using System.Globalization;
using GridLookupDock.Spike.Editing;

namespace GridLookupDock.Spike.Tests;

public sealed class EditCellTests
{
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    [Theory]
    [InlineData("")]
    [InlineData("-")]
    [InlineData(",")]
    [InlineData("2,")]
    [InlineData("2.25")]
    public void InvalidCommit_RetainsTextCaretAndPreviousValue(string text)
    {
        var cell = new EditCellController(3m, Vietnamese);
        cell.Begin("3", 1);
        cell.UpdateRaw(text, text.Length, false);
        Assert.Equal(EditResult.Invalid, cell.Commit(Vietnamese));
        Assert.True(cell.IsEditing);
        Assert.Equal((text, text.Length, 3m, 0), (cell.RawText, cell.Caret, cell.Value, cell.CommitCount));
        cell.Cancel();
        Assert.Equal(("3", 1, 3m), (cell.RawText, cell.Caret, cell.Value));
    }

    [Theory]
    [InlineData("vi-VN", "1,25")]
    [InlineData("en-US", "1.25")]
    public void CultureSpecificDecimal_ExportsInvariantValue(string name, string input)
    {
        var culture = CultureInfo.GetCultureInfo(name);
        var line = new SalesLineVm(41, "hộp", culture: culture);
        line.Qty.Begin("1", 0);
        line.Qty.UpdateRaw(input, 4, false);
        Assert.Throws<InvalidOperationException>(() => SubmittedLines.Capture([line]));
        Assert.Equal(EditResult.Committed, line.Qty.Commit(culture));
        Assert.Equal("1.25", Assert.Single(SubmittedLines.Capture([line]).Lines).Qty.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void EnterDuringComposition_LeavesFinalTextForExplicitCommit()
    {
        var line = new SalesLineVm(28, "cái", culture: Vietnamese);
        line.Qty.Begin("1", 1);
        line.Qty.UpdateRaw("21", 1, true);
        Assert.Equal(EditResult.PendingComposition, line.Qty.Commit(Vietnamese));
        Assert.Throws<InvalidOperationException>(() => SubmittedLines.Capture([line]));
        line.Qty.UpdateRaw("2,5", 3, false);
        Assert.True(line.Qty.IsEditing);
        Assert.Equal(0, line.Qty.CommitCount);
        Assert.Equal(EditResult.Committed, line.Qty.Commit(Vietnamese));
        Assert.Equal(2.5m, line.Qty.Value);
        Assert.Equal(1, line.Qty.CommitCount);
    }
}
