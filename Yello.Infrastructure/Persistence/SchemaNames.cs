namespace Yello.Infrastructure.Persistence;

/// <summary>
/// Every table, column and object name the row-level security policy and the schema test both
/// have to agree on, stated once.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is what the LIVE schema is asserted against, not what the migration is generated
/// from.</b> The distinction matters and is the opposite of the usual "state it once" rule. An
/// applied migration is a historical record: it has already run against real databases, so
/// deriving its SQL from a constant a later story could rename would rewrite history rather than
/// change the future. The migration therefore carries literals, and
/// <c>SpaceIsolationSchemaTests</c> queries <c>sys.security_policies</c>,
/// <c>sys.security_predicates</c> and <c>sys.indexes</c> for the names below.
/// </para>
/// <para>
/// So drift between the two is not prevented - it is <i>detected</i>, which is the useful
/// property here. Rename a table in this file without adding a migration and the schema test
/// fails saying the object is missing, which is exactly the signal a rename with no migration
/// should produce.
/// </para>
/// <para>
/// <b>Table names are singular and match the Glossary exactly.</b> <c>Account</c>, not
/// <c>Users</c>; <c>Space</c>, not <c>Workspace</c>, <c>Tenant</c> or <c>Org</c>. A generic
/// tenant column or ambient tenant middleware is an explicitly rejected shape
/// (<c>decisions-settled.md:18</c>, <c>addendum.md:18</c>), not a naming preference.
/// </para>
/// <para>
/// Properties rather than constants throughout: S2339 refuses a public <c>const</c>, and it is
/// right to here - a constant is copied into every consumer at compile time, so a renamed table
/// would reach a test assembly that had not been rebuilt as the old name.
/// </para>
/// </remarks>
public static class SchemaNames
{
    /// <summary>
    /// The Account table.
    /// </summary>
    public static string AccountTable => "Account";

    /// <summary>
    /// The Space table.
    /// </summary>
    public static string SpaceTable => "Space";

    /// <summary>
    /// The Membership table.
    /// </summary>
    public static string MembershipTable => "Membership";

    /// <summary>
    /// The StatusDefinition table.
    /// </summary>
    public static string StatusDefinitionTable => "StatusDefinition";

    /// <summary>
    /// The StatusDeltaOperation table: every Project's Status delta, one row per operation. Space-scoped, and like
    /// <see cref="ProjectTable"/> its policy carries a BLOCK predicate <c>AFTER UPDATE</c>.
    /// </summary>
    public static string StatusDeltaOperationTable => "StatusDeltaOperation";

    /// <summary>
    /// The SpacePresence table - who is live in a Space, for NFR-8's concurrent-Sessions bound.
    /// </summary>
    public static string SpacePresenceTable => "SpacePresence";

    /// <summary>
    /// The Project table (story 2.1). Space-scoped, and the one table whose policy also carries a
    /// BLOCK predicate <c>AFTER UPDATE</c>, so no statement can move a Project to another Space.
    /// </summary>
    public static string ProjectTable => "Project";

    /// <summary>
    /// The Task table (story 2.2). Space-scoped, and like <see cref="ProjectTable"/> its policy carries a
    /// BLOCK predicate <c>AFTER UPDATE</c>, so no statement can move a Task to another Space.
    /// </summary>
    public static string TaskTable => "Task";

    /// <summary>
    /// The Label table (story 2.4). Space-scoped, and like <see cref="ProjectTable"/> its policy carries a BLOCK
    /// predicate <c>AFTER UPDATE</c>, so no statement can move a Label to another Space.
    /// </summary>
    public static string LabelTable => "Label";

    /// <summary>
    /// The TaskLabel table (story 2.4): the many-to-many between Tasks and Labels that the Glossary's Label entry
    /// names. Space-scoped, with the same three predicates.
    /// </summary>
    public static string TaskLabelTable => "TaskLabel";

    /// <summary>
    /// The TaskDescriptionChange table: each Task's append-only description log. Space-scoped, and like
    /// <see cref="ProjectTable"/> its policy carries a BLOCK predicate <c>AFTER UPDATE</c>, so no statement can move a row to
    /// another Space.
    /// </summary>
    public static string TaskDescriptionChangeTable => "TaskDescriptionChange";

    /// <summary>
    /// The TaskDescriptionOrigin table: which Account each editing identity of a description belongs to. Space-scoped, with
    /// the same three predicates as <see cref="TaskDescriptionChangeTable"/>.
    /// </summary>
    public static string TaskDescriptionOriginTable => "TaskDescriptionOrigin";

