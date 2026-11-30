---
name: 'Yello'
type: architecture-spine
purpose: build-substrate
altitude: initiative
paradigm: 'Vertical slices inside a hexagonal shell'
scope: 'Yello v1 — the whole system. FR-1…FR-43, NFR-1…NFR-9. Reconciled against prd.md as revised 2026-08-20.'
status: final
created: '2026-08-17'
updated: '2026-08-20'
binds:
  - '4.1 Accounts and Authentication'
  - '4.2 Spaces'
  - '4.3 Membership and Invitations'
  - '4.4 Access Control'
  - '4.5 Projects'
  - '4.6 Tasks'
  - '4.7 Status Configuration'
  - '4.8 Board and List Views'
  - '4.9 Collaborative Task Editing'
  - '4.10 Public API'
  - '4.11 Notifications'
sources:
  - '_bmad-output/planning-artifacts/prds/prd-YelloBMAD-2026-08-15/prd.md'
  - '_bmad-output/planning-artifacts/prds/prd-YelloBMAD-2026-08-15/addendum.md'
  - 'docs/bmad-coverage.md'
companions: []
---

# Architecture Spine — Yello

## Design Paradigm

**Vertical slices inside a hexagonal shell.**

Four rings, dependencies pointing inward only. Inside `Application`, one folder per use case, so a story maps to one folder.

| Ring | Namespace | Holds |
| --- | --- | --- |
| Domain | `Yello.Domain` | Entities, value objects, domain invariants, port interfaces. References nothing. |
| Application | `Yello.Application` | One folder per use case (`Tasks/MoveTaskToProject/`), plus the request pipeline every slice traverses. |
| Infrastructure | `Yello.Infrastructure` | EF Core, Identity, RLS session wiring, merge adapter, email adapter, outbox. |
| Host | `Yello.Host` | Minimal API endpoints, the sync WebSocket endpoint, composition root. |
| Client | `Yello.Client` | Blazor WebAssembly. Shares `Yello.Contracts` and `Yello.Merge` with the server. |

Cross-cutting invariants live in the pipeline, never inside a slice. A slice that re-implements authorisation, Space resolution, refusal recording or idempotency is a defect.

```mermaid
graph TD
    Client[Yello.Client - Blazor WASM]
    Host[Yello.Host - endpoints, sync, composition root]
    Infra[Yello.Infrastructure - EF Core, Identity, adapters]
    App[Yello.Application - use-case slices, pipeline]
    Domain[Yello.Domain - entities, invariants, ports]
    Contracts[Yello.Contracts - wire DTOs]
    Merge[Yello.Merge - shared merge implementation]

    Host --> Infra
    Host --> App
    Infra --> App
    App --> Domain
    Host --> Contracts
    Client --> Contracts
    Host --> Merge
    Client --> Merge
    Merge --> Contracts
```

## Invariants & Rules

### AD-1 — Authorisation is a function of (Account, Space), resolved per request from a Membership row

