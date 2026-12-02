namespace GridLookupDock.Spike.Editing;

public sealed record SubmittedLine(Guid LineId, long SaleLineId, int ProductId, string Unit, decimal Qty, decimal UnitPrice, bool Gift);
public sealed record SubmittedSnapshot(IReadOnlyList<SubmittedLine> Lines);

public static class SubmittedLines
{
    public static SubmittedSnapshot Capture(IReadOnlyList<SalesLineVm> lines)
    {
        var captured = new SubmittedLine[lines.Count];
        for (var i = 0; i < lines.Count; i++)
        {
            var row = lines[i];
            if (row.ProductId <= 0)
                throw new InvalidOperationException("Select a product for every draft line before taking a snapshot.");
            if (row.Qty.IsEditing || row.UnitPrice.IsEditing)
                throw new InvalidOperationException("Finish or cancel the active edit before taking a snapshot.");
            captured[i] = new SubmittedLine(row.LineId, row.SaleLineId, row.ProductId, row.Unit,
                row.Qty.Value, row.UnitPrice.Value, row.Gift);
        }
        return new SubmittedSnapshot(Array.AsReadOnly(captured));
    }
}