    /// <summary>
    /// The Invitation table (story 4.1). Space-scoped, and like <see cref="ProjectTable"/> its policy carries a BLOCK
    /// predicate <c>AFTER UPDATE</c>, so no statement can move an Invitation to another Space.
    /// </summary>
    public static string InvitationTable => "Invitation";

    /// <summary>
    /// The unique index on an Invitation's token hash (story 4.1, Task 3): one Invitation per token. Story 4.3 resolves a
    /// token through <see cref="InvitationTokenTable"/>, which is outside the policy.
    /// </summary>
    public static string InvitationTokenHashUniqueIndex => "UX_Invitation_TokenHash";

    /// <summary>
    /// The Invitation token index (story 4.3, Lee's Q1 (a)). <b>Not</b> Space-scoped: its Space column is
    /// <c>OfferedSpaceId</c>, and it carries no predicate - see <c>InvitationTokenConfiguration</c>.
    /// </summary>
    public static string InvitationTokenTable => "InvitationToken";

    /// <summary>
    /// The unique index the token index is read through: one seek by the hash of the presented token.
    /// </summary>
    public static string InvitationTokenIndexTokenHashUniqueIndex => "UX_InvitationToken_TokenHash";

    /// <summary>
    /// The outbox (story 4.1, AD-10). <b>Not</b> Space-scoped: it has no Space column and carries no predicate - Lee's
    /// Q6, a recorded AD-2 variance; see <c>OutboxMessage</c>.
    /// </summary>
    public static string OutboxMessageTable => "OutboxMessage";

    /// <summary>
    /// The notification send record: Space-scoped, with the same three predicates. Its Space, kind and time only - see
    /// <c>NotificationSend</c>.
    /// </summary>
    public static string NotificationSendTable => "NotificationSend";

    /// <summary>
    /// The idempotency record (story 2.1, AD-18). Space-scoped: a stored response holds Space content.
    /// </summary>
    public static string IdempotencyRecordTable => "IdempotencyRecord";

    /// <summary>
    /// The Account-scoped idempotency record (story 3.1, open question 2 (a); AD-18): the answer to a Space creation's
    /// <c>Idempotency-Key</c>. Under <see cref="AccountIsolationPolicy"/>, not the Space policy - it has no
    /// <c>SpaceId</c> column.
    /// </summary>
    public static string AccountIdempotencyRecordTable => "AccountIdempotencyRecord";

    /// <summary>
    /// The predicate function the Account-scoped tables' policy is built from: the row's <c>AccountId</c> is
    /// <c>SESSION_CONTEXT('AccountId')</c> (story 3.1).
    /// </summary>
    public static string AccountPredicateFunction => "fn_AccountIsolationPredicate";

    /// <summary>
    /// The security policy that applies <see cref="AccountPredicateFunction"/> to every Account-scoped table. A
    /// policy of its own, so the Space policy still covers exactly the tables with a <c>SpaceId</c> (story 3.1).
    /// </summary>
    public static string AccountIsolationPolicy => "AccountIsolationPolicy";

    /// <summary>
    /// The tables <see cref="AccountIsolationPolicy"/> covers, each with a FILTER and a BLOCK AFTER INSERT predicate.
    /// </summary>
    public static IReadOnlyList<string> AccountScopedTables { get; } = [AccountIdempotencyRecordTable];

    /// <summary>
    /// The AccessRefusal table. <b>Not</b> Space-scoped: its target column is <c>TargetSpaceId</c>,
    /// and it carries no predicate - see <c>AccessRefusalConfiguration</c>.
    /// </summary>
    public static string AccessRefusalTable => "AccessRefusal";

    /// <summary>
    /// The ApiToken table. <b>Not</b> Space-scoped: its Space column is <c>BoundSpaceId</c>, and it
    /// carries no predicate - see <c>ApiTokenConfiguration</c>.
    /// </summary>
    public static string ApiTokenTable => "ApiToken";

    /// <summary>
    /// The Host's Data Protection key ring. <b>Not</b> Space-scoped and carries no predicate - see
    /// <c>DataProtectionKey</c>.
    /// </summary>
    public static string DataProtectionKeyTable => "DataProtectionKey";

