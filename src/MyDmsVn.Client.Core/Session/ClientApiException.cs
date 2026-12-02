namespace MyDmsVn.Client.Core.Session;

public enum ApiFailure { Unauthorized, Forbidden, Network, Timeout, Application, InvalidResponse, NoSession }

public sealed class ClientApiException(ApiFailure failure, string? code = null, int? httpStatus = null) : Exception(failure.ToString())
{
    public ApiFailure Failure { get; } = failure;
    public string? Code { get; } = code;
    public int? HttpStatus { get; } = httpStatus;
}
