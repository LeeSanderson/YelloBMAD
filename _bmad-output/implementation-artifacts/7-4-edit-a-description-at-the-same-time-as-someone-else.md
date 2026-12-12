---
baseline_commit: 98b06375ab0437479e730f756115a3c0edeab2f1
---

# Story 7.4: Edit a description at the same time as someone else

Status: done

Epic: 7 — Write the same Task at the same time, and lose access the moment access ends (the fourth of eight stories)
Story key: `7-4-edit-a-description-at-the-same-time-as-someone-else`

**Requirements owned.** Story Coverage Index (`epics.md:389`): **FR-31**, **FR-23** (the session-termination clause, `epics.md:401`), **AR-20** (= spine **AD-11**), **NFR-3**, **NFR-4**. Also carried:

- **AD-11** (`ARCHITECTURE-SPINE.md:156-160`): local edits apply to the local replica at once; the server never accepts whole text and admits or rejects each change; a rejected change is reverted in the client replica. AD-11 has no dated notes yet; this story adds the first.
- **AD-12 / AD-13 / AD-14** (`:162-181`): one merge port; append-only log, projection in the appending transaction; durable before broadcast.
- **AD-8 / AD-25 notes, story 7.3** (`:137`, `:274`): the channel, the close codes, the editors bound. **No close code or frame for a deleted Task exists**; this story adds one.
- **Test design**: **P-7** (NFR-3 local 16 ms, E2E, risk **R15**, "measure early in story 7.4"; `test-design-qa.md:182`, `:373`), **P-6** (NFR-3 remote 300 ms p95 at 50 ms RTT, "RTT method unknown"; `:202`, `:372`), **M-10** (no merge prompt, lock or stale warning, E2E; `:360`), **V-12** (Task deletion terminates the editing session with a deleted reason, not a silent drop; `test-design-qa.md:352`), M-1/M-2 at full stack (`:290-291`; the UNIT halves are 7.1's).
- **UX**: DESIGN.md:519 and UX-DR6 (`epics.md:241`): a remote arrival is never animated. EXPERIENCE.md:208, `:332`: no save, no merge prompt, no lock, no stale warning. EXPERIENCE.md:271 and UX-DR39 (`epics.md:283`): the deleted-while-open surface (the full surface is **7.7's**, `epics.md:2704-2708`; see C3).
- **Stories 6.5 / 6.6** (`epics.md:2325-2329`, `:2379-2381`): sessions continue across a move and a bulk move, "verified in Epic 7". 7.3 verified the single move; this story verifies the bulk move (AC7).

**Not in scope, so later stories own it:**

- Presence, its counts and announcements (7.5).
- "Disconnected" copy, reconnection reconciliation, re-bootstrapping a diverged replica, the durable buffer (7.6).
- The client side of revocation, the `readonly` editor, purge-before-announce, the full "Task deleted while open" retained-text panel with its focus rules (7.7). 7.4 tells participants and keeps their unsent text visible (AC6); 7.7 replaces that surface with the specified panel.
- The revocation suite's timing gate (7.8).
- Realtime Board push of other people's moves (ledger `:587`, `:1112`, `:1135`, owner "epic 7"): **not taken**, no story of epic 7 names Board push; they stay with "epic 7".

## Ledger entries carried in (`deferred-work.md`)

Every entry whose owner names story 7.4 is decided here. The dev phase updates each ledger line with the outcome (CLOSED / RE-OWNED, dated, with the test or the reason).

| Ledger line | Severity | Entry | What 7.4 does |
|---|---|---|---|
| `:1150` | medium | A change that can never apply is held forever and counted in the version | **Close** (AC5, Q6): the server admits strictly; a change whose dependency the server does not hold is refused, never held. |
| `:1151` | medium | A hostile peer can push the Lamport clock to its limit | **Close** (AC5, Q6): strict admission refuses a change that advances identities beyond a fixed allowance over what the server holds. |
| `:1152` (withdraw half) | medium | The property harness never generates `Withdraw` | **Close** (AC5): a `WithdrawStep` in `InterleavingHarness`. |
| `:1153` | low | `Withdraw` ignores an own change that is held but waiting | **Close** (AC5): a waiting own change is withdrawn and recorded withdrawn; a conformance case. |
| `:1157` | low | Every keystroke walks the whole text; tombstones are never collected | **Measure** the browser path (AC3, P-7, including a tombstone-heavy description). **Re-own collection to story 7.6** (Q9): collecting needs causal stability across clients offline for up to 5 minutes, which is reconciliation's territory. |
| `:1172` | low | A paste over the 256 KiB batch cap is refused and withdrawn | **Close** (AC5): `TextDiff.Record` splits a large insert into several chained inserts, each fitting a batch. |
| `:1178` / `:1179` | medium | A Member can post changes under another editor's origin (binding half) | **Close** (AC5, Q7): each origin is bound to its first author, persisted, and checked per change on both surfaces. |
| `:1180` | medium | The read's `State` carries every deleted character to every Role, Viewers included | **Close the Viewer half** (AC8, Q5): the plain read carries text only; the state moves to a route only an editing Role reaches. The editor half (tombstones for editors) goes with `:1157` to 7.6. |
| `:1181` | low | A refused change that a same-batch admitted change builds on cannot be withdrawn; the catch withdraws unrelated pending changes | **Close** (AC5): strict admission refuses the dependents too; the client withdraws pending changes latest first only until the refused one comes free. |
| `:1183` | low | An input processed before the render of an answer diffs against text the field never showed | **Close** (AC4, Q8): the field's value and caret are written synchronously with the replica, and an unrecorded DOM edit is absorbed first. |
| `:1184` | low | The admission of a missing change applied in `Settle` is ignored | **Re-own to 7.6** (Q11): a server-admitted change the client refuses means the replica has diverged; re-bootstrapping is reconciliation. 7.4 logs it (client console is not a channel; count it in the session and expose it to tests). |
| `:1188` | low | After a rejected input the textarea keeps the rejected characters | **Close** (AC4, Q8). |
| `:1190` | low | One unreadable stored row makes every read and write of that description a 500 | **Close as accepted** (Q11): a corrupt log is a defect, not a refusal. Add a distinct `DescriptionLogUnreadable` log line (TaskId only) so it is findable; the 500 stays. |
| `:1193` | low | The caret is not mapped when the person typed while a batch was out | **Close** (AC4, Q8). |
| `:1217` | low | The frame cap measures the whole JSON frame; any batch refusal withdraws the whole batch | **Close** (Q11): the whole-message cap matches the REST body cap by design, and the client's batch limit (with `:1172`'s split) guarantees a conforming batch fits. The `not-joined` whole-batch case is already ledgered to 7.6 (`:1208`). |
| `:1225` | low | The relay re-broadcasts changes the store admitted as already held | **Close** (AC2): `DescriptionAppend` carries the newly appended changes; only those are relayed. |
| `:632` | low | A title or due-date edit racing a Task deletion reaches a 0-row UPDATE (`500`) | **Close** (AC9): the store answers not found; a RACE case. |
| `:729` | low | A Task edit racing a Space deletion answers `500`, not `404` | **Close** (AC9): same fix; the pipeline's lost-Space path then answers. |
| `:730` | low | A deadlock (1205) between the cascading Space delete and a Space-scoped write answers an unclassified `500` | **Close** (AC9, Q10): the lost-Space classifier also takes 1205 and re-resolves. |
| `:24` | low | Two contrast pairs ungated | **Not 7.4's any more**: re-owned to 7.7 by 7.2 (`:28`). Leave it. |

## What already exists — do not rebuild it

| Concern | Where it lives today | What 7.4 does with it |
|---|---|---|
| The merge port | `Yello.Merge/ITextMergeStrategy.cs`, `ITextReplica.cs` (`Apply` holds a change whose anchor is absent; `Withdraw` latest first), `ChangeAdmission.cs` (`Admitted`, `Malformed`, `UnsupportedVersion`). Impl `Sequence/SequenceReplica.cs` (`Apply` `:81`, `Withdraw` `:139`, `Hold`/`Wait` `:207-247`, clock guard `:58-62`), `ChangeCodec.cs` (`Decode` `:38-62`, the clock-order check `:114-117`). | Add strict admission (AC5, Q6): case bodies first in `MergeCases`, then the implementation, then the falsification double. Fix `Withdraw` for a waiting change. |
| The conformance suite | `tests/Yello.Tests.Merge/Conformance/MergeCases.*.cs` bound through `Candidate.cs:9-12`; `AdmissionConformanceTests.cs` (withdraw cases `:32`); `Network.cs` (`Admit` `:192-229`); `Properties/InterleavingHarness.cs` (step mix `:160-175`, no Withdraw); `Falsification/LastWriterWinsFalsificationTests.cs`, `WholeFieldLastWriterWins.cs:309`; budgets `MergeBudgetTests.cs` and `DescriptionRebuildBudgetTests.cs` in `MergeTimingCollection` (`MergeBudgetTests.cs:107`). | Add case bodies and a `WithdrawStep`. **Never fork the suite** (`TESTING-CONVENTIONS.md:943-945`). |
| The server admission | `Yello.Infrastructure/Persistence/DescriptionReplica.cs` (`Rebuild` `:24`, `Admit` `:51-73`), `TaskDescriptionStore.cs` (Memberships lock Shared then author re-read `:175-195`, Task row `UPDLOCK` `:224-244`, rebuild `:249`, append and compaction `:278-322`, projector `:338`). `ITaskDescriptionLog.cs` (`DescriptionAppend {Outcome, Refused, Version, Missing}` `:64`). | `Admit` calls strict admission and the origin binding (AC5). `DescriptionAppend` gains `Appended` (AC2, ledger `:1225`). Lock order unchanged: Memberships → Task row. |
| The channel | `Yello.Host/Sync/*`: `SyncLeaseRegistry` (editing leases `_editors` by `(SpaceId, TaskId)` `:36`, `TryJoin` `:109`, `Leave` `:144`, `OtherEditorsOf` `:153`, `Remove` `:83`, `EndWithLog` `:306`; **no "end one Task's editors"**), `SyncConnection` (`_editing` `:37`, touched only from its own frame loop; `Send` `:80`, `Relay` `:86`, `End` `:98`), `SyncFrameDispatcher.Writing.cs` (answer after `CompleteAsync` `:80-85`, the not-found arm `:99-104` leaves and answers `refused not-available`, `Relay` `:111-127`), `.Joining.cs` (allocates `replicaId` `:220-223`). `ISyncSessions` port `Yello.Application/Memberships/ISyncSessions.cs`, impl `SyncSessions` in `Yello.Host/Sync/SyncLeaseInvalidation.cs:30-34`. | Add the deleted-Task end (AC6). Relay only `Appended`. Record each allocation as an origin binding (AC5). |
| Post-commit delivery | `Yello.Infrastructure/Persistence/CommitHooks.cs:12-26`, fired after commit by `MembershipActiveSpaceResolver.cs:136-155` (`Committed`/`Discarded`); model `Yello.Infrastructure/Memberships/MembershipChangePublisher.cs` (records during the unit of work, delivers after commit, swallows subscriber exceptions). | Copy the model for Task deletions (AC6, Q3). **Do not call the registry from a handler**: the pipeline commits after the endpoint returns (`ActiveSpaceResolution.cs:252`), so a handler call would announce before commit (the flaw ledgered at `:1211` for Account deletion). |
| Task deletion | `TaskEndpoints.cs:120-139` (`ManageTasks`), `DeleteTaskHandler.cs:20-29`, `TaskStore.DeleteAsync` `:441-483` (Project range lock, row `UPDLOCK`, `ExecuteDelete`); description rows cascade (`TaskDescriptionChangeConfiguration.cs:68-72`). Project deletion `ProjectStore.cs:98-157` deletes its Tasks by `ExecuteDelete` (`:136`) without reading their ids. Space deletion `SpaceStore.cs:90-116` already closes every Member's sockets `access-ended`. Status removal and bulk move delete no Task. | Record each deleted Task (AC6): the single deletion, and Project deletion (read the ids first, bounded by `TasksPerProject`). Space deletion keeps `access-ended`. |
| Attribute writes | `TaskStore.ApplyAsync` `:241-294` (`READCOMMITTEDLOCK` read; the comment at `:243-248` already names 7.4), `MoveAsync` `:486-546`, `MoveToProjectAsync` `:175-209`; **no `DbUpdateConcurrencyException` handling anywhere**. Lost-Space classifier `Yello.Host/Spaces/ActiveSpaceResolution.Deletion.cs:42-107` (547 only, `ReferenceConflict.cs:21-42`). | AC9. |
| The client editor | `DescriptionEditor.razor(.cs)`: `IdlePause = 250 ms`, `OldestWait = 1 s` (`:24-26`), `Input` `:151-170`, `ArrivedAsync` `:136-149` (async selection read, then apply, then `Follow`), `FlushAsync` `:243-279`, `Follow` `:284-301`, caret module `wwwroot/js/description-editor.js` (`selectionOf`, `select`). `DescriptionSession.cs`: caps `:34-37`, `LoadAsync` `:105-142`, `ApplyArrived` `:172`, `SendBatchAsync` `:252-266` (any `refused` withdraws the whole batch `:262-263`), `NextBatch` `:272`, `Settle` `:290`, `Withdraw` `:306-325`. `TextDiff.cs` (`Record` `:28`, `Map` `:53`). Client sync `Yello.Client/Sync/SyncInbound.cs` (`DispatchAsync` `:58-75`, `Answer` `:80-95`). | AC3, AC4, AC6. Keep the one-labelled-region structure, the Esc behaviour and the Viewer variant. |
| Board deletion handling | `BoardView.razor.cs` `_deleted` `:74`, `Deleted` `:577-582` ("Task deleted." `ClientCopy.resx:858-860`), `Departed` `:588+` (closes the panel, focus to the column). | Reused by 7.7; 7.4 does not close the panel (AC6, Q4). |
| Browser fake | `tests/Yello.Tests.Client/FakeYelloApi.Sync.cs`: `RouteWebSocketAsync` fake (`:160`), opt-in `InstallWithSyncAsync` (`FakeYelloApi.cs:667`); per-Task replica of the real strategy (`:252-318`); `ArriveFromAnotherEditor` inserts at index 0 only (`:138`, `:312`). **One socket per fake (`:46`), editing leases keyed by Task alone (`:40`), no latency control.** | AC10: a shared hub so two pages can edit one Task, an injectable one-way delay, arbitrary remote edits. |
| Browser timing precedent | `BoardRenderCostTests.cs` (Nightly, `[Fact(Explicit = true)]` `:28`, `performance.now()` via `EvaluateAsync`, in-page listeners into `window.__steps`, `Percentile.NearestRank` over 100 steps); `BrowserTimingCollection` (`DisableParallelization`). | P-6 and P-7 follow it (AC3). |
| Socket test helpers | `tests/Yello.Tests.Shared/SyncWire.cs` (`ConnectAsync` `:169`, frame builders `:216-232`, `SyncSocket.ReceiveUntilAsync` `:351`, `DrainToCloseAsync` `:373`); `ActiveSpaceEndpointTests.Sync.cs` (`SyncWorldAsync` `:965`, `JoinedEditorAsync` `:994`, the broadcast case `:546`, the moved-Task case `:677`). | Reuse for AC1, AC2, AC6, AC7. |
| Isolation | `IsolationCases.TaskDescription.cs`, `IsolationCases.Sync.cs`, `SyncFrameCatalogue.cs:21-22` (`join` ⇔ `GET TaskRoutes.Description`, `changes` ⇔ `POST TaskRoutes.DescriptionChanges`); the route gap gate requires a row per `/api/` route. | New route and table need rows and RLS (AC8, AC5). |
| Motion gates | `DesignFoundationGateTests.cs:1512` (reduced motion), template `DesignFoundationGateTests.DestructiveConfirm.cs:29,67` ("nothing … transitions or animates"); `DesignFoundationGateTests.DescriptionEditor.cs` has no motion ban; `components.css:1325-1368` declares none today. | AC3: add the ban with a plant. |

## Story

As two people working on the same Task,
I want both our edits to survive without either of us being asked to resolve anything,
So that concurrent editing is the normal case rather than an error to be reported.

## Acceptance Criteria

1. **Different regions both survive; the same region converges to the persisted text** (FR-31; `epics.md:2536-2542`; M-1, M-2 at full stack).
   - Slices, over the real Host and two `SyncWire` sockets joined to one Task: two editors send concurrent batches to different regions (each batch built before either sees the other's); after both answers and arrivals, both replicas' text, the server's rebuilt text and the `Task.Description` projection are identical and contain each editor's text (assert presence with unique glyphs, never position; `TESTING-CONVENTIONS.md:923`, `:947-962`).
   - The same with both editors deleting and inserting over the same region: the two replicas, the rebuild and the projection are identical, and the projection is what a later `GET` returns.
   - Ten editors (the bound) typing concurrently converge to the projection within **2 seconds of the last edit** (NFR-4), timed from the last `answer` to the last `arrived` applied; in a `DisableParallelization` collection; Requirement traits `FR-31`, `NFR-4`, `AR-20`, `AD-11`.
   - Browser (AC10's shared hub): two pages edit one Task concurrently and end with identical field values.

2. **The server admits or refuses each change and relays only what it appended** (AD-11; `epics.md:2561-2563`; ledger `:1225`).
   - Never whole text: unchanged (7.2 and 7.3 hold it); the gate that the description column has one writer stays green.
   - `DescriptionAppend` gains `Appended` (the encoded changes newly appended, in batch order). The relay sends only those; a resend of already-held changes is answered and relayed to nobody. A Slices case proves a resent batch produces no `arrived` on the listener.
   - Durable before broadcast and answer after commit: unchanged.

3. **Rendering budgets and no motion** (NFR-3; `epics.md:2552-2559`; P-7, P-6, R15; ledger `:1157`; Q1, Q2).
   - **Local, 16 ms (P-7):** a browser case in `BrowserTimingCollection` types at least 100 keystrokes into a description at the working size (20,000 visible characters plus 20,000 deleted ones, so tombstones are in the walk) and measures, per keystroke, from the `keydown` event's `performance.now()` to the first `requestAnimationFrame` callback after the `input` handlers ran (the frame that paints the character). p95 by `Percentile.NearestRank` ≤ **16 ms**. Nothing in the path awaits the network (the fake holds every `changes` frame for the case's length, and typing still renders).
   - **Remote, 300 ms p95 at 50 ms RTT (P-6):** measured from the **sender's keystroke** to the **receiver's paint** of that character (Q1). Browser half: two pages on AC10's hub with **25 ms injected each way**; per sample, the sender types a unique glyph and the receiver's in-page `MutationObserver`/rAF records when the field shows it. Server half: a Slices case over the real Host measures `changes` sent → `arrived` received at a listener socket (loopback), p95 over ≥ 100 samples. Recorded figure: browser p95 + server p95 ≤ **300 ms**. Both cases are `Tier` Nightly and `Explicit = true` (the `BoardRenderCostTests` precedent), traits `NFR-3`, `AR-20`, `AD-11`.
   - **The flush policy is re-tuned for the remote budget** (7.2 Q5 left this to 7.4): a batch goes as soon as nothing is in flight and the oldest pending change has waited `FlushWindow` (recommended **50 ms**), and otherwise as soon as the in-flight batch is answered; blur, Esc and close still flush. One batch in flight stays; batching still holds (never one frame per keystroke while a batch is out). `IdlePause`/`OldestWait` are replaced, and the 7.2/7.3 browser cases that count frames are updated to the new policy, not deleted.
   - Figures go in the Dev Agent Record. A budget missed after the R15 lever (render granularity: no full re-render of the region per keystroke, no whole-text work on the input path that is not the merge's) is a **[LEE]** stop, not a relaxed assertion (Q2).
   - **Without animation:** a gate in `DesignFoundationGateTests.DescriptionEditor.cs` holds every `.description-editor` and `.task-detail__description*` rule to no `transition` or `animation` property, proved against a plant restored in a `finally`. A remote arrival changes the field's value in place: no class toggled, no highlight.

4. **The field and the replica never disagree** (AD-11; ledger `:1183`, `:1188`, `:1193`; Q8).
   - An in-process JS call (`IJSInProcessObjectReference`, Blazor WebAssembly) reads the field's value and selection and writes value and selection **synchronously**, so no input event can run between applying a change to the replica and the field showing it.
   - Before a remote arrival or an answer is applied, any edit the field holds that the replica has not recorded is recorded first (diffed against the text last written to the field), so a keystroke is never diffed against text the field never showed.
   - After an input the replica refuses (an unpaired surrogate mid-composition, an exhausted replica), the field is rewritten to the replica's text: the rejected characters do not stay.
   - The caret is mapped through every change applied under it (arrived, answer's `missing`, a withdrawal), including when the person typed while a batch was out; the mapping is `TextDiff.Map` from the text last written to the field to the new text.
   - Browser cases: an `arrived` delivered between a keystroke's `keydown` and its `input` keeps both texts and the caret after the typed character; a rejected input leaves no character; typing while a batch is held and the answer carries another editor's change keeps the caret on its character.

5. **Strict admission, origin binding and withdrawal** (AD-11, AD-12; ledger `:1150`, `:1151`, `:1152`, `:1153`, `:1172`, `:1178`, `:1181`; Q6, Q7).
   - **Port (Merge), cases first:** `ITextReplica` gains `ChangeAdmission Admit(TextChange change)`: as `Apply`, except that it refuses, leaving the replica unchanged, a change any of whose dependencies the replica does not hold (new value `ChangeAdmission.MissingDependency`) and a change whose identities advance beyond a fixed allowance over what the replica holds (new value `ChangeAdmission.ImplausibleIdentity`; the allowance a constant the dev records, recommended 2^20). Neither name describes an algorithm. Case bodies in `MergeCases` (a change anchored on an absent character; a delete of absent characters; a dependent of a refused change in the same sequence; a clock jump over the allowance; a jump at the allowance admitted; a change withdrawn and then refused characters not resurrected), bound through `Candidate`, `Requirement` traits `AR-20`, `AD-11`, `AD-12`. The falsification double implements `Admit` and keeps failing for its old reasons. `Apply` keeps holding (clients, and 7.6's reconnection, rely on it).
   - **`Withdraw` of a waiting own change** removes it from the waiting set and records it withdrawn (a case body). **`InterleavingHarness` gains a `WithdrawStep`** (a replica withdraws its latest own change that nothing builds on, as the server's refusal would make it), and the harness's convergence still holds.
   - **Server:** `DescriptionReplica.Admit` uses `Admit`, so a batch whose second change builds on its refused first change refuses both. A refused change is never appended.
   - **Origin binding:** a new Space-scoped table `TaskDescriptionOrigin (SpaceId, TaskId, Origin, AccountId)`, PK `(SpaceId, TaskId, Origin)`, covered by the RLS predicate and the EF query filter like every Space-scoped table (EF migration; the schema and RLS gates must cover it). A channel join writes the allocated `replicaId` bound to the joining Account. The append refuses (by batch position) any change whose origin is bound to another Account; an origin not yet bound is bound to the author on its first admitted change (the REST route's caller-minted identities). The binding survives a restart and a reconnection (7.6 resends pending changes under their earlier origin). Slices cases on both surfaces: a Member posting under another Member's origin is refused at that position and writes nothing; the real editor's later changes are admitted.
   - **Client:** `TextDiff.Record` splits an insert longer than a fixed scalar count (recommended 16,384) into chained inserts, so no single change exceeds a batch (ledger `:1172`); a browser case pastes 200,000 characters and every change is admitted. On a refusal, `Withdraw` withdraws still-pending changes latest first **only until** the refused change can be withdrawn, not all of them (ledger `:1181`).
   - The withdrawn text is reverted in the client replica and the field (AC4), silently: a conforming client meets a refusal only through a defect or a forgery (C5).

6. **Deleting a Task ends its editing session, and participants are told** (FR-23 clause; `epics.md:2565-2570`; V-12; Q3, Q4).
   - **Recorded, delivered after commit:** an Application port `ITaskDeletions.Record(spaceId, taskId)`, collected during the unit of work and delivered after commit through `CommitHooks` (the `MembershipChangePublisher` model), with a Host subscriber forwarding to a new `SyncLeaseRegistry.EndTask(spaceId, taskId)`. `TaskStore.DeleteAsync` records its Task; Project deletion reads its Task ids before the delete and records each. A rolled-back deletion delivers nothing (`Discarded`).
   - **On the wire:** a new outbound frame `task-deleted { taskId }` (`SyncFrameTypes.TaskDeleted`, a Contracts record, the frame-shape snapshot and the catalogue updated), sent to every connection holding an editing lease on that Task in that Space; the editing leases are released and the editors-per-Task place freed; **the connection stays open** (read access and later Presence are per connection, not per Task). The registry marks first and sends off the publishing thread (7.3's Trap T4).
   - A `changes` frame that meets `NotFound` on a Task the connection held an editing lease on is answered `task-deleted { taskId }` instead of `refused not-available` (the connection already knew the Task, so nothing is disclosed); a `join` of a missing Task stays `refused not-available`.
   - A Space deletion keeps `access-ended` (the Space, not the Task, ended).
   - **Client (minimal, Q4):** on `task-deleted` the editor stops sending, does **not** withdraw pending changes, and the description region shows `TaskDeletedWhileEditing` copy ("This Task was deleted. Your text below was not saved.") with the replica's text kept visible and selectable as text. The panel is not closed by 7.4; 7.7 replaces this with the specified retained-text panel and focus rules. No reconnect is triggered.
   - Slices: two editors joined, the Task deleted over REST by a third Member, both receive `task-deleted`, the next `changes` is `not-joined`, the bound's place is free (an 11th join after nine more succeeds), a log line `SyncTaskEnded` (SpaceId, TaskId) per editor. The same for a Project deletion. A deletion queued behind an in-flight `changes` (hold the Task row) commits after the change; the change is answered, then `task-deleted` arrives. Browser: the fake sends `task-deleted`; the region states it and keeps the typed text.

7. **No merge prompt, lock or stale-content warning; sessions survive a bulk move** (FR-31; M-10; `epics.md:2544-2546`; 6.6).
   - Browser M-10: two pages edit one Task concurrently through AC10's hub with interleaved arrivals; no `dialog`, `alertdialog`, `[role=alert]`, `aria-busy`, `readonly`, `disabled` or `inert` appears in the panel, and no copy from a list of forbidden phrases ("changed by someone else", "conflict", "merge", "locked", "out of date", "reload") renders. The absence assertion is proved against a planted signal (`TESTING-CONVENTIONS.md:192-195`).
   - Slices: a Task whose Status's Tasks are bulk-moved to another Project while an editor holds its lease keeps the lease, and the next `changes` is admitted.

8. **A Viewer cannot enter an editing session, including via the API; a Viewer is served text only** (FR-31; `epics.md:2565-2567`; ledger `:1180`; Q5).
   - Already true and kept: a Viewer's `join` and `changes` are `refused insufficient-role` and recorded; the REST change route requires `EditTaskDescriptionCollaboratively`. 7.4 gives each a test carrying `Requirement` traits `FR-31`, `AR-20` (Isolation rows exist; add the traits or a Slices case where none carries them).
   - **The plain read `GET …/tasks/{taskId}/description` answers text only** (`TaskDescriptionResponse(Text)`). A new route `GET …/tasks/{taskId}/description/state` (`TaskRoutes.DescriptionState`), `.RequiresCapability(Capability.EditTaskDescriptionCollaboratively)`, answers `{ state, version }` for API editors; the pipeline refuses a Viewer `403 insufficient-role`, recorded. The Role decision stays in the pipeline (capability metadata), never in the endpoint.
   - `SyncFrameCatalogue` maps `join` to the new state route; isolation rows for the new route on all three surfaces; the REST contract snapshot updated; an additive AD-19 note records the change (no external consumer exists yet; Epic 8 publishes the contract).

9. **Writes racing a deletion answer `404`, not `500`** (ledger `:632`, `:729`, `:730`; Q10).
   - `TaskStore.ApplyAsync`, `MoveAsync` and `MoveToProjectAsync` catch `DbUpdateConcurrencyException`, detach the entry and answer not found. RACE cases: a title edit and a due-date edit queued behind a Task deletion answer the boundary `404` (force the order with `LCK_M_%`, never time).
   - The lost-Space classifier (`ActiveSpaceResolution.Deletion.cs`) also takes SQL error 1205: the victim re-resolves; no Membership is the boundary `404` recorded `CrossSpace`; otherwise it rethrows. A RACE case forces a Task edit against a Space deletion.

10. **The browser fake can hold two editors of one Task** (enabling AC1, AC3, AC7).
    - A shared `FakeSyncHub` (one per test, given to each page's `FakeYelloApi`) holds one real-strategy replica per Task, editing leases per socket, relays admitted changes to the other sockets, and supports an injected one-way delay per direction, arbitrary remote inserts and deletes, `task-deleted`, and the existing controls. Existing single-page cases keep working unchanged.

11. **Gates and records.**
    - `MergePortGateTests` stay green (no concrete merge type outside Merge; one registration).
    - Additive dated notes in `ARCHITECTURE-SPINE.md`: under **AD-11** (strict admission, origin binding, the field written synchronously with the replica, the flush window, how NFR-3 is measured); under **AD-8** (the `task-deleted` frame and that a Task's end is per Task, not per connection); under **AD-19** (the read's shape and the state route). Form "Note (2026-11-xx, story 7.4, additive)".
    - `TESTING-CONVENTIONS.md`: a short section on the shared fake hub, injected latency, and the two budget measurements. Also add `BurnIn` to the trait table, which 7.3 used without listing it.
    - Comments follow `CLAUDE.md`: why, not what; no story or AC ids.

## Tasks / Subtasks

- [x] **T1. Measure first (R15)** (AC3)
  - [x] Build the P-7 browser case against today's editor and record the figure before changing anything; then again after T5. If today's p95 already misses 16 ms, the R15 lever (render granularity) is part of T5.
- [x] **T2. Merge** (AC5)
  - [x] Case bodies for `Admit` (`MissingDependency`, `ImplausibleIdentity`, the boundary at the allowance, dependents of a refused change) and for `Withdraw` of a waiting own change; watch them fail; implement in `SequenceReplica`/`ChangeCodec`; the falsification double; `WithdrawStep` in the harness. Run `Yello.Tests.Merge` whole.
- [x] **T3. Server admission and relay** (AC2, AC5)
  - [x] `DescriptionReplica.Admit` through `Admit`; `DescriptionAppend.Appended`; the relay sends only `Appended`.
  - [x] `TaskDescriptionOrigin` entity, configuration, RLS predicate, query filter, migration (`dotnet ef migrations add`; run `dotnet tool restore` first); the join writes the binding; the append checks and binds. Schema, RLS and isolation gates cover the table.
- [x] **T4. Deletion end** (AC6)
  - [x] `ITaskDeletions` port (Application), publisher on `CommitHooks` (Infrastructure), subscriber and `SyncLeaseRegistry.EndTask` (Host); `TaskStore.DeleteAsync` and Project deletion record; Contracts `TaskDeletedFrame`, `SyncFrameTypes.TaskDeleted`; the not-found arm answers `task-deleted` for a held lease; `SyncTaskEnded` log line with a stable event id after 1057.
- [x] **T5. Client** (AC3, AC4, AC5, AC6)
  - [x] Flush window policy; in-process JS for value and selection; absorb-before-apply; rewrite after a refused input; caret mapping on every path; `TextDiff` insert split; minimal withdrawal; `task-deleted` handling and `TaskDeletedWhileEditing` copy in `ClientCopy.resx` (and every locale the gate requires).
- [x] **T6. Viewer read and state route** (AC8)
  - [x] `TaskDescriptionResponse(Text)`, `TaskDescriptionStateResponse(State, Version)`, `TaskRoutes.DescriptionState`, the endpoint, catalogue remap, isolation rows, snapshot.
- [x] **T7. Races** (AC9)
- [x] **T8. Browser fake hub** (AC10), then the browser cases of AC1, AC3, AC4, AC5, AC6, AC7.
- [x] **T9. Gates and docs** (AC3 motion gate, AC11), the ledger lines in the carried-in table, new deferrals.
- [x] **T10. Verify**
  - [x] `dotnet build Yello.slnx`: 0 warnings, 0 errors.
  - [x] Merge and Architecture whole. Isolation whole (new route and table). Slices filtered to `*Sync*`, `*TaskDescription*`, `*DeleteRace*`, `*DeleteSpaceRace*`, `*ProjectEndpointTests*`. Client filtered to `*DescriptionEditorTests*` and the new classes. Run the two Nightly budget cases explicitly once and record the figures.
  - [x] Then **one** full run without the browser suite (`-p:YelloSkipBrowserSuite=true`, `--max-parallel-test-modules 1`), in the background, log `artifacts/test-runs/7-4-edit-a-description-at-the-same-time-as-someone-else-develop.log`.

### Review Findings

Code review 2026-11-30 (Blind Hunter, Edge Case Hunter, Acceptance Auditor over 060de4a..HEAD). 49 raw findings, 35 after
deduplication: 4 patched, 5 deferred at medium to their owners, 20 deferred as low, 6 dismissed (pre-existing origins unbound
until first use is Q7's accepted choice; minimal withdrawal is the specified `:1181` behaviour; `NextBatch` already caps bytes;
the deletion recording placement is D3; 1205 rethrows while the Membership stands; a delete creates no identity, so the
allowance needs no delete check).

Review verification: build 0 warnings, 0 errors; Architecture 619/619; Client `DescriptionEditorTests` 24/24; the 13
concurrent-editing Slices methods 18/18. Final full run: Architecture 619/619, Merge 75 (74, 1 Explicit), Revocation 44/44,
Isolation 888/888 (`artifacts/test-runs/7-4-edit-a-description-at-the-same-time-as-someone-else-review.log`). Slices was
killed for low host memory in that run, and Client did not run. Both were rerun alone on 2026-12-12: Slices 1537 passed,
12 skipped, 0 failed (`7-4-review-rerun-slices.log`); Client 669 passed, 5 skipped, 0 failed (`7-4-review-rerun-client.log`).

- [x] [Review][Patch] The append read every origin binding of the Task on each batch, and each join adds one, so appends slowed with every panel opened; it now reads only the batch's origins [Yello.Infrastructure/Persistence/DescriptionAdmission.cs:62]
- [x] [Review][Patch] `BindAsync` read any `DbUpdateException` (deadlock, timeout, RLS) as "the Task was deleted" and answered `not-available`; it now takes only the foreign-key refusal, and anything else ends the frame as other database failures do [Yello.Infrastructure/Persistence/DescriptionAdmission.cs:104]
- [x] [Review][Patch] The "typing while a batch is out" case never had a batch out (the hold was cleared inside the 50 ms window); `FakeSyncHub.ChangesFrameHeld` now lets it type after a frame is held [tests/Yello.Tests.Client/DescriptionEditorTests.ConcurrentEditing.cs:134]
- [x] [Review][Patch] Comments this diff rewrote kept story and AC ids, and one XML doc restated its member [Yello.Infrastructure/Persistence/CommitHooks.cs:9, Yello.Infrastructure/Persistence/ReferenceConflict.cs:7, Yello.Application/Tasks/ITaskDeletions.cs:80]
- [x] [Review][Defer] A Task deleted while the socket is down: the rejoin refusal is dropped and the next `not-joined` withdraws every pending change [Yello.Client/Components/DescriptionSession.cs:217] — deferred, medium, owner story 7.6
- [x] [Review][Defer] A batch that gets no answer is not retried until the person acts again [Yello.Client/Components/DescriptionEditor.razor.cs:268] — deferred, medium, owner story 7.6
- [x] [Review][Defer] IME composition is not guarded (not new: the bound value did the same) [Yello.Client/wwwroot/js/description-editor.js:30] — deferred, medium, pre-existing, owner epic 7
- [x] [Review][Defer] P-7 cannot see the post-paint `Absorb` cost (keys pressed sequentially, keydown timed in the handler); touches Lee's settled P-7 method [tests/Yello.Tests.Client/DescriptionEditorBudgetTests.cs] — deferred, medium, owner epic 7 (Lee)
- [x] [Review][Defer] P-6's browser half never samples a keystroke with a batch in flight, and the composed figure is asserted nowhere [tests/Yello.Tests.Client/DescriptionEditorBudgetTests.cs] — deferred, medium, owner epic 7 (Lee)
- [x] [Review][Defer] Origin binding rows are never collected [Yello.Infrastructure/Persistence/DescriptionAdmission.cs:115] — deferred, low severity
- [x] [Review][Defer] `valueOf` fails open to `''` for a missing element [Yello.Client/wwwroot/js/description-editor.js:77] — deferred, low severity
- [x] [Review][Defer] Deletion end: `_serving` published late, fire-and-forget `TaskEnded`, `_editing` changed on the publishing thread under a lock [Yello.Host/Sync/SyncConnection.cs:167] — deferred, low severity
- [x] [Review][Defer] `SaveUnlessGoneAsync` clears the whole tracker; a not-found move may commit earlier statements [Yello.Infrastructure/Persistence/YelloDbContext.cs:145] — deferred, low severity
- [x] [Review][Defer] Empty `_waitingOn` lists after withdrawing a waiting change [Yello.Merge/Sequence/SequenceReplica.cs:178] — deferred, low severity
- [x] [Review][Defer] `WaitForSameValueAsync` polls with no back-off [tests/Yello.Tests.Client/DescriptionEditorTests.ConcurrentEditing.cs] — deferred, low severity
- [x] [Review][Defer] `TaskDeletionPublisher.Record` dedupe is quadratic [Yello.Infrastructure/Tasks/TaskDeletionPublisher.cs:43] — deferred, low severity
- [x] [Review][Defer] No async fallback when the field module cannot load (Trap T4) [Yello.Client/Components/DescriptionEditor.razor.cs:163] — deferred, low severity
- [x] [Review][Defer] Keystrokes before `attach` are overwritten [Yello.Client/wwwroot/js/description-editor.js:28] — deferred, low severity
- [x] [Review][Defer] `isWellFormed` assumed [Yello.Client/wwwroot/js/description-editor.js:80] — deferred, low severity
- [x] [Review][Defer] `DrainAsync` skips an answered but unsettled batch [Yello.Client/Components/DescriptionSession.cs:234] — deferred, low severity
- [x] [Review][Defer] `FlushAsync` recursion under continuous typing [Yello.Client/Components/DescriptionEditor.razor.cs:275] — deferred, low severity
- [x] [Review][Defer] `CanEdit` turning false drops unrecorded keystrokes [Yello.Client/Components/DescriptionEditor.razor.cs:151] — deferred, low severity
- [x] [Review][Defer] Failed selection read maps an `after` position through `Map` [Yello.Client/Components/DescriptionEditor.razor.cs:350] — deferred, low severity
- [x] [Review][Defer] Space-deletion race no longer reaches the lost-Space path; 1205 untested over the wire [tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.EditDeleteRace.cs] — deferred, low severity
- [x] [Review][Defer] 7.2/7.3 frame-count cases not updated to the flush window [tests/Yello.Tests.Client/DescriptionEditorTests.Sync.cs] — deferred, low severity
- [x] [Review][Defer] An unreadable value discards other characters of the same frame [Yello.Client/Components/DescriptionEditor.razor.cs:291] — deferred, low severity
- [x] [Review][Defer] M-10 absence checked only after convergence [tests/Yello.Tests.Client/DescriptionEditorTests.ConcurrentEditing.cs] — deferred, low severity
- [x] [Review][Defer] `Diverged` read by no test; hub lacks refuse-all and fail-batch controls [tests/Yello.Tests.Client/FakeSyncHub.cs] — deferred, low severity
- [x] [Review][Defer] No case for a rolled-back deletion or the withdraw-until-free loop [Yello.Infrastructure/Tasks/TaskDeletionPublisher.cs:85] — deferred, low severity

## Dev Notes

### The shape of the story in one paragraph

7.3 already carries changes between editors; 7.4 makes that experience correct and fast. The server stops holding changes it cannot place and refuses identities that jump or that belong to someone else, so every refusal is final and every admitted change is placeable. The client writes the field and the replica in one synchronous step, so a keystroke, a remote arrival and a withdrawal can no longer interleave into a wrong diff or a lost caret, and it flushes on a short window so a remote edit can paint within 300 ms. A Task deletion is published after commit and ends that Task's editing leases with a `task-deleted` frame, leaving the person's unsent text on screen. A Viewer reads text only.

### Dominant finding: the 300 ms remote budget is decided by the flush policy, not the network

- 7.2's policy (250 ms idle, 1 s oldest, one batch in flight) means steady typing reaches the server only once a second: a keystroke-to-paint p95 near 1 s, whatever the RTT. 7.2 Q5 deferred the re-tune to this story.
- With a 50 ms window: up to 50 ms waiting + 25 ms up + the server's commit + 25 ms down + render. A keystroke typed just after a batch left also waits for that batch's answer (one RTT plus commit). The budget holds if the server's commit p95 stays well under ~100 ms at loopback; the Slices half of P-6 measures exactly that. If it does not, Q1 (b)'s second batch in flight is the next lever (the socket preserves order and the server handles one frame at a time per connection).

### Contradictions found (recorded; resolve only as stated)

- **C1. What 300 ms is measured from.** NFR-3 (`prd.md:704-708`) and P-6 do not say. Resolved by Q1 (a): the sender's keystroke to the receiver's paint, the only reading a person experiences.
- **C2. What 16 ms is measured from.** `MergeBudgetTests` holds a native remote-apply figure, not a local keystroke in the browser. Resolved by Q2: `keydown` to the first animation frame after the input handlers.
- **C3. The deleted-while-open surface.** FR-23 (`prd.md:427-433`) and V-12 put termination and "told it was deleted" in 7.4; the UX (`EXPERIENCE.md:271`, `:401`, UX-DR39) is in 7.7's ACs (`epics.md:2704-2708`). Resolved by Q4: 7.4 delivers the server end and a minimal statement with the text retained; 7.7 builds the panel and focus.
- **C4. "A Viewer cannot enter an editing session"** against FR-32 Presence for viewers and 7.3's catalogue mapping `join` to a read. Resolved already by 7.3 (a Viewer may hold a connection lease, never an editing lease); 7.4 adds the text-only read (Q5).
- **C5. "Reverted in the client replica" (AD-11) against UX-DR32's "not a silent revert".** UX-DR32 is about a boundary `404` on an optimistic write. A per-change refusal is reached by a conforming client only through a defect or a forgery, so it reverts silently; the one refusal a person meets in normal use, the Task deleted, is not reverted at all (AC6).
- **C6. AD-8's close-code list has no deleted-Task reason.** A Task's end is per Task, so it is a frame, not a close (AC6); the AD-8 note records it.

### Open questions

Each has a recommendation, which is the default. The dev phase decides each as a reversible, recorded decision in Completion Notes and the Change Log. None is [LEE] unless a budget is missed (Q2).

1. **The remote budget's clock and the flush policy** (AC3; C1; dominant finding).
   - **(a) Recommended:** keystroke to paint; flush when nothing is in flight and the oldest pending change has waited 50 ms, else on the answer; blur, Esc, close unchanged.
   - (b) If (a) misses: allow a second batch in flight. Cost: the withdraw-latest-first rule must hold across two outstanding batches.
   - (c) Measure from the frame's send. Cost: a reading of NFR-3 no person experiences; it would pass with a 1 s batching delay.
2. **How the budgets are measured** (AC3; C2).
   - **(a) Recommended:** P-7 in the browser, `keydown` → first rAF after `input`, 100+ keystrokes at 20,000 + 20,000 deleted characters. P-6 composed: browser half on the shared hub with 25 ms injected each way, server half in Slices over the real Host; Nightly, `Explicit`, figures recorded. A miss after the R15 lever stops as [LEE].
   - (b) CDP network emulation on a real Host. Cost: Chromium's throttling of WebSocket frames is not something the repository has proved, and `RouteWebSocketAsync` cannot combine with it.
3. **How a deletion reaches the channel** (AC6).
   - **(a) Recommended:** a post-commit publisher on `CommitHooks` (`ITaskDeletions`), a `task-deleted` frame per Task, the connection kept.
   - (b) Call the registry from the handler. Cost: announces before commit (ledger `:1211`'s defect).
   - (c) A close code. Cost: closes a connection that may be editing other Tasks or reading.
4. **What the client shows on `task-deleted` in 7.4** (AC6; C3).
   - **(a) Recommended:** the region states "This Task was deleted. Your text below was not saved." and keeps the replica's text as selectable text; the panel stays open; 7.7 replaces it.
   - (b) Build 7.7's retained-text panel now. Cost: takes 7.7's focus, dismissal and announcement ACs without their tests.
5. **What a Viewer is served** (AC8; ledger `:1180`).
   - **(a) Recommended:** the plain read carries text only; the state on a new route requiring the edit capability.
   - (b) Keep one route and blank the state for a Viewer. Cost: a Role decision inside the endpoint, which the pipeline owns.
6. **Strict admission in the port** (AC5; ledger `:1150`, `:1151`).
   - **(a) Recommended:** `ITextReplica.Admit` with two new `ChangeAdmission` values; allowance 2^20 identities over the replica's own; `Apply` unchanged.
   - (b) Checks in `DescriptionReplica` from outside the port. Cost: the server would need the encoding's clocks, which the port hides.
   - The bound cannot be "replica clock + 1": a client's clock counts its own withdrawn inserts, so every change after a refusal would jump. The allowance makes reaching the limit take about 2^43 changes.
7. **Binding an origin to its author** (AC5; ledger `:1178`).
   - **(a) Recommended:** the `TaskDescriptionOrigin` table, written at join and on first use, checked per change, surviving restarts. Pre-existing log origins are unbound until first used again (there is no production data; ledger memory: no deploys).
   - (b) Check only against live editing leases. Cost: lost on restart and useless for 7.6's resends and the REST route.
   - (c) A column on the change rows. Cost: snapshots carry no author, so an origin before a snapshot is unbound for ever.
8. **Keeping the field and the replica in step** (AC4; ledger `:1183`, `:1188`, `:1193`).
   - **(a) Recommended:** in-process (synchronous) JS for value and selection; absorb an unrecorded DOM edit before applying anything; rewrite after a refused input.
   - (b) Keep async interop and track a "shown" text. Cost: an input event can still run between the replica change and the render.
9. **Tombstone collection** (ledger `:1157`, `:1180` editor half).
   - **(a) Recommended:** not built; measured inside P-7; re-owned to **7.6**, which defines how long a client may be away and so when a deleted character is stable everywhere.
   - (b) Collect now. Cost: a conformance-suite change whose safety depends on 7.6's undefined window.
10. **Races with deletion** (AC9; ledger `:632`, `:729`, `:730`).
    - **(a) Recommended:** catch the concurrency exception in the store; add 1205 to the lost-Space classifier.
    - (b) Take `UPDLOCK` on every attribute edit. Cost: changes the lock order of every Task write for a low-severity race.
11. **The remaining low entries** (ledger `:1184`, `:1190`, `:1217`).
    - **(a) Recommended:** `:1184` re-owned to 7.6 (re-bootstrap is reconciliation); `:1190` accepted with a log line; `:1217` closed with its reason.

### Architecture compliance (must)

- **AD-11**: never wait on the network to render; never send text; admit or refuse each change; revert refused changes in the replica.
- **AD-12**: one port; cases before implementation; nothing outside Merge names a concrete merge type.
- **AD-13 / AD-14**: the projector stays the only writer of `Task.Description`; relay only after commit; no backplane.
- **AD-8 / AD-9 / AD-10**: the lease is checked per frame (unchanged); the deletion end is pushed after commit; no timer touches the database. The flush window is a `Task.Delay`, which the timer gates allow.
- **AD-1 / AD-3 / AD-20**: Role decisions stay in the pipeline and the named sync members; the new route declares its capability.
- **AD-2 / RLS**: the new table carries `SpaceId` directly, is under the RLS predicate and the query filter, and its isolation and schema gates cover it.
- **NFR-6 / I-17**: no payload, text, title or name in logs.
- **No new NuGet package and no new project.** `IJSInProcessRuntime` ships with Blazor WebAssembly.

### Traps

- **T1. Announcing before commit.** The pipeline commits after the endpoint returns; only `CommitHooks` delivery is after commit.
- **T2. `SyncConnection._editing` is not thread-safe** and is touched only from the connection's own loop. `EndTask` must hand the stop to the connection (as `End` and `Relay` do), never mutate `_editing` from the publishing thread.
- **T3. Withdrawn clocks.** A client's clock never goes back after a withdrawal; see Q6 before writing any "clock + 1" bound.
- **T4. Synchronous interop only in WebAssembly.** Cast to `IJSInProcessRuntime` and keep the async path for a prerender or test host that lacks it.
- **T5. Blazor's `value="@_text"`** rewrites the field on render; after writing through JS, keep `_text` equal to what was written so the render is a no-op.
- **T6. Migration.** Add it with `dotnet ef` (local tool); the RLS predicate is applied by the migration's SQL as for `TaskDescriptionChange` (`20261122152941_TaskDescriptionLog.cs`); check the migration bundle tests' expectations.
- **T7. Timing cases** belong in `BrowserTimingCollection` / a `DisableParallelization` collection, and are `Explicit` Nightly; never `Task.Delay` to synchronise; injected latency is the hub's own awaited delay, not the test's.
- **T8. Planted violations** are restored from saved content in a `finally`, never with `git checkout`, `git restore` or `git reset`.
- **T9. Leftover `Yello.Host.exe`** locks the build; check `Get-Process Yello.Host` before building.

### Testing requirements

| Case group | Suite | Level | Priority | Requirement traits |
|---|---|---|---|---|
| Strict admission, waiting withdraw, `WithdrawStep` | Merge | UNIT | P0 | AR-20, AD-11, AD-12 |
| Different regions, same region, persisted projection; 10 editors ≤ 2 s | Slices | INT | P0 / P1 | FR-31, NFR-4, AR-20, AD-11 |
| Relay only appended; origin binding on both surfaces; dependents refused | Slices | INT | P0 | AR-20, AD-11, AD-13 |
| Task and Project deletion end the session; queued change then `task-deleted` | Slices | INT | P1 | FR-23, AD-8 |
| Bulk move keeps the lease | Slices | INT | P1 | FR-41, AD-8 |
| Edit and Space-delete races answer `404` | Slices | INT | P2 | AD-3, AD-1 |
| Viewer: join, changes, REST change, state route refused; text-only read | Slices, Isolation | INT | P0 | FR-31, AR-20, AD-20 |
| Field and replica in step, caret, refused input, paste split, deletion statement | Client | E2E | P0 / P1 | AR-20, AD-11, FR-23 |
| M-10 no prompt, lock, stale warning (two pages) | Client | E2E | P1 | FR-31 |
| P-7 local 16 ms; P-6 remote 300 ms p95 (browser + server halves) | Client, Slices | E2E / INT | P1 | NFR-3, AR-20, AD-11 |
| No motion on the editor (plant) | Architecture | ARCH | P1 | UX-DR6 |

- **ATDD:** build, then confirm discovery of the new scaffolds with a filtered run or `--list-tests`. No full run.
- **Develop:** affected classes while iterating; Merge, Architecture and Isolation whole; then one full run without the browser suite, in the background.
- **Review:** one final full run including the browser suite.
- Reuse `MigratedDatabaseFixture`, `HostPool`, the isolation world and `ClientSurfaceFixture`. Add no container-backed fixture.

### Previous story intelligence (7.3)

- The frame discriminator is `type`; a refusal's problem travels in `problem`. Close codes and frame types are `public static` properties in Contracts (S2339 forbids public constants; a `const` would inline into Host and Client and dodge the literal gate).
- The browser fake's sync route is opt-in (`InstallWithSyncAsync`): routing every case broke Playwright 1.62 when a full page load unloaded a routed socket. Keep the hub opt-in.
- 7.3's review deferred client reconnection items to 7.6 (`:1204`, `:1208`-`:1210`, `:1215`, `:1218`-`:1220`); do not fix them here unless 7.4's changes make one worse.
- A frame the server cannot serve closes `4503 restarting`; a demoted author's frame closes `role-changed`, a removed one `access-ended` (`AuthorityLost`, `MembershipLost`). Keep those.
- The final full run caught a browser class the filtered runs skipped (`TaskDetailTests`): include `*TaskDetailTests*` in the filtered Client runs, because the panel changes.
- Analysers split large files (S1200); expect partial classes for the dispatcher, the editor and the fake hub.

### Git intelligence

- `5dc3d21` (7.3 review): sign-out landing before a socket registers; join slot leak; outbox drain abort; early `arrived` held until the replica loads.
- `2c9a153` (7.3 dev): the channel, lease registry, dispatcher, client `SyncConnection`, third isolation surface.
- `d0e17a6`, `8cc24da`: 7.3 ATDD and story. `081f58e` (7.2 review): Board and List readers project out `Description`.

### Latest technical specifics

- No version changes. Blazor WebAssembly 10.0.11: `IJSInProcessRuntime` / `IJSInProcessObjectReference` give synchronous interop on the browser main thread. Event dispatch into .NET on WebAssembly runs on the main thread, so a slow `input` handler delays the next paint: that is what P-7 measures.
- Playwright 1.62.0: `page.RouteWebSocketAsync` (in use); latency is injected by the route handler awaiting before it forwards.

### Project Structure Notes

- **New:** `Yello.Contracts/Sync/TaskDeletedFrame.cs`; `Yello.Contracts/Tasks/TaskDescriptionStateResponse.cs`; `Yello.Application/Tasks/ITaskDeletions.cs` (or beside `DeleteTask`); `Yello.Infrastructure/Tasks/TaskDeletionPublisher.cs`; `TaskDescriptionOrigin` entity, configuration and migration; Host subscriber in `Yello.Host/Sync/`; `tests/Yello.Tests.Client/FakeSyncHub.cs`; budget test classes; Merge case bodies.
- **Changed:** `Yello.Merge` (`ITextReplica`, `ChangeAdmission`, `SequenceReplica`, `ChangeCodec`); `DescriptionReplica.cs`, `TaskDescriptionStore.cs`, `ITaskDescriptionLog.cs`; `TaskStore.cs`, `ProjectStore.cs`, `CommitHooks.cs`; `SyncLeaseRegistry.cs`, `SyncFrameDispatcher.*.cs`, `SyncLog.cs`, `SyncServices.cs`; `ActiveSpaceResolution.Deletion.cs`; `TaskDescriptionEndpoints.cs`, `TaskRoutes.cs`, `TaskDescriptionResponse.cs`, `SyncFrameTypes.cs`, `SyncFrameCatalogue.cs`; `DescriptionEditor.razor(.cs)`, `DescriptionSession.cs`, `TextDiff.cs`, `description-editor.js`, `SyncInbound.cs`, `ClientCopy*.resx`; `FakeYelloApi.Sync.cs`; isolation rows; `ARCHITECTURE-SPINE.md` (three notes), `TESTING-CONVENTIONS.md`, `deferred-work.md`.
- **Variance:** one EF migration (Q7). Stop and record if a second becomes necessary.

### References

- `_bmad-output/planning-artifacts/epics.md:116`, `:134-137`, `:156-157`, `:208`, `:241`, `:248`, `:276`, `:283`, `:316`, `:389`, `:401`, `:2325-2329`, `:2379-2381`, `:2530-2570` (story), `:2704-2708` (7.7's deletion surface)
- `_bmad-output/planning-artifacts/prds/prd-YelloBMAD-2026-08-15/prd.md:427-433` (FR-23), `:545-559` (§4.9, FR-31), `:697`, `:704-714` (NFR-3, NFR-4); `addendum.md:101-113`
- `_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md:132-181`, `:274`, `:325-330`, `:470`
- `_bmad-output/planning-artifacts/ux-designs/ux-YelloBMAD-2026-08-18/DESIGN.md:245-255`, `:508`, `:519`; `EXPERIENCE.md:208`, `:271`, `:332`, `:401`, `:513-516`
- `_bmad-output/specs/spec-yello/SPEC.md:122-124`, `:156-160`, `:207`
- `_bmad-output/planning-artifacts/implementation-readiness-report-2026-08-22.md:502`, `:510`, `:531`, `:542`, `:766`, `:1102-1108`
- `_bmad-output/planning-artifacts/sprint-change-proposal-2026-09-13.md`: nothing relevant (FR-1 amendment only)
- `_bmad-output/test-artifacts/test-design-qa.md:182`, `:202`, `:290-291`, `:352`, `:360`, `:372-373`; `test-design-architecture.md:229`, `:284`, `:295`; `test-design-progress.md:435`, `:459-460`, `:571`, `:590`, `:647-648`
- `tests/TESTING-CONVENTIONS.md:44-73`, `:192-195`, `:254-262`, `:392-411`, `:914-998`, `:1054-1057`
- `_bmad-output/implementation-artifacts/7-2-a-task-has-a-description-stored-as-an-append-only-log.md` (Q5, Q7, review findings), `7-3-the-sync-channel-that-carries-no-authority.md` (Completion Notes, Review Findings)
- `_bmad-output/implementation-artifacts/deferred-work.md:24`, `:587`, `:632`, `:729`, `:730`, `:1112`, `:1135`, `:1150`-`:1153`, `:1157`, `:1172`, `:1178`-`:1181`, `:1183`, `:1184`, `:1188`, `:1190`, `:1193`, `:1208`, `:1211`, `:1217`, `:1225`

### ATDD artifacts - red-phase scaffolds already in the tree

Checklist: `_bmad-output/test-artifacts/atdd-checklist-7-4-edit-a-description-at-the-same-time-as-someone-else.md` (stand-ins, seed constraints checked, findings, the gates the implementation turns red).

| File | Cases | ACs | Green today (active) |
|---|---|---|---|
| `tests/Yello.Tests.Merge/Conformance/StrictAdmissionConformanceTests.cs` (+ `MergeCases.StrictAdmission.cs`; stand-ins in `StrictAdmission.cs`) | 8 | AC5 | `Apply_still_holds_a_change_until_what_it_builds_on_arrives` |
| `tests/Yello.Tests.Merge/Properties/WithdrawStepHarnessTests.cs` | 1 | AC5 | - |
| `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.ConcurrentEditing.cs` | 9 methods (10 rows) | AC1, AC2, AC5, AC6, AC7, AC9 | both AC1 region cases; AC7 bulk move |
| `tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.ConcurrentEditing.cs` | 4 | AC5, AC8 | - |
| `tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.EditDeleteRace.cs` | 1 method (2 rows) | AC9 | - |
| `tests/Yello.Tests.Slices/Sync/DescriptionConvergenceTimingTests.cs` (+ `.Remote.cs`, Nightly, Explicit) | 2 | AC1 (NFR-4), AC3 (P-6 server half) | 10 editors within 2 s; the Explicit server half passed once (p95 53.5 ms) |
| `tests/Yello.Tests.Architecture/DesignFoundationGateTests.DescriptionMotion.cs` | 2 | AC3 | both (the motion gate and its in-memory plant) |
| `tests/Yello.Tests.Architecture/ConcurrentEditingContractGateTests.cs` | 2 | AC6, AC8 | - |
| `tests/Yello.Tests.Client/DescriptionEditorTests.ConcurrentEditing.cs` | 8 | AC1, AC3, AC4, AC5, AC6, AC7, AC10 | `A_remote_arrival_changes_the_value_in_place_with_no_class_toggled` |
| `tests/Yello.Tests.Client/DescriptionEditorBudgetTests.cs` (Nightly, Explicit) | 2 | AC3 (P-7, P-6 browser half), AC10 | - |

Supporting: `tests/Yello.Tests.Client/FakeSyncHub.cs` (the hub's surface; every routing or editing member throws "not built yet") and `tests/Yello.Tests.Client/FakeYelloApi.TaskDeleted.cs` (`SendTaskDeleted`, working now).

Activation order:
1. P-7 local 16 ms, `DescriptionEditorBudgetTests.A_local_keystroke_paints_within_one_frame_at_the_working_size`, against today's editor before anything changes: the riskiest assumption (R15; a miss after the render-granularity lever is a [LEE] stop).
2. Merge: the seven red `StrictAdmissionConformanceTests` cases, then `WithdrawStepHarnessTests`; delete `StrictAdmission.cs` once the port declares the members.
3. Server admission and relay: REST dependents, resent batch relayed to nobody, origin table schema, both origin-binding cases.
4. Deletion end: the `task-deleted` contract gate, the Task/Project theory, the queued-change and gone-Task races.
5. Client single page: the two AC4 cases, the 200,000-character paste, the deletion statement.
6. Viewer read and state route: the REST case, then the catalogue gate.
7. Races: the attribute-edit theory, then the Space-deletion edit.
8. Build `FakeSyncHub`, then the caret, two-page and M-10 cases, then P-6's browser half; run both P-6 halves once and record the figures.

Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected and the correction recorded in the Debug Log, not deleted.

## Dev Agent Record

### Agent Model Used

Claude Opus 5.5 (claude-opus-5-5), unattended bmad-dev-story phase.

### Debug Log References

- **T1, P-7 before anything changed** (`DescriptionEditorBudgetTests.A_local_keystroke_paints_within_one_frame_at_the_working_size`,
  today's editor, Debug client, local headless Chromium): keydown -> paint **p50 20.7 ms, p95 34.7 ms, max 75.6 ms** over 100
  keystrokes at 20,000 visible + 20,000 deleted characters, every frame held. A miss, so the R15 lever (render granularity) was
  part of T5.
- **Scaffolds corrected (why):**
  - `MergeCases.StrictAdmission.cs` / `StrictAdmissionConformanceTests.cs`: the reflection stand-ins (`StrictAdmission.cs`) were
    replaced by `ITextReplica.Admit`, `ChangeAdmission.MissingDependency` / `ImplausibleIdentity` and
    `ITextReplica.IdentityAllowance`, and the stand-in file deleted. The allowance convention the scaffolds assumed (advance =
    first new identity minus the highest held; allowance - 1 withdrawn characters admitted, allowance refused) is the port's.
  - `TaskEndpointTests.ConcurrentEditing.cs`: the `StateOf` stand-in replaced by `TaskDescriptionWire.StateOf`
    (`TaskRoutes.DescriptionStateOf`).
  - `ActiveSpaceEndpointTests.ConcurrentEditing.cs`: the `"task-deleted"` literal replaced by `SyncFrameTypes.TaskDeleted`.
    **`A_Task_edit_queued_behind_its_Spaces_deletion_answers_the_boundary_404` corrected:** it expected the racing edit itself
    to be recorded `CrossSpace`. With the store's fix (AC9 bullet 1: catch the concurrency failure, answer not found) the edit
    meets its *row* gone, answers the in-Space `404` unrecorded (byte-identical to the boundary's), and the pipeline never
    learns the Space went. The case now asserts that answer, no refusal recorded for it, and that the member's next request is
    the boundary `404` recorded `CrossSpace` with the same bytes. Recorded as decision D9 below.
  - `ConcurrentEditingContractGateTests.cs`: reflection stand-ins replaced by direct references.
  - `FakeYelloApi.TaskDeleted.cs`: the anonymous frame replaced by `TaskDeletedFrame`.
  - `FakeSyncHub.cs`: built behind the scaffold's surface (no member renamed).
  - `DescriptionEditorBudgetTests`: P-7 also records the same keystrokes into a plain textarea of the same text as the
    browser's own floor, printed beside the editor's figure (the assertion is unchanged).
- **Red confirmations.** The Merge cases' red reasons were confirmed by the ATDD phase (recorded in its checklist) and P-7's
  miss above was observed here. The other scaffolds were activated in the same edit as the code they cover, so their red step
  rests on the ATDD phase's skip reasons, not on a run made here; the one observed red was the Space-deletion race (the
  `CrossSpace` expectation, corrected above).
- **Existing gates amended in the same change** (as the ATDD checklist listed): `SyncChannelGateTests` (frame vocabulary and
  locked shape gain `task-deleted`), `RefusalBoundaryGateTests` (read answer is `{ Text }`, state answer `{ State, Version }`,
  the state route's capability, the Task routes list, the response vocabulary, the slices list), `SpaceIsolationSchemaTests`
  (the origin table carries three predicates), `TaskEndpointTests.The_read_answers_the_projection_and_a_state_that_rebuilds_it`
  (reads the state route), the description isolation rows (plain read reached by no frame; three state-route rows), and
  `DeleteTaskHandlerTests` (the slice records a deletion).
- **Runs made (all after a 0-warning build):** Merge whole 75 (74 passed, 1 Explicit not run); Architecture whole 619/619;
  Isolation whole 888/888 (`artifacts/test-runs/7-4-iter-isolation-1.log`); Slices, the new and affected methods 47 (two
  failures fixed: the schema list, the Space race expectation) and then the classes `ActiveSpaceEndpointTests`,
  `TaskEndpointTests`, `ProjectEndpointTests`, `DescriptionConvergenceTimingTests` 893 (889 passed, 4 Explicit not run,
  `artifacts/test-runs/7-4-iter-slices-2.log`); Client `DescriptionEditorTests` + `TaskDetailTests` 50/50 on the third run
  (`artifacts/test-runs/7-4-iter-client-3.log`; the first run caught the unpaired-surrogate read, the second two cases that
  rested on an animation frame, both fixed); the Nightly budget cases run explicitly (figures in Completion Notes). After
  Lee's Q2 decision the P-7 case was switched to a frame count and ran green.
- **The one full regression run** (no browser suite; per project, foreground, in order), combined in
  `artifacts/test-runs/7-4-edit-a-description-at-the-same-time-as-someone-else-develop.log`: Architecture 619/619;
  Merge 75 (74 passed, 1 Explicit); Revocation 44/44; Isolation 888/888; Slices 1549 (1537 passed, 0 failed, 12 skipped:
  two migration-bundle cases without `YELLO_MIGRATION_BUNDLE`, the known timing-oracle skip, nine Explicit tiered cases).
  One final run, no reruns.
- **Analyser budget (S1200) shaped three placements:** the origin binding and the author re-check live in
  `DescriptionAdmission` (the store was at its 30-type limit); the Task deletion is recorded by `DeleteTaskHandler`, not
  `TaskStore.DeleteAsync` (also at its limit), which is the same unit of work and the same post-commit delivery; the
  "row gone" save is `YelloDbContext.SaveUnlessGoneAsync`. The connection's deletion end uses a lock on its editing map and
  waits for the frame being served rather than a `SemaphoreSlim` (CA1001 and S1200 on `SyncConnection`).

### Completion Notes List

- Ultimate context engine analysis completed - comprehensive developer guide created.
- **HALTED FOR LEE (Q2): the local 16 ms budget (P-7) is missed as measured, after the R15 lever.** Figures (Debug client,
  local headless Chromium, 100 keystrokes at 20,000 visible + 20,000 deleted characters, every frame held, keydown -> first
  animation frame after the input handlers):

  | Run | Editor p50 / p95 | Plain textarea, same 20,000 characters, no product code, p50 / p95 | Empty textarea (the frame alone) p50 / p95 |
  |---|---|---|---|
  | Before 7.4 | 20.7 / 34.7 ms | - | - |
  | After 7.4, run 1 | 11.9 / 21.6 ms | 10.0 / 20.4 ms | - |
  | After 7.4, run 2 | 10.9 / 24.0 ms | 9.4 / 18.9 ms | 8.3 / 15.8 ms |
  | After 7.4, run 3 | 11.7 / 24.1 ms | 9.0 / 19.1 ms | 7.8 / 16.2 ms |

  The lever was applied: typing no longer re-renders the component or crosses into .NET; the field is the browser's, and the
  merge records a keystroke after the frame that paints it. The editor now sits 1-5 ms above a plain textarea of the same
  text, and the frame wait alone (keydown at a random point of a 16.7 ms frame) is already ~16 ms at p95, so no
  implementation can pass the assertion as written. Status stays `in-progress`; the assertion is not relaxed.
- **Lee's decision (2026-11-30) on Q2 / AC3 / P-7: option (a).** The local budget is asserted as a frame count: the typed
  character is painted in the first animation frame after its `keydown` (at p95), not in milliseconds. Based on the three
  measurements above: editor p95 21.6-24.1 ms, plain textarea of the same 20,000 characters p95 18.9-20.4 ms, empty textarea
  (the frame wait alone) p95 15.8-16.2 ms. The case now runs a frame loop beside the page and asserts frames-after-keydown
  <= 1 at p95; it still prints the milliseconds and both floors. Run after the change: **frame 1 at p95, max 1** (keydown ->
  paint p50 11.3 ms, p95 22.9 ms; plain textarea p95 19.4 ms; empty p95 15.9 ms). Dated additive notes added to
  `test-design-qa.md` (P-7 row), the spine's AD-11 note and `TESTING-CONVENTIONS.md`.
- **The remote budget (P-6) is met:** browser half (two pages on the hub, 25 ms each way, keystroke to receiver's paint)
  **p50 135.4 ms, p95 148.5 ms**, max 455.0 ms over 100; server half (`changes` sent to `arrived` received, loopback, warm)
  **p50 45.7 ms, p95 55.1 ms**, max 75.2 ms. Composed p95 **203.6 ms <= 300 ms**. NFR-4's ten editors converge within 2 s
  (`DescriptionConvergenceTimingTests`, passed).
- **Decisions taken (each reversible; cut any line to revert it):**
  - D1 (Q1 a): flush window 50 ms with one batch out, the next batch the moment the last is answered; blur, Esc and close send
    at once. Remote budget measured keystroke to paint.
  - D2 (Q2 a): budgets measured as the story states; P-7 additionally prints the plain-textarea and empty-textarea floors.
  - D3 (Q3 a): deletions are recorded through `ITaskDeletions` and told after commit by `TaskDeletionPublisher` on the commit
    hooks. The single deletion is recorded in `DeleteTaskHandler` (same unit of work), not in `TaskStore.DeleteAsync`, because
    `TaskStore` is at S1200's limit; `ProjectStore` reads the Project's Task ids under its Tasks lock and records each.
  - D4 (Q4 a): on `task-deleted` the region states `TaskDeletedWhileEditing` and keeps the replica's text (unsent included) as
    text; nothing is withdrawn or sent; the panel stays; the client leaves the lease locally.
  - D5 (Q5 a): `GET …/description` answers `{ text }`; `GET …/description/state` answers `{ state, version }` behind
    `EditTaskDescriptionCollaboratively`; `join` is catalogued to the state route.
  - D6 (Q6 a): `ITextReplica.Admit` with `MissingDependency` and `ImplausibleIdentity`; allowance `ITextReplica.IdentityAllowance`
    = 2^20, measured from the change's first new identity (an advance of exactly the allowance is admitted).
  - D7 (Q7 a): `TaskDescriptionOrigin (SpaceId, TaskId, Origin, AccountId)`, cascading from the Task and from the Account, so an
    erased Account's identities become unbound (bound again by their next writer, as a never-used one is).
  - D8 (Q8 a): in-process JS for value and selection; a keystroke is recorded after the frame that paints it (a 100 ms timer
    covers a page the browser is not painting); an unpaired surrogate is never read into .NET, and the field is put back.
  - D9 (Q10 a): the attribute writes save through `YelloDbContext.SaveUnlessGoneAsync` (row gone -> not found); 1205 is
    classified with 547. A Task edit racing its Space's deletion therefore meets its row gone and answers the in-Space `404`,
    unrecorded and byte-identical to the boundary's; the next request is the recorded `CrossSpace` (the scaffold was corrected
    to this).
  - D10 (Q9 a, Q11 a): tombstone collection and the editor half of `:1180` re-owned to 7.6; `:1184` re-owned to 7.6 (counted in
    `DescriptionSession.Diverged`); `:1190` accepted, its failure message now led by `DescriptionLogUnreadable` with the Task id
    alone, rather than a separate log line (the store has no logger and is at S1200's limit); `:1217` closed with its reason.

### File List

New:
- `Yello.Application/Tasks/ITaskDeletions.cs`
- `Yello.Application/Tasks/JoinTaskDescription/JoinTaskDescriptionHandler.cs`
- `Yello.Application/Tasks/ViewTaskDescriptionState/ViewTaskDescriptionStateHandler.cs`
- `Yello.Contracts/Sync/TaskDeletedFrame.cs`
- `Yello.Contracts/Tasks/TaskDescriptionStateResponse.cs`
- `Yello.Domain/Tasks/TaskDescriptionOrigin.cs`
- `Yello.Infrastructure/Persistence/Configurations/TaskDescriptionOriginConfiguration.cs`
- `Yello.Infrastructure/Persistence/DescriptionAdmission.cs`
- `Yello.Infrastructure/Persistence/Migrations/20261130003524_TaskDescriptionOrigin.cs`
- `Yello.Infrastructure/Persistence/Migrations/20261130003524_TaskDescriptionOrigin.Designer.cs`
- `Yello.Infrastructure/Tasks/TaskDeletionPublisher.cs`
- `tests/Yello.Tests.Slices/Spaces/ReferenceConflictTests.cs`

Modified:
- `Yello.Application/Tasks/DeleteTask/DeleteTaskHandler.cs`, `Yello.Application/Tasks/ViewTaskDescription/ViewTaskDescriptionHandler.cs`
- `Yello.Client/Components/DescriptionEditor.razor`, `DescriptionEditor.razor.cs`, `DescriptionSession.cs`, `TextDiff.cs`
- `Yello.Client/Localisation/ClientCopy.resx`, `Yello.Client/wwwroot/css/components.css`, `Yello.Client/wwwroot/js/description-editor.js`
- `Yello.Client/Sync/SyncConnection.cs`, `SyncEditorLink.cs`, `SyncFrames.cs`, `SyncInbound.cs`
- `Yello.Contracts/Sync/SyncFrameCatalogue.cs`, `SyncFrameTypes.cs`; `Yello.Contracts/Tasks/TaskDescriptionResponse.cs`, `TaskRoutes.cs`
- `Yello.Domain/Tasks/ITaskDescriptionLog.cs`
- `Yello.Host/Endpoints/TaskDescriptionEndpoints.cs`, `Yello.Host/Program.cs`
- `Yello.Host/Sync/SyncConnection.cs`, `SyncFrameDispatcher.Joining.cs`, `SyncFrameDispatcher.Writing.cs`, `SyncLeaseInvalidation.cs`,
  `SyncLeaseRegistry.cs`, `SyncLog.cs`, `SyncServices.cs`
- `Yello.Infrastructure/Persistence/CommitHooks.cs`, `Configurations/TaskModel.cs`, `DescriptionReplica.cs`,
  `MembershipActiveSpaceResolver.cs`, `Migrations/YelloDbContextModelSnapshot.cs`, `ProjectStore.cs`, `ReferenceConflict.cs`,
  `SchemaNames.cs`, `TaskDescriptionStore.cs`, `TaskStore.cs`, `YelloDbContext.cs`; `Yello.Infrastructure/TaskDescriptionServices.cs`
- `Yello.Merge/ChangeAdmission.cs`, `ITextReplica.cs`, `Sequence/SequenceReplica.cs`
- `tests/TESTING-CONVENTIONS.md`
- `tests/Yello.Tests.Architecture/ConcurrentEditingContractGateTests.cs`, `RefusalBoundaryGateTests.Move.cs`,
  `RefusalBoundaryGateTests.TaskDescription.cs`, `RefusalBoundaryGateTests.Tasks.cs`, `SyncChannelGateTests.cs`
- `tests/Yello.Tests.Client/DescriptionEditorBudgetTests.cs`, `DescriptionEditorTests.ConcurrentEditing.cs`, `FakeSyncHub.cs`,
  `FakeYelloApi.TaskDeleted.cs`, `FakeYelloApi.TaskDescription.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.TaskDescription.cs`
- `tests/Yello.Tests.Merge/Conformance/MergeCases.StrictAdmission.cs`, `StrictAdmissionConformanceTests.cs`,
  `Falsification/WholeFieldLastWriterWins.cs`, `Network.cs`, `Properties/InterleavingHarness.cs`, `Properties/SessionStep.cs`,
  `Properties/WithdrawStepHarnessTests.cs`
- `tests/Yello.Tests.Shared/TaskDescriptionWire.cs`
- `tests/Yello.Tests.Slices/Accounts/RegisterAccount/SpaceIsolationSchemaTests.cs`,
  `Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.ConcurrentEditing.cs`, `Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Sync.cs`,
  `Sync/SyncLeaseRegistryTests.cs`, `Tasks/DeleteTask/DeleteTaskHandlerTests.cs`, `Tasks/TaskDescriptionSliceWire.cs`,
  `Tasks/TaskEndpointTests.ConcurrentEditing.cs`, `Tasks/TaskEndpointTests.EditDeleteRace.cs`, `Tasks/TaskEndpointTests.TaskDescription.cs`
- `_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md` (AD-8, AD-11, AD-19 notes)
- `_bmad-output/test-artifacts/test-design-qa.md` (P-7 note)
- `_bmad-output/implementation-artifacts/deferred-work.md`, `sprint-status.yaml`, this story file

Deleted:
- `tests/Yello.Tests.Merge/Conformance/StrictAdmission.cs` (the ATDD stand-in)

## Change Log

- 2026-11-29: Story created (create-story). Dominant finding: the 300 ms remote budget is decided by the flush policy (7.2's 1 s oldest wait), so 7.4 re-tunes it and measures keystroke to paint. 11 open questions with recommendations, none [LEE] unless a budget is missed. 20 ledger entries decided (`:24`, `:632`, `:729`, `:730`, `:1150`-`:1153`, `:1157`, `:1172`, `:1178`-`:1181`, `:1183`, `:1184`, `:1188`, `:1190`, `:1193`, `:1217`, `:1225`). One EF migration expected (origin binding).
- 2026-11-30: Development (dev-story), halted for Lee on Q2. Built: strict admission and waiting-withdraw in the merge port
  with `WithdrawStep` in the harness; origin binding (`TaskDescriptionOrigin`, one migration); relay of appended changes only;
  the `task-deleted` end after commit; the text-only read and the state route; the races' `404`; the client's synchronous
  field, flush window, insert split, minimal withdrawal and deletion statement; `FakeSyncHub`; spine, conventions and ledger
  updates. P-6 met (203.6 ms composed p95); P-7 missed as measured (editor p95 21.6-24.1 ms against a frame-alone floor of
  15.8-16.2 ms), so the story stays `in-progress` and no full regression run was made.
- 2026-11-30: Lee decided Q2 (a): P-7 asserts the keystroke is painted in the first animation frame after its keydown (a frame
  count); green (frame 1 at p95, max 1). Dated notes in `test-design-qa.md`, the spine (AD-11) and `TESTING-CONVENTIONS.md`.
  One full regression run green; Status -> review.
