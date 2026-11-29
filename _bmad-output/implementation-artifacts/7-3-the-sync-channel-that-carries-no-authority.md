---
baseline_commit: d0e17a6b0369a5b1e1412bbafccfc7d6a8ce7cf5
---
# Story 7.3: The sync channel that carries no authority

Status: done

Epic: 7 — Write the same Task at the same time, and lose access the moment access ends (the third of eight stories)
Story key: `7-3-the-sync-channel-that-carries-no-authority`

**Requirements owned.** Story Coverage Index (`epics.md:388`): **AR-15** (= spine **AD-8**), **AR-17** (= **AD-14**), **AR-30** (the concurrent-editors-per-Task entry, `epics.md:782`), **NFR-2** (the channel half: a lease held until push, every frame checked), **NFR-8** (the 10-editor bound as a refusal), **UX-DR35** (the bound-reached state, visible and never silent). Also carried:

- **AD-9 / AR-16** (`ARCHITECTURE-SPINE.md:138-145`): this story registers the **first production `IMembershipChangeSubscriber`** (the seam exists since 4.4, `Yello.Application/Memberships/IMembershipChanges.cs:38`; "Production registers none yet: story 7.3 … and 7.7 subscribe").
- **AD-10** (`:147-152`): no timer touches the database. The heartbeat and the lease touch none.
- **AD-11 / AD-12 / AD-13** (`:154-172`): frames carry merge changes, never text; the channel calls the 7.2 slice `EditTaskDescriptionHandler` ("the sync channel's frames are to reach the same slice", its remarks).
- **AD-1 / AD-3 / AD-4 / AD-20** (`:71-104`, `:220-224`): the upgrade is resolved by the pipeline; a foreign Space is the boundary `404`; refusals are recorded.
- **AD-19 / Consistency Conventions "Real-time transport"** (`:214-218`, `:321`): one WebSocket, 30 s application heartbeat (ingress severs idle at 240 s), frames versioned alongside the API.
- **AD-25** (`:264-270`): the 11th editing lease is refused from the bound registry with a machine-readable reason.
- **Test design B1 / R1** (`test-design-architecture.md:102-104`, `:206`, `:310`, `:404-420`; `test-design-qa.md:116-117`, `:164`, `:229`, `:249`, `:498`): **"7.3 is not done until a test can force both orderings"** of an in-flight frame against a removal commit. **V-7** (`test-design-qa.md:286`, P0) a frame on an invalidated lease is discarded, not queued, not persisted; **V-13** (`:353`, P1) leases do not survive a restart; **A-9** (`:306`) nothing queries the database on a fixed interval; **P-5** (`:313`) each bound refuses at the bound.
- **Story 1.9 Q7 (a)** (`1-9-prove-isolation-on-both-surfaces.md:380`, `:490`): the channel becomes a third `IsolationSurface` member in this story.
- **Story 6.5** (`epics.md:2324-2329`): "a Task carrying an active collaborative editing session … when it is moved … the session continues … verified in Epic 7 once editing sessions exist." Verified here.
- **Readiness report** `:616-633`, `:1377-1381`: the editor bound is a refusal, not an exemption; read access and Presence are unaffected.

**Not in scope, so later stories own it:**

- Admit or refuse policy beyond "decodes and applies" (dependency refusal, clock-jump bound, binding an origin to its first author), rendering budgets (16 ms local, 300 ms p95 remote), Task deletion terminating the session with a "deleted" reason, the Viewer statement in the UI (7.4). 7.3 broadcasts admitted changes to the other editors of the Task, because AC6 needs the ordering "durable, then broadcast" to be true of something; 7.4 owns how they render.
- Presence and its counts (7.5). 7.3 only guarantees that a refused editing lease leaves the connection open for read and (later) Presence.
- The "Disconnected" message, reconnection reconciliation, the in-memory durable buffer (7.6). 7.3 reconnects with backoff and re-authorises; it shows nothing new.
- The client side of revocation: purge-before-announce, the "Access ended." banner, the `readonly` editor, demotion narration, `ActiveSpaceState.ReconcileAsync` fed from the push (7.7). 7.3 closes the connection with the right reason and discards the frames; it adds no copy for it.
- The 1-second timing assertion and the 100% gate (7.8). 7.3 builds the seam that makes both orderings deterministic (AC9); 7.8 measures time through it.

**Ledger entries carried in (`deferred-work.md`).** Every one is decided here, closed or re-owned with a reason. The dev phase updates each ledger line.

| Ledger line | Entry | What 7.3 does |
|---|---|---|
| `:428` (medium) | `/sync` becomes a third isolation surface | **Close** (AC10, Q8). |
| `:1148` (low) | An origin or replica id of `Guid.Empty` is accepted although the document's start sentinel uses it | **Close** (AC8): `DecodeChange` refuses it as `Malformed`, a `MergeCases` body; the server allocates editor identities. |
| `:1165` (low) | The read answers projection and state from two statements | **Close for the editor** (AC5, Q7): the editor bootstraps from the `joined` frame, which carries state and version only, so text and state cannot disagree for it. The Viewer's rendered text lagging one append stays as accepted; record that in the ledger. |
| `:1169` (medium, 7.4 "with 7.3") | A Member can post changes under another editor's replica identity | **Allocation half** (AC8): the server allocates the identity on `join`, the client never mints one for the channel. **Binding an origin to its first author stays with 7.4** (it must survive 7.6's reconnection, where pending changes carry an earlier identity). |
| `:446` (medium) | The single-revision swap briefly runs two Host processes | **Close** (AC6, Q10): correctness never rests on the push. Every persisting frame re-reads its Membership under the Memberships lock (AC9), so a lease the old process never heard about still admits nothing after removal. On `ApplicationStopping` every connection is closed with `restarting`, and clients reconnect to the new revision and re-authorise (V-13). The push's 1-second clause may miss inside the overlap window; record that as the accepted cost under AD-14. |
| `:702` (medium, 7.3 and 7.7) | UX-DR31's purge holders: the replica, its projections, queued inbound frames, lease invalidation as a trigger | **Holders half** (AC12): the client sync connection, its inbound frame queue and the editor replica register with `ActiveSpaceState.RegisterPurge`. **Lease invalidation as a purge trigger, and purge-before-announce, stay with 7.7.** |
| `:741` (low) | The client static-state gate judges declared types only | **Close** (AC12): 7.3 adds the next client-held state, so tighten the gate (a `static readonly` interface-typed field initialised with a mutable collection, a `static readonly` mutable non-collection object, a `ServiceDescriptor` with `ServiceLifetime.Singleton`), each with a plant. |
| `:716` (medium, 7.7 "with 7.3") | A Space deletion publishes no `MembershipChanged` | **Close** (AC7, Q6): the subscriber now exists, so a Space deletion records one change per affected Account in its unit of work. |
| `:630` (low) | After a re-read, a kept Task that another Session moved pages its whole column | **Re-own to sweep** with the fix "cap the restore loop": 7.3 builds no Board push, so the channel cannot tell the tab where the Task went. |
| `:232` (medium, reopened, 7.3) | The sequential Guid generator's clock-step and two-instance half; locality of product-created rows unmeasured | **Measure and close** (AC13, Q12): a Weekly-tagged case measures the `Task` clustered index's page density with product-created rows only. The clock-step half is recorded as accepted (index locality, never correctness). |

## What already exists — do not rebuild it

