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

    [Theory]
    [InlineData("vi-VN", "0,00000000000000000000000000001", true, false)]
    [InlineData("en-US", "1.000000000000000000000000000001", false, false)]
    [InlineData("vi-VN", "99999999999999,9999", false, true)]
    [InlineData("en-US", "100000000000000", false, false)]
    [InlineData("en-US", "100000000000000", true, true)]
    [InlineData("vi-VN", "999999999999999,9999", true, true)]
    [InlineData("vi-VN", "1000000000000000", true, false)]
    [InlineData("en-US", "-0.01", true, false)]
    [InlineData("en-US", "0", true, true)]
    [InlineData("en-US", "0", false, false)]
    [InlineData("vi-VN", "1,25000000000000000000000000000000000", false, true)]
    public void QuantityAndPriceRequireAnExactlyRepresentableSalesValue(string name, string raw, bool price, bool accepted)
    {
        var culture = CultureInfo.GetCultureInfo(name);
        var row = new SalesLineVm(7, "cái", culture: culture);
        var cell = price ? row.UnitPrice : row.Qty;
        var before = cell.Value;
        cell.Begin(cell.RawText, 0);
        cell.UpdateRaw(raw, raw.Length, false);
        Assert.Equal(accepted ? EditResult.Committed : EditResult.Invalid, cell.Commit(culture));
        Assert.Equal(raw, cell.RawText);
        Assert.Equal(accepted ? 1 : 0, cell.CommitCount);
        if (accepted)
        {
            Assert.Equal(decimal.Parse(raw, culture), cell.Value);
            Assert.InRange((decimal.GetBits(cell.Value)[3] >> 16) & 0xff, 0, 4);
        }
        else
        {
            Assert.Equal(before, cell.Value);
            Assert.Throws<InvalidOperationException>(() => SubmittedLines.Capture([row]));
        }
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
