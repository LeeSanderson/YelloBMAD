using Microsoft.AspNetCore.Http;
using Xunit;
using Yello.Host.Endpoints;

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
        var request = Unreadable();

        var refusal = reader switch
        {
            "edit" => (await TaskEditBody.ReadAsync(request, CancellationToken.None)).Refusal,
            "project-move" => (await TaskProjectMoveBody.ReadAsync(request, CancellationToken.None)).Refusal,
            "bulk-move" => (await TaskProjectMoveBody.ReadBulkAsync(request, CancellationToken.None)).Refusal,
            "move" => (await TaskMoveBody.ReadAsync(request, CancellationToken.None)).Refusal,
            "description-changes" => (await TaskDescriptionBody.ReadAsync(request, CancellationToken.None)).Refusal,
            _ => throw new ArgumentOutOfRangeException(nameof(reader), reader, "Not a reader this case drives."),
        };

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
    private sealed class CutShortBody : Stream
    {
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

        public override int Read(byte[] buffer, int offset, int count) => throw CutShort();

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => throw CutShort();

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => throw CutShort();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private static BadHttpRequestException CutShort() => new("Unexpected end of request content.", StatusCodes.Status400BadRequest);
    }
}
