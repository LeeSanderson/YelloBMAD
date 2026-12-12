using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Yello.Client.Sessions;
using Yello.Contracts;

namespace Yello.Client.Spaces;

/// <summary>
/// Sends a state-changing request about the active Space: its <c>Idempotency-Key</c>, an anti-forgery
/// token, and one resend - with the same key - when the held token is refused. Stories 2.1 and 2.2.
/// </summary>
/// <remarks>
/// <para>
/// <b>One copy, shared by every Space-scoped write</b> - the Project list's create and rename, and the
/// Board's Task creation - so the key and token rules cannot drift between them.
/// </para>
/// <para>
/// <b>One Account-scoped write goes through it too</b> (story 3.1): Space creation, from the create page, which passes
/// a token of its own (its disposal, linked to the Session) instead of the active Space's - the page is in no Space.
/// No sibling class: the method already takes whatever token the caller owns, and the key and anti-forgery rules are
/// the same.
/// </para>
/// <para>
/// <b>The caller owns the key</b>: a fresh one per attempt, and the same one again for a resend after an
/// attempt that got no answer, because that attempt may have been applied (2.1 review, R3).
/// </para>
/// </remarks>
/// <param name="http">The API client.</param>
/// <param name="antiforgery">The anti-forgery token source.</param>
/// <param name="ownWrites">Told of each Task this tab writes to, so the tab's own write is not counted as someone else's.</param>
public sealed class SpaceWrites(HttpClient http, AntiforgeryTokenSource antiforgery, OwnTaskWrites? ownWrites = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Sends the request, and once more with the same key if the anti-forgery token is refused.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="path">The path.</param>
    /// <param name="body">The body, serialised as JSON.</param>
    /// <param name="key">The <c>Idempotency-Key</c>.</param>
    /// <param name="token">The active Space's token, cancelled by its purge.</param>
    /// <returns>The answer; the caller disposes it.</returns>
    public Task<SpaceWriteAnswer> SendAsync(HttpMethod method, string path, object body, string key, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(body);

        return SendCoreAsync(method, path, body, key, token);
    }

    /// <summary>
    /// Sends a bodiless state-changing request - a deletion (story 2.4) - with its key, and once more with the same key
    /// if the anti-forgery token is refused.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="path">The path.</param>
    /// <param name="key">The <c>Idempotency-Key</c>.</param>
    /// <param name="token">The active Space's token, cancelled by its purge.</param>
    /// <returns>The answer; the caller disposes it.</returns>
    public Task<SpaceWriteAnswer> SendWithoutBodyAsync(HttpMethod method, string path, string key, CancellationToken token) =>
        SendCoreAsync(method, path, body: null, key, token);

    /// <summary>
    /// Sends a bodiless state-changing request that takes no <c>Idempotency-Key</c> - Account deletion, whose replay after
    /// success meets a dead Session - and once more if the anti-forgery token is refused.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="path">The path.</param>
    /// <param name="token">The caller's token.</param>
    /// <returns>The answer; the caller disposes it.</returns>
    public Task<SpaceWriteAnswer> SendWithoutKeyAsync(HttpMethod method, string path, CancellationToken token) =>
        SendCoreAsync(method, path, body: null, key: null, token);

    /// <summary>
    /// The problem body of a refusal, or <c>null</c> when it carries none.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The problem, or <c>null</c>.</returns>
    public static Task<ProblemResponse?> ProblemOfAsync(HttpResponseMessage response, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(response);

        return ProblemOfCoreAsync(response, token);
    }

    private static async Task<ProblemResponse?> ProblemOfCoreAsync(HttpResponseMessage response, CancellationToken token) =>
        response.Content.Headers.ContentType?.MediaType is "application/problem+json"
            ? await response.Content.ReadFromJsonAsync<ProblemResponse>(JsonOptions, token)
            : null;

    private async Task<SpaceWriteAnswer> SendCoreAsync(HttpMethod method, string path, object? body, string? key, CancellationToken token)
    {
        await antiforgery.EnsureTokenAsync();

        var answer = await AnswerOfAsync(await http.SendAsync(Message(method, path, body, key), token), token);

        if (answer.StatusCode != HttpStatusCode.BadRequest || answer.Problem?.Type != ProblemTypes.AntiforgeryTokenMissing)
        {
            Written(path, answer);

            return answer;
        }

        answer.Dispose();
        antiforgery.Invalidate();
        await antiforgery.EnsureTokenAsync();

        var resent = await AnswerOfAsync(await http.SendAsync(Message(method, path, body, key), token), token);

        Written(path, resent);

        return resent;
    }

    private void Written(string path, SpaceWriteAnswer answer)
    {
        if (ownWrites is not null && OwnTaskWrites.TaskOf(path, answer.Response.Headers.Location) is { } taskId)
        {
            ownWrites.Writing(taskId);
        }
    }


    private static HttpRequestMessage Message(HttpMethod method, string path, object? body, string? key)
    {
        var message = new HttpRequestMessage(method, new Uri(path, UriKind.Relative))
        {
            Content = body is null ? null : JsonContent.Create(body, body.GetType(), options: JsonOptions),
        };

        if (key is not null)
        {
            message.Headers.TryAddWithoutValidation(Idempotency.HeaderName, key);
        }

        return message;
    }

    private static async Task<SpaceWriteAnswer> AnswerOfAsync(HttpResponseMessage response, CancellationToken token)
    {
        if (response.IsSuccessStatusCode)
        {
            return new SpaceWriteAnswer(response, Problem: null);
        }

        try
        {
            return new SpaceWriteAnswer(response, await ProblemOfCoreAsync(response, token));
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }
}

/// <summary>
/// A state-changing request's response, and its problem body when it was refused with one.
/// </summary>
/// <param name="Response">The response.</param>
/// <param name="Problem">The problem body, or <c>null</c>.</param>
public sealed record SpaceWriteAnswer(HttpResponseMessage Response, ProblemResponse? Problem) : IDisposable
{
    /// <summary>
    /// The response's status.
    /// </summary>
    public HttpStatusCode StatusCode => Response.StatusCode;

    /// <inheritdoc />
    public void Dispose() => Response.Dispose();
}
