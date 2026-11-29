using Xunit;

namespace Yello.Tests.Merge.Conformance;

/// <summary>
/// The empty identity is reserved: a document's start sentinel uses it, so a change claiming it as its origin is refused as
/// malformed, and no replica is created or loaded under it. The server allocates editor identities, so a well-behaved
/// client never meets either refusal.
/// </summary>
[Trait("Suite", "Merge")]
[Trait("Priority", "P0")]
[Trait("Requirement", "AR-18")]
[Trait("Requirement", "AD-12")]
public sealed class IdentityConformanceTests
{
    [Fact(Skip = "red: AC8 - DecodeChange admits a change whose origin is Guid.Empty today")]
    public void A_change_whose_origin_is_the_empty_identity_is_refused_as_malformed() =>
        MergeCases.A_change_whose_origin_is_the_empty_identity_is_refused_as_malformed(Candidate.Strategy);

    [Fact(Skip = "red: AC8 - CreateReplica and LoadReplica accept ReplicaId(Guid.Empty) today")]
    public void A_replica_is_never_created_or_loaded_under_the_empty_identity() =>
        MergeCases.A_replica_is_never_created_or_loaded_under_the_empty_identity(Candidate.Strategy);
}
