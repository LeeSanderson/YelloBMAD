using Xunit;
using Yello.Merge;

namespace Yello.Tests.Merge.Conformance;

internal static partial class MergeCases
{
    public static void A_change_whose_origin_is_the_empty_identity_is_refused_as_malformed(ITextMergeStrategy strategy)
    {
        var author = Network.IdOf(0);
        var valid = strategy.CreateReplica(author).Insert(0, "a").Encoded.ToArray();

        // Anchor: the untouched bytes are admitted, so the refusal below is the empty origin's and nothing else's.
        Assert.Equal(ChangeAdmission.Admitted, strategy.DecodeChange(valid).Admission);

        var forged = WithIdentityErased(valid, author);

        Assert.Equal(ChangeAdmission.Malformed, strategy.DecodeChange(forged).Admission);
    }

    public static void A_replica_is_never_created_or_loaded_under_the_empty_identity(ITextMergeStrategy strategy)
    {
        var state = strategy.CreateReplica(Network.IdOf(0)).EncodeState().ToArray();
        var empty = new ReplicaId(Guid.Empty);

        Assert.Throws<ArgumentException>(() => strategy.CreateReplica(empty));
        Assert.Throws<ArgumentException>(() => strategy.LoadReplica(empty, state));
    }

    /// <summary>
    /// The change's bytes with the author's identity replaced by the empty one, wherever it is written.
    /// </summary>
    /// <remarks>
    /// The port states no byte layout beyond the format byte, so the identity is found by value: a change inserted at the
    /// start of an empty text names no other replica, so the author's identity is the only one it can carry. A candidate
    /// that does not write it verbatim fails here, and the case is rewritten for it rather than passing vacuously.
    /// </remarks>
    private static byte[] WithIdentityErased(byte[] encoded, ReplicaId author)
    {
        var forged = encoded.ToArray();
        var found = false;

        foreach (var form in new[] { author.Value.ToByteArray(), author.Value.ToByteArray(bigEndian: true) })
        {
            var at = encoded.AsSpan().IndexOf(form);

            if (at >= 0)
            {
                Array.Clear(forged, at, form.Length);
                found = true;
            }
        }

        Assert.True(found, "The change does not carry its author's identity verbatim; this case must be rewritten for the candidate.");

        return forged;
    }
}