| Concern | Where it lives today | What 7.3 does with it |
|---|---|---|
| The publish seam | `IMembershipChanges.Record(accountId, spaceId)` (`Yello.Application/Memberships/IMembershipChanges.cs:21`), `record MembershipChanged` (`:29`), `IMembershipChangeSubscriber.OnMembershipChanged` (`:38-44`). Publisher `Yello.Infrastructure/Memberships/MembershipChangePublisher.cs:26` (scoped, delivers after commit at `:47`, swallows subscriber exceptions and logs `SubscriberFailed`). Registered at `Yello.Infrastructure/SpaceContentStores.cs:57-59`. Log line EventId 1047 `MembershipChangedPublished` (`MembershipLog.cs:15-20`). | Register one scoped subscriber that forwards to the singleton lease registry. **The publisher is scoped**, so the subscriber is resolved from the request scope; it must hold no state of its own. It runs on the request thread after commit and must not fail the request or block on a socket send (Trap T4). |
| Who records a change | Role change `MembershipStore.cs:365`; remove and leave `RemovedAsync` `:313-324`; Invitation accept `InvitationStore.cs:341`; Ownership accept two records `OwnershipOfferStore.Answers.cs:119-120`; Account deletion via each Space's leave (`AccountDeletion.cs:39-72`). **Space deletion records nothing** (`DeleteSpaceHandler`, `SpaceStore`). Sign-out and Token revocation publish nothing. | Add the Space deletion records (AC7). Add an Account-wide end for sign-out (AC7). |
| The bound registry | `Yello.Domain/Bounds/BoundRegistry.cs`: `ConcurrentEditorsPerTaskLimit = 10` (`:29-34`), entry `new(Bound.ConcurrentEditorsPerTask, 10, BoundOperation.EstablishTaskSyncLease)` (`:46`), `For(Bound)` (`:55`). Gate `RefusalBoundaryGateTests.cs:122-127`. | Read the limit with `BoundRegistry.For(Bound.ConcurrentEditorsPerTask)`. **Do not add a constant.** `IBoundCounter` (`Yello.Application/Spaces/IBoundCounter.cs:30`, impl `BoundCounter.cs:49-71`) throws for this bound: it counts rows, and editing leases are not rows (Q4). |
| The bound refusal | `BoundaryProblems.BoundReached(BoundEntry)` (`Yello.Host/Spaces/BoundaryProblems.cs:103-112`): `409`, `type urn:yello:problem:bound-reached` (`ProblemTypes.cs:135`), extensions `bound` = `StableCode.Of(bound)` (kebab-case, `concurrent-editors-per-task`) and `limit`. Log EventId 1019 `BoundReached` (`Yello.Host/SpaceLog.cs:48-52`, `BoundReachedFor` `:75`). | The `edit-refused` frame carries the same `type`, `bound` and `limit`, and the same log line. The client must own copy for the code (a gate checks codes against copy). |
| The pipeline | Group filters in order (`Yello.Host/ApiRouteGroup.cs:43-52`): `RequireAccountAsync`, `AccountScopedResolution`, `AntiforgeryRequirement` (by method), `NotAvailableFloor`, `ActiveSpaceResolution.ResolveAsync`, … `ResolveCoreAsync` (`ActiveSpaceResolution.cs:124-202`) resolves, records `CrossSpace`/`InsufficientRole`, echoes `Yello-Role`; `ServeAsync` (`:214-255`) runs the presence bound (`TryEnterAsync`, `:220-233`), the endpoint, then **`CompleteAsync` before the returned `IResult` executes** (`:252`, `UnitOfWorkResults.EnsureMaterialised`). | The upgrade is an ordinary Space-scoped GET through this pipeline (Q1). Its endpoint returns an `IResult` whose `ExecuteAsync` accepts the socket, **after** the upgrade's unit of work has committed, so no transaction is held for the life of the connection (Trap T1). |
| The Space resolver | `IActiveSpaceResolver.BeginAsync(accountId, spaceId, ct)` → `IActiveSpaceUnitOfWork { Context; CompleteAsync }` (`Yello.Application/Spaces/IActiveSpaceResolver.cs:35-66`); impl `MembershipActiveSpaceResolver.cs:56-157`. `ActiveSpaceContext(AccountId, SpaceId, Role)` (`ActiveSpaceContext.cs:33`). Gate `SpaceResolutionSeamTests.cs:303` `Only_the_pipeline_depends_on_the_Space_resolver`, allow-list `:307-318`, with **`AccountDeletion` as the precedent of a named non-request caller** (`BeginAsync` → work → `CompleteAsync`, `spaceScope.Clear()` in `finally`, `AccountDeletion.cs:43-70`). | Each persisting frame runs in **its own DI scope and its own unit of work** from `BeginAsync`. The frame dispatcher joins the resolver allow-list by name, and the Role-read gates (`RefusalBoundaryGateTests.cs:604` `Nothing_but_the_pipeline_reads_the_Role_off_the_active_Space_context`) by name, as a named pipeline member (Q3). |
| The capability matrix | `Capability.EditTaskDescriptionCollaboratively` (`Capability.cs:47`), `RoleCapabilityMatrix.Decide(Role, Capability)` (`:145`), row `:41` `[Yes, Yes, Yes, No]`. Refusal recorder `IAccessRefusalRecorder.RecordAsync` (`IAccessRefusalRecorder.cs:40`). | The `join` for editing and each `changes` frame are judged with `Decide` against the **lease's** Role, and a denial is recorded `InsufficientRole` (AD-20). The upgrade itself declares `ReadProjectsAndTasks` (every Role), so a Viewer may connect. |
| The acting-Role clause | AD-1 note 2026-11-02 (`ARCHITECTURE-SPINE.md:76`): a guarded statement carries "actor still holds its Role" so an actor demoted while its change is queued cannot act on authority it lost. Memberships application lock `Yello/Memberships/{spaceId}`, taken **Shared** by an assignment (AD-5 note 2026-11-08, `:113`). | The description append takes the same lock **Shared** and re-reads that the author's Membership still exists with the Role it was judged under, before it writes a row (AC9). This is the interleaving seam. |
| The description slice | `EditTaskDescriptionHandler.HandleAsync(ActiveSpaceContext, taskId, DescriptionBatch, ct)` (`Yello.Application/Tasks/EditTaskDescription/EditTaskDescriptionHandler.cs:32`); `ITaskDescriptionLog` (`Yello.Domain/Tasks/ITaskDescriptionLog.cs:16-102`: `AppendAsync`, `ReadAsync`, `DescriptionBatch`, `DescriptionAppend {Outcome, Refused, Version, Missing}`, `DescriptionRead {Text, State, Version}`); store `TaskDescriptionStore.cs:45` (`LockAsync` `UPDLOCK, INDEX(1)`, rebuild, `DescriptionReplica.Admit` `:82`, append, compaction, projector); body caps `MostChanges = 256`, `MostBodyBytes = 256 KiB` (`Yello.Host/Endpoints/TaskDescriptionBody.cs:27-32`). Server replica identity `new ReplicaId(taskId)` (`DescriptionReplica.cs:26`). | **Reuse unchanged** except AC9's lock and Role clause inside the store (which then also protects the REST route) and a new outcome for "the author no longer holds the Role" (Q5). Frames reuse the caps. |
| Session auth | Cookie scheme `SessionCookiePolicy` (`Yello.Host/Sessions/SessionCookiePolicy.cs:92-189`, `SameSite=None`, absolute expiry, `OnValidatePrincipal = SessionRevocation.ValidateAsync`); `SessionRevocation.ValidateAsync` (`SessionRevocation.cs:114-125`) checks `Account.SessionsValidAfter` against the `.yello.issued` stamp **once per HTTP request**, so only at the upgrade. Token selector `ApiTokenAuthentication` (`ApiTokenAuthenticationHandler.cs:63-140`), `SessionOnlyEndpoint` metadata (`:140`). | The lease captures the Session's issued stamp and expiry at connect (AC7). The route carries `SessionOnlyEndpoint` (Q2). |
| CORS and antiforgery | `CrossOriginPolicy` (`Yello.Host/Sessions/CrossOriginPolicy.cs:51-84`, origin key `ClientOrigin`); antiforgery enforced by method on the group (`Program.cs:285-292`) — **a GET upgrade is not covered, and CORS does not apply to WebSocket upgrades.** | The upgrade checks `Origin` against `ClientOrigin` itself, before any Space is resolved (AC2, Trap T2). |
| The timer gates | `RefusalBoundaryGateTests.cs:735-758` `No_production_code_runs_on_a_timer_or_as_a_hosted_service` (bans `BackgroundService`, `IHostedService`, `PeriodicTimer`, `System.Threading.Timer`, `System.Timers.Timer` in every production assembly, Client included); `RefusalBoundaryGateTests.RoleDrop.cs:220` `No_client_file_polls_on_an_interval` (bans `setInterval`); `No_client_code_shares_a_Role_or_a_narration_between_tabs` (`:183`). `Task.Delay` is not banned (`DescriptionEditor.razor.cs` uses it). | The heartbeat and the reconnect backoff are `Task.Delay` loops. The server's idle limit is a receive cancellation (`CancellationTokenSource.CancelAfter`), never a timer type (AC11). |
| Probes | `Yello.Host/Deployment/HealthProbes.cs:29-35`, gates `ProbeGateTests.cs:56`, `:85`. | Untouched. The channel adds no probe. |
| Client purge seam | `ActiveSpaceState.RegisterPurge(Action)` (`Yello.Client/Spaces/ActiveSpaceState.cs:139-148`), `Purge()` (`:175-208`), triggers (`Program.cs:170-210`), remarks `:53-57` naming Epic 7's holders. `ReconcileAsync` (`:265-301`, 7.7's entry point). | Register the sync connection and its queue (AC12). Do not add a second purge mechanism. |
| The editor | `DescriptionEditor.razor(.cs)` (flush policy `IdlePause = 250 ms`, `OldestWait = 1 s`, one batch in flight, caret `Follow` `:264-281`), `DescriptionSession.cs` (`LoadAsync` `:87-110` GETs the description and `LoadReplica(new ReplicaId(Guid.NewGuid()), …)` at `:101`; `PostAsync` `:208-229`; `Settle` `:231-245`; caps `:30-33`). Client `ITextMergeStrategy` scoped (`Program.cs:136`); `HttpClient` scoped with `HostBaseAddress` (`Program.cs:84-108`). | Move the editor's bootstrap and its batches onto the channel (AC5). Keep the flush policy, the withdraw-latest-first rule and the caret mapping. The Viewer keeps the REST read. |
| Isolation and revocation harness | `IsolationSurface` (`tests/Yello.Tests.Shared/IsolationSurface.cs:22-32`, remarks `:18-19` already promise the third member); `SurfaceGaps` (`SurfaceGaps.cs:7-24`); gates `IsolationCaseListTests.cs:35-45`, `RevocationCaseTests.cs:43-50` (vacuity `surfaces.Length >= 2`); `Both(...)` helpers (`IsolationCases.cs:988-989`, `RevocationCases.cs:387-388`) map **every** enum value; `ProductActor.SendAsync` (`ProductActor.cs:339-380`) **silently treats anything but `ApiToken` as `Session`** in its 5-argument overload; route gap gate `IsolationCaseListTests.cs:71-87` (all `/api/` routes); `RunningHost` is real Kestrel over loopback https (`HostProcess.cs:260`), so a `ClientWebSocket` can reach it with the loopback certificate callback (`HostProcess.cs:296-300`) and the cookie attached by hand. No `WebApplicationFactory`/TestServer (`HostProcess.cs:14-22`). | AC10. |
| Client test fakes | `FakeYelloApi` routes `**/api/v1/**` with `page.RouteAsync` (`FakeYelloApi.cs:656`); Playwright 1.62.0 offers `page.RouteWebSocketAsync`, unused so far. | Fake the channel with `RouteWebSocketAsync`, backed by the real strategy as 7.2's description routes are. |
| Deployment | `infra/modules/containers.bicep`: `activeRevisionsMode: 'Single'` (`:57`), ingress `transport: 'auto'` (`:58-65`), `maxReplicas: 1` (`:147-150`). Container Apps ingress carries WebSockets over `auto`/`http` transport with no extra setting. | Assert `maxReplicas: 1` in the deployment's own tests if no assertion exists (AC6). No bicep change is expected. |

## Story

As the operator,
I want the real-time channel to authorise every frame rather than authorising once at connect,
So that a permission change can take effect on an open session at all.

## Acceptance Criteria

1. **The channel and its lease** (AR-15, AD-8; `epics.md:2489-2496`).
   - One WebSocket per tab, accepted at `GET /api/v1/spaces/{spaceId}/sync` (Q1), declared `.RequiresCapability(Capability.ReadProjectsAndTasks)` and `SessionOnlyEndpoint` (Q2), with the WebSocket subprotocol `yello.sync.v1` (AC11). A plain GET without an upgrade is `400 sync-upgrade-required`.
   - The connection **grants nothing by itself.** On accept, a singleton `SyncLeaseRegistry` (Host, `Yello.Host/Sync/`) issues a lease carrying `(AccountId, SpaceId, Role)` from the `ActiveSpaceContext` the pipeline resolved, plus the Session's issued stamp and expiry (AC7). The first server frame is `welcome { protocol, role }`; the Role is carried for 7.7's `ReconcileAsync`, because a browser cannot read the `101`'s headers.
   - The lease has **no TTL and no periodic revalidation**; it is held until invalidated by push (AC7) or the connection ends. A `<remarks>` on the lease states why, in the code's own words: a timer-expired lease would need a database read per connection per interval, which AD-10 forbids and the free-tier allowance cannot afford.
   - The upgrade's unit of work commits **before** the socket is accepted (the endpoint returns an `IResult` that accepts in `ExecuteAsync`). No transaction, `DbContext` or request-scoped service outlives the upgrade (Trap T1).

2. **The upgrade is refused like any other Space-scoped request** (AD-1, AD-3, AD-20, AD-7).
   - A foreign or unknown `spaceId` answers the boundary `404 not-available`, recorded `CrossSpace`, with no socket.
   - A request with no Session is the no-credential `401`; a bearer Token is the `401` that `SessionOnlyEndpoint` gives today (Q2).
   - An `Origin` header that is absent or not exactly the configured `ClientOrigin` is refused **before the Space is resolved**, so the refusal says nothing about the Space: `403 sync-origin-refused`, not recorded as an `AccessRefusal` (no Space was judged). This replaces the protection CORS and antiforgery give other routes (Trap T2).
   - The concurrent-active-Sessions-per-Space bound runs at the upgrade, as for any request (`ServeAsync` `:220-233`).

