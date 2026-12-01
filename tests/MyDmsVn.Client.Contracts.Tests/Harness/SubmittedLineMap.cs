namespace MyDmsVn.Client.Contracts.Tests.Harness;

internal sealed class SubmittedLineMap
{
    private readonly IReadOnlyList<Guid> submitted;
    private SubmittedLineMap(IReadOnlyList<Guid> submitted) => this.submitted = submitted;

    public static SubmittedLineMap Capture(IReadOnlyList<Guid> lineIds) =>
        new(Array.AsReadOnly(lineIds.ToArray()));

    public Guid Resolve(int submittedIndex) => submitted[submittedIndex];
}
