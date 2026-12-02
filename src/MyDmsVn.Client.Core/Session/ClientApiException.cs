namespace MyDmsVn.Client.Core.Session;

public enum ApiFailure { Unauthorized, Forbidden, Network, Timeout, Application, InvalidResponse, NoSession }

public sealed class ClientApiException(ApiFailure failure, string? code = null, int? httpStatus = null,
    ClientApiError? error = null) : Exception(failure.ToString())
{
    public ApiFailure Failure { get; } = failure;
    public string? Code { get; } = error?.Code ?? code;
    public int? HttpStatus { get; } = httpStatus;

    // Server text is available for explicit use without being part of exception formatting.
    public ClientApiError? Error { get; } = error;
}

public sealed class ClientApiError(string code, string message, IEnumerable<ClientApiErrorDetail> details, string? correlationId)
{
    public string Code { get; } = code;
    public string Message { get; } = message;
    public IReadOnlyList<ClientApiErrorDetail> Details { get; } = Array.AsReadOnly(details.ToArray());
    public string? CorrelationId { get; } = correlationId;
}

public sealed class ClientApiErrorDetail(string code, string message, string? field)
{
    public string Code { get; } = code;
    public string Message { get; } = message;
    public string? Field { get; } = field;
}
