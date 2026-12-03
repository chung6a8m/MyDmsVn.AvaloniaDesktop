using System.Globalization;
using MyDmsVn.Client.Core.Features.GoodsReceipts;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Tests;

public sealed class ReceiptDraftTests
{
    [Fact]
    public void DuplicateProductIsRejectedOnTheSecondStableLine()
    {
        var first = Line(7, "2", "0");
        var duplicate = Line(7, "3", "4");
        var edit = Edit(first, duplicate);
        var error = Assert.Single(edit.Validate(out var submission));
        Assert.Null(submission);
        Assert.Equal(new ReceiptFieldError(duplicate.LineId, "productId", "GoodsReceipt.DuplicateProduct"), error);
    }

    [Fact]
    public void OrderedSubmittedSnapshotMapsOnlyReceiptFields()
    {
        var first = Line(7, "1,2500", "2,0000");
        var second = Line(8, "0,0001", "0,5000");
        var edit = Edit(first, second);
        Assert.Empty(edit.Validate(out var snapshot));
        Assert.Equal(2.5001m, edit.PreviewTotal);
        edit = edit with { Lines = [second, first] };

        var errors = snapshot!.MapErrors(new ClientApiError("ValidationError", "Invalid",
            [new("Validation.PrecisionScale", "Invalid cost", "request.lines[1].unitCost"),
             new("Validation.Unknown", "Unexpected field", "lines[1].unitPrice")], null));
        Assert.Equal(new ReceiptFieldError(second.LineId, "unitCost", "Validation.PrecisionScale"), errors[0]);
        Assert.Equal(new ReceiptFieldError(null, null, "Validation.Unknown"), errors[1]);
    }

    [Theory]
    [InlineData("0", "0", "quantity")]
    [InlineData("1,00000", "0", "quantity")]
    [InlineData("1", "-1", "unitCost")]
    [InlineData("1", "0,00000", "unitCost")]
    [InlineData("1", "1000000000000000", "unitCost")]
    public void InvalidScalarsKeepRawText(string quantity, string cost, string field)
    {
        var edit = Edit(Line(7, quantity, cost));
        Assert.Equal(field, Assert.Single(edit.Validate(out var submission)).Field);
        Assert.Null(submission);
        Assert.Null(edit.PreviewTotal);
        Assert.Equal(quantity, edit.Lines[0].Quantity);
        Assert.Equal(cost, edit.Lines[0].UnitCost);
    }

    [Fact]
    public void ExcessPostValuationDoesNotVetoDraftSave()
    {
        var edit = Edit(Line(7, "99999999999999,9999", "999999999999999,9999"));
        Assert.Empty(edit.Validate(out var submission));
        Assert.NotNull(submission);
        Assert.Null(edit.PreviewTotal);
    }

    [Fact]
    public void SaveResultAcceptsServerReplacementLineIdWithoutLosingLocalIdentity()
    {
        var line = Line(7, "1,25", "2") with { ReceiptLineId = 4 };
        var edit = Edit(line) with { ReceiptId = 97, OriginalVersion = "AAAAAAAAAAE=" };
        Assert.Empty(edit.Validate(out var submission));
        var result = new ReceiptDetail(97, "GR-97", edit.ReceiptDate!.Value,
            new(1, "Warehouse", true), new(2, "Employee", true),
            DocumentStatus.Draft, null, null, "AAAAAAAAAAI=",
            [new(19, 1, 7, 1.25m, 2m, "P07 - Product", true)]);
        var committed = Assert.IsType<ReceiptEdit>(ReceiptEdit.ApplyCommitted(edit, submission!, result));
        Assert.Equal(line.LineId, committed.Lines[0].LineId);
        Assert.Equal(19, committed.Lines[0].ReceiptLineId);
        Assert.Equal("AAAAAAAAAAI=", committed.OriginalVersion);
        Assert.Null(ReceiptEdit.ApplyCommitted(edit, submission!, result with { Lines = [result.Lines[0] with { UnitCost = 3m }] }));
    }

    private static ReceiptRawLine Line(int productId, string quantity, string cost) =>
        new(Guid.NewGuid(), null, productId, "P", "Product", null, quantity, cost);

    private static ReceiptEdit Edit(params ReceiptRawLine[] lines) =>
        new(new DateOnly(2026, 12, 3), 1, 2, null, CultureInfo.GetCultureInfo("vi-VN").Name, lines);
}
