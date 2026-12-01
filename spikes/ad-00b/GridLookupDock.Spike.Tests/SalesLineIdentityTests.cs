using System.Globalization;
using GridLookupDock.Spike.Editing;

namespace GridLookupDock.Spike.Tests;

public sealed class SalesLineIdentityTests
{
    [Fact]
    public void SubmittedSnapshot_RetainsOrderAndLineIds()
    {
        var culture = CultureInfo.GetCultureInfo("en-US");
        var first = new SalesLineVm(22, "chai", culture: culture);
        var second = new SalesLineVm(22, "chai", 3, 1200, true, culture);
        Assert.NotEqual(first.LineId, second.LineId);
        Assert.Equal(0L, first.SaleLineId);
        Assert.Equal(0L, second.SaleLineId);
        List<SalesLineVm> lines = [second, first];
        var snapshot = SubmittedLines.Capture(lines);
        lines.Reverse();
        first.Gift = true;
        second.Gift = false;
        first.Qty.Begin("1", 1);
        first.Qty.UpdateRaw("4.5", 3, false);
        Assert.Equal(EditResult.Committed, first.Qty.Commit(culture));
        Assert.Equal(3m, second.Qty.Value);
        Assert.Collection(snapshot.Lines,
            row => Assert.Equal((second.LineId, 22, "chai", 3m, 1200m, true), (row.LineId, row.ProductId, row.Unit, row.Qty, row.UnitPrice, row.Gift)),
            row => Assert.Equal((first.LineId, 22, "chai", 1m, false), (row.LineId, row.ProductId, row.Unit, row.Qty, row.Gift)));
    }
}