3. **Every inbound frame is checked before it is applied, persisted or broadcast** (AD-8; `epics.md:2498-2505`; V-7).
   - Frames are JSON text messages of Contracts types in `Yello.Contracts/Sync/` (no ASP.NET type; Contracts and Merge forbid them, `AllowedReferenceEdges.cs:247-260`), discriminated by `type`. Inbound: `join`, `leave`, `changes`, `ping`. Outbound: `welcome`, `joined`, `answer`, `arrived`, `edit-refused`, `refused`, `pong`, and the close reasons (AC4).
   - The receive loop handles **one frame at a time per connection**, in order. For each frame, before anything else, the lease is checked in memory. **A frame on an invalidated lease is discarded: not queued, not persisted, not answered**, and the connection is closed with `access-ended` (or the more specific reason the invalidation recorded, AC7).
   - A persisting frame (`changes`) then runs in its own DI scope and unit of work (`IActiveSpaceResolver.BeginAsync` with the lease's Account and Space). A null unit of work (the Membership is gone) is the same discard and `access-ended` close. Capability is judged with `RoleCapabilityMatrix.Decide` against the lease's Role; a denial answers `refused { type: insufficient-role }` and is recorded `InsufficientRole`, and the connection stays open (a Viewer may hold a lease).
   - A frame that does not parse, names an unknown `type`, or exceeds the caps (256 changes, a message of at most 256 KiB, assembled across fragments with the cap enforced while reading) answers `refused` with `invalid-sync-frame` or `description-batch-too-large`, persists nothing and keeps the connection. A connection that sends a binary message, or a message over 1 MiB before the cap could be judged, is closed with `protocol-error`.
   - Nothing logs a frame payload, a description, a title or a Space name (NFR-6, I-17). The log carries `SpaceId` and the frame `type`.

4. **Close reasons are stable codes** (AD-8, AD-19).
   - Close with WebSocket status `4403` and reason `access-ended` (Membership gone, Space gone), `4401` `session-ended` (sign-out, Session past its expiry, Account deleted), `4409` `role-changed` (Role changed but Membership kept: the client reconnects at once and is re-authorised under the new Role), `4503` `restarting` (`ApplicationStopping`), `4400` `protocol-error`, `4408` `idle` (AC11). Declare them once in Contracts (`SyncCloseReasons`), and give the client copy only where 7.3 shows something (none of them: 7.6 and 7.7 own the copy). A gate holds every code to a Contracts constant.

5. **The editor works over the channel** (AD-11, AD-13; ledger `:1165`, `:1169`, `:1148`).
   - `join { taskId }` asks for an **editing lease** on one Task. The server judges `EditTaskDescriptionCollaboratively` against the lease's Role, then the editors-per-Task bound (AC6), then reads the description through `ITaskDescriptionLog.ReadAsync` in a unit of work, and answers `joined { taskId, replicaId, state, version }`. **The `joined` frame carries no text**: the editor's text is its replica's (Q7), so projection and state cannot disagree for it (ledger `:1165`).
   - **The server allocates `replicaId`** (`IIdentifierGenerator`, never `Guid.Empty`) per editing lease (ledger `:1169` allocation half, `:1148`). The client loads its replica under that identity and never mints one for the channel. The REST route is unchanged and still takes a caller's identity, which Merge now refuses when it is `Guid.Empty` (AC8).
   - `changes { taskId, changes[], version }` requires a live editing lease on that Task (otherwise `refused { type: not-joined }`), then calls `EditTaskDescriptionHandler.HandleAsync` with the frame's batch. The answer is `answer { taskId, refused[], version, missing[] }`, the same shape as `TaskDescriptionChangesResponse`, sent **after** `CompleteAsync`. `NotFound` answers `refused { type: not-available }` and drops the editing lease; it never says whether the Task exists in another Space.
   - `leave { taskId }` releases the editing lease. Closing the connection releases all of them.
   - The client editor (`DescriptionSession`) bootstraps from `joined` and sends its batches as `changes` frames, keeping 7.2's flush policy, caps, one-in-flight rule, withdraw-latest-first and caret mapping. It applies `arrived` frames (AC6) through the same path as `missing`. A Viewer keeps the REST read and its rendered-text variant (7.2 AC8).
   - The REST change route stays (the API's write path, FR-35); the client no longer calls it.

6. **Single replica, durable before broadcast, the 10-editor bound** (AR-17, AD-14, AD-25, NFR-8; `epics.md:2511-2523`; Q4, Q10).
   - After a `changes` frame commits, the newly appended changes are sent as `arrived { taskId, changes[] }` to every **other** connection holding an editing lease on that Task in the same Space, each recipient's lease checked first (an invalidated lease receives nothing). Nothing is broadcast from an uncommitted unit of work. In-memory state is a cache only: the registry holds leases and connections, never document text, and every editor rebuilds from the log on `join`.
   - A restart mid-session loses no admitted change, because an `answer` is only sent after commit. A case kills the Host process between a commit and a client's next frame, starts a new one on the same database, and proves the change is in the log and the reconnected client receives it.
   - **No shared in-memory backplane and no sticky per-document routing**: the registry is process-local, keyed by `(SpaceId, TaskId)` for editing leases and by `(AccountId, SpaceId)` for connection leases. An architecture gate fails on a reference to a backplane package (SignalR, StackExchange.Redis, Azure Web PubSub) in production code. A spine Note under AD-14 records what happens across the revision swap (ledger `:446`).
   - **The 11th editing lease on a Task is refused** from `BoundRegistry.For(Bound.ConcurrentEditorsPerTask)`: `edit-refused { taskId, type: bound-reached, bound: concurrent-editors-per-task, limit: 10 }`, the `BoundReached` log line, no `AccessRefusal`. The count and the admission are one atomic step under the registry's lock for that Task, so two joins racing at 9 cannot both be admitted (a deterministic case controls the race with a test hook in the registry's own unit tests, not timing).
   - **Read access is unaffected**: the connection stays open, the Task stays viewable, and the client renders the editor region as the Viewer's rendered-text variant (same section and heading, 7.2 AC8) with the bound stated: "This Task has 10 people editing, the maximum." in the client's copy for `concurrent-editors-per-task` (UX-DR35; `EXPERIENCE.md:276`). Presence (7.5) is not touched by the refusal.
   - A Task moved to another Project while a connection holds its editing lease keeps the lease, and the next `changes` frame is admitted (`epics.md:2324-2329`).

7. **Invalidation is pushed, never polled** (AD-9, AR-16, NFR-2; ledger `:716`; Q6).
   - A scoped `SyncLeaseInvalidation : IMembershipChangeSubscriber` forwards each `MembershipChanged(AccountId, SpaceId)` to the singleton registry, which marks every connection lease for that pair **invalidated at once** (in memory, before any I/O), then decides the close reason with **one** Membership read per affected pair (event-driven, not a timer; AD-10 holds): Membership gone → `access-ended`; Role changed → `role-changed`; Role unchanged (an Invitation accept, a no-op) → the lease is re-issued and the connection kept. The read and the closes run off the request thread (a fire-and-forget `Task` that logs failures), so the publishing request never waits on a socket (Trap T4).
   - **A Space deletion records one `MembershipChanged` per Member Account** inside its unit of work, read before the cascade (ledger `:716`). Its connections close `access-ended`.
   - **Sign-out and Account deletion end every connection of the Account** with `session-ended`, by an in-process call after their commit (`ISyncSessions.EndAccount(accountId)`, an Application port with a Host implementation, so Infrastructure does not reach the Host). Independently, a frame arriving after the Session's captured expiry closes `session-ended`.
   - The `MembershipChangedPublished` log line is followed by one `SyncLeaseInvalidated` line per invalidated connection (`SpaceId`, reason, no Account email).

8. **Replica identity** (ledger `:1148`).
   - `ITextMergeStrategy.DecodeChange` refuses a change whose origin is `Guid.Empty` as `Malformed`, and `LoadReplica`/`CreateReplica` refuse `ReplicaId(Guid.Empty)` with `ArgumentException`. Each behaviour is a case body in `MergeCases` bound through `Candidate`, with a `Requirement` trait. The falsification double keeps failing for its old reasons. The interface does not change.

9. **Both orderings can be forced** (B1, R1; `test-design-architecture.md:404-420`; Q5). **This is the story's definition of done.**
   - The description append takes the Memberships application lock `Yello/Memberships/{spaceId}` **Shared** (the assignment precedent), then re-reads that the author's Membership exists with the Role the context was judged under, **before** the Task row lock and before any row is written. A miss is a new outcome `DescriptionAppendOutcome.AuthorityLost`: nothing is written; the REST route answers it as the recorded `403 insufficient-role` when the Membership exists with a lower Role and as the boundary `404` when it is gone; the channel discards the frame and closes `access-ended` or `role-changed`. Lock order stays Memberships → Task row, as the removal's is.
   - Because removal takes that lock **Exclusive**, the lock is the seam. Two Slices cases force each ordering by waiting on `LCK_M_%` (`TaskWire.WaitUntilBlockedOnALockAsync`), never on time:
     - **Admitted, then revoked:** hold the Task row (`HoldTaskAsync`) so a `changes` frame blocks after taking the Shared lock; start the removal, wait until it blocks on the lock; release the Task row. The change commits and is in the log; the removal then commits, the lease is invalidated and the connection closes `access-ended`. The change is retained (AD-9).
     - **Revoked, then arrives:** hold the Memberships lock Exclusive in a test transaction that deletes the Membership; send a `changes` frame and wait until it blocks on the lock; commit. The frame finds no Membership: nothing is persisted, no `answer` is sent, the connection closes `access-ended`.
     - **Retried after invalidation:** a `changes` frame already in the server's receive buffer when the lease is invalidated is discarded unanswered (the in-memory check, AC3); a resend after the close needs a reconnect, which is the boundary `404`. Nothing from either reaches the log.
   - The three cases carry the `Requirement` traits `NFR-2`, `FR-34`, `AD-8`, `AD-9` and are tagged for the 100× burn-in (`test-design-qa.md:288`); record the burn-in run's result in the Dev Agent Record (one local 100× run of the three cases; the CI schedule is 7.8's).
   - The REST change route gets the same protection, because the check is in the store.

