using System.Text;
using Microsoft.AspNetCore.Http;
using Xunit;
using Yello.Contracts;
using Yello.Host.Endpoints;
using Yello.Host.Spaces;

namespace Yello.Tests.Slices.Tasks;

/// <summary>
/// A body Kestrel cannot read to its end - over its size limit, or cut short - is the route's own <c>400</c> refusal from
/// each Task body reader, never an exception that the Host's exception handler would answer as a <c>500</c>.
/// </summary>
/// <remarks>
/// Driven in process with a body stream that raises Kestrel's own exception, because a real socket cannot cut a body short
/// through an HTTP client deterministically.
/// </remarks>
[Trait("Suite", "Slices")]
[Trait("Priority", "P1")]
[Trait("Requirement", "NFR-5")]
[Trait("Requirement", "AR-34")]
public sealed class UnreadableBodyTests
{
    /// <summary>
    /// The readers that answer with a refusal of their own.
    /// </summary>
    public static TheoryData<string> Readers => new() { "edit", "project-move", "bulk-move", "move", "description-changes" };

    /// <summary>
    /// Each Task body reader answers an unreadable body with a <c>400</c> refusal.
    /// </summary>
    /// <param name="reader">Which reader.</param>
    /// <returns>A task.</returns>
    [Theory]
    [MemberData(nameof(Readers))]
    public async Task An_unreadable_body_is_the_readers_own_400(string reader)
    {
        var refusal = await RefusalOfAsync(reader, Unreadable());

        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsAssignableFrom<IStatusCodeHttpResult>(refusal).StatusCode);
    }

    /// <summary>
    /// The shared reader behind Task creation and the Project bodies reads an unreadable body as no body, which each of
    /// its routes refuses as its own <c>400</c>.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_shared_reader_and_Task_creation_read_an_unreadable_body_as_none()
    {
        Assert.Null(await JsonRequestBody.ReadAsync(Unreadable(), typeof(object), CancellationToken.None));

        var (created, refusal) = await TaskCreateBody.ReadAsync(Unreadable(), CancellationToken.None);

        Assert.Null(created);
        Assert.Null(refusal);
    }

    /// <summary>
    /// A keyed request whose body is cut short after its first bytes - a client that timed out mid-upload - is not
    /// fingerprinted (so the pipeline records nothing for its key), and each Task body reader then still meets the cut and
    /// answers its own <c>400</c>, exactly as the request without a key does.
    /// </summary>
    /// <param name="reader">Which reader.</param>
    /// <returns>A task.</returns>
    [Theory(Skip = "red: AC5 - IdempotentResponses.FingerprintAsync lets Kestrel's BadHttpRequestException out, which the Host answers 500")]
    [MemberData(nameof(Readers))]
    [Trait("Requirement", "FR-38")]
    [Trait("Requirement", "AD-18")]
    public async Task A_keyed_body_cut_short_is_not_fingerprinted_and_is_still_the_readers_own_400(string reader)
    {
        var request = Keyed(CutShortAfterItsFirstBytes());

        object? fingerprint = await IdempotentResponses.FingerprintAsync(request, CancellationToken.None);

        Assert.Null(fingerprint);

        var refusal = await RefusalOfAsync(reader, request);

        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsAssignableFrom<IStatusCodeHttpResult>(refusal).StatusCode);
    }

    /// <summary>
    /// The keyed twin of the shared reader's case: after the fingerprint gave up on a cut-short body, the shared reader and
    /// Task creation still read it as no body, which each route refuses as its own <c>400</c>.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC5 - IdempotentResponses.FingerprintAsync lets Kestrel's BadHttpRequestException out, which the Host answers 500")]
    [Trait("Requirement", "FR-38")]
    [Trait("Requirement", "AD-18")]
    public async Task A_keyed_body_cut_short_is_still_read_as_none_by_the_shared_reader_and_Task_creation()
    {
        var shared = Keyed(CutShortAfterItsFirstBytes());

        Assert.Null(await IdempotentResponses.FingerprintAsync(shared, CancellationToken.None));
        Assert.Null(await JsonRequestBody.ReadAsync(shared, typeof(object), CancellationToken.None));

        var creation = Keyed(CutShortAfterItsFirstBytes());

        Assert.Null(await IdempotentResponses.FingerprintAsync(creation, CancellationToken.None));

        var (created, refusal) = await TaskCreateBody.ReadAsync(creation, CancellationToken.None);

        Assert.Null(created);
        Assert.Null(refusal);
    }

    /// <summary>
    /// Anchor for the keyed cases: a body that reads to its end still has its 64-character fingerprint, and the endpoint
    /// can still read the whole body after it.
    /// </summary>
    /// <remarks><b>Active - green today, a standing gate.</b> Catching the cut must not cost a readable body its key.</remarks>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AD-18")]
    public async Task A_keyed_body_that_reads_to_its_end_keeps_its_fingerprint_and_its_content()
    {
        const string body = """{"title":"Read to the end"}""";
        var request = Keyed(new MemoryStream(Encoding.UTF8.GetBytes(body)));

        object? fingerprint = await IdempotentResponses.FingerprintAsync(request, CancellationToken.None);

        Assert.Matches("^[0-9A-F]{64}$", Assert.IsType<string>(fingerprint));

        using var remaining = new StreamReader(request.Body, Encoding.UTF8);

        Assert.Equal(body, await remaining.ReadToEndAsync(CancellationToken.None));
    }

    private static async Task<IResult?> RefusalOfAsync(string reader, HttpRequest request) =>
        reader switch
        {
            "edit" => (await TaskEditBody.ReadAsync(request, CancellationToken.None)).Refusal,
            "project-move" => (await TaskProjectMoveBody.ReadAsync(request, CancellationToken.None)).Refusal,
            "bulk-move" => (await TaskProjectMoveBody.ReadBulkAsync(request, CancellationToken.None)).Refusal,
            "move" => (await TaskMoveBody.ReadAsync(request, CancellationToken.None)).Refusal,
            "description-changes" => (await TaskDescriptionBody.ReadAsync(request, CancellationToken.None)).Refusal,
            _ => throw new ArgumentOutOfRangeException(nameof(reader), reader, "Not a reader this case drives."),
        };

    private static HttpRequest Keyed(Stream body)
    {
        var context = new DefaultHttpContext();

        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/v1/spaces/00000000-0000-0000-0000-000000000001/tasks";
        context.Request.ContentType = "application/json";
        context.Request.Headers[Idempotency.HeaderName] = Guid.NewGuid().ToString("D");
        context.Request.Body = body;

        return context.Request;
    }

    private static CutShortBody CutShortAfterItsFirstBytes() => new(Encoding.UTF8.GetBytes("""{"title":"cut sh"""));

    private static HttpRequest Unreadable()
    {
        var context = new DefaultHttpContext();

        context.Request.ContentType = "application/json";
        context.Request.Body = new CutShortBody();

        return context.Request;
    }

    /// <summary>
    /// A request body that ends early, as Kestrel reports it.
    /// </summary>
    private sealed class CutShortBody(byte[]? prefix = null) : Stream
    {
        private byte[] _prefix = prefix ?? [];

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => Next(buffer.AsSpan(offset, count));

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.FromResult(Next(buffer.Span));

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => Task.FromResult(Next(buffer.AsSpan(offset, count)));

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <summary>
        /// The bytes that arrived, once, and then Kestrel's exception on every read after them, as a faulted body does.
        /// </summary>
        private int Next(Span<byte> buffer)
        {
            if (_prefix.Length == 0)
            {
                throw CutShort();
            }

            var count = Math.Min(buffer.Length, _prefix.Length);

            _prefix.AsSpan(0, count).CopyTo(buffer);
            _prefix = _prefix[count..];

            return count;
        }

        private static BadHttpRequestException CutShort() => new("Unexpected end of request content.", StatusCodes.Status400BadRequest);
    }
}
