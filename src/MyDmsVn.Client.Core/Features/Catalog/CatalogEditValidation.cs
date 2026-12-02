using System.Text;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Features.Catalog;

internal static class CatalogEditValidation
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal static IReadOnlyList<CatalogFieldError> Validate(CatalogEdit edit)
    {
        if (!Enum.IsDefined(edit.Action) || (edit.Action == CatalogWriteAction.Create) != (edit.Original is null))
            return [new(null, "Catalog.InvalidIntent")];

        List<CatalogFieldError> errors = [];
        if (edit.Action == CatalogWriteAction.Create && !edit.IsActive)
            errors.Add(new("isActive", "Catalog.CreateRequiresActive"));
        if (edit.Original is { } original && (original.Id <= 0 || !WriteIntent.IsRowVersion(original.RowVersion)))
            errors.Add(new(null, "Catalog.InvalidRowVersion"));
        if (edit.Action == CatalogWriteAction.SetActive)
            return errors.AsReadOnly();

        AddText("code", edit.Code, 32, required: true);
        AddText("name", edit.Name, 256, required: true);
        switch (edit)
        {
            case CustomerEdit customer:
                AddText("address", customer.Address, 500);
                AddText("phone", customer.Phone, 64);
                AddText("taxCode", customer.TaxCode, 32);
                break;
            case WarehouseEdit warehouse:
                AddText("address", warehouse.Address, 500);
                break;
            case EmployeeEdit employee:
                AddText("phone", employee.Phone, 64);
                if (employee.UserId is <= 0)
                    errors.Add(new("userId", "Validation.GreaterThan"));
                break;
        }
        return errors.AsReadOnly();

        void AddText(string field, string? value, int limit, bool required = false)
        {
            if (TextErrorCode(value, limit, required) is { } code)
                errors.Add(new(field, code));
        }
    }

    // Lengths are UTF-16 code units. Strict UTF-8 prevents loss during fingerprinting.
    private static string? TextErrorCode(string? value, int limit, bool required)
    {
        if (required && (value is null || value.All(c => c is ' ' or '\t' or '\n' or '\v' or '\f' or '\r' or '\u00a0')))
            return "Validation.Required";
        if (value is null)
            return null;
        if (value.Length > limit)
            return "Validation.MaximumLength";
        if (required && value.Contains('\0'))
            return "Validation.InvalidCharacter";
        try
        {
            _ = StrictUtf8.GetByteCount(value);
            return null;
        }
        catch (EncoderFallbackException)
        {
            return "Validation.InvalidCharacter";
        }
    }

    internal static IReadOnlyList<CatalogFieldError> MapSubmittedErrors(CatalogEdit edit, ClientApiError? error)
    {
        if (error is null)
            return [];
        if (error.Code == "Auth.Forbidden")
            return [new(null, nameof(WriteCapabilityAssessment.MissingPermission))];

        string[] fields = edit.Action == CatalogWriteAction.SetActive ? ["isActive"] : EditableFields(edit);
        var details = error.Details
            .Where(detail => detail.Code.Length is > 0 and <= 128 &&
                detail.Code.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))
            .Select(detail =>
            {
                var field = detail.Field ?? InferField(detail.Code);
                if (field?.StartsWith("request.", StringComparison.OrdinalIgnoreCase) == true)
                    field = field["request.".Length..];
                var recognized = fields.FirstOrDefault(candidate => candidate.Equals(field, StringComparison.OrdinalIgnoreCase));
                return new CatalogFieldError(recognized, detail.Code);
            })
            .Distinct().ToArray();

        if (details.Length != 0)
            return Array.AsReadOnly(details);

        return [new(InferField(error.Code), error.Code)];

        string? InferField(string code)
        {
            string? inferred = code switch
            {
                "Employee.UserNotFound" or "Employee.UserAlreadyLinked" when edit is EmployeeEdit => "userId",
                var duplicate when duplicate == $"{CatalogOperations.EntityName(edit.Kind)}.DuplicateCode" => "code",
                _ => null
            };
            return fields.Contains(inferred, StringComparer.Ordinal) ? inferred : null;
        }
    }

    private static string[] EditableFields(CatalogEdit edit) => edit switch
    {
        CustomerEdit => ["code", "name", "address", "phone", "taxCode"],
        WarehouseEdit => ["code", "name", "address"],
        EmployeeEdit => ["code", "name", "phone", "userId"],
        _ => throw new ArgumentOutOfRangeException(nameof(edit))
    };
}
