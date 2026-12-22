namespace FillIn.Shared.Results;

/// <summary>
/// An expected failure (bad input, conflict, etc.). <see cref="Code"/> is a stable,
/// machine-readable id for the apps; <see cref="Message"/> is shown to the user, in Spanish.
/// </summary>
public sealed record Error(
    string Code,
    string Message,
    int StatusCode,
    IReadOnlyDictionary<string, object?>? Details = null)
{
    public static Error Validation(string code, string message, IReadOnlyDictionary<string, object?>? details = null)
        => new(code, message, 400, details);

    public static Error Unauthorized(string code, string message) => new(code, message, 401);

    public static Error Forbidden(string code, string message) => new(code, message, 403);

    public static Error NotFound(string code, string message) => new(code, message, 404);

    public static Error Conflict(string code, string message) => new(code, message, 409);

    public static Error Locked(string code, string message) => new(code, message, 423);

    public static Error TooManyRequests(string code, string message, IReadOnlyDictionary<string, object?>? details = null)
        => new(code, message, 429, details);
}