- **Binds:** all — FR-9, FR-15, FR-16, NFR-2
- **Prevents:** one slice reading a Role from a claim while another reads it from the database, collapsing per-Space Roles into a global role.
- **Rule:** Every Space-scoped request resolves an `ActiveSpaceContext` from the authenticated `AccountId` plus the requested `SpaceId` by reading the Membership row, before any authorisation decision. A request whose Space context cannot be resolved — no such Space, or no Membership in it — is refused with **404** (AD-3), never defaulted and never distinguished. Role is never read from a cookie, a claim, an API Token payload, or any cache outliving the request. `[Authorize(Roles = …)]`, `ClaimsPrincipal.IsInRole`, `IdentityRole` and Identity's role store are forbidden; an architecture test fails the build on their presence. ASP.NET Core Identity is used for authentication only — Account store, password hashing, cookie issuance.
- **Note (2026-11-02, story 4.4; Lee's Q1 (a)).** Additive; the rule above stands. The matrix's `Qualified` cells (an Admin changes Roles between Member and Viewer only, and removes only Members and Viewers) carry their target rule through a **pipeline-owned acting authority**: the pipeline, the only reader of the acting Role, asks `RoleCapabilityMatrix.RoleChangeAuthorityOf(role)` for the Role **sets** the actor may change from and to (Owner in none) plus the Roles it must still hold, and places them in the request-scoped `ActingAuthority`, which only the pipeline writes. The slice hands the sets to its store, which composes them into one guarded `UPDATE` under the Space's Memberships application lock, with an actor-still-holds-its-Role clause so an actor demoted while its change is queued cannot act on authority it lost (NFR-2). A change beyond the authority comes back as a typed `QualifiedRefusal` that the pipeline records and answers as the `403 insufficient-role` (AD-20 unchanged). Neither Role-read gate is widened. Gates: `Only_the_pipeline_sets_the_acting_authority`, `The_target_rules_agree_with_the_matrix_transcription`, `A_Qualified_cell_reaches_no_endpoint_without_its_target_rule`. Story 4.5's removal reuses the seam.
- **Note (2026-11-08, story 4.7; Lee's Q1 (a)).** Additive; the rule above stands. The pipeline echoes the Role it judged a Space-scoped request under in the `Yello-Role` response header (`Yello.Contracts.Spaces.RoleHeader`), on every `2xx` and every `403` it answers and never on a `404` of either kind, so the header cannot tell an in-Space `404` from the boundary's (AD-3). It is added when the answer starts, so an idempotency record never stores it and a replay carries the replaying request's live Role (AD-18). The pipeline stays the only reader of the Role; the header is its output, and `Exactly_one_production_type_writes_the_Role_header` holds the single writer. The client keeps the Role only in the tab's active-Space state, which every answer corrects; it caches it nowhere else, and the server never reads it back.

### AD-2 — Space scoping is enforced in the database, not the application

- **Binds:** every Space-scoped entity — NFR-1, FR-15, SM-1
- **Prevents:** a slice omitting a Space predicate and leaking across the boundary; the API surface leaking where the UI does not.
- **Rule:** Every Space-scoped table carries a non-nullable `SpaceId` and a row-level security policy filtering on `SESSION_CONTEXT('SpaceId')`.
  - Infrastructure calls `sp_set_session_context 'SpaceId', …, @read_only = 1` at the start of **every unit of work**, from `ActiveSpaceContext` and never from a client-supplied value. It is never set once per connection: a pooled connection reused across two requests for different Spaces is the exact leak this guards against.
  - The database is configured `MAXDOP = 1`. A documented SQL Server defect makes a parallel plan reading `SESSION_CONTEXT()` on a pool-reset session return **another tenant's rows, silently and successfully**. Serial execution removes the class; at NFR-8 scale it costs nothing.
  - EF Core global query filters restate every policy as an **independent** second layer, derived from application state rather than session context, so neither layer alone carries NFR-1. Raw SQL that bypasses global query filters is forbidden outside `Infrastructure`.
  - Cross-entity references inside a Space use composite foreign keys carrying `SpaceId` — an Assignee is `(SpaceId, MembershipId)` — so FR-21's same-Space constraint holds by construction rather than by validation.
  - A Space-scoped table without an RLS policy fails the schema test. The isolation suite includes a **pooled-connection reuse** case: two requests for different Spaces served consecutively on one physical connection.
- **Amendment (2026-11-02, story 4.3).** Additive; the rule above stands. A fourth named unit of work sets the `SpaceId` key: the Invitation unit of work (`InvitationScope`), on which the Invitation view and accept run (Lee's Q1 (a) and Q2 (a)). Its value is never client-supplied and never read from an `ActiveSpaceContext` (the caller holds no Membership there yet): the presented token is hashed and looked up in the policy-free `InvitationToken` index - token hash, Invitation id and `OfferedSpaceId`, written by the Invitation store in the issue's transaction and cascading from the Invitation - and the key is set to the `OfferedSpaceId` stored there at issue; a token that resolves to nothing sets a server-generated sentinel id that names no Space, so every state does the same work. The index is a named AD-2 variance beside `ApiToken.BoundSpaceId` (looked up by hash before any Space is known), read by exactly one type. The unit sets the `SpaceId` key alone and never `AccountId`, so it is not an Account-scoped surface and AD-24's rule line is untouched; it narrows `SpaceScope` without resolving a Role. It reads only the Invitation's offer fields through `OfferPredicates.Actionable`, the invited Space's name, the caller's own `Account` address, the Space's Memberships (the accept's screen and AD-25's Memberships-per-Space count) and its idempotency record; it writes only the Invitation's `State` (one guarded statement) and one `Membership`, plus the accept's idempotency record - the view writes nothing and never commits. No RLS policy, query filter or BLOCK predicate is added or relaxed. Gates: `SpaceSwitcherGateTests.The_SpaceId_key_is_set_by_exactly_the_named_units_of_work`, `RefusalBoundaryGateTests.The_token_index_is_read_by_its_configuration_and_one_named_reader_only` and `The_acceptance_unit_of_work_is_reached_only_by_its_port_its_registration_and_the_pipeline_step`, and `SchemaVarianceTests.NamedVariances`.
- **Note (2026-11-02, story 4.4; Lee's Q3 (a)).** `Membership` gains a `BLOCK AFTER UPDATE` predicate on `fn_SpaceIsolationPredicate(SpaceId)` (migration `MembershipBlockAfterUpdate`, expand-only), like every other Space table the product updates; its BLOCK AFTER INSERT stays Space-only and its FILTER is unchanged. A tightening: no RLS policy, query filter or session key is relaxed.

### AD-3 — The 403/404 line is drawn at the Space boundary and nowhere else

- **Binds:** all read and write paths, both surfaces — FR-15, NFR-1
- **Prevents:** each slice inventing its own refusal code and disclosing existence across Spaces; and a route shape that turns AD-20's refusal record into a timing oracle.
- **Rule:** A resource in a Space the caller holds no Membership in returns **404**, identically to a resource that does not exist. A resource in a Space the caller does belong to, refused for Role, returns **403**. No handler converts one into the other. Error bodies carry no Space name, resource title, or existence hint.
  - **Every Space-scoped route carries `{spaceId}` in the path** — the Consistency Convention is load-bearing for isolation, not just for naming, and an architecture test (AD-21) fails the build on a Space-scoped endpoint that resolves a `Task`, `Project`, `Label` or `StatusDefinition` without it. This is what keeps AD-20's asymmetry harmless: because the caller always supplies the Space, the boundary refusal that writes a record fires on exactly the condition the caller already knows — whether they hold a Membership there. A bare-id route (`/tasks/{taskId}`, a shareable deep link) would let the server resolve the owning Space itself, and then a record-writing boundary refusal and a recordless ordinary not-found become separable **by duration**, disclosing that the id exists somewhere in Yello. AD-23 already treats duration as part of its contract; that discipline is met here structurally instead, by removing the case rather than by padding it.
  - The isolation suite (AD-21) carries a **timing** case, not only a disclosure case: a boundary 404 and an in-Space not-found are compared for duration as well as for body. SM-1 as originally scoped measures what a response *says*, not how long it takes to say it.

### AD-4 — Browser and API traverse one authorisation path

- **Binds:** FR-16, FR-35, FR-36, NFR-1, SM-1
- **Prevents:** the two surfaces drifting so that a rule holds in the browser and not over the API.
- **Rule:** Browser requests and API-Token requests differ only in how `AccountId` and `SpaceId` are established. After that they enter the identical pipeline and the identical slice. No slice branches on calling surface. The isolation suite runs every case against both surfaces; a case that exists for one and not the other is a gap, not a choice.

### AD-5 — Owner uniqueness is a schema guarantee

- **Binds:** FR-3, FR-5, FR-7, FR-8, FR-13, FR-14, FR-42
- **Prevents:** two slices enforcing "exactly one Owner" differently in application code, and transfer passing through zero or two Owners.
- **Rule:** A filtered unique index on `Membership(SpaceId) WHERE Role = Owner` guarantees at most one Owner per Space. Ownership does **not** move in one step: it is an offer the named Membership must accept (AD-26), so the Space holds durable pending state between the two halves. Removing the Owner's Membership is rejected while it holds ownership, and a pending offer does not relax that — making an offer is not itself an exit (FR-8). Account deletion is refused inside the same transaction that checks for owned Spaces. Four deletion behaviours are fixed here because a cascade is the default an implementer reaches for and all four are wrong: a deleted Account leaves a tombstone so authored content keeps attribution (FR-3); removing a Membership does **not** delete Invitations that Membership issued (FR-12); removing a Membership or deleting an Account sets dependent `Task.AssigneeMembershipId` to null and never deletes the Task (FR-21); and those same two events **lapse** a pending Ownership Offer naming that Membership rather than deleting it or leaving it orphaned (FR-8, FR-14, FR-3).
- **Note (2026-11-02, story 4.4; Lee's Q2 (a)).** The filtered unique index carries **"at most one"** Owner: a second Owner row fails `2601` whatever the application does. It cannot carry **"at least one"**, because zero rows never violate uniqueness - which AD-26's demote-then-promote swap relies on. That half is held by the Role change's guarded statement (Owner is in no acting-authority set, so no Role change can read an Owner row as its target or write `Owner`) and watched by the S-2 invariant test after every Role operation and race. No trigger and no BLOCK predicate on the Owner row: neither is compatible with AD-26's swap, which passes through zero Owners mid-transaction.
- **Note (2026-11-07, story 4.5; Lee's Q1 (a), Q2 (a)).** Removing a Membership uses the same seam: the pipeline hands the slice `ActingAuthority.Removals` (`RoleCapabilityMatrix.RemovalAuthorityOf`: Owner removes Admin, Member and Viewer; Admin removes Member and Viewer; Owner is in no removable set), and the store composes it into one guarded `DELETE` under `Yello/Memberships/{spaceId}`, with the actor-still-holds clause and `Role <> 'Owner'`. The actor's own non-Owner row is removable on that route too. Leaving is a separate route, `DELETE /api/v1/spaces/{spaceId}/membership`, decided by **identity, not Role** (as AD-26 decides acceptance): it declares `ReadProjectsAndTasks`, the capability every Role holds, and its statement deletes only the caller's own non-Owner row; a gate keeps it the one write under that capability. The Owner on its own row, by either route, is `409 ownership-held`. "Never zero Owners" on removal rests, as for the Role change, on the guarded statements and the S-2 invariant test, not on the schema: a BLOCK BEFORE DELETE predicate or trigger would also block Space deletion's cascade of the Owner row. Invitations a removed Membership issued are untouched because their issuer key references `Account`; Tasks have no Assignee yet, so the `AssigneeMembershipId` clause is story 4.6's to honour inside this transaction.
- **Note (2026-11-08, story 4.6).** The Assignee is the composite key `(SpaceId, AssigneeMembershipId) -> Membership(SpaceId, Id)` with **NO ACTION**: `SET NULL` cannot apply to a key that shares the non-nullable `SpaceId`, and `CASCADE` would delete the Task. So the removal and the leave unassign explicitly - one `UPDATE dbo.[Task] SET AssigneeMembershipId = NULL WHERE SpaceId = @space AND AssigneeMembershipId = @target` - inside their own transaction, under the Exclusive `Yello/Memberships/{spaceId}` lock and before the guarded `DELETE`; a removal the `DELETE` then refuses is answered as a refusal, which rolls the unassignment back. An assignment takes the same lock **Shared** (compatible with other assignments, incompatible with a removal, a leave or a Role change), so no assignment can commit between the unassignment and the `DELETE`. A Space's deletion still works in one statement: the engine checks a NO ACTION key after the statement's cascades. Account deletion (story 5.4) must unassign the same way.
- **Note (2026-11-08, story 5.1).** The lapse is **written**. `RemoveCoreAsync` and `LeaveAsync`, under the Exclusive `Yello/Memberships/{spaceId}` lock and beside the unassignment, before the guarded `DELETE`, run `UPDATE dbo.[OwnershipOffer] SET State = 'Lapsed' WHERE SpaceId = @space AND RecipientMembershipId = @target AND State = 'Pending'` (`OwnershipOfferWrites.LapseNamingAsync`) - every pending offer naming the departing Membership, actionable or past its expiry - and a refused removal rolls it back with the unit of work. Account deletion (story 5.4) calls the same method for each of the Account's Memberships. A **Space deletion cascades its offers**: `FK_OwnershipOffer_Space_SpaceId` is the offer's only key, so the one deletion statement takes the offers together with every Membership they could name; nothing is orphaned and no lapse is meaningful there.
- **Note (2026-11-09, story 5.2; Lee's Q1 (a)).** The writes under `ReadProjectsAndTasks` are an explicit allow-list of identity-decided writes: leaving a Space, accepting an Ownership Offer and declining one (`Only_the_identity_decided_writes_sit_under_ReadProjectsAndTasks`, which replaced the leave-only gate). Each is guarded by identity in its own statement. The swap passes through zero Owners inside its one transaction, demote then promote under the Memberships lock; no other session sees that moment under RCSI, and the filtered index stays the last word on "at most one".
- **Note (2026-11-21, story 5.4; Lee's Q1 (a), Q3 (a)).** Account deletion is the AD-24 amendment of the same date's three-step sequence, and the four deletion behaviours land as follows. **Refused:** "inside the same transaction that checks for owned Spaces" is the Account-scoped check (step 1), which reads the caller's own `Owner` Memberships under `Yello/SpacesPerAccount/{accountId}` and writes nothing; an Owner with a pending offer is refused the same way. **Unassign and lapse:** each Space's leave is the existing `MembershipStore.LeaveAsync` on that Space's own unit of work - unassign, `OwnershipOfferWrites.LapseNamingAsync`, guarded `DELETE ... AND Role <> 'Owner'` - so "inside the deletion transaction" reads per Space as the transaction that deletes that Membership (the story's C1). An offer accepted before a Space's leave makes the leave meet an Owner row and the deletion stops with `409 account-owns-spaces`; Spaces already left stay left. **Tombstone:** read as the rendered attribution (UX-DR10), never a retained Account row - `Account` is hard-deleted and its address freed (C2). The one Account-keyed attribution, `Invitation.IssuedByAccountId`, becomes nullable with `ON DELETE SET NULL` (migration `InvitationIssuerSetNull`, expand-only); the engine's cascade reaches `Invitation` rows in Spaces whose key is not set, a Space the issuer was earlier removed from included, past the Space-only FILTER and BLOCK AFTER UPDATE predicates - proven by `An_Invitation_issued_in_a_Space_its_issuer_was_removed_from_survives_the_issuers_deletion_with_no_issuer`. A null issuer is served as `IssuerName = null` and rendered as a deleted Account; the stored `IssuerName` text stays in the row (a §6.4 ledger entry).

### AD-6 — An API Token's capability resolves at request time

- **Binds:** FR-36, FR-16, NFR-6
- **Prevents:** a Token freezing its Role at issue and outliving the permission that justified it.
- **Rule:** The Token record stores a hash only and the plaintext is returned exactly once. A Token is bound to one `SpaceId` at issue and that binding is immutable. Capability is the issuing Account's *current* Membership Role in that Space, resolved through AD-1. Membership removal, Space deletion and Account deletion invalidate the Token in the same transaction.
- **Note (2026-11-07, story 4.5).** Membership removal and leaving delete the `Membership` row - never a soft delete - so `FK_ApiToken_Membership_BoundSpaceId_AccountId ON DELETE CASCADE` takes every Token the Account holds for that Space in the same statement, the calling Token included when a Token leaves. The same transaction deletes the Account's `SpacePresence` row for the Space, so a removed Account stops counting toward NFR-8's presence bound at once and a rejoin starts with no presence.
- **Note (2026-11-21, story 5.4).** Account deletion invalidates its Tokens per Space: each Space's leave deletes the Account's `Membership` row there, and the cascade takes that Space's Tokens in the same statement and transaction (the story's C3 reading of "the same transaction"). The Account row is erased only once no Membership remains, so no Token outlives its Account; the raw-SQL `Deleting_the_Account_with_its_Memberships_invalidates_its_Tokens` stays as the schema proof and `REV-ACCOUNT-DELETED-BY-HOLDER` is the product-driven one.

### AD-7 — The cross-origin session contract is fixed

- **Binds:** FR-2, every browser request
- **Prevents:** per-endpoint cookie configuration, silent fallback to browser-storage tokens, and an unprotected cross-site surface.
- **Rule:** The client origin (Static Web Apps) and the API origin (Container App) are distinct. The Session cookie is `HttpOnly; Secure; SameSite=None`. CORS allows exactly the configured client origin with credentials — never a wildcard, never a reflected `Origin`. Because `SameSite=None` removes implicit CSRF protection, every state-changing request carries an anti-forgery token. No credential is ever written to `localStorage` or `sessionStorage`.

### AD-8 — The sync channel carries no authority; every inbound frame is authorised

- **Binds:** FR-31, FR-33, FR-34, NFR-2 — *the load-bearing decision*
- **Prevents:** the conventional "authorise at connect, then relay" design, under which FR-34 is unsatisfiable.
- **Rule:** A WebSocket connection grants nothing. Each connection holds an authorisation lease carrying `(AccountId, SpaceId, Role)`, established at connect and held **until invalidated by push** (AD-9). There is no TTL and no periodic revalidation — a lease that expired on a timer would require a database read per connection per interval, which AD-10 forbids and the free-tier allowance cannot afford; NFR-2's live-session clause — within **1 second** of the transaction boundary — is met by push latency, not by expiry: in-process push on a single replica (AD-14) clears it by a wide margin, and NFR-2 is deliberately worded so that a poller or a cross-replica hop would fail it. Every inbound frame is checked against a valid lease before it is applied, persisted or broadcast. A frame arriving on an invalidated lease is **discarded, not queued and not persisted**, and the connection is closed with an access-ended reason. Leases do not survive a process restart; connections re-establish and re-authorise.
- **Note (2026-11-29, story 7.3, additive).** The rule above stands. The channel is `GET /api/v1/spaces/{spaceId}/sync`, an ordinary Space-scoped request: the pipeline resolves, records and bounds the upgrade, and its unit of work commits before the socket is accepted, so no transaction outlives the upgrade. Session only (a Token is the `401` a Session-only route gives), subprotocol `yello.sync.v1`, and an `Origin` other than the configured client origin is `403 sync-origin-refused` before any Space is read, because neither CORS nor anti-forgery covers a WebSocket upgrade. The lease is `(AccountId, SpaceId, Role)` plus the Session's expiry, held by the process-local `SyncLeaseRegistry`; the first frame, `welcome`, reports its Role. Frames are JSON text discriminated by `type`; a refusal's problem travels in `problem`. Each frame is checked in memory, one at a time; a persisting frame runs in its own scope and unit of work and is judged by the named pipeline member `SyncFrameDispatcher`. The description append takes the Memberships lock Shared and re-reads its author's Membership and Role under it, so a removal or demotion that commits first wins whether or not its push arrived. Close codes are declared once in `SyncCloseReasons`: `4403 access-ended`, `4401 session-ended`, `4409 role-changed`, `4503 restarting`, `4400 protocol-error`, `4408 idle`.
- **Note (2026-11-30, story 7.4, additive).** The rule above stands. A Task's end is per Task, not per connection, so it is a frame, not a close: a deleted Task's editors receive `task-deleted { taskId }` and their editing leases end, freeing the editors-per-Task places, while each connection stays open for everything else it reads or edits. The deletion is recorded through the Application port `ITaskDeletions` during the unit of work and told after commit through the unit of work's commit hooks (never from a handler's return path, which runs before the pipeline commits); a rolled-back deletion tells nobody. `SyncLeaseRegistry.EndTask` frees the places at once and each connection tells its client after any frame it is already serving, so a change committed ahead of a deletion queued behind it is answered first. A `changes` frame that meets its Task gone on a connection that held the lease is answered `task-deleted` too, since the connection already knew the Task; a `join` of a missing Task stays `refused not-available`. A Space deletion keeps `access-ended`. Each end is logged `SyncTaskEnded` (Space, Task).

### AD-9 — Permission change is pushed to the sync layer, never polled

- **Binds:** FR-13, FR-14, FR-34, FR-42, NFR-2
- **Prevents:** a revocation that arrives whenever a poller happens to run, and per-slice divergence in how revocation propagates.
- **Rule:** Any operation mutating a Membership publishes `MembershipChanged(AccountId, SpaceId)` at its transaction boundary, delivered in-process to the sync layer, which invalidates matching leases immediately. An operation mutating more than one Membership publishes once **per affected Account**: accepting an Ownership Offer moves two Roles (AD-26) and must publish both, because a lease carries `Role` (AD-8). Effect is observable without the affected participant acting. Changes admitted before invalidation are retained; nothing authored after it is admitted by any route, including a delayed or retried frame.
- **Note (2026-11-29, story 7.3, additive).** The first production subscriber is `SyncLeaseInvalidation` (scoped, forwarding to the registry): it marks the named leases pending on the publishing request's thread, and one Membership read per affected pair, off that thread, decides each - gone ends it `access-ended`, another Role `role-changed`, the same Role re-issues it. A Space deletion records one `MembershipChanged` per Member in its unit of work, read before the cascade. Sign-out (after its commit) and Account deletion (once past its ownership check, before the first leave) end every connection of the Account `session-ended` through the Application port `ISyncSessions`, which the Host implements. An event made with raw SQL publishes nothing, and the next persisting frame meets it under the Memberships lock.
- **Note (2026-11-02, story 4.4, Q7 (a) and Q18 (a)).** The publish seam exists: a store records `MembershipChanged` through the Application port `IMembershipChanges`, the unit of work publishes it after its commit (never on a rollback, a refusal or a no-op) to every registered `IMembershipChangeSubscriber`, in-process, and writes one `MembershipChangedPublished` log line per publish. The Role change and the Invitation accept publish; production registers no subscriber until stories 7.3 and 7.7. No timer and no table (AD-10).
- **Note (2026-11-08, story 4.7; Lee's Q1 (a)).** Until the sync channel exists, a Role change reaches an open tab on that tab's **next request of any kind**, a read included, through the `Yello-Role` header (AD-1's note); nothing is polled and the client runs no timer (`No_client_file_polls_on_an_interval`). The client has one Role entry point, `ActiveSpaceState.ReconcileAsync`, filtered to the tab's active Space; a drop is narrated before the lower Role is applied. The sync channel's push (stories 7.3, 7.7) calls the same entry point, and the 1-second clause of NFR-2 is proven through it then (7.8).
- **Note (2026-11-09, story 5.2).** An acceptance records `MembershipChanged` twice - the former Owner and the new Owner, each once - only after both statements wrote one row; a refusal, a rollback and a replay record nothing. The `Yello-Role` header on the acceptance's own `204` is the Role judged at request start, the recipient's old one, by the header's contract; the client therefore re-reads the Space after the `204` (`ActiveSpaceState.RequestReread`), and the rise reaches `ReconcileAsync` like any other. The former Owner's tab learns of its drop on its next request.

### AD-10 — Nothing touches the database on an unconditional timer

- **Binds:** all — §6.3 cost ceiling, NFR-8
- **Prevents:** a health check, poller or keep-alive that both prevents Azure SQL auto-pause and silently drains the free vCore allowance.
- **Rule:** No component queries the database on a fixed interval. Liveness and readiness probes answer from process state without a round trip. The outbox dispatcher is triggered in-process when a message is enqueued; its recovery sweep for messages unflushed by a crash runs at process start and otherwise **piggybacks on inbound request traffic**, so it never wakes an idle database. Cleanup jobs run at most daily. Introducing any scheduled database access more frequent than daily requires amending this AD.
- **Note (2026-11-08, story 4.6; Lee's Q4 (a)).** Every enqueue also writes a `NotificationSend` record - the Space, the kind and the time, never the content or the recipient - in the same request transaction, beside the outbox row, so it commits or rolls back with the triggering write and keeps SM-C4 derivable after the outbox row is deleted on send (FS-NFR-2). It is Space-scoped under the policy and cascades with its Space. It is written at enqueue because the dispatcher runs with no session key and cannot insert a Space-scoped row; so it counts an enqueue that committed, not a confirmed delivery, and an email abandoned after its last attempt still counts. An enqueue outside a Space-scoped unit of work is refused rather than recorded without a Space. The assignment email (FR-40) is the second kind on this path: enqueued only when the Assignee changes to a Membership whose Account is not the actor's.

### AD-11 — The client edits a replica; the server admits or rejects

- **Binds:** FR-31, FR-33, FR-34, NFR-3
- **Prevents:** a design that round-trips keystrokes (failing the 16 ms budget) or one that trusts client-supplied text.
- **Rule:** The client applies local edits to its own replica immediately and never blocks on the network. The server never accepts whole-text from a client as truth; it admits or rejects each change. A rejected change is reverted in the client replica. The client is never the arbiter of what is in the Space.
- **Note (2026-11-30, story 7.4, additive).** The rule above stands. *Strict admission:* the server admits through `ITextReplica.Admit`, which refuses (`MissingDependency`) a change that builds on anything the server does not hold and (`ImplausibleIdentity`) one whose identities run more than `ITextReplica.IdentityAllowance` (2^20) ahead of the highest it holds, so every refusal is final, every admitted change is placeable, and a dependent of a refused change in the same batch is refused too. `Apply` keeps holding such a change, for clients and reconnection. *Origin binding:* every editing identity belongs to one Account (`TaskDescriptionOrigin`, Space-scoped under the RLS policy and the query filter): the channel binds the identity it allocates at `join`; an identity a REST caller mints is bound to its first author; a change under an identity bound to another Account is refused at its position. *Relay:* only what the append newly wrote is relayed; a resend reaches nobody. *Field and replica in step:* the client reads and writes its field only through an in-process (synchronous) module; it records a keystroke after the frame that paints it, by comparing the field with the text last written there, and before any change from elsewhere (an arrival, an answer's missing changes, a withdrawal) it records what the field holds first, applies the change and writes the field back with the caret mapped through it. A refused input is written back out of the field. A refusal is reverted silently: a conforming client meets one only through a defect or a forgery. *Flush window:* pending changes go once the oldest has waited 50 ms with no batch out, and as soon as the batch out is answered; one batch is out at a time. *NFR-3 measured:* the local budget as a frame count (Lee's decision of 2026-11-30): the typed character is painted in the first animation frame after its `keydown` at p95, at 20,000 visible plus 20,000 deleted characters, because the wait for the next frame alone is ~16 ms at p95, so a millisecond figure measures the browser's frame clock; the remote budget from the sender's keystroke to the receiver's paint, composed of a browser half (two pages on the test hub, 25 ms injected each way) and a server half (`changes` sent to `arrived` received over the real Host); both Nightly and explicit.

### AD-12 — Text merge sits behind one port whose contract is the conformance suite

- **Binds:** FR-31, FR-33, NFR-3, NFR-4
- **Prevents:** two stories choosing different merge semantics, and whole-field last-writer-wins entering by the back door.
- **Rule:** Exactly one interface (`ITextMergeStrategy`) with exactly one registered implementation. No domain, application or sync code references a concrete merge type. The port's contract is an executable conformance suite encoding FR-31, FR-33 and NFR-4, written before any implementation and passing before any implementation merges. Expected implementation: a plain-text sequence CRDT in `Yello.Merge`, one source compiled to WASM for the client and native for the server.
- **Note (2026-11-22, story 7.1, additive).** The rule above stands. The algorithm chosen is a hand-written, operation-based plain-text sequence CRDT of the RGA family, as internal sealed types in Yello.Merge behind `TextMerge.CreateStrategy()`: every Unicode scalar has a unique (replica, Lamport clock) identity, an insert names the character it follows and is ordered against concurrent inserts at the same place by identity, a delete names the characters it removes and leaves them as placeholders, and a change whose anchor or targets have not arrived is held until they do. The has exchanged on reconnection is per-origin ranges of change sequence numbers, not one counter per origin, because a change withdrawn after the server refused it (AD-11) leaves a permanent gap. Why: it matches the expectation above and the memlog's resolution (one C# source for the WASM client and the native server), it adds no dependency (YDotNet has no WASM target; Ycs is unreleased), and it passes the conformance suite in `tests/Yello.Tests.Merge`, which whole-field last-writer-wins demonstrably fails. This sets aside the earlier preference for a proven library over hand-rolling (memlog, first merge decision), which the later deferral behind this port superseded when the client became WebAssembly; the risk that preference named, a hand-rolled merge failing silently at ten editors or five minutes offline, is what the conformance suite and its seeded interleaving harness exist to catch, and a vendored library remains a registration change behind the factory. Interleaving of concurrent multi-character inserts at one place is not prevented; FR-31 does not require it. **Any other candidate that passes the suite remains admissible**; replacing this one is a change behind the factory, with no caller edited.

### AD-13 — A Task description persists as an append-only change log plus a derived projection

- **Binds:** FR-30, FR-31, FR-33, FR-35
- **Prevents:** one slice storing the description as a mutable column while another stores changes, making the merge strategy unswappable.
- **Rule:** `TaskDescriptionChange` rows are append-only and immutable. The plain-text projection on `Task` is derived from them and is the only representation read by the REST API and the List View. Nothing writes the projection except the projector, which recomputes it **inside the same transaction that appends the change** — so a read after an admitted write is never stale, and there is no second writer to race with. Clients batch frames rather than sending one per keystroke, which is what keeps that affordable. Compaction replaces a prefix of the log with a snapshot row and never mutates existing rows.
- **Note (2026-11-22, story 7.2, additive).** The rule above stands. What compaction preserves: every `Change` row, with its author (`AuthorAccountId`, nulled only by Account erasure), the author's name captured at write time and its `RecordedAt`, is never removed or altered, so per-author change counts and timestamps (AR-19, SM-5) are preserved by construction. "Replaces a prefix" is read as **for the rebuild**: when the `Change` rows after the latest `Snapshot` reach a threshold (500 by default, the `TaskDescription:CompactionThreshold` setting), the appending transaction also appends one `Snapshot` row holding the server replica's encoded state up to its sequence, and deletes the superseded `Snapshot`, which is derived and carries no author. A rebuild reads the latest snapshot plus the change rows after it. The projector is the description store's one `ExecuteUpdate` of `Task.Description`, after the rows are added and inside their transaction; the write path before the sync channel is `POST …/tasks/{taskId}/description/changes`, carrying encoded changes and never text, through the Application slice the sync channel is to reuse.

### AD-14 — The sync service is single-replica and rebuildable from the log

- **Binds:** FR-31, FR-33, NFR-4, NFR-8
- **Prevents:** an implementation that assumes it is the only process forever, or one that assumes a shared backplane that the budget does not buy.
- **Rule:** The Container App runs at most one replica. In-memory document state is a cache only: every admitted change is durable in the log before it is broadcast, and a replica restart mid-session loses no admitted change. No design may require a shared in-memory backplane or sticky per-document routing.
- **Note (2026-11-29, story 7.3, additive).** The single-revision swap briefly runs the old and the new process together. Correctness does not rest on the push: every persisting frame re-reads its Membership under the Memberships lock, so a lease the old process never heard about still admits nothing after a removal. On `ApplicationStopping` every connection is closed `4503 restarting` and clients reconnect to the new revision and re-authorise. The 1-second push clause of NFR-2 is accepted as unguaranteed inside the swap window; during it each process counts its own editors. An architecture gate bans SignalR, Redis and Web PubSub references in production.

### AD-15 — Board position is a jittered fractional index, scoped to (Project, Status)

- **Binds:** FR-29, FR-35, and AD-29's read path
- **Prevents:** integer positions and bulk renumbering, which make concurrent moves discard one another; and a key whose ordering the database does not actually reproduce.
- **Rule:** `Task` carries a lexicographically sortable position key unique within `(ProjectId, StatusId)`, generated by fractional indexing with jitter. A move writes only the moved Task's key — never a renumber of siblings. The key is readable over the API and not writable (FR-35).
  - **The key column is declared `COLLATE Latin1_General_100_BIN2`, and the migration is what enforces it.** "Lexicographically sortable" is a property of the *algorithm*; whether the database reproduces that order is a property of the *collation*, and the two do not agree by default. Azure SQL Database's default is `SQL_Latin1_General_CP1_CI_AS` — **case-insensitive** — under which a mixed-case fractional-index alphabet (base62 is the usual choice) makes `a0` and `A0` compare **equal**: `ORDER BY` becomes non-deterministic between them and the uniqueness constraint rejects the second as a duplicate. A binary collation compares by code point, which is exactly what the algorithm assumes. `ALTER DATABASE … COLLATE` is not supported on Azure SQL Database, so this is set at column definition and cannot be retrofitted server-wide later.
  - Same collation on the `(ProjectId, StatusId, PositionKey)` index that AD-29 seeks against — a keyset seek of `PositionKey > @last` is wrong in precisely the same way if the comparison is case-insensitive.

### AD-16 — Status deltas key on Status identity; the effective set is derived, never stored

- **Binds:** FR-19, FR-20, FR-24, FR-25, FR-26, FR-27, FR-41
- **Prevents:** name-keyed deltas, which cannot express FR-27's rename-cascade conflict detection, and a materialised set going stale against a Space-level change.
- **Rule:** A `StatusDefinition` has a stable id surviving rename at both levels. A Project's delta is a set of operations keyed by that id, never a materialised list. The effective set is computed on read; caching is permitted only within a single request. No table stores a Project's effective Status set.
- **Note (2026-11-21, story 6.1, additive):** a Status a Project adds is itself a `STATUS_DEFINITION` row owned by that Project (nullable `OwnerProjectId`, a NO ACTION key to `PROJECT`, since a cascade would be a second path from `SPACE`), so `TASK`'s `(SpaceId, StatusId)` key covers every Status a Task can hold. `STATUS_DELTA_OP` is the table `StatusDeltaOperation`: `Add`, `Rename` and `Place` operations, at most one per Project, Status and kind, applied in `Sequence` order; a `Place` names the Status it goes after, never an ordinal, so a Status no Project placed keeps its Space-order slot. The ER below therefore also has `PROJECT ||--o{ STATUS_DEFINITION : adds`.
- **Note (2026-11-21, story 6.2, additive):** the delta gains a fourth kind, `Remove`, keyed on a Space default's id, so the default stays "removed in this Project" against later Space-level changes and can be added back under the same id by deleting that operation. Removing a Status the Project added writes no `Remove`: its definition and its operations are deleted, so its name leaves the owned-name index and adding it again makes a new Status. A removal re-anchors every other `Place` so the remaining order does not move, and deletes the removed Status's own `Rename` and `Place`. `(SpaceId, ProjectId, Sequence)` is unique.
- **Note (2026-11-21, story 6.3, additive):** a Space-level change of the defaults writes only `STATUS_DEFINITION` rows with no owner: an add inserts one, a reorder rewrites the defaults' `Position` to 0..n-1, and a rename sets the default's `Name`. No Project row is written for any of them; every Project follows through the derivation. The one per-Project write is a rename deleting `Rename` operations of that Status: those whose name equals the old or the new Space name exactly, and, on a "replace" decision, those of the Projects whose own name differs from both (the conflict a rename without a decision is refused for, naming each such Project). A Space-level Status lock, `Yello/StatusDefaults/{spaceId}`, held Exclusive by a Space-level change and Shared by every Project delta write before its Project's lock, serialises the two levels' name checks, so no Project's effective set ever holds a name twice.
- **Note (2026-11-22, story 6.4, additive):** a Space-level removal deletes the default's own `STATUS_DEFINITION` row, last, after every affected Project's Tasks have been migrated and every `STATUS_DELTA_OP` naming it - as its Status or as a `Place` anchor, in any Project, the `Remove` ops of Projects that had already removed it included - has been deleted. A Project whose places the default anchored has every `Place` replaced by `EffectiveStatusSet.Reanchored` against its set before the removal, so the rest of its order does not move; those re-anchored places are the only per-Project rows written. The remaining defaults' `Position` values are not rewritten. Ids are never reused, so a Project cannot add the removed default back.

### AD-17 — Status removal and Task move are single atomic operations

- **Binds:** FR-26, FR-27, FR-41
- **Prevents:** partial application leaving a Task holding a Status its Project does not expose.
- **Rule:** Removing a Status and remapping every occupying Task is one transaction, with no partial application. Moving a Task between Projects (FR-41) is one transaction combining reparent and, where required, Status migration. No endpoint accepts a Status removal or a cross-Project move without the mapping it requires. An invariant test asserts that no Task ever holds a Status absent from its Project's effective set.
- **Note (2026-11-22, story 6.4, additive):** the Space-level removal (`POST …/statuses/{statusId}/remove`) is one transaction across every Project of the Space. Its mapping is one Space-wide destination plus a destination of its own for each Project that holds the Status with Tasks in it and whose set after the removal lacks the Space-wide one; it is judged at commit, and a Project still without one refuses the whole removal (`409 status-project-destination-required`), never falls back. A default that is some Project's only Status is not removed (`409 status-set-empty`, naming the Projects). Lock order: `StatusDefaults` Exclusive, then `ProjectsPerSpace`, then `ProjectTasks` of every Project whose set holds the Status in one sorted order (`ApplicationLocks.TakeProjectTasksAsync`, which a cross-Project move reuses); the occupancy is counted after the last lock is granted. Nothing takes `StatusDefaults` after either of the others, and nothing takes `ProjectsPerSpace` after `ProjectTasks`.
- **Note (2026-11-22, story 6.5, additive):** the single-Task cross-Project move is `POST …/tasks/{taskId}/project` with `{ projectId, statusId? }`, on both surfaces. One transaction, one row write: `ProjectTasks` of the source and the destination through the sorted `ApplicationLocks.TakeProjectTasksAsync` only (never two single takes, never `StatusDefaults` or `ProjectsPerSpace`), then the Task row (`UPDLOCK, INDEX(1)`). Decision order, every read after the last lock: the Task again (gone, or no longer in the source, is the boundary `404`); the destination again (deleted meanwhile is `400 invalid-task-project`); the destination's effective set (a named Status outside it is `400 invalid-status-destination`; none named and the Task's own outside it is `409 status-destination-required`, and a named Status is applied even when the Task's own would be kept); the destination's Tasks-per-Project count (AD-25 note); then `ProjectId`, `StatusId` and `PositionKey` (after the destination column's last key) in one `UPDATE`. Every other writer that locked a Project by the Task's Project re-checks it under the lock and answers `404` when the Task left.
- **Note (2026-11-22, story 6.6, additive):** the bulk form is `POST …/projects/{projectId}/statuses/{statusId}/tasks/project` with `{ projectId, statusId? }`, on both surfaces: every Task of one source Status moves in one transaction, one Status at a time. The same two `ProjectTasks` locks through the same sorted helper, and no other lock. The selection is decided under the locks, never sent by the caller: every Task holding the Status when the locks are granted. Decision order, every read after the last lock: the source again (gone is the boundary `404`), the source's set (not holding the Status is the boundary `404`), the destination again (`400 invalid-task-project`), the destination's set (the single move's mapping rule, through one shared helper), the count selected (none is `200` with nothing moved), the bound (AD-25 note), then one set-based `UPDATE` writing `ProjectId`, `StatusId` and `PositionKey` - `TaskStatusMigration`, which the Status removals share with the source as their own destination. A write that does not cover exactly the Tasks counted fails and rolls back.

### AD-18 — Every state-changing request is idempotent under retry

- **Binds:** NFR-5, FR-38
- **Prevents:** a retried write applying twice, in a system that explicitly rate-limits and therefore invites retries.
- **Rule:** Every state-changing endpoint accepts an `Idempotency-Key`. A replayed key returns the original response without re-applying the effect. Rate-limit refusals are machine-readable and carry `Retry-After`. Rate limiting is partitioned per Token so one Space's consumption cannot exhaust another's.
- **Variance (2026-10-31, story 3.3).** The Space deletion (`DELETE /api/v1/spaces/{spaceId}`) accepts and validates an `Idempotency-Key` (a malformed one is `400`) and looks it up, but records nothing: its record would hang off the Space it destroys (the record's foreign key refuses the insert, and the cascade would take it). A replay after a committed deletion therefore finds no Membership and answers the boundary's `404`, not the original `204` - the original answer's scope no longer exists. Nothing is applied twice (NFR-5 holds), and the client treats a `404` on its own deletion as already gone. The route carries the `DestroysItsSpace` marker, and `RefusalBoundaryGateTests.Only_the_deletion_route_carries_the_marker_that_it_destroys_its_own_Space` holds it to that one route.

### AD-19 — The API is versioned by URL path segment and its shape is contract-tested

- **Binds:** FR-37
- **Prevents:** a field being removed, renamed, retyped or an input narrowed inside a live version.
- **Rule:** Routes carry the version as the first path segment — `/api/v1/…`, then `/api/v2/…`; at most two versions are served concurrently. A snapshot contract test locks each served version's response shape and accepted input; any breaking change within a version fails the build. Deprecation is announced before withdrawal and the version keeps serving throughout the announced period.
- **Note (2026-11-30, story 7.4, additive).** The description read `GET …/tasks/{taskId}/description` now answers `{ text }` alone, and the state an editor bootstraps from moves to `GET …/tasks/{taskId}/description/state` (`{ state, version }`), which declares `EditTaskDescriptionCollaboratively`, so a Viewer is never served deleted text. This narrows a `v1` response inside its version, which the rule forbids for a published contract; it is taken now because no external consumer exists yet (Epic 8 publishes the contract), and the snapshot gates are updated with it. The channel's `join` is catalogued as equivalent to the state route. The sync channel gains the outbound frame `task-deleted { taskId }` (AD-8's note of the same date).

### AD-20 — Every refusal is recorded and classified

- **Binds:** NFR-7, SM-1, SM-2
- **Prevents:** cross-Space probing being indistinguishable from ordinary permission failures in the record.
- **Rule:** The pipeline — not the slice — writes an `AccessRefusal` row for every 403 and every Space-boundary 404, carrying the acting Account, the target Space, the capability attempted, the outcome, and a kind of `CrossSpace` or `InsufficientRole`. Retained 90 days, purged by a job running at most daily (AD-10).

### AD-21 — The dependency rule is a build gate, not a convention

- **Binds:** all
- **Prevents:** the paradigm eroding one story at a time.
- **Rule:** `Domain` references no other project. `Application` references only `Domain`. `Infrastructure` references `Application` and `Domain`. `Host` references all. EF Core types never appear in `Domain`; ASP.NET Core types never appear in `Application` or `Domain`. Enforced by ArchUnitNET tests that fail the build.
- **Note (2026-11-22, story 7.2, additive).** `Infrastructure` also references `Yello.Merge`. The merge adapter lives in Infrastructure, as the source tree places it: the description store rebuilds a Task's description from its log and writes the projection inside the appending transaction, which needs the merge port and the unit of work in one place. It consumes the `ITextMergeStrategy` the Host registers and registers none of its own; `Yello.Merge` carries no EF Core or ASP.NET Core type. Domain declares the port the slice uses (`ITaskDescriptionLog`), speaking bytes and outcomes, so no merge type reaches `Domain` or `Application`. The edge is a row in `AllowedReferenceEdges`.

### AD-22 — An Account and its Personal Space are created by one implementation, in one transaction

- **Binds:** FR-1, FR-4, FR-11
- **Prevents:** the two paths that create an Account — direct registration and registration-while-accepting-an-Invitation — provisioning differently, leaving an Account with no Space or with two.
- **Rule:** Exactly one slice creates an Account, and it provisions the Personal Space and its Owner Membership in the same transaction. `AcceptInvitation` delegates to it and never provisions independently; the invited Space's Membership is a separate, additional Membership. Registration completing with anything other than exactly one owned Space is a failed transaction, not a repairable state.

### AD-23 — An Account's existence is never disclosed to an unauthenticated or unrelated caller

- **Binds:** FR-1, FR-2, FR-10, §6.1
- **Prevents:** one slice returning `409 Conflict` on a duplicate email while another returns `200`, turning registration into an account-enumeration oracle.
- **Rule:** Registration, authentication and Invitation issue return responses that are **identical in status, body and shape** whether or not the address is known to Yello. They are also identical in *duration*: the work performed does not branch on existence — a registration attempt for an existing address still performs the password hash it would otherwise skip. Failed authentication never distinguishes unknown address from wrong password. Email addresses are readable only by Owners and Admins of a Space the Account is a Member of; no endpoint returns an email address to anyone else.

### AD-24 — Exactly two surfaces are Account-scoped rather than Space-scoped, and they are enumerated

- **Binds:** FR-9, FR-2, §7, §8
- **Prevents:** a slice needing to read across Spaces (listing "my Spaces") disabling RLS, opening a second connection, or inventing its own bypass — and that bypass then spreading.
- **Rule:** AD-2's Space-scoped context is the default and applies everywhere except two named surfaces: **Space switcher** (list the Spaces this Account holds Membership in) and **Account settings** (profile, password, API Tokens, account deletion). Those run under an `AccountScopedContext` whose RLS predicate is `SESSION_CONTEXT('AccountId')`, never a disabled policy and never a raw connection. They may return Space **identity** — id and name — and nothing else: no Project, Task, Membership, Label or count crosses a Space boundary through them. Adding a third Account-scoped surface requires amending this AD; §8 rules out cross-Space views, so there should not be one.
- **Amendment (2026-10-29, story 3.1).** Additive; the rule above stands.
  - **A third Account-scoped unit of work is named: Space creation** (`POST /api/v1/spaces`, FR-5). It reads exactly one thing across Spaces — the acting Account's own Membership count, for AD-25's Spaces-per-Account bound — and writes the new Space under its own server-generated `SpaceId`. It returns the new Space's identity (id and name) and nothing else; the count is never returned as data, only as the bound's `limit` in a refusal. It is not a cross-Space view, so §8 is untouched.
  - **The second permitted read is named now as well:** the delete-Account refusal that lists every Space the Account owns (FR-3). Its implementation stays story 5.4's, inside Account settings.
  - **Why this is recorded rather than left implicit.** The count is the caller's own and discloses no other Account's data. But this AD exists precisely so that an unauthorised read is never solved by disabling row-level security, opening a second connection, or inventing a bypass that then spreads — so a read it did not name, however harmless, is named here before it is built.
  - **The mechanism, as a rule.** Space creation runs on **one** named unit of work (`SpaceCreationScope`) that sets **both** session-context keys, `AccountId` from the Session and `SpaceId` to the server-generated id of the Space being created, inside one transaction: it takes the Account's application lock, counts `Membership` `WHERE AccountId` = the caller, inserts the Space, its Owner Membership and its default Statuses, and commits — so the count and the creation are AD-25's one transaction. `Membership`'s BLOCK predicate stays Space-only, so the `AccountId` key admits no write into any other Space. **This is the only unit of work that may carry both keys.** It is not a pattern for any other read or write: a later story that needs both keys (story 4.3's registration-while-accepting, for one) amends this AD again rather than reusing this exemption, and `SpaceSwitcherGateTests.No_caller_but_the_Space_creation_unit_of_work_sets_both_session_context_keys` fails on a second caller. The creation's `Idempotency-Key` record is Account-scoped (`AccountIdempotencyRecord`, under its own policy on `SESSION_CONTEXT('AccountId')`).
  - **`Space` and `Account` stay policy-free, as a recorded variance.** `Account` is global and holds no Space content. `Space` has no `SpaceId` column to scope by; a predicate on it would have to admit by `Id` = the `SpaceId` key or by a Membership join under the `AccountId` key — a correlated predicate on the switcher's hot path that NFR-1 does not need, because `Space` carries identity only. Instead, the types that read or write `Space` are a named list (`RefusalBoundaryGateTests.Space_is_read_only_where_named`), and its one update — the rename — filters on the resolved context's `SpaceId` (`The_only_update_of_a_Space_is_the_rename_of_the_resolved_Space`).
- **Amendment (2026-10-31, story 3.3):** `SpaceStore` gains the one deletion of `Space`, the resolved Space only, under the `SpaceId` key alone. `The_only_update_of_a_Space_is_the_rename_of_the_resolved_Space` becomes '... the rename or the deletion of the resolved Space'. Additive; the rule above stands. No unit of work sets the `AccountId` key alongside it, and no RLS policy or block predicate is added or relaxed: the deletion is one statement filtered on the resolved id, the database's cascades do the rest, and `The_only_bulk_writes_of_a_Space_are_the_rename_and_the_deletion_in_SpaceStore` names both bulk writes.
- **Amendment (2026-11-02, story 4.3) - a correction to the 2026-10-29 amendment's example.** Additive; the rule above and the 2026-10-29 text stand as written. That amendment named "story 4.3's registration-while-accepting" as a later story that would need both keys. It does not: `Membership`'s BLOCK AFTER INSERT predicate is Space-only, so no single unit of work can insert both the Personal Space's Owner Membership and the invited Space's Membership, whatever keys it carries. Registration-while-accepting is therefore two units of work (Lee's Q3 (a)): the unchanged registration slice (its own Personal Space, AD-22), then the accept on the Invitation unit of work, which sets the `SpaceId` key alone (AD-2's amendment of 2026-11-02). `SpaceCreationScope` remains the only unit of work that carries both keys, and no Account-scoped surface is added.
- **Amendment (2026-11-21, story 5.4; Lee's Q1 (a)) - Account deletion.** Additive; the rule above stands. `DELETE /api/v1/account` is part of the **Account settings** surface (no new `AccountScopedSurface` member), Session only.
  - **The owned-Space read named on 2026-10-29 is built**: the caller's own `Membership` rows with `Role = Owner`, joined to `Space` for the name, under the `AccountId` key - the caller's own Memberships and Roles, never anyone else's - answered as identity only (`409 account-owns-spaces`, `spaces: [{ id, name }]`, by name then id). It is not an `AccessRefusal`: the caller acts on itself.
  - **The write is a sequence of three units of work, not one transaction**, because `Task`, `OwnershipOffer`, `SpacePresence` and `Invitation` admit only the `SpaceId` key, which AD-2 sets read-only once per connection. (1) **Check** - Account-scoped (`AccountSpaceDirectory`), under `Yello/SpacesPerAccount/{accountId}`: any owned Space refuses; otherwise the held `SpaceId`s are read, and nothing is written. (2) **Leave each Space**, in id order, on the existing Space-scoped unit of work (`IActiveSpaceResolver.BeginAsync` + `MembershipStore.LeaveAsync` + commit, one Space at a time; `AccountDeletion` is the one non-pipeline type admitted to the resolver by `Only_the_pipeline_depends_on_the_Space_resolver`). An `OwnershipHeld` leave stops the sequence with the owned-Space refusal, read again. (3) **Erase** - Account-scoped again, under the same lock: the Account's Memberships are read again; any left get one more leave pass, then `409 account-deletion-interrupted` if they still arrive; otherwise the Account's `AccessRefusal` rows and its `Account` row are deleted and committed (its `AccountIdempotencyRecord` rows cascade; `Invitation.IssuedByAccountId` is set null).
  - **It adds no session-key setter, relaxes no policy, adds no BLOCK predicate and carries no unit of work with both keys.** The `AccountId` key keeps exactly its two setters (`AccountSpaceDirectory`, `SpaceCreationScope`); the account lock is never held across step 2, so no Account lock is held while a Space lock is taken.
  - **Recorded cost.** A crash or a mid-sequence refusal leaves the Account out of the Spaces already left with its row intact. Deletion is irreversible by intent (PRD §6.2) and sending it again completes it, so the partial state is further along the caller's own request and never another Account's loss. Owner: Lee (ledger).

### AD-25 — NFR-8's bounds are enforced as refusals at one choke point

- **Binds:** NFR-8, all creation slices
- **Prevents:** each creation slice deciding independently whether a limit exists, so that some refuse, some silently accept and the stated scale envelope means nothing.
- **Rule:** Every bound in NFR-8 — Spaces per Account, Memberships per Space, Projects per Space, Tasks per Project, concurrent editors per Task, concurrent Sessions per Space — is declared in one place and checked by the pipeline, not by the slice. Exceeding a bound is a refusal with a machine-readable reason, inside the same transaction as the creation it refuses. A bound that is not enforced is a defect, not a relaxation: NFR-8 requires visible degradation, never a wrong answer.
- **Note (2026-11-22, story 6.5, additive):** a move of a Task into another Project adds a Task to the destination, so the Tasks-per-Project bound is consulted there too. The destination is in the body, not the route, so the pipeline cannot count it; and a pipeline lock on the destination taken before the move's sorted pair of Project locks would let two opposite moves deadlock. The move's slice (`MoveTaskToProjectHandler`) therefore counts the destination itself, after both locks, through the same `IBoundCounter`, the same `BoundRegistry` limit and the same refusal body (`409 bound-reached`) and log line as a creation. It is the one slice that counts a bound; the gates that keep the registry and the counter to the pipeline name it as their one exception. The source is never counted.
- **Note (2026-11-22, story 6.6, additive):** the bulk move of one Status into another Project (`MoveStatusTasksToProjectHandler`) counts the destination the same way, after both locks, and refuses when the destination's count plus every Task it would add exceeds the limit; landing exactly on the limit is admitted. The pipeline and the two cross-Project slices are therefore the only readers of the registry and the counter, and the two gates name exactly those two slices. Each slice's handler test pins that `TasksPerProject` is counted, for the destination only, after `LockProjectsAsync`.
- **Note (2026-11-29, story 7.3, additive):** the concurrent-editors-per-Task bound is counted by the sync channel's lease registry, in memory, with the count and the admission one step under its gate, because an editing lease is not a row and must not outlive the process. Its refusal is the frame `edit-refused { taskId, problem: bound-reached, bound: concurrent-editors-per-task, limit }`, the same `BoundReached` log line, and no `AccessRefusal`; the connection and read access stay. The registry is the third named reader of `BoundRegistry`.

### AD-26 — An Ownership Offer is durable pending state, and accepting one is authorised by row identity rather than Role

- **Binds:** FR-8, FR-42, FR-3, FR-14, NFR-1
- **Prevents:** at-most-one-pending-offer enforced differently in each slice; an implementer Role-gating the offer because every other capability is Role-gated; and a two-row ownership swap that transiently shows two Owners.
- **Rule:** An `OwnershipOffer` carries `SpaceId`, the named recipient `MembershipId`, `ExpiresAt`, and a `State` of `Pending`, `Accepted`, `Declined`, `Revoked` or `Lapsed`. A filtered unique index on `OwnershipOffer(SpaceId) WHERE State = Pending` guarantees at most one pending offer per Space — the same schema-level guarantee AD-5 gives Owner uniqueness, for the same reason. **Accepting or declining is authorised by row identity — is the caller the named Membership — never by Role.** FR-8 permits any Role to be named, so this is the only capability in Yello decided outside the FR-16 Role matrix. Every transition is guarded in the slice by `WHERE State = Pending` with a rowcount check, not by the endpoint's `Idempotency-Key` alone (AD-18 still applies on top), because FR-42 admits no route — the API included — by which ownership arrives unrequested. Acceptance performs the Role change as **two `UPDATE` statements inside one transaction, in this order**: demote the current Owner to `Admin`, *then* promote the recipient to `Owner`. The order is load-bearing, not a style choice. SQL Server has no deferred constraint enforcement — uniqueness is checked per row as the index is maintained, and `SET CONSTRAINTS … DEFERRED` does not exist — so promote-before-demote transiently writes a second `Owner` row for the Space and fails on AD-5's filtered unique index. Demote-first is safe because that index is **filtered**: demoting removes the row from it entirely, leaving zero matching rows, and zero never violates uniqueness. This is also why the usual swap-via-temporary-value dance is unnecessary here. Performing the change through tracked-entity `SaveChanges` is **forbidden**: EF Core picks its own statement order for two tracked rows, so correctness would rest on an ordering it does not guarantee — use two explicit ordered `ExecuteUpdate` calls. FR-42's *never zero or two Owners* is an invariant on **observable** state, delivered by the single transaction; splitting it across two transactions violates it, and an invariant test asserts no Space ever holds zero or two Owner Memberships — the same gating pattern AD-17 uses for Status. A transition refused because the offer is no longer `Pending` — already accepted, declined, revoked, lapsed, or lost to a concurrent offer hitting the filtered index — returns **409** with a stable problem `type`, never 404: the caller holds a Membership in the Space, so AD-3's boundary rule does not apply and inventing a 404 here would be a divergence, not a disclosure. The named recipient reads a pending offer **inside the Space's own context** under AD-2, at whatever Role they hold; this deliberately needs no third Account-scoped surface, so AD-24 stands unamended and an offers inbox spanning Spaces is not the way to surface this.
  - **Exactly one notification per offer (FR-43).** Creating the offer enqueues one email through the existing outbox in the **same transaction** as the `OwnershipOffer` insert, dispatched in-process on enqueue — the AD-10 path already built for FR-39, so no new mechanism and no timer, and AD-10's no-timer rule is untouched. Nothing is emitted on revoke, decline, or lapse. For lapse-by-time that is not a policy choice but a structural consequence: AD-27 computes expiry on read and never writes it, so there is **no event to hang a notification on** — which is the same asymmetry AD-27 already records, seen from the notification side. The email's content constraint is FR-43's, and it is load-bearing here because delivery is irreversible: AD-5 lapses a pending offer when the recipient's Membership ends, but an email already sent cannot be recalled, so anything it carried outlives the Membership that justified carrying it.
  - **Note (2026-11-08, story 5.1; Lee's Q1 (a), Q2 (a), Q5 (a)).** The offer row carries `RecipientMembershipId` and `OfferedByMembershipId` as **plain columns with no foreign key** to `Membership` or `Account`; its only key is to `Space`, cascading. A retained terminal offer outlives the Memberships it names, which a NO ACTION key would refuse, a CASCADE would erase and a composite SET NULL would null with the Space. That no `Pending` offer names a vanished Membership rests instead on the guarded insert (`INSERT ... SELECT` proving the recipient a non-Owner Membership of this Space and the caller its Owner, under the Exclusive Memberships lock) and on AD-5's written lapse under the same lock - recorded here as AD-5 records that "at least one Owner" rests on the guarded statements and S-2. `OffererName` is captured when the offer is made. Because AD-27 never writes expiry, a pending offer past `ExpiresAt` would hold the filtered index forever, so **a new offer first writes `Lapsed` on its Space's `Pending` rows that fail the shared predicate**, in its own transaction, under the lock, before its insert. The index stays the guarantee: a second pending offer fails `2601`, answered `409 ownership-offer-pending`.
  - **Note (2026-11-09, story 5.2; Lee's Q1 (a), Q3 (a), Q5 (a)).** The recipient's side is three routes, all on both surfaces and all declaring `ReadProjectsAndTasks`, which every Role holds, so the pipeline admits any Membership and identity decides inside the store: `GET .../ownership-offers/mine` (`200 OwnershipOfferForRecipientResponse(Id, OffererName, ExpiresAt, ReadAt)` or `204`), `POST .../ownership-offers/{offerId}/acceptance` and `POST .../{offerId}/decline` (`204`). No `Capability` member was added. Each write is one guarded `ExecuteUpdate` whose `WHERE` holds the actionable predicate and that the offer names the caller's own Membership in this Space. A miss is disambiguated by one read: the caller's Membership gone is the pipeline's recorded `404`; an offer naming the caller but no longer actionable is `409 ownership-offer-not-pending`; anything else - an unknown id, another Space's, or one naming someone else, the Owner's own offer included - is the unrecorded in-Space `404`, byte-identical to the boundary, so a non-recipient learns nothing about whom an offer names and never gets a Role-shaped `403`. The demote targets `OfferedByMembershipId AND Role = Owner` and must write exactly one row; a miss (only a seeded row can produce one) is `OfferStale`, answered `409 ownership-offer-not-pending` with everything rolled back. A `2601` on the promote is `409 owner-role-fixed`. A former Owner whose offer or revoke waited on the lock while the swap committed is `NoLongerOwner`, the recorded `403` for `offer-ownership-transfer`.
  - **Note (2026-11-21, story 5.3; Q1 (a), Q2 (a), Q3 (a)).** *The `409` goes to the party the transition belongs to.* Accept and decline belong to the recipient the offer names, the revoke to the Owner: each gets `409 ownership-offer-not-pending` once the offer is settled. A Member the offer does not name keeps the unrecorded in-Space `404`, byte-identical to the boundary, so nothing is disclosed about whom an offer names; a non-Owner calling the revoke keeps the pipeline's recorded `403 offer-ownership-transfer`, because capability is judged before any state. Neither is the `404`-to-the-party this AD forbids. *Space first, state second, in the store too:* a caller whose Membership ended while its request waited on the Memberships lock passes the pipeline, so every store miss reads the caller's own Membership before the offer. The revoke gains `OwnershipOfferRevocation.LostMembership`, answered as the recorded boundary `404` (`MembershipLost`), where it used to answer `409`/`404` for an offer that exists. *The offering Owner is told of a decline by a read:* `GET .../ownership-offers/declined` under `OfferOwnershipTransfer`, both surfaces, answers `200 DeclinedOwnershipOfferResponse(Id, RecipientName?)` while the Space's most recent offer (latest `CreatedAt`, then `Id`) is `Declined`, else `204`; the name is read now and is `null` once the Membership is gone. Ownership moves only by accepting the latest offer, so its offerer is the current Owner and no offerer clause is needed. The Ownership panel states it above the picker until a new offer is made; nothing is emailed (FR-43) and nothing is pushed before the sync channel.

### AD-27 — Time-based expiry is computed on read, never written by a timer

- **Binds:** FR-8, FR-11, FR-39, FR-42, §6.3 cost ceiling
- **Prevents:** each slice deciding for itself whether an expired Invitation or Offer is still actionable, and a cleanup job becoming the thing that makes expiry true.
- **Rule:** Anything expiring by the passage of time carries `ExpiresAt` and is evaluated by exactly one predicate — `State = Pending AND ExpiresAt > now` — declared once as a shared specification and applied by every read and every transition, never restated per slice. The predicate is evaluated **server-side inside the guarded statement's own `WHERE` clause**, against the database clock — never loaded into memory and checked in C# first, which would both split the check from the transition into a race and let two slices disagree across two clock sources. Consistent with the `DateTimeOffset`/UTC convention; a client-supplied time is never an input to expiry. No job and no timer writes the lapsed state, which is what keeps AD-10 intact: expiry costs no database wakeup and cannot drain the free vCore allowance. The architecture suite (AD-21) fails the build on a scheduled component writing a terminal expiry state, so this holds by construction rather than by discipline. Rows are never deleted on expiry, so SM-4's invitation-conversion figure stays derivable by an operator applying the same predicate (§10). Lapse **by event** is the opposite case and *is* written: removing a Membership or deleting an Account lapses a pending Ownership Offer inside that transaction (AD-5). The two are deliberately not unified — one is the passage of time, the other an effect of a transaction.
- **Note (2026-11-08, story 5.1; Lee's Q1 (a)).** A new Ownership Offer writes `Lapsed` on its Space's `Pending` offers that are past `ExpiresAt` (`OfferPredicates.OwnershipOfferPendingButExpired`, declared beside the shared predicate and compared against the database clock in the statement's own `WHERE`). This is a request-path write caused by the new offer, not expiry being written by a schedule: no job and no timer reads it, and an expired offer nobody supersedes stays `Pending` and is read as not actionable.
- **Note (2026-11-21, story 5.3; Q6 (a)).** A-10 has a concrete predicate. `RefusalBoundaryGateTests.No_scheduled_component_reaches_an_offer_or_Invitation_state_write` computes the writers (every production method that bulk-writes `OwnershipOffer` or `Invitation`, calls its `set_State`, or holds SQL writing its table) and the scheduled roots (every type deriving from, implementing or referencing `BackgroundService`, `IHostedService`, `IHostedLifecycleService`, `PeriodicTimer` or either `Timer`; every delegate loaded where a timer is made; every `AddHostedService` registration), and fails when the transitive call graph from a root - through state machines, lambdas and interface implementations - reaches a writer. Two anchors keep it from passing vacuously while no root exists. `Only_a_new_offer_composes_the_expired_predicate_and_no_Invitation_expiry_write_exists` names the one sanctioned request-path write of `Lapsed` on an expired row, and `Every_OwnershipOffer_state_transition_composes_the_actionable_predicate` holds that every transition to `Accepted`, `Declined` or `Revoked` composes the shared predicate. Unlike the timer ban, these still hold A-10 should that ban be lifted for an unrelated reason.

### AD-28 — An Invitation token identifies an offer; it never authorises acceptance

- **Binds:** FR-10, FR-11, FR-12, FR-39, NFR-1
- **Prevents:** an acceptance route that mutates on a bare fetch, so a mail security scanner, a link prefetcher or a forwarded link silently creates a Membership; and a token treated as a bearer credential, which would let anyone holding the link into a Space.
- **Rule:** Presenting an Invitation is a **safe, side-effect-free read** — fetching the acceptance route creates nothing and changes nothing. Membership is created only by a **separate explicit state-changing request**, authorised on the authenticated Account matching the address the Invitation names: the token identifies *which* offer is in play and is never the authority for accepting it. For an invitee with no Account, completing registration is that explicit act, and AD-22 provisions their own Personal Space in the same transaction independently of the Space they were invited to; for an invitee who already has an Account, it is a confirmation issued as its own request. Neither is satisfied by loading a URL. Acceptance transitions the Invitation out of `Pending` under the same guarded-`WHERE`-plus-rowcount discipline as AD-26, so a replayed or second attempt is refused rather than creating a second Membership. A revoked, accepted or lapsed Invitation reports only that it is no longer valid, disclosing neither the Space, its contents, nor who revoked it (AD-23).
- **Amendment (2026-11-02, story 4.3).** Additive; the rule above stands. The read is `GET /api/v1/invitations/offer` with the token in the `Yello-Invitation-Token` header, answering the Space's name, the Role and the issuer's captured name and nothing else; the explicit request is `POST /api/v1/invitations/acceptance` with the token in the body, Session-only (a bearer Token is the no-credential `401`), and the token never travels in a URL path. A revoked, accepted, expired, lapsed or unrecognised token answers one byte-identical `404 invitation-not-valid` on both, held to the not-found floor and recorded as no refusal; an actionable Invitation addressed to another Account is `403 invitation-for-another-account`, naming neither address.

### AD-29 — Board and List View read paths are keyset-paginated on the position key; nothing is virtualised

- **Binds:** FR-28, FR-29, FR-30, FR-35 — NFR-5, NFR-8, NFR-9
- **Prevents:** the three-way deferral in which the PRD hands Board rendering to the architecture, the architecture never decides it, and the UX spine defers back — leaving the one requirement the PRD flags as unsatisfiable naively owned by nobody. Also prevents the two mechanisms an implementer would otherwise reach for, both of which fail a stated requirement.
- **Rule:** A Board column and a List View page are read by **keyset (seek) pagination on the AD-15 position key**, never by `OFFSET`, and the rendered rows are **appended to the DOM and never recycled**.
  - **Why keyset.** AD-15 already gives every Task a lexicographically sortable key unique within `(ProjectId, StatusId)`. A page is therefore an index seek of bounded cost — `WHERE (ProjectId, StatusId) = … AND PositionKey > @last ORDER BY PositionKey` — whose latency is independent of how deep in the column it sits. `OFFSET` degrades linearly with depth, so at NFR-8's 5,000 Tasks the last page of a column would blow NFR-5's 300 ms p95 read budget on 0.5 vCore with `MAXDOP = 1` (AD-2), while the first page passed. A budget that holds only near the top of a column is not a budget.
  - **Why not DOM virtualisation**, which is the conventional answer and is forbidden here: a virtualiser recycles row elements as the window moves, and a recycled row silently re-points keyboard focus at a different Task — so the next keyboard move operates on the wrong Task. That is a data-corrupting defect reachable only by keyboard, which is to say only by the users NFR-9 exists to protect, and invisible to pointer testing. Appending never recycles, so the defect cannot occur rather than being mitigated.
  - **The count is separate from the page.** A column header states the **true total** for that Status (`COUNT` over the same indexed predicate), never the number loaded. `aria-setsize` carries that total and `aria-posinset` the Task's true ordinal, so assistive technology and the visible chip agree — the UX spine requires this and it is only satisfiable because the count is queried rather than derived from the page.
  - **Consistency with the other view is deliberate.** FR-30 requires the List View to hold the same bounds *"on the same terms as FR-28"*, and the UX spine independently chose paging there for the focus-identity reason above. One mechanism serves both views, and the UX ban on infinite scroll is what makes an explicit page boundary coherent rather than a regression.
  - **But the List View does not sort by the position key**, and keyset pagination is only correct on a sort that is **total**. FR-30 sorts by Status, Assignee, due date or Label — all non-unique, and due date nullable — so a naive keyset seek on any of them silently skips or repeats rows across a page boundary wherever values tie. Every List View keyset is therefore `(sortColumn, TaskId)` with `TaskId` as the mandatory tiebreaker, the seek predicate compares the pair, and the supporting index carries both columns in that order. Nullable sort columns fix `NULL` at one end explicitly rather than relying on the default. A List View sort offered in the interface without a matching composite index is a defect, not a slow query — at 5,000 Tasks it is an NFR-5 failure.
  - `[ASSUMPTION: initial page size 50 per column. Chosen so a three-to-five Status Board's first paint is one bounded seek per column at the specified density, not from measurement. Tunable without changing this AD; the seek shape is the invariant, the page size is not.]`
- **Note (2026-11-08, story 4.6; Q6 (a)).** The List View's Assignee sort keys on `AssigneeMembershipId`, then `TaskId`, read in two segments with unassigned Tasks fixed last, on its own composite index `(SpaceId, ProjectId, AssigneeMembershipId, Id) INCLUDE (StatusId, DueDate)`. It groups each person's Tasks together; the order between people is the `uniqueidentifier` order of their Membership ids, stable but not alphabetical, because a name key would have to be copied onto every Task and rewritten in every Space on a rename. The Assignee filter is any of the named Memberships, plus unassigned Tasks when `unassigned=true` (the `dueNone` precedent); an id that names no Membership of the Space drops out and matches nothing, never a refusal.

## Consistency Conventions

| Concern | Convention |
| --- | --- |
| Naming — entities | PRD §2 Glossary verbatim: `Account`, `Space`, `Membership`, `Role`, `Invitation`, `Project`, `Task`, `StatusDefinition`, `Label`, `ApiToken`, `Session`. No synonyms — never `Workspace`, `Tenant`, `Org`, `User` for `Account`. |
| Naming — slices | `Yello.Application/{Area}/{UseCase}/` where `{UseCase}` is the imperative in the FR title, e.g. `Memberships/RevokeInvitation/`. One folder holds its command, handler, validator and tests. |
| Naming — endpoints | `/api/v1/spaces/{spaceId}/…`. `spaceId` is always the first path segment after the version; it is the input to AD-1. |
| Ids | `Guid` for all entities, generated application-side via EF Core's `SequentialGuidValueGenerator`. **Not** `Guid.CreateVersion7()` — SQL Server's `uniqueidentifier` collation orders the low-order bytes first, so a UUIDv7 fragments an index exactly like a v4 despite its leading timestamp. Never sequential integers: they leak volume and neighbours across a Space boundary. |
| Dates | `DateTimeOffset` in UTC everywhere; ISO 8601 with offset on the wire. Never `DateTime`. |
| Error shape | RFC 9457 `application/problem+json` with a stable machine-readable `type` a client can branch on (NFR-5). Prose is never the contract. |
| Mutation | State changes only through an Application slice inside one transaction. No entity mutation in Host or Client. Domain invariants are enforced in `Domain`, not validators. |
| Real-time transport | One WebSocket at `/sync`. Application-level heartbeat every 30 s — Container Apps' ingress request timeout is 240 s and severs idle connections. Frames are versioned alongside the API (AD-19). |
| Config & secrets | Configuration via environment variables only. Connection strings and the ACS key from Azure Key Vault via managed identity in Azure, user-secrets locally. No secret in source, appsettings, or a container image. |
| Logging | Structured logs to stdout. Never log a password, API Token, session cookie, or Task/Project/Space content (NFR-6, §6.1). Correlate on request id; include `SpaceId` as a field, never the Space name. |
| Migrations | EF Core migrations, including the RLS policies and the filtered Owner index. Applied as an explicit deploy step, never on application start. |
| Tests | xUnit v3. Four suites gate release: **isolation** (SM-1, every case on both surfaces), **revocation** (SM-2, FR-34 — asserting both NFR-2 clauses: next-request on the request path, 1 s on the live-session path), **merge conformance** (AD-12), **architecture** (AD-21). Integration tests run against `mssql/server:2025-latest` via Testcontainers — never an in-memory provider, which cannot exercise RLS. |
| Accessibility | NFR-9 applies to registration, Space switching, the Board, the Task editor and invitation. Every Board pointer operation has a keyboard equivalent. Presence and permission-change notices are announced via ARIA live regions. |
| Operations | The free-tier vCore allowance is load-bearing, so a metric alert fires at 10% of the monthly `Free amount remaining`. `Behavior when free limit reached` is set to **auto-pause until next month**, never to paid overage — exceeding the budget must be visible (§6.3), not billed silently. Free-tier exhaustion and rate-limit refusals are the two operational signals worth alerting on. |

## Stack

| Name | Version |
| --- | --- |
| .NET | 10.0.11 (LTS, supported to 2028-11-10) |
| ASP.NET Core / Blazor WebAssembly | 10 (in-band with .NET 10) |
| Entity Framework Core | 10 (in-band with .NET 10) |
| ASP.NET Core Identity | 10 (in-band; authentication only — AD-1) |
| Asp.Versioning.Http | 10.0.0 |
| Aspire | 13.4 (local orchestration via `aspire run`) |
| xunit.v3 | 4.0.0 |
| Testcontainers.XunitV3 | 4.6.0 |
| TngTech.ArchUnitNET | 0.13.3 |
| Azure SQL Database | Serverless, General Purpose, free offer — 100,000 vCore-s + 32 GB data + 32 GB backup per month, min capacity 0.5 vCore, auto-pause delay 15 min |
| Azure Container Apps | Consumption, max 1 replica |
| Azure Static Web Apps | Free plan |
| Azure Communication Services Email | Pay-as-you-go, $0.00025/email + $0.00012/MB |
| SQL Server (local) | `mcr.microsoft.com/mssql/server:2025-latest` |

## Structural Seed

### Deployment and environments

Two environments only: **Local** and **Azure**. There is no staging environment; the free-tier budget does not buy a second of everything, and a second Azure environment would consume the same free grants that make production free.

```mermaid
graph LR
    subgraph LOCAL["Local — aspire run"]
        LC[Blazor WASM dev server]
        LH[Host: API + sync]
        LDB[(mssql/server:2025-latest<br/>container)]
        LC --> LH
        LH --> LDB
    end

    subgraph AZURE["Azure"]
        SWA[Static Web Apps - Free<br/>Blazor WASM assets]
        CA[Container App - Consumption, max 1<br/>API + sync + outbox]
        DB[(Azure SQL Database<br/>serverless, RLS, auto-pause 15m)]
        EM[Communication Services Email]
        KV[Key Vault]
    end

    BROWSER[Browser] -->|HTTPS| SWA
    BROWSER -->|HTTPS + cookie, CORS| CA
    BROWSER -->|WSS /sync| CA
    CA --> DB
    CA --> EM
    CA --> KV
```

Deployment is by GitHub Actions: the Static Web Apps deploy action for the client, and a container build plus revision update for the Container App. Migrations run as an explicit job before the revision is promoted.

### The FR-34 path

```mermaid
sequenceDiagram
    participant B as Beatriz (open editor)
    participant S as /sync endpoint
    participant A as RemoveMembership slice
    participant D as Azure SQL

    B->>S: frame(change) — lease valid
    S->>D: append TaskDescriptionChange
    S-->>B: admitted
    A->>D: delete Membership (transaction)
    A->>S: MembershipChanged (in-process, at tx boundary)
    S->>S: invalidate lease for (Account, Space)
    B->>S: frame(change) — unsynchronised text
    S--xB: discarded, not persisted; close: access-ended
    Note over B,D: changes admitted before invalidation are retained
```

### Core entities

```mermaid
erDiagram
    ACCOUNT ||--o{ MEMBERSHIP : holds
    ACCOUNT ||--o{ API_TOKEN : issues
    SPACE ||--o{ MEMBERSHIP : grants
    SPACE ||--o{ INVITATION : offers
    SPACE ||--o| OWNERSHIP_OFFER : "has at most one pending"
    MEMBERSHIP ||--o{ OWNERSHIP_OFFER : "is offered to"
    SPACE ||--o{ PROJECT : contains
    SPACE ||--o{ LABEL : defines
    SPACE ||--o{ STATUS_DEFINITION : defaults
    SPACE ||--o{ API_TOKEN : scopes
    PROJECT ||--o{ TASK : contains
    PROJECT ||--o{ STATUS_DELTA_OP : overrides
    PROJECT ||--o{ STATUS_DEFINITION : adds
    STATUS_DEFINITION ||--o{ STATUS_DELTA_OP : targets
    MEMBERSHIP ||--o{ TASK : "is assignee of"
    TASK ||--o{ TASK_LABEL : carries
    LABEL ||--o{ TASK_LABEL : "applied via"
    TASK ||--o{ TASK_DESCRIPTION_CHANGE : appends
    SPACE ||--o{ ACCESS_REFUSAL : records
```

Every entity below `SPACE` carries `SpaceId` directly, including `TASK` and `TASK_DESCRIPTION_CHANGE` — denormalised deliberately so the RLS predicate in AD-2 never needs a join.

### Source tree

```text
Yello/
  Yello.AppHost/              # Aspire orchestration for local run
  Yello.Domain/               # entities, invariants, ports — references nothing
  Yello.Application/          # use-case slices + the request pipeline
    Spaces/CreateSpace/
    Memberships/RevokeInvitation/
    Spaces/AcceptOwnershipOffer/
    Tasks/MoveTaskToProject/
    ...                       # one folder per FR-level use case
  Yello.Infrastructure/       # EF Core, Identity, RLS session, outbox, email, merge adapter
  Yello.Host/                 # Minimal API endpoints, /sync WebSocket, composition root
  Yello.Contracts/            # wire DTOs, shared client + server
  Yello.Merge/                # ITextMergeStrategy implementation, shared client + server
  Yello.Client/               # Blazor WebAssembly
  tests/
    Yello.Tests.Isolation/    # SM-1 — every case on both surfaces
    Yello.Tests.Revocation/   # SM-2 — FR-34
    Yello.Tests.Merge/        # AD-12 conformance suite
    Yello.Tests.Architecture/ # AD-21
    Yello.Tests.Slices/
```

## Capability → Architecture Map

| Capability / Area | Lives in | Governed by |
| --- | --- | --- |
| 4.1 Accounts and Authentication | `Application/Accounts/*`, Identity in Infrastructure | AD-1, AD-5, AD-7, AD-22, AD-23, AD-24 |
| 4.2 Spaces | `Application/Spaces/*` | AD-1, AD-2, AD-5, AD-24, AD-25, AD-26, AD-27 |
| 4.3 Membership and Invitations | `Application/Memberships/*`, `Application/Invitations/*` | AD-1, AD-5, AD-9, AD-22, AD-23, AD-25, AD-27, AD-28 |
| 4.4 Access Control | the request pipeline; RLS policies in migrations | AD-1, AD-2, AD-3, AD-4, AD-20, AD-24 |
| 4.5 Projects | `Application/Projects/*` | AD-2, AD-16, AD-25 |
| 4.6 Tasks | `Application/Tasks/*` | AD-2, AD-13, AD-15, AD-17, AD-25 |
| 4.7 Status Configuration | `Application/Statuses/*` | AD-16, AD-17 |
| 4.8 Board and List Views | `Application/Boards/*`, `Application/Lists/*` | AD-13, AD-15, AD-16, AD-29 |
| 4.9 Collaborative Task Editing | `Host/Sync/*`, `Yello.Merge` | AD-8, AD-9, AD-11, AD-12, AD-13, AD-14, AD-25 |
| 4.10 Public API | `Host/Api/V1/*` | AD-4, AD-6, AD-18, AD-19 |
| 4.11 Notifications | `Infrastructure/Outbox`, `Infrastructure/Email` | AD-10, AD-23, AD-26 |

## Deferred

| Deferred | Revisit when |
| --- | --- |
| **The text merge algorithm itself.** Fixed: the port, the persistence shape, the authorisation seam, the conformance suite. Not fixed: what merges. | **Closed 2026-11-22 by story 7.1 (AR-40a, open question 5 (a)):** an RGA-family plain-text sequence CRDT in `Yello.Merge`, recorded in the AD-12 note. Any candidate that passes the AD-12 conformance suite stays admissible; whole-field last-writer-wins cannot pass it, and adopting it would be a PRD amendment to FR-31 and FR-33, not an architecture decision. |
| **Cold start against NFR-5.** Container Apps scale-to-zero plus Azure SQL auto-pause means sparse traffic makes most requests cold, against a 300 ms p95 read budget. | **Closed 2026-10-28 by story 2.9 (AR-40b, open question 9 (a)):** NFR-5 is measured warm and the cold path is exempt, stated in `docs/operations.md` §7. `minReplicas` stays 0: one pinned replica (~£12–15/month) removes only the container's cold start, while the database's resume from auto-pause dominates and AD-10 forbids a keep-alive. The local cold path is characterised weekly (P-11); the deploy-target observation is operations P6. `MAXDOP = 1` stays unrelaxable to buy latency (R3, R5); re-measure after AR-40c. |
| **Horizontal scaling of the sync service.** AD-14 keeps it possible by forbidding designs that need a backplane; it does not build one. | If concurrent editors approach NFR-8's bounds, or a second replica is ever needed. Requires a backplane the current budget does not buy. |
| **The SESSION_CONTEXT parallel-plan defect on Azure SQL.** Documented across SQL Server 2019 CU14–CU31, 2022 CU1–CU23 and 2025 RTM–CU2: a parallel plan reading `SESSION_CONTEXT()` on a pool-reset session can return another tenant's rows silently. AD-2 removes the class with `MAXDOP = 1`; whether Azure SQL Database is affected at all is not established. | Before first production deploy. Confirm Azure SQL's status directly; if it is unaffected, `MAXDOP = 1` may be relaxed — but only with the pooled-connection isolation test still green. The trace-flag workaround (11042) is not available on Azure SQL. |
| **Azure SQL Developer for local parity.** Private preview and credential-gated as of 2026-07-23; `mssql/server:2025-latest` is bound instead. | At public preview. It would remove the only real cost of choosing Azure SQL over PostgreSQL. |
| **Board ordering interleaving.** Jitter mitigates concurrent same-slot inserts (AD-15); it does not eliminate them. | If interleaving is observed in use. A non-interleaving sequence CRDT is the escalation. |
| **OAuth sign-in.** PRD §9.2 defers it; it would be Yello's first genuine inbound third-party dependency, bringing provider outage, token expiry and revoked consent — none of which FR-1 or FR-2 handle today. | When scheduled. It is also the P4 coverage gap and a P6 candidate in `docs/bmad-coverage.md`. |
| **Trash and restore.** The PRD assumptions on FR-7 and FR-17 make deletion immediate and irreversible; nothing here softens that. | If the assumption is reversed. It would change the delete path for Space, Project and Task simultaneously. |
| **Audit store growth.** `AccessRefusal` lives in the same database and consumes the free-tier storage and vCore allowance. | If refusal volume becomes material, or the 32 GB data limit comes into view. |
| **Search.** PRD §9.2 scopes search to a Project in v1; nothing here provides an index. | When cross-Project search is scheduled. It inherits AD-2 and AD-3 in full. |
| **Disaster recovery beyond the included backups.** The free offer gives 7-day point-in-time restore and locally redundant backup only. | If the data ever matters more than the budget. |
