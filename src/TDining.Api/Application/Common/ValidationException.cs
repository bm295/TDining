namespace TDining.Api.Application.Common;

public sealed class ValidationException(Dictionary<string, string[]> errors) : Exception("One or more validation errors occurred.")
{
    public Dictionary<string, string[]> Errors { get; } = errors;
}