    /// <summary>
    /// The unique index a Token is authenticated through: one seek by the hash of what was presented.
    /// </summary>
    public static string ApiTokenSecretHashUniqueIndex => "UX_ApiToken_SecretHash";

    /// <summary>
    /// The column every Space-scoped table carries, and the one the security predicate reads.
    /// </summary>
    public static string SpaceIdColumn => "SpaceId";

    /// <summary>
    /// The <c>SESSION_CONTEXT</c> key the predicate compares against. AD-2 names it, and it is
    /// set <c>@read_only = 1</c> so nothing downstream in the same session can move it.
    /// </summary>
    public static string SpaceIdSessionKey => "SpaceId";

    /// <summary>
    /// The second <c>SESSION_CONTEXT</c> key, which an Account-scoped unit of work sets in place of
    /// <see cref="SpaceIdSessionKey"/> (AD-24 / AR-29). Read by <c>Membership</c>'s filter predicate
    /// alone; no other table's predicate mentions it.
    /// </summary>
    public static string AccountIdSessionKey => "AccountId";

    /// <summary>
    /// The column <c>Membership</c>'s Account-scoped predicate compares with
    /// <see cref="AccountIdSessionKey"/>.
    /// </summary>
    public static string AccountIdColumn => "AccountId";

    /// <summary>
    /// The predicate function <c>Membership</c>'s FILTER uses since story 1.7: its Space, or its
    /// Account. Its BLOCK predicate stays <see cref="SpacePredicateFunction"/> - the switcher never
    /// writes.
    /// </summary>
    public static string MembershipVisibilityFunction => "fn_MembershipVisibilityPredicate";

    /// <summary>
    /// The inline table-valued predicate function the policy is built from.
    /// </summary>
    public static string SpacePredicateFunction => "fn_SpaceIsolationPredicate";

    /// <summary>
    /// The security policy that applies the predicate to every Space-scoped table.
    /// </summary>
    public static string SpaceIsolationPolicy => "SpaceIsolationPolicy";

    /// <summary>
    /// The unique index that makes an email address unique across Accounts. FR-1.
    /// </summary>
    public static string AccountEmailUniqueIndex => "UX_Account_NormalizedEmailAddress";

    /// <summary>
    /// The filtered unique index that makes "exactly one Owner per Space" a database fact.
    /// AD-5 / AR-12.
    /// </summary>
    public static string MembershipOwnerUniqueIndex => "UX_Membership_SpaceId_Owner";

    /// <summary>
    /// The Ownership Offer table. Space-scoped, with the same three predicates as the Invitation's.
    /// </summary>
    public static string OwnershipOfferTable => "OwnershipOffer";

    /// <summary>
    /// The filtered unique index that makes "at most one pending Ownership Offer per Space" a database fact, for the reason
    /// <see cref="MembershipOwnerUniqueIndex"/> makes "one Owner" one: no application check holds under concurrency.
    /// </summary>
    public static string OwnershipOfferPendingUniqueIndex => "UX_OwnershipOffer_SpaceId_Pending";

    /// <summary>
    /// The tables this story gives a row-level security policy, in the order the policy names
    /// them.
    /// </summary>
    /// <remarks>
    /// <b>The schema test derives from this; the migration deliberately does not.</b> Corrected at
    /// code review on 2026-09-10, where this said "both the migration and the schema test derive
    /// from this rather than listing tables twice" - which contradicts this file's own opening
    /// remark two paragraphs above, and contradicts the migration, which states "literal names
    /// rather than <c>SchemaNames</c>, deliberately" and writes <c>dbo.Membership</c> and
    /// <c>dbo.StatusDefinition</c> as literals. A migration that moved when a constant moved would
    /// rewrite history rather than record it, which is why it holds literals. Drift between the
    /// two is therefore <i>detected</i> by
    /// <c>SpaceIsolationSchemaTests.Every_table_with_a_SpaceId_column_is_covered_by_the_policy</c>
    /// rather than <i>prevented</i> by a shared source - and the wrong sentence was the one a
    /// reader would have acted on.
    /// </remarks>
    public static IReadOnlyList<string> SpaceScopedTables { get; } =
        [MembershipTable, StatusDefinitionTable, SpacePresenceTable, ProjectTable, IdempotencyRecordTable, TaskTable, LabelTable, TaskLabelTable, InvitationTable, NotificationSendTable, OwnershipOfferTable, StatusDeltaOperationTable, TaskDescriptionChangeTable, TaskDescriptionOriginTable];
}
