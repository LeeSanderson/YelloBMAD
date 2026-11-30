using Xunit;

namespace Yello.Tests.Merge.Conformance;

/// <summary>
/// Strict admission, the server's side of the port: a change the replica cannot place now, or whose identities jump beyond
/// a fixed allowance, is refused and leaves the replica unchanged, so every refusal is final and every admitted change is
/// placeable. <c>Apply</c> keeps holding, because clients and reconnection rely on it. An own change still waiting can be
/// withdrawn.
/// </summary>
[Trait("Suite", "Merge")]
[Trait("Priority", "P0")]
[Trait("Requirement", "AR-20")]
[Trait("Requirement", "AD-11")]
[Trait("Requirement", "AD-12")]
public sealed class StrictAdmissionConformanceTests
{
    [Fact(Skip = "red: AC5 - ITextReplica.Admit and ChangeAdmission.MissingDependency do not exist yet")]
    public void A_change_anchored_on_a_character_the_replica_does_not_hold_is_refused_and_leaves_it_unchanged() =>
        MergeCases.A_change_anchored_on_a_character_the_replica_does_not_hold_is_refused_and_leaves_it_unchanged(Candidate.Strategy);

    [Fact(Skip = "red: AC5 - ITextReplica.Admit and ChangeAdmission.MissingDependency do not exist yet")]
    public void A_delete_of_characters_the_replica_does_not_hold_is_refused() =>
        MergeCases.A_delete_of_characters_the_replica_does_not_hold_is_refused(Candidate.Strategy);

    [Fact(Skip = "red: AC5 - strict admission does not exist yet, so a dependent of a refused change is held")]
    public void A_change_built_on_a_refused_change_is_refused_too() =>
        MergeCases.A_change_built_on_a_refused_change_is_refused_too(Candidate.Strategy);

    [Fact(Skip = "red: AC5 - ChangeAdmission.ImplausibleIdentity and the identity allowance do not exist yet")]
    public void A_change_whose_identities_jump_beyond_the_allowance_is_refused() =>
        MergeCases.A_change_whose_identities_jump_beyond_the_allowance_is_refused(Candidate.Strategy);

    [Fact(Skip = "red: AC5 - ITextReplica.Admit does not exist yet; the boundary of the allowance is admitted")]
    public void A_change_whose_identities_advance_by_exactly_the_allowance_is_admitted() =>
        MergeCases.A_change_whose_identities_advance_by_exactly_the_allowance_is_admitted(Candidate.Strategy);

    [Fact(Skip = "red: AC5 - ITextReplica.Admit does not exist yet")]
    public void Refused_changes_withdrawn_by_their_author_are_never_resurrected() =>
        MergeCases.Refused_changes_withdrawn_by_their_author_are_never_resurrected(Candidate.Strategy);

    [Fact]
    public void Apply_still_holds_a_change_until_what_it_builds_on_arrives() =>
        MergeCases.Apply_still_holds_a_change_until_what_it_builds_on_arrives(Candidate.Strategy);

    [Fact(Skip = "red: AC5 - Withdraw ignores an own change that is held but waiting and records nothing withdrawn")]
    public void A_waiting_own_change_can_be_withdrawn_and_stays_withdrawn() =>
        MergeCases.A_waiting_own_change_can_be_withdrawn_and_stays_withdrawn(Candidate.Strategy);
}
