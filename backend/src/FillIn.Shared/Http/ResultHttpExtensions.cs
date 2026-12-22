using FillIn.Shared.Results;
using Microsoft.AspNetCore.Http;

namespace FillIn.Shared.Http;

public static class ResultHttpExtensions
{
    /// <summary>Turns an <see cref="Error"/> into an RFC 7807 problem response with a "code" field.</summary>
    public static IResult ToProblem(this Error error)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = error.Code };
        foreach (var (key, value) in error.Details ?? new Dictionary<string, object?>())
        {
            extensions[key] = value;
        }
        return TypedResults.Problem(statusCode: error.StatusCode, detail: error.Message, extensions: extensions);
    }

    public static IResult ToHttpResult<T>(this Result<T> result, Func<T, IResult> onSuccess)
        => result.IsSuccess ? onSuccess(result.Value) : result.Error.ToProblem();

    public static IResult ToHttpResult(this Result result, Func<IResult> onSuccess)
        => result.IsSuccess ? onSuccess() : result.Error.ToProblem();
}
