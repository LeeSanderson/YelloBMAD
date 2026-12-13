using Yello.Contracts;

namespace Yello.Host;

/// <summary>
/// The answer to an exception nothing else handled: <c>500</c> as a problem with a stable type, so a script branches on
/// the type rather than on a bodiless status.
/// </summary>
/// <remarks>
/// <para>
/// <b>A fixed body.</b> The exception's message and stack never reach the caller: they can carry a title, a name or an id
/// from any Space. The framework's exception middleware still logs the exception before this writes.
/// </para>
/// <para>
/// <b>Not <c>AddProblemDetails</c></b>: registering the problem-details service would route every <c>Results.Problem</c>
/// through it and stamp a per-request <c>traceId</c> on every refusal, which breaks the byte-identical refusals the
/// isolation suite holds.
/// </para>
/// </remarks>
internal static class UnexpectedFailure
{
    /// <summary>
    /// The options that make the framework's exception middleware answer with this body.
    /// </summary>
    internal static ExceptionHandlerOptions Options { get; } = new() { ExceptionHandler = WriteAsync };

    private static Task WriteAsync(HttpContext context) =>
        Results.Problem(
            statusCode: StatusCodes.Status500InternalServerError,
            type: ProblemTypes.UnexpectedFailure,
            title: "Something went wrong.",
            detail: "The request could not be completed. Nothing in this answer describes the failure.")
        .ExecuteAsync(context);
}