10. **The channel is a third isolation surface** (1.9 Q7 (a); ledger `:428`; Q8).
    - `IsolationSurface` gains `Sync`. `Both(...)` is replaced by helpers that name their surfaces (`Http(...)` for Session and ApiToken, plus an explicit Sync expectation), so the gap gates fail on every row until it states what the channel gets. Raise the vacuity guards to `>= 3`.
    - `ProductActor`'s 5-argument `SendAsync` and `GetDetachedAsync` throw for `Sync` instead of sending a Session request.
    - A frame catalogue (`SyncFrameCatalogue`, Contracts) names, for each inbound frame type, the REST route it is equivalent to: `join` ⇔ `GET TaskRoutes.Description`, `changes` ⇔ `POST TaskRoutes.DescriptionChanges`. A row on one of those routes gets a **real Sync expectation run over a socket** (a `SyncRunner` that connects, joins and sends); every other row gets `Expectation.NoFrameReaches(route)`, whose check is that the catalogue maps no frame to the route (vacuity: the catalogue is non-empty and each mapped route is a mapped Host route). Revocation rows state the Sync step: the open connection is closed with the stated reason and a `changes` frame sent through a second connection opened before the event is not persisted (no timing assertion; 7.8's).
    - New isolation rows (`IsolationCases.Sync.cs`, spread into `All`), each on all three surfaces:
      - the upgrade for a foreign Space: boundary `404`, recorded `CrossSpace`;
      - a `join` and a `changes` naming a Task of another Space on a valid lease: `refused { not-available }`, byte-identical to a Task id that exists nowhere, nothing written in either Space;
      - a Viewer's `changes`: `refused { insufficient-role }`, recorded, nothing written; a Viewer's `join` refused the same way;
      - a bearer Token on the upgrade: `401`;
      - an `Origin` other than the client's: `403 sync-origin-refused`;
      - the log check (I-17) over a session that joins and sends.
    - The upgrade route is under `/api/`, so the route gap gate requires these rows; no row is left pending (GATE-003).

11. **Heartbeat and versioning** (Consistency Conventions; `epics.md:2525-2528`; Q9).
    - The client sends `ping` every 30 s while connected, from a `Task.Delay` loop (no `setInterval`, no timer type); the server answers `pong` from memory. Neither touches the database (AD-10).
    - The server closes a connection that has sent nothing for 75 s with `idle`, by cancelling its pending receive (`CancelAfter` on the receive's token, reset per message), so no timer type and no sweeper exists.
    - The subprotocol is `yello.sync.v{n}` with `n` equal to the API's path version; a request offering no supported subprotocol is `400 sync-protocol-unsupported`. A snapshot contract test locks the frame shapes and close codes (AD-19), beside the REST snapshots.
    - The client reconnects after any close except `access-ended` and `session-ended`, with backoff (1 s, 2 s, 4 s, then 30 s, by `Task.Delay`), and re-joins its editing leases. It shows nothing new while doing so (7.6 owns the message).

12. **The client holds the channel as Space-scoped state** (UX-DR31; ledger `:702`, `:741`).
    - A scoped `SyncConnection` service in `Yello.Client/Sync/` owns the `ClientWebSocket`, the inbound queue and the reconnect loop. It registers with `ActiveSpaceState.RegisterPurge`: a Space switch, sign-out or Account switch closes the socket and drops every queued inbound frame synchronously. The editor's replica registers likewise (already a `BoardView` holder; confirm and note).
    - The socket URL is derived from `HostBaseAddress` (`https` → `wss`), never hard-coded.
    - `ClientStaticStateGateTests` catches the three shapes in ledger `:741`, each proved against a plant and restored from saved content in a `finally`.

13. **Index locality of product-created rows** (ledger `:232`; Q12).
    - A Weekly-tagged Slices case (`BoardScaleCollection`) creates at least 5,000 Tasks through the product on a fresh database and records the `Task` clustered index's `avg_page_space_used_in_percent` and fragmentation. Record the figure in the Dev Agent Record and in the ledger line. Not a gate.

14. **Gates and records** (AD-21, AD-14, A-9).
    - The frame dispatcher and the registry are named members of the pipeline: admitted by name to `Only_the_pipeline_depends_on_the_Space_resolver`, to `Nothing_but_the_pipeline_reads_the_Role_off_the_active_Space_context`, and to the gates that keep `BoundRegistry` readers named (AD-25 notes 6.5/6.6 name two slices; the registry becomes the third named reader).
    - `No_production_code_runs_on_a_timer_or_as_a_hosted_service` and `No_client_file_polls_on_an_interval` stay green unchanged.
    - `MergePortGateTests` stay green: the Host makes no second strategy registration and no sync type names a concrete merge type.
    - Additive dated Notes in `ARCHITECTURE-SPINE.md`: under **AD-8** (the route is `/api/v1/spaces/{spaceId}/sync`, Session-only, Origin-checked, the lease shape, close codes); under **AD-9** (the subscriber, the Space deletion records, sign-out's Account-wide end); under **AD-14** (the swap window, `restarting`); under **AD-25** (the editors-per-Task count lives in the lease registry, in memory, atomic per Task, not in a transaction, because an editing lease is not a row). Use the form "Note (2026-11-xx, story 7.3, additive)".
    - `TESTING-CONVENTIONS.md`: a short "The sync channel (7.3)" section: the socket client against `RunningHost` (certificate callback, cookie by hand, harness tag, the request-finished line is written only at close), the lock seam for orderings, the third surface and the catalogue, and `RouteWebSocketAsync` in the browser suite.

## Tasks / Subtasks

- [x] **T1. Merge identity** (AC8), first
  - [x] Case bodies in `MergeCases` (`Guid.Empty` origin refused, `Guid.Empty` replica refused); watch them fail; then `Sequence/ChangeCodec.cs:49` and the replica constructors. Run `Yello.Tests.Merge` whole.
- [x] **T2. The lock seam in the store** (AC9)
  - [x] `DescriptionAppendOutcome.AuthorityLost`; the store takes `Yello/Memberships/{spaceId}` Shared through the existing application-lock helper, re-reads the author's Membership and Role, then the Task row. The judged Role reaches the store the way the acting-authority precedent carries it (AD-1 note 2026-11-02: a pipeline-written, request-scoped value the slice hands on without reading), never as a Role decision in the slice; `Nothing_but_the_pipeline_reads_the_Role_off_the_active_Space_context` must stay green without widening for the slice.
  - [x] REST answers for `AuthorityLost` (recorded `403` or boundary `404`), and the two ordering cases on the REST route first (they need no socket).
- [x] **T3. Contracts** (AC3, AC4, AC11)
  - [x] `Yello.Contracts/Sync/`: frame records, `SyncFrameTypes`, `SyncCloseReasons`, `SyncRoutes.Sync` (`/api/v1/spaces/{spaceId:guid}/sync`), `SyncProtocol` (`yello.sync.v1`), `SyncFrameCatalogue`. Problem types `sync-upgrade-required`, `sync-origin-refused`, `sync-protocol-unsupported`, `invalid-sync-frame` in `ProblemTypes.cs`. Bytes as `ReadOnlyMemory<byte>` (base64), as 7.2 did.
- [x] **T4. Host** (AC1-AC7, AC11)
  - [x] `Yello.Host/Sync/`: `SyncEndpoints.MapSync` (the upgrade, `SessionOnlyEndpoint`, `ReadProjectsAndTasks`, returning `SyncSessionResult : IResult`), the Origin check before resolution (a group filter step or endpoint metadata read by an early filter; never after `ActiveSpaceResolution`), `SyncLeaseRegistry` (singleton; leases, editing leases per Task with the atomic bound, connections; `ApplicationStopping` closes all with `restarting`), `SyncConnection` (receive loop, one frame at a time, serialized sends, idle cancel), `SyncFrameDispatcher` (lease check, per-frame scope and unit of work, capability via `Decide`, refusal recording, the slice), `SyncLeaseInvalidation : IMembershipChangeSubscriber` (scoped, forwards), the `ISyncSessions` implementation. `app.UseWebSockets()` before the API group. Logs in `SpaceLog` or a new `SyncLog` with stable event ids.
  - [x] Space deletion records per Member Account (AC7); sign-out and Account deletion call `ISyncSessions.EndAccount` after commit.
- [x] **T5. Client** (AC5, AC6, AC11, AC12)
  - [x] `Yello.Client/Sync/SyncConnection.cs` (scoped), the ping loop and backoff, purge registration. `DescriptionSession` over frames (bootstrap from `joined`, `changes`/`answer`, `arrived`), the bound refusal rendering the text variant with the copy, copy for `concurrent-editors-per-task`.
  - [x] `FakeYelloApi`: a channel fake through `page.RouteWebSocketAsync`, backed by the real strategy, with controls to hold, refuse at the bound, and close with each reason.
- [x] **T6. Tests**
  - [x] Slices `tests/Yello.Tests.Slices/Sync/` with a socket helper in `Yello.Tests.Shared` (`SyncWire`): lease and welcome; refusals at upgrade; per-frame check; invalidated lease discards (V-7); the three ordering cases (AC9); broadcast after commit; the 11th editor and read unaffected; the moved Task; restart (V-13) with `HostPool`; sign-out, Account deletion and Space deletion closes; heartbeat and idle (use a lowered idle setting through configuration, never a 75 s wait).
  - [x] Isolation: the third surface, the catalogue, `IsolationCases.Sync.cs`. Revocation: the Sync step on every row.
  - [x] Architecture: backplane ban, close-code gate, named-member admissions, client static-state tightening with plants.
  - [x] Client: the editor over the fake channel (bootstrap, batching still one frame per pause, refused withdrawn, `arrived` applied with the caret kept, the bound refusal's text variant and copy, purge on Space switch closes the socket).
  - [x] Weekly locality case (AC13).
- [x] **T7. Gates and docs** (AC14): spine notes, `TESTING-CONVENTIONS.md`, the ledger lines in the carried-in table, new deferrals.
- [x] **T8. Verify**
  - [x] `dotnet build Yello.slnx`: 0 warnings, 0 errors.
  - [x] Merge and Architecture whole. Slices filtered to `*Sync*`, `*TaskDescription*`, `*ActiveSpaceEndpointTests`, the Space deletion and sign-out classes. Isolation and Revocation whole (they change shape). Client filtered to `*DescriptionEditorTests` and the new sync class.
  - [x] The 100× local burn-in of the three ordering cases.
  - [x] Then **one** full run without the browser suite (`-p:YelloSkipBrowserSuite=true`, `--max-parallel-test-modules 1`), in the background.

### Review Findings

Code review 2026-11-29 (Blind Hunter, Edge Case Hunter, Acceptance Auditor over `8cc24da..HEAD`): 53 raw findings, 38 after merging duplicates, plus one the final run found; 15 patched, 4 deferred at medium, 18 deferred as low, 2 dismissed (the Role-set re-read and `restarting` for a failed frame are recorded decisions).

- [x] [Review][Patch] A join whose read throws after the registry admitted it keeps the editors-per-Task place for the life of the process [Yello.Host/Sync/SyncFrameDispatcher.Joining.cs:30]
- [x] [Review][Patch] A sign-out or Membership change that commits between the upgrade's resolution and the connection's registration pushes to nobody, and per-frame checks never re-read the Session: the socket kept read and write until the cookie expired. The connection is now confirmed by one read once registered (Session against `SessionsValidAfter`, then the Membership), and the lease captures the Session's issued instant [Yello.Host/Sync/SyncEndpoints.cs:154, Yello.Host/Sync/SyncLeaseRegistry.cs]
- [x] [Review][Patch] A peer that stops reading blocks the outbox for good, so the connection is never removed and its editing leases never released; a peer that keeps sending after the close resets the idle wait for ever. The drain now aborts after the idle limit, and the close handshake has one idle limit in all [Yello.Host/Sync/SyncConnection.cs:120, Yello.Host/Sync/SyncOutbox.cs]
- [x] [Review][Patch] A re-issue for one push cleared the pending mark a second, undecided push relied on, letting frames and relays through before the second decision [Yello.Host/Sync/SyncLease.cs:57]
- [x] [Review][Patch] The upgrade's Origin check compared the raw configured value ordinally, so a `ClientOrigin` CORS accepts (trailing slash, case) refused every upgrade [Yello.Host/Sync/SyncEndpoints.cs:101]
- [x] [Review][Patch] A failed invalidation decision closed every affected connection `access-ended`, which the client treats as final; it now closes `restarting`, so the client reconnects and is authorised afresh [Yello.Host/Sync/SyncLeaseRegistry.cs:253]
- [x] [Review][Patch] An `arrived` relayed between the server's read for a join and the `joined` frame was dropped by the client (no replica yet) and is in neither; it is now held until the replica loads [Yello.Client/Components/DescriptionSession.cs:141]
- [x] [Review][Patch] A join answered `edit-refused` or `refused` left its link registered, so every reconnect joined again for a panel that only reads [Yello.Client/Components/DescriptionSession.cs:99]
- [x] [Review][Patch] After a reconnect the socket was published before the editors joined again, so a batch could reach the server ahead of its join and be withdrawn as `not-joined` [Yello.Client/Sync/SyncConnection.cs:237]
- [x] [Review][Patch] A panel reopened on a Task before the last one let go: the old panel's `Leave` removed the new editor's link and released the connection's lease on the Task [Yello.Client/Sync/SyncConnection.cs:138]
- [x] [Review][Patch] No test covered the Session-expiry close or the Role-unchanged re-issue; added registry cases for both, the pushed-change decision and the confirm [tests/Yello.Tests.Slices/Sync/SyncLeaseRegistryTests.cs]
- [x] [Review][Patch] No snapshot locked the frames' wire shapes (only their `type` values) [tests/Yello.Tests.Architecture/SyncChannelGateTests.cs]
- [x] [Review][Patch] New comments carried requirement ids or a decision reference (`NFR-6`, `AD-10`, "Lee's decision 2") [Yello.Host/Sync/SyncLog.cs:8, Yello.Host/Sync/SyncLease.cs:13, tests/Yello.Tests.Revocation/RevocationCases.Sync.cs:78]
- [x] [Review][Patch] New test comments carried ATDD narrative the code has outgrown ("stand-ins … until", "today each misses its plant", "the develop phase's") [tests/Yello.Tests.Shared/SyncWire.cs:17, ActiveSpaceEndpointTests.Sync.cs:30, ClientStaticStateGateTests.Sync.cs:14, SyncChannelGateTests.cs:17, SyncSurfaceTests.cs:15, DescriptionEditorTests.Sync.cs:15]
- [x] [Review][Patch] Found by the final full run: `The_panels_one_multi_line_field_is_the_description_editor` installed the fake without the sync channel, so the editor, which now loads over the channel, never rendered; the develop phase's filtered runs never included the class [tests/Yello.Tests.Client/TaskDetailTests.cs:205]
- [x] [Review][Defer] A re-join after a reconnect has its answer dropped: an `edit-refused` (the bound filled meanwhile) or `refused` is never seen, and the next batch is withdrawn as `not-joined` [Yello.Client/Sync/SyncConnection.cs:241, Yello.Client/Sync/SyncInbound.cs:82] — deferred, medium, story 7.6 (reconnection reconciliation)
- [x] [Review][Defer] Other editors' relays dropped while a lease is pending are not replayed when it is re-issued; with the ignored re-join state, an editor that does not type stays stale [Yello.Host/Sync/SyncConnection.cs:84] — deferred, medium, story 7.6
- [x] [Review][Defer] When the channel cannot open, or after a final close, `JoinAsync`, `SendChangesAsync` and `DrainAsync` wait until the Space is left, so an editor's panel shows nothing, not even the read [Yello.Client/Sync/SyncConnection.cs:86, :109] — deferred, medium, story 7.6 (the "Disconnected" state)
- [x] [Review][Defer] Account deletion ends the Account's connections `session-ended` before its commit (a recorded deviation from AC7's "after their commit"); a deletion that then fails has closed every tab with a final code [Yello.Application/Accounts/DeleteAccount/DeleteAccountHandler.cs:58] — deferred, medium, story 7.7
- [x] [Review][Defer] The outbox queue is unbounded, so a peer flooding `ping` while not reading grows memory [Yello.Host/Sync/SyncOutbox.cs:19] — deferred, low severity
- [x] [Review][Defer] A connection accepted after `ApplicationStopping` ran is never sent `restarting` [Yello.Host/Sync/SyncServices.cs:39] — deferred, low severity
- [x] [Review][Defer] Space deletion reads its Members without the Memberships lock, so a Member accepted concurrently is not pushed; a ping-only connection then stays open [Yello.Infrastructure/Persistence/SpaceStore.cs:94] — deferred, low severity
- [x] [Review][Defer] `SendChangesAsync` spins on `Task.Yield` while a completed open signal names a closed socket [Yello.Client/Sync/SyncConnection.cs:109] — deferred, low severity
- [x] [Review][Defer] `Retried_after_invalidation` passes whether the in-memory check or the database re-check discards the frame [tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.SyncOrdering.cs] — deferred, low severity
- [x] [Review][Defer] The frame byte cap measures the whole JSON frame against the REST body cap, and any batch refusal withdraws the whole batch [Yello.Host/Sync/SyncFrameDispatcher.Writing.cs:42, Yello.Client/Components/DescriptionSession.cs:226] — deferred, low severity
- [x] [Review][Defer] An old connection's teardown settles the next Space's links (no generation guard) [Yello.Client/Sync/SyncConnection.cs:256] — deferred, low severity
- [x] [Review][Defer] An exception from an editor callback or a malformed frame ends the client's reconnect loop [Yello.Client/Sync/SyncInbound.cs:46] — deferred, low severity
- [x] [Review][Defer] The backoff resets after any successful connect, and `role-changed` waits 1 s before reconnecting rather than reconnecting at once [Yello.Client/Sync/SyncConnection.cs:197] — deferred, low severity
- [x] [Review][Defer] The Session's expiry is checked only when a frame arrives, so relays reach an expired Session until the next inbound frame [Yello.Host/Sync/SyncConnection.cs:179] — deferred, low severity
- [x] [Review][Defer] A `leave` for a Task never joined is accepted silently although `SyncNotJoined` documents a refusal for it [Yello.Host/Sync/SyncFrameDispatcher.cs:70] — deferred, low severity
- [x] [Review][Defer] A `changes` naming another Space's Task answers `not-joined` (AC5) where AC10 says `not-available`, and a test summary still claims `not-available` for both [ActiveSpaceEndpointTests.Sync.cs:495] — deferred, low severity
- [x] [Review][Defer] The request scope (its `DbContext` and `SpaceScope` instances, committed and idle) lives as long as the socket [Yello.Host/Sync/SyncEndpoints.cs:139] — deferred, low severity
- [x] [Review][Defer] The relay re-broadcasts changes the store admitted as already held, not only newly appended ones [Yello.Host/Sync/SyncFrameDispatcher.Writing.cs:111] — deferred, low severity
- [x] [Review][Defer] The editor replica's purge registration (AC12 "confirm and note") is not noted [Yello.Client/Components/DescriptionEditor.razor.cs] — deferred, low severity
- [x] [Review][Defer] A client test summary quotes the bound copy without "it" [tests/Yello.Tests.Client/DescriptionEditorTests.Sync.cs:132] — deferred, low severity
- [x] [Review][Defer] No case sends a message between 256 KiB and 1 MiB, or a fragmented one [ActiveSpaceEndpointTests.Sync.cs] — deferred, low severity
- [x] [Review][Defer] The conventions section's heading reads "added by story 7.3" and lacks blank lines around it [tests/TESTING-CONVENTIONS.md:962] — deferred, low severity

## Dev Notes

### The shape of the story in one paragraph

Open one WebSocket per tab on a Space-scoped route that the ordinary pipeline resolves, so connect is authorised exactly like a request, then hand the socket a lease `(Account, Space, Role)` held in a process-local registry until a `MembershipChanged` push invalidates it. Every inbound frame is checked against the lease in memory, and every frame that persists runs in its own unit of work that takes the Memberships lock Shared and re-reads the Membership, so a removal and a frame are linearised by the database and a test can force either order with `LCK_M_%` waits. The editor moves onto the channel: it joins a Task for editing (refused at 10 with the registry's reason, read left intact), bootstraps from a server-allocated identity and state, sends 7.2's batches as frames into 7.2's slice, and receives the other editors' admitted changes after they commit.

### Dominant finding: the interleaving seam is a lock the code already has, not a test hook

- The test design makes 7.3's done-ness conditional on "a test can force both orderings" of an in-flight frame and a removal commit (B1, R1, score 9), and suggests "a test-only barrier the frame handler awaits, or an injectable hook" (`test-design-architecture.md:310`).
- A hook would be production code that exists only for tests, inside a separate Host process (`RunningHost`) a test cannot inject into, and it would test the hook's order, not the product's.
- The product already linearises Membership changes against Space writes with `Yello/Memberships/{spaceId}`: removal, leave and Role change take it Exclusive; an assignment takes it Shared (AD-5 note 2026-11-08). Taking it Shared in the description append and re-reading the author's Membership under it (the AD-1 acting-Role clause) makes the database decide the order, and the existing `LCK_M_%` technique (`TESTING-CONVENTIONS.md:102-113`) forces either side deterministically (Q5).
- It also closes the swap-window hole (ledger `:446`) and any lost push: correctness never rests on the push arriving, only the 1-second clause does.

### Contradictions found (recorded; resolve only as stated)

- **C1. "A WebSocket connection at `/sync`"** (`epics.md:2489`, AD-8, Consistency Conventions `:321`) against **AD-3's "every Space-scoped route carries `{spaceId}` in the path"** (`:97`), AD-19's version segment, and the Token selector that admits only Space-scoped routes. Resolved by Q1 (a): `/api/v1/spaces/{spaceId}/sync`. It is still one WebSocket at a path ending `/sync`; the lease is per (Account, Space) anyway, and a Space switch already purges everything Space-scoped (UX-DR31), so one socket per active Space is the natural lifetime.
- **C2. AD-25 "inside the same transaction as the creation it refuses"** against an editing lease that is not a row. Resolved by Q4 (a): the registry counts, atomically per Task, in memory; recorded as an AD-25 note.
- **C3. `test-design-qa.md:283` (V-4) says the editor goes "inert"**; UX-DR10/UX-DR30 and 7.2's C4 say `readonly`. Not 7.3's state to build; never use `inert`.
- **C4. AD-4 "browser and API traverse one path"** against a Session-only channel. Resolved by Q2 (a): the API keeps its write path (the REST route, same slice); the channel is a browser transport, as the Session-only sign-in routes are. Isolation rows still run the Token surface on the upgrade and assert its `401`.

### Open questions

Each has a recommendation, which is the default. The dev phase decides each as a reversible, recorded decision in Completion Notes and the Change Log. None is marked [LEE]; Q1 and Q2 are the closest to the line, because they read an AC's literal path and AD-4's symmetry, and their reasoning is in C1 and C4.

1. **The route** (AC1; C1).
   - **(a) Recommended:** `GET /api/v1/spaces/{spaceId}/sync`, through the pipeline. Connect is resolved, recorded and bounded like any request, with nothing re-implemented.
   - (b) Literal `/sync`, Space named in a first frame. Cost: a second resolver path outside the pipeline, invisible to the route gap gate, and a Token handler that never admits it.
2. **Which credentials may open the channel** (AC2; C4).
   - **(a) Recommended:** Session only. A Token's socket would outlive a Token deletion, which publishes nothing, and scripts already have the REST change route.
   - (b) Both, with Token deletion pushing an end. Cost: a new publish for Token revocation and a per-frame Token re-check.
3. **Where the per-frame authorisation lives** (AC3).
   - **(a) Recommended:** a named pipeline member in `Yello.Host/Sync/`, admitted by name to the resolver and Role-read gates, as `AccountDeletion` was.
   - (b) Route each frame through an internal HTTP call to the REST endpoint. Cost: a loopback request per frame, and the lease check becomes a header.
4. **Counting editors** (AC6; C2).
   - **(a) Recommended:** in the lease registry, atomic per Task, limit from `BoundRegistry`. Process-local is exactly right on one replica; during the swap window each process counts its own (at most 20 for seconds), recorded as accepted under AD-14.
   - (b) Persist editing leases as rows and count through `IBoundCounter`. Cost: a table written per join and leave, rows that outlive a crash, and leases surviving a restart, which AD-8 forbids.
5. **The interleaving seam** (AC9; dominant finding).
   - **(a) Recommended:** the Memberships lock Shared plus the acting-Role re-read in the store, with the new outcome `AuthorityLost`.
   - (b) A test-only barrier in the frame handler. Cost: production code for tests, unreachable in a separate process, and it would not prove the database's order.
6. **Space deletion, sign-out and Account deletion** (AC7; ledger `:716`).
   - **(a) Recommended:** do all three now. The lease is the first subscriber; a deleted Space's or signed-out Session's open socket otherwise lives until its next frame, and `CLAUDE.md` records that sign-out invalidates server-side by design.
   - (b) Leave Space deletion to 7.7 as ledgered. Cost: the per-frame check still discards, but the socket stays open on a deleted Space.
7. **What `joined` carries** (AC5; ledger `:1165`).
   - **(a) Recommended:** state and version only; the editor's text is its replica's. Projection text is for the Viewer and the API.
   - (b) Text too, read in one statement. Cost: a second text the client must reconcile with its replica.
8. **The third isolation surface** (AC10; ledger `:428`).
   - **(a) Recommended:** `Sync` as a member, `Both` split so the gate bites, a frame catalogue deciding which rows run a real socket and which assert "no frame reaches this route".
   - (b) Keep two members and add Sync-only rows. Cost: reverses 1.9's Q7 (a), and a future frame type could reach a route with no row noticing.
9. **Heartbeat shape** (AC11).
   - **(a) Recommended:** the client pings every 30 s; the server only answers and closes after 75 s of silence by receive cancellation. No timer type on either side.
   - (b) Server-sent pings. Cost: a per-connection loop on the server that the timer gate's spirit forbids even if `Task.Delay` slips past its letter.
10. **The revision swap** (AC6; ledger `:446`).
    - **(a) Recommended:** close everything `restarting` on `ApplicationStopping`; correctness rests on AC9's re-read; the 1-second push clause is accepted as unguaranteed inside the swap window and recorded under AD-14.
    - (b) A cross-process signal. Cost: a backplane, which AD-14 forbids.
11. **Presence refresh for a socket-only tab.** The concurrent-Sessions bound is refreshed on requests (15-minute window); frames do not run `ServeAsync`, so a tab that only sends frames for over 15 minutes drops out of the count.
    - **(a) Recommended:** leave it, ledger it to **7.5** (Presence), which owns what "here" means. Heartbeats must not touch the database (AD-10).
    - (b) Refresh presence on each persisting frame. Cost: a bound check that could refuse a frame, a new failure mode on an admitted editor.
12. **The locality measurement** (AC13; ledger `:232`).
    - **(a) Recommended:** measure once on a product-only database, Weekly, not a gate; accept the clock-step half as index locality, never correctness.
    - (b) Re-own again. Cost: the entry has moved twice already.

### Architecture compliance (must)

- **AD-8**: no TTL, no periodic revalidation, every frame checked before apply, persist or broadcast; an invalidated lease's frames are discarded, never queued; leases die with the process.
- **AD-9 / AD-10**: invalidation is pushed; the only database reads it causes are one Membership read per affected pair, on the event. Nothing on a timer touches the database; no hosted service; no `PeriodicTimer`.
- **AD-11 / AD-12 / AD-13**: frames carry changes; the server never takes text; the projector is still the only writer of `Task.Description`; the Host registers the strategy once.
- **AD-14**: one replica, cache-only state, durable before broadcast, no backplane, no sticky routing.
- **AD-1 / AD-3 / AD-20 / AD-25**: the upgrade is the pipeline's; per-frame Role decisions are the named member's; refusals recorded; the bound from the registry.
- **NFR-6 / I-17**: no payload, text or name in logs.
- **No new NuGet package and no new project.** `System.Net.WebSockets` and ASP.NET Core's WebSocket middleware are in the shared framework; `ClientWebSocket` works in Blazor WebAssembly through the browser's WebSocket. Playwright's `RouteWebSocketAsync` is in the pinned 1.62.0.
- **Comments**: why, not what; no story or AC ids (CLAUDE.md).

### Traps

- **T1. A transaction held for the socket's life.** If the endpoint itself loops on the socket, `ServeAsync` cannot complete the unit of work until the socket closes. Return an `IResult` that accepts in `ExecuteAsync`; never touch the request's `DbContext`, `SpaceScope` or `ActiveSpaceContext` after the upgrade. Each frame gets `IServiceScopeFactory.CreateAsyncScope()`.
- **T2. Cross-site WebSocket hijacking.** The cookie is `SameSite=None`; CORS does not apply to upgrades and antiforgery is not checked on GET. Without the Origin check any site can open the channel as the signed-in person.
- **T3. Discard means discard.** Do not buffer frames that arrive while an invalidation's Membership read runs: the lease is marked invalidated first, synchronously, and the receive loop checks that flag before reading the next frame's body into any structure that outlives it.
- **T4. The subscriber runs on the publishing request's thread.** Mark leases synchronously, then do the read and the socket closes off-thread. Never await a socket send inside `OnMembershipChanged`; never throw from it (the publisher swallows, but a slow subscriber delays every Membership write).
- **T5. Concurrent sends on one `WebSocket`** throw. Serialize sends per connection (a `SemaphoreSlim`); broadcast must not block the sender's loop on a slow recipient.
- **T6. Static state.** The registry is a DI singleton, never a `static` field. The client service is scoped (`No_client_service_is_registered_as_a_singleton`).
- **T7. The request-finished log line** for the upgrade is written only when the socket closes; the harness's per-row log check must close the socket before reading.
- **T8. Lock order.** Memberships (Shared) before the Task row; never take the Memberships lock after the Task row.
- **T9. `Guid.Empty`.** The server's own description replica uses `new ReplicaId(taskId)`; allocated editor identities come from `IIdentifierGenerator` and so cannot collide with a Task id in practice, but assert the allocation is never a Task id of the same Space in a unit test.
- **T10. Planted violations** are restored from saved content in a `finally`, never with `git checkout`, `git restore` or `git reset`.
- **T11. Leftover `Yello.Host.exe`** processes after a restart case lock the build; the restart case must kill its own process tree.

### Library / framework

- .NET 10.0.11. Server: `app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.Zero })` (application heartbeat, not protocol pings; set the protocol keep-alive off or leave the default, and record which), `HttpContext.WebSockets.IsWebSocketRequest`, `AcceptWebSocketAsync(new WebSocketAcceptContext { SubProtocol = … })`. Client: `System.Net.WebSockets.ClientWebSocket` (`Options.AddSubProtocol`; the browser sends the cookie for the API origin on `wss` because it is `SameSite=None; Secure`, and the browser sets `Origin`).
- System.Text.Json for frames, with the same options the REST contracts use (base64 bytes).
- Playwright 1.62.0 `page.RouteWebSocketAsync(url, handler)` for the browser fake.
- No web research was needed beyond confirming these APIs ship in the pinned framework and packages; no version changes.

### Testing requirements

| Case group | Suite | Level | Priority | Requirement traits |
|---|---|---|---|---|
| Upgrade: welcome, lease Role, Origin refusal, Token `401`, foreign Space `404` recorded, no transaction held | Slices | INT | P0 | AR-15, AD-8, AD-3, AD-20 |
| Per-frame check: invalidated lease discards (V-7); Viewer `changes` refused and recorded; malformed and oversized frames | Slices | INT | P0 | AR-15, AD-8, NFR-2 |
| Both orderings and the retry (AC9), on the channel and on the REST route | Slices | INT | P0 | NFR-2, FR-34, AD-8, AD-9 |
| Push: removal, Role change, Space deletion, sign-out, Account deletion close with the right reason | Slices | INT | P0 / P1 | AR-16, AD-9, NFR-2 |
| Editing: join, server-allocated identity, changes through the slice, broadcast after commit, moved Task keeps its lease | Slices | INT | P0 | AR-17, AD-14, AD-11 |
| The 11th editor refused, read unaffected; atomic admission | Slices + unit | INT | P0 | AR-30, NFR-8, AD-25 |
| Restart (V-13) and no admitted change lost | Slices | INT | P1 | AD-8, AD-14 |
| Heartbeat answered, idle close (lowered setting) | Slices | INT | P1 | AR-15 |
| Merge `Guid.Empty` | Merge | UNIT | P0 | AR-18, AD-12 |
| Third surface, catalogue, Sync rows | Isolation, Revocation | INT | P0 | AR-5, AD-2, SM-1, FR-34 |
| Backplane ban, close-code gate, named members, static-state tightening, frame snapshot | Architecture | ARCH | P0 / P1 | AD-14, AD-19, AD-21, UX-DR31 |
| Editor over the channel, bound refusal text variant, purge closes the socket | Client | E2E | P0 / P1 | UX-DR10, UX-DR31, UX-DR35 |
| Locality figure | Slices (Weekly) | INT | P2 | AD-15 (ids convention) |

- **ATDD:** build, then confirm discovery of the new scaffolds with a filtered run or `--list-tests`. No full run.
- **Develop:** affected classes while iterating; Isolation and Revocation whole because their row shape changes; then one full run without the browser suite, in the background.
- **Review:** one final full run including the browser suite.
- Reuse `MigratedDatabaseFixture`, `HostPool`, the isolation and revocation worlds and `ClientSurfaceFixture`. Add no container-backed fixture (CLAUDE.md "Test memory budget"). No `Task.Delay` as synchronisation in a test; the idle case lowers the limit through configuration (`Sync__IdleLimit`) rather than waiting 75 s.

### ATDD artifacts - red-phase scaffolds already in the tree

Checklist: `_bmad-output/test-artifacts/atdd-checklist-7-3-the-sync-channel-that-carries-no-authority.md`.

| Scaffold file | Cases | ACs | Today |
|---|---|---|---|
| `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.SyncOrdering.cs` | 5 | AC9 (with AC3) | all skipped (red) |
| `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Sync.cs` | 20 methods, 30 rows | AC1-AC7, AC11 (I-17 log case) | all skipped (red) |
| `tests/Yello.Tests.Slices/Boards/EnvelopeLoadTests.Locality.cs` | 1 | AC13 | `Explicit` Weekly measurement, can pass today |
| `tests/Yello.Tests.Merge/Conformance/IdentityConformanceTests.cs` (+ `MergeCases.Identity.cs`) | 2 | AC8 | skipped (red) |
| `tests/Yello.Tests.Architecture/SyncChannelGateTests.cs` | 8 | AC3, AC4, AC6, AC7, AC14 | 2 green and active (backplane ban and its plant oracle), 6 skipped |
| `tests/Yello.Tests.Architecture/ClientStaticStateGateTests.Sync.cs` | 3 | AC12 | skipped (red) |
| `tests/Yello.Tests.Isolation/SyncSurfaceTests.cs` | 3 | AC10 | skipped (red) |
| `tests/Yello.Tests.Client/DescriptionEditorTests.Sync.cs` | 7 | AC5, AC6, AC11, AC12 | skipped (red) |

Supporting: `tests/Yello.Tests.Shared/SyncWire.cs` (stand-in route, subprotocol, close codes, problem types, frame builders,
`ClientWebSocket` helper; swap to the contract and delete), `tests/Yello.Tests.Client/FakeYelloApi.Sync.cs` (inert controls
until routed with `RouteWebSocketAsync`). `ClientStaticStateGateTests`, `DescriptionEditorTests` and `EnvelopeLoadTests` were
made `partial`. The Slices scaffolds live in `ActiveSpaceEndpointTests` (not `Slices/Sync/`) to reuse its database and
Memberships helpers; filter with `--filter-method "*<name>"`. Not scaffolded, and why, is listed in the checklist
(`IsolationCases.Sync.cs` rows and the `Both` split, the Revocation Sync step, the registry's two-joins race unit test,
routing the browser fake). Finding: the frame discriminator `type` collides with the refusal's problem `type`; the scaffolds
read it from `problem` (or `reason`), so record the chosen name and correct them in one place.

Green today: the backplane ban and its oracle (standing regression gates); the locality case is a measurement.

Activation order, riskiest assumption first:
1. `A_REST_append_queued_behind_the_removal_of_its_author_is_the_boundary_404_and_writes_nothing`, then
   `A_REST_append_queued_behind_the_demotion_of_its_author_is_403_recorded_and_writes_nothing` (the lock seam, no socket).
2. `IdentityConformanceTests` (2).
3. The upgrade: welcome, no transaction held, the `400`s, foreign-Space `404`, the `401`s, the Origin `403`.
4. The per-frame check: Viewer refusals, bad frames, protocol-error, the log case.
5. Editing: join, changes through the slice, foreign Task, broadcast, the 11th editor, the moved Task.
6. The two socket orderings and the retry (AC9), then their 100x burn-in (`[Trait("BurnIn", "100x")]`).
7. Push: the Membership-change theory, sign-out and Account deletion, ping/idle, restart.
8. Gates: `SyncChannelGateTests`, the static-state plants, `SyncSurfaceTests`, then the isolation rows and the Revocation step.
9. Client: route the fake, the 7 browser cases, and move 7.2's REST-batch browser cases onto the channel.
10. The locality measurement, once.

Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected and the correction recorded in the Debug Log, not deleted.

### Previous story intelligence (7.2)

- The slice, the store and the client session were shaped for this story: the handler's remarks already say frames will reach it, and `DescriptionSession` separates replica and exchange from the component's timing, so only the exchange changes transport.
- `refused` is a list of **batch positions**, not ids; keep it on the frame.
- A whole-batch `4xx` on REST withdrew the batch; on the channel the equivalent is a `refused` frame for that batch, while a close keeps the batch for the reconnect (7.6 owns reconciliation; do not drop pending changes on a `restarting` or `idle` close).
- Analysers shaped 7.2's files (S1200 coupling limits split `YelloDbContext`, `InfrastructureServices`, the store). Expect the same around `Program.cs`: register the channel through a `SyncServices.AddSync` extension in Host.
- 7.2's review deferred several client edges to 7.4 (rejected characters kept in the field, input before render, caret while a batch is out). Do not fix them here unless the transport change makes them worse.
- The permission policy refused deleting an oversight gate in 7.2; tighten gates by adding, not deleting.

### Git intelligence

- `081f58e` (7.2 review): Board and List readers project out `Description` (`TaskRows.WithoutDescription`).
- `f0cb76f` (7.2 dev): the log, the store, the slice, the REST routes, the editor, the Aspire 13.6.5 upgrade.
- `5c6892c`, `124ef68`: 7.2 ATDD and story.
- `78ef8f4` (7.1 review): Merge hardening; the `Guid.Empty` entry this story closes.

### Project Structure Notes

- **New:**
  - Contracts: `Yello.Contracts/Sync/*` (frames, routes, protocol, close reasons, catalogue).
  - Application: `ISyncSessions` (an Account-wide end port) beside `IMembershipChanges`.
  - Host: `Yello.Host/Sync/*` (endpoint and result, registry, connection, dispatcher, subscriber, `ISyncSessions` implementation, `SyncServices`, log).
  - Client: `Yello.Client/Sync/SyncConnection.cs` (and frame handling).
  - Tests: `tests/Yello.Tests.Slices/Sync/*`, `tests/Yello.Tests.Shared/SyncWire.cs`, `tests/Yello.Tests.Isolation/IsolationCases.Sync.cs`, Architecture gate class(es), a Client sync test class, Merge case bodies.
- **Changed:**
  - `Yello.Merge/Sequence/ChangeCodec.cs`, the replica constructors;
  - `Yello.Domain/Tasks/ITaskDescriptionLog.cs` (`AuthorityLost`), `TaskDescriptionStore.cs`, `TaskDescriptionEndpoints.cs`;
  - Space deletion (`SpaceStore` or `DeleteSpaceHandler`), sign-out and Account deletion call sites;
  - `Yello.Host/Program.cs` (`UseWebSockets`, `AddSync`, `MapSync`), `ProblemTypes.cs`;
  - `DescriptionSession.cs`, `DescriptionEditor.razor(.cs)`, client `Program.cs`, `ClientCopy.resx`;
  - `IsolationSurface.cs`, `ProductActor.cs`, `IsolationCases*.cs`, `RevocationCases.cs`, the gap-gate vacuity guards;
  - `SpaceResolutionSeamTests.cs`, `RefusalBoundaryGateTests*.cs`, `ClientStaticStateGateTests.cs`;
  - `TESTING-CONVENTIONS.md`, `ARCHITECTURE-SPINE.md` (four notes), `deferred-work.md`.
- **Variance from the Structural Seed:** the route path (C1). `Host/Sync/*` is the seed's own location (`ARCHITECTURE-SPINE.md:466`).
- **No EF migration is expected**: no table or column changes. If one becomes necessary, stop and record why.

### References

- `_bmad-output/planning-artifacts/epics.md:479-487`, `:2481-2528` (story), `:155`, `:157`, `:161`, `:203-205`, `:274-282` (UX-DR30, UX-DR31, UX-DR35, UX-DR38), `:388`, `:760-785` (bound registry), `:2324-2329` (6.5)
- `_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md:42-44`, `:71-77`, `:97`, `:104`, `:113`, `:132-178`, `:214-231`, `:264-270`, `:321-325`, `:382-400`, `:466`, `:476`; `.memlog.md:48`, `:54`, `:59`
- `_bmad-output/planning-artifacts/prds/prd-YelloBMAD-2026-08-15/prd.md:746`; `addendum.md:141`
- `_bmad-output/planning-artifacts/ux-designs/ux-YelloBMAD-2026-08-18/EXPERIENCE.md:23`, `:103`, `:109`, `:164-165`, `:229-242`, `:276-278`, `:386`, `:398`
- `_bmad-output/specs/spec-yello/SPEC.md:206`, `:261`
- `_bmad-output/planning-artifacts/implementation-readiness-report-2026-08-22.md:604`, `:616-633`, `:1377-1381`
- `_bmad-output/test-artifacts/test-design-qa.md:116-117`, `:164`, `:205`, `:229`, `:249`, `:283-289`, `:306`, `:313`, `:351-353`, `:498`; `test-design-architecture.md:58-60`, `:102-104`, `:206`, `:310`, `:339-347`, `:404-420`
- `tests/TESTING-CONVENTIONS.md:97-113`, `:791-892`, `:914-962`
- `_bmad-output/implementation-artifacts/1-9-prove-isolation-on-both-surfaces.md:380`, `:490`
- `_bmad-output/implementation-artifacts/7-2-a-task-has-a-description-stored-as-an-append-only-log.md` (Completion Notes, Review Findings)
- `_bmad-output/implementation-artifacts/deferred-work.md:232`, `:428`, `:446`, `:630`, `:702`, `:716`, `:741`, `:1148`, `:1165`, `:1169`

## Dev Agent Record

### Agent Model Used

Claude Opus 5.5 (bmad-dev-story, unattended story cycle)

### Debug Log References

- **Red, then green, per scaffold.** Merge `IdentityConformanceTests` (2) ran red for the stated reasons (`Admitted` not `Malformed`; no `ArgumentException`), then green. The two REST ordering cases were activated after the store change and pass; their red was the ATDD phase's reasoning (the append took no Memberships lock, so `WaitUntilBlockedOnALockAsync` could not see it wait). Every Slices sync scaffold was red by construction (no route); all 25 now pass. Static-state plants (3) were red at ATDD and are green with the tightened detectors.
- **Scaffold corrections (each kept, not deleted):**
  1. `SyncChannelGateTests`: the close codes and frame types are read as `public static` properties, not `const` fields. The repository's analyser forbids public constants (S2339), and a `const` would be inlined into the Host and client as an `ldstr`, which `No_close_reason_is_a_literal_outside_the_contract` exists to forbid.
  2. `ActiveSpaceEndpointTests.Sync.cs` sign-out case: `DELETE SessionRoutes.Current` (a 404) corrected to `DELETE SessionRoutes.Authenticate`, the sign-out route; the Account-deletion row first deletes the Account's own Personal Space through the product, which otherwise refuses the deletion `409 account-owns-spaces`.
  3. `not-joined` is read as `ProblemTypes.SyncNotJoined` (`urn:yello:problem:not-joined`): every `problem` value is a problem-type URN.
  4. The restart case is renamed `A_restart_loses_no_admitted_change_and_leases_do_not_survive_it`: `RunningHost` stops a Host by killing it, which sends no close frame, so the `4503 restarting` assertion moved to `SyncLeaseRegistryTests.A_stopping_process_closes_every_connection_restarting` (a real loopback socket pair).
  5. The client bound copy is the existing resource, "This Task has {0} people editing it, the maximum." (the scaffold dropped "it").
  6. `FakeYelloApi.Sync.cs`'s inert controls are now served through `page.RouteWebSocketAsync`; `ArmedClose` became an immediate `CloseSync`, and `SyncSocketsClosed` is counted by the route. The route is opt-in (`InstallWithSyncAsync`): with it installed for every case, Playwright 1.62's `WebSocketRoute` threw `KeyNotFoundException` when a full page load unloaded a routed socket, which killed the browser connection for every later case (seen in `SpaceSwitchCarryOverTests`).
  7. 7.2's REST-batch browser cases moved onto the channel (`HoldChangesFrameAsync`, `DropTheNextChangesFrame`, `SyncFramesOfType("changes")`).
- **Burn-in (AC9):** the three socket ordering cases run 100 times each in one local run (a temporary theory, deleted after): **100/100 runs passed, 300 case executions, 10m 04s**, log `artifacts/test-runs/7-3-burn-in.log`.
- **Locality (AC13):** 5,000 Tasks created through the product on a fresh database: the `Task` clustered index's leaf level is **97.4% page space used, 1.0% fragmentation, 97 pages** (local engine; `artifacts/test-runs/7-3-locality.xml`). Product-created sequential ids append densely; the clock-step and two-instance half is accepted as index locality, never correctness.
- **Full regression run (one, without the browser suite):** Architecture 613/0/0, Merge 65 passed/0 failed/1 skipped, Revocation 44/0/0, Isolation 876/0/0, Slices 1508 passed/0 failed/11 skipped; combined log `artifacts/test-runs/7-3-the-sync-channel-that-carries-no-authority-develop.log`.
- Isolation whole: 876 passed. Revocation whole: 44 passed. Architecture whole: 613 passed. Merge whole: 65 passed, 1 skipped (pre-existing). Client: `DescriptionEditorTests` (16), `SpaceSwitchCarryOverTests`, `RealHostBrowserTests`, `RealHostRefusalNoiseTests`: 48 passed.

### Completion Notes List

Decisions (each reversible; cut a line to reverse it):

- Q1 (a): the route is `GET /api/v1/spaces/{spaceId}/sync`, through the pipeline.
- Q2 (a): Session only; a Token on the upgrade is the Session-only `401`.
- Q3 (a): per-frame authority is `SyncFrameDispatcher` (and `SyncLeaseRegistry`), admitted by name to the resolver, Role-read, matrix/recorder, acting-authority-setter and `BoundRegistry` reader gates.
- Q4 (a): editors are counted in the registry, atomically per Task under its gate, limit from `BoundRegistry`.
- Q5 (a): the append takes the Memberships lock Shared and re-reads the author. The judged Role reaches the store as a Role *set*: `ActingAuthority.CapabilityHeldBy`, set by the pipeline (and the dispatcher) from `RoleCapabilityMatrix.HoldersOf(capability)`, so a promotion keeps the write and a demotion below the capability loses it.
- Two outcomes rather than one: `AuthorityLost` (demoted; REST recorded `403`, channel `role-changed`) and `MembershipLost` (gone; REST recorded boundary `404`, channel `access-ended`), because the REST route must answer them differently.
- Q6 (a): Space deletion records per Member; sign-out ends the Account's connections after its commit; Account deletion ends them once past its ownership check and before its first leave, so the client hears `session-ended` rather than one Space's `access-ended`.
- Q7 (a): `joined` carries state and version, no text.
- Q8 (a): `Sync` is the third surface; `Both` became `Http(onBoth, sync)`; `NoFrameReaches` is checked against the catalogue and sends nothing.
- Q9 (a): the client pings every 30 s; the server closes after `Sync:IdleLimit` (75 s) of silence by cancelling the wait on its pending receive (the receive itself stays pending, because cancelling a WebSocket receive aborts the socket and the `idle` close could not be sent).
- Q10 (a): `ApplicationStopping` closes everything `restarting`; the 1-second clause is accepted as unguaranteed in the swap window.
- Q11 (a): presence refresh for a socket-only tab is ledgered to 7.5.
- Q12 (a): locality measured once, Weekly, not a gate.
- The frame discriminator is `type`; a refusal's problem travels in `problem` (the ATDD finding).
- The upgrade's early checks run in the order: no upgrade `400 sync-upgrade-required`, foreign or absent `Origin` `403 sync-origin-refused`, no supported subprotocol `400 sync-protocol-unsupported`, all before any Space is read; a plain request names nothing about the Space either way.
- A `changes` frame naming a Task the connection holds no editing lease on is `refused { not-joined }` whatever the Task is, so it discloses nothing about the Task; a `join` of another Space's Task is `refused { not-available }`.
- A Membership-change decision that finds the same Role re-issues the lease; a frame read while the decision runs waits for it (holding that one frame only) and is dropped if the lease ends.
- A frame the server cannot serve (database down, defect) closes the connection `4503 restarting`, so the client reconnects.
- The lease captures the Session's expiry (checked per frame), not its issued stamp: sign-out is pushed, and a per-frame stamp check would be a database read per frame.
- The client re-joins after a reconnect and keeps its replica (it ignores the new `joined` state); reconciling with the server is 7.6's.
- WebSocket protocol keep-alive is off (`KeepAliveInterval = 0`); the application heartbeat replaces it.
- `ClientRoutes.SessionEndedReason` now reads `SyncCloseReasons.SessionEnded` (the same text), so no close reason is a literal outside the contract.

Implemented: Merge refuses the empty identity; the append's lock seam and `AuthorityLost`/`MembershipLost`; Contracts `Yello.Contracts.Sync` (frames, `SyncFrameTypes`, `SyncCloseReasons`, `SyncRoutes`, `SyncProtocol`, `SyncFrameCatalogue`) and five problem types; Host `Yello.Host/Sync` (endpoint and early refusal filter, result that accepts after commit, lease, registry, connection with serialised outbox, dispatcher, subscriber, `ISyncSessions`, log 1050-1057); Space deletion's per-Member records; the client `SyncConnection` (purge-registered, `wss` from `HostBaseAddress`, heartbeat, backoff, re-join) and `DescriptionSession` over frames with the bound's text variant; isolation and revocation third surface; architecture gates; spine notes; conventions; ledger lines.

### File List

- `_bmad-output/implementation-artifacts/deferred-work.md`
- `_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md`
- `tests/TESTING-CONVENTIONS.md`
- `tests/Yello.Tests.Architecture/ClientStaticStateGateTests.cs`
- `tests/Yello.Tests.Architecture/ClientStaticStateGateTests.Sync.cs`
- `tests/Yello.Tests.Architecture/RefusalBoundaryGateTests.cs`
- `tests/Yello.Tests.Architecture/RefusalBoundaryGateTests.Memberships.cs`
- `tests/Yello.Tests.Architecture/RefusalBoundaryGateTests.StatusBulkMove.cs`
- `tests/Yello.Tests.Architecture/SpaceResolutionSeamTests.cs`
- `tests/Yello.Tests.Architecture/SyncChannelGateTests.cs`
- `tests/Yello.Tests.Client/DescriptionEditorTests.cs`
- `tests/Yello.Tests.Client/DescriptionEditorTests.Sync.cs`
- `tests/Yello.Tests.Client/FakeYelloApi.cs`
- `tests/Yello.Tests.Client/FakeYelloApi.Sync.cs`
- `tests/Yello.Tests.Isolation/CaseRun.cs`
- `tests/Yello.Tests.Isolation/IsolationCaseListTests.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.AccountDeletion.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.Assignment.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.InvitationAcceptance.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.Invitations.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.Memberships.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.OwnershipOfferAnswers.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.OwnershipOffers.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.ProjectMove.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.ProjectStatuses.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.SettledOwnershipOffers.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.SeveralSpaces.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.SpaceDefaultStatuses.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.SpaceDefaultStatusRemoval.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.StatusBulkMove.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.StatusRemoval.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.Sync.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.TaskDescription.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.ViewerSpace.cs`
- `tests/Yello.Tests.Isolation/IsolationWorld.cs`
- `tests/Yello.Tests.Isolation/SyncCases.cs`
- `tests/Yello.Tests.Isolation/SyncSurfaceTests.cs`
- `tests/Yello.Tests.Merge/Conformance/IdentityConformanceTests.cs`
- `tests/Yello.Tests.Revocation/RevocationCases.cs`
- `tests/Yello.Tests.Revocation/RevocationCases.Sync.cs`
- `tests/Yello.Tests.Revocation/RevocationCaseTests.cs`
- `tests/Yello.Tests.Revocation/RevocationWorld.cs`
- `tests/Yello.Tests.Shared/IsolationSurface.cs`
- `tests/Yello.Tests.Shared/IsolationSurfaces.cs`
- `tests/Yello.Tests.Shared/ProductActor.cs`
- `tests/Yello.Tests.Shared/SyncWire.cs`
- `tests/Yello.Tests.Shared/WireDatabase.cs`
- `tests/Yello.Tests.Slices/Accounts/DeleteAccount/DeleteAccountHandlerTests.cs`
- `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Sync.cs`
- `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.SyncOrdering.cs`
- `tests/Yello.Tests.Slices/Sync/SyncLeaseRegistryTests.cs`
- `Yello.Application/Accounts/DeleteAccount/DeleteAccountHandler.cs`
- `Yello.Application/Accounts/SignOut/SignOutHandler.cs`
- `Yello.Application/Memberships/ActingAuthority.cs`
- `Yello.Application/Memberships/ISyncSessions.cs`
- `Yello.Application/Tasks/EditTaskDescription/EditTaskDescriptionHandler.cs`
- `Yello.Client/Components/DescriptionEditor.razor`
- `Yello.Client/Components/DescriptionEditor.razor.cs`
- `Yello.Client/Components/DescriptionSession.cs`
- `Yello.Client/Pages/ClientRoutes.cs`
- `Yello.Client/Program.cs`
- `Yello.Client/Sync/SyncConnection.cs`
- `Yello.Client/Sync/SyncEditorLink.cs`
- `Yello.Client/Sync/SyncFrames.cs`
- `Yello.Client/Sync/SyncInbound.cs`
- `Yello.Client/Sync/SyncSockets.cs`
- `Yello.Contracts/ProblemTypes.cs`
- `Yello.Contracts/Sync/AnswerFrame.cs`
- `Yello.Contracts/Sync/ArrivedFrame.cs`
- `Yello.Contracts/Sync/ChangesFrame.cs`
- `Yello.Contracts/Sync/EditRefusedFrame.cs`
- `Yello.Contracts/Sync/JoinedFrame.cs`
- `Yello.Contracts/Sync/JoinFrame.cs`
- `Yello.Contracts/Sync/LeaveFrame.cs`
- `Yello.Contracts/Sync/PingFrame.cs`
- `Yello.Contracts/Sync/PongFrame.cs`
- `Yello.Contracts/Sync/RefusedFrame.cs`
- `Yello.Contracts/Sync/SyncCloseReasons.cs`
- `Yello.Contracts/Sync/SyncFrameCatalogue.cs`
- `Yello.Contracts/Sync/SyncFrameTypes.cs`
- `Yello.Contracts/Sync/SyncProtocol.cs`
- `Yello.Contracts/Sync/WelcomeFrame.cs`
- `Yello.Domain/Memberships/RoleCapabilityMatrix.cs`
- `Yello.Domain/Tasks/ITaskDescriptionLog.cs`
- `Yello.Host/ApiRouteGroup.cs`
- `Yello.Host/Endpoints/TaskDescriptionEndpoints.cs`
- `Yello.Host/Program.cs`
- `Yello.Host/Spaces/ActiveSpaceResolution.Authority.cs`
- `Yello.Host/Sync/SyncConnection.cs`
- `Yello.Host/Sync/SyncEndpoints.cs`
- `Yello.Host/Sync/SyncEnds.cs`
- `Yello.Host/Sync/SyncFrameDispatcher.cs`
- `Yello.Host/Sync/SyncFrameDispatcher.Joining.cs`
- `Yello.Host/Sync/SyncFrameDispatcher.Judge.cs`
- `Yello.Host/Sync/SyncFrameDispatcher.Writing.cs`
- `Yello.Host/Sync/SyncLease.cs`
- `Yello.Host/Sync/SyncLeaseInvalidation.cs`
- `Yello.Host/Sync/SyncLeaseRegistry.cs`
- `Yello.Host/Sync/SyncLog.cs`
- `Yello.Host/Sync/SyncOptions.cs`
- `Yello.Host/Sync/SyncOutbox.cs`
- `Yello.Host/Sync/SyncServices.cs`
- `Yello.Infrastructure/Persistence/SpaceStore.cs`
- `Yello.Infrastructure/Persistence/TaskDescriptionStore.cs`
- `Yello.Merge/Sequence/ChangeCodec.cs`
- `Yello.Merge/Sequence/SequenceMergeStrategy.cs`

## Change Log

- 2026-11-29: Story created (create-story). Dominant finding: the B1 interleaving seam is the existing Memberships application lock taken Shared by the description append, with the acting-Role re-read, so both orderings are forced by `LCK_M_%` waits rather than a test hook. 12 open questions with recommendations, none [LEE]. Ten ledger entries carried in (`:232`, `:428`, `:446`, `:630`, `:702`, `:716`, `:741`, `:1148`, `:1165`, `:1169`). No EF migration expected.
- 2026-11-29: Developed (bmad-dev-story). The sync channel at `/api/v1/spaces/{spaceId}/sync`: Session-only, Origin-checked upgrade through the pipeline; process-local lease registry with the atomic editors bound; per-frame checks and units of work; `MembershipChanged` subscriber, Space deletion records and Account-wide ends; the Memberships-lock seam in the description append (both orderings forced, 100x burn-in green); the client editor over the channel; third isolation surface; Merge refuses the empty identity. Status: review.
- 2026-11-29: Code review (bmad-code-review). 15 patches applied: the join slot leak, the upgrade-to-registration gap (closed by one confirming read of the Session and Membership), connections that stop cooperating, the shared pending mark, Origin normalisation, the failed decision's reason, and four client fixes around joins, re-joins and early relays; frame-shape snapshot and lease decision tests added; a browser case routed through the sync fake. Final full run green (DragTests' two load timeouts passed alone). 22 deferred (4 medium to 7.6 and 7.7, 18 low). Status: done.
