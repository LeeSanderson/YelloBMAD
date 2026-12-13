---
baseline_commit: 4ba029b3e4796d3b9239097dc354afc7d088bd6b
---

# Story 8.1: Read and write Projects and Tasks over the API

Status: done

Epic: 8 — Drive Yello from a script (the first of three stories)
Story key: `8-1-read-and-write-projects-and-tasks-over-the-api`

**Requirements owned.** `epics.md:394` (Story Coverage Index): **FR-35**, **AR-35**, **NFR-1**, **NFR-5**. Also:

- **SM-1**, "parity swept 8.1" (readiness `:544`; `prd.md:854`).
- **FR-16**: "A Viewer's write is refused at the API regardless of what the interface offered" (`prd.md:327-345`).
- **AD-4**: browser and API traverse one authorisation path (`ARCHITECTURE-SPINE.md:100-104`).
- **AD-6**: Token capability resolves at request time (`:118-124`).
- **AD-15**: the position key is readable, not writable (`:200`).
- **AD-20**: every refusal recorded and classified (`:237`).
- **Test design**:
  - **C-5**, P0, INT: Board position readable over the API and not writable (`test-design-qa.md:359`).
  - **C-6**, P0, INT: the parity audit, where nothing refused in the browser succeeds via the API (`test-design-qa.md:317`).
  - Surfaces as a parameter, not a duplicated file (`test-design-qa.md:559-568`).
  - R17 / T6, the case list held as data (`test-design-architecture.md:231`, `:313`).
- **UJ-7** (`prd.md:118-119`).

**What 8.1 is.** It is an **audit and proof story**, not a build. The epic says so (`epics.md:2753`, `:493-497`): AD-4 forbids a
slice branching on calling surface, so every endpoint has accrued to both surfaces in the epic that built its slice. 8.1 adds:

- the **Role-matrix parity sweep** (C-6), generated from the Host's route table and `RoleCapabilityMatrix`, not hand rows;
- a **gap report** over `IsolationCases.All`, so a case for one surface and not the other is a reported gap;
- the **named, closed list of deliberate narrowings**. The PRD says position is "the single place". The code has four
  Token-unreachable Space-scoped routes. See C1;
- the **enumeration gate**: no Token-reachable operation lists Spaces, Accounts or Memberships beyond the Token's Space;
- **position not writable**, proven on every Token-reachable Task body;
- **every API refusal carries a problem `type`**, including the one path that today has none, the unhandled `500`.

Production code changes only where an AC finds a defect. The expected ones are the `500` problem body (AC7) and the
position-member refusal (AC5).

**Not in scope:**

- Versioning, the snapshot contract test, deprecation (story 8.2). Do not reference `Asp.Versioning.Http` (it is pinned in
  `Directory.Packages.props:68-70` as "first referenced by story 8.2").
- Per-Token rate limiting, `Retry-After`, the idempotency ledger entries (story 8.3, eleven open entries, listed below and
  left alone).
- OpenAPI or Swagger documents. No package is referenced and none is needed (Q6).
- Any new route, unless Q4 is decided otherwise.
- Any client (Blazor) change. FR-35 has no UX surface. `EXPERIENCE.md` names API Tokens only on Account settings (`:55`,
  `:191`, `:274`), and those already exist.

## Story

As someone driving Yello from a script,
I want the API to do what the browser does under the same rules,
so that automation is a first-class surface rather than a side door.

## Acceptance Criteria

1. **A Token reads and writes Projects and Tasks in its Space, at the issuing Account's current Role** (FR-35 `prd.md:600`;
   FR-36 `:614`; AD-6).
   - On the `ApiToken` surface, each Project and Task operation answers as it does on `Session` for the same Account and Role:
     - list, create, rename and delete Projects;
     - create, read, edit (title, Status, due date, Labels) and delete Tasks;
     - assign a Task;
     - the Board, its column pages and the List View;
     - the cross-Project move, single and bulk;
     - the description read and the description change append.
   - "Current" is already proven by `A_Token_acts_with_the_current_Role_read_on_each_request`
     (`ActiveSpaceEndpointTests.Tokens.cs:318`) and the Token rows of `RevocationCases`. Cite them. Do not duplicate them.
   - The sweep (AC2) proves the per-Role half for every route.

2. **Every capability in the Role matrix is enforced identically on both surfaces** (FR-16, FR-35, AD-4; C-6).
   - Add a **parity sweep**. Its rows are generated, never listed by hand:
     - every Space-scoped route the real Host maps (read in process, as `HostRouteTable` does), crossed with
     - every Role (`Owner`, `Admin`, `Member`, `Viewer`), crossed with
     - the two HTTP surfaces.
   - For each route and Role, the `Session` and `ApiToken` answers must agree on status, problem `type` and body bytes. The
     `AccessRefusal` record must also agree (kind and capability, NFR-7, AD-20). A cell where they differ fails as a gap,
     unless the route is in the **narrowing list** (AC4). On a narrowing-list route, the Token's answer is the
     no-credential `401`, byte-identical to sending no credential.
   - The **expected** outcome per cell comes from `RoleCapabilityMatrix.Decide` (and `QualifiedAuthority` for the
     Qualified cells), never from a hand-written table:
     - a `No` cell is `403 insufficient-role` naming the route's capability, on both surfaces;
     - an allowed cell is anything **but** `403`, `401` or the boundary `404` (AD-3).
   - **Nothing is destroyed by the sweep.** An allowed cell targets an id that matches nothing in the Space (the in-Space
     not-found) or sends an empty JSON body (the route's own `400`). A route that would still mutate with no target id and
     no body is named in one list, with its reason, and its allowed cell cites the existing isolation or slice row that
     covers it. Examples are Space deletion (`.DestroysItsSpace()`) and leaving (`DELETE …/membership`). A route in that
     list that has no citation fails the sweep.
   - The sweep covers **every** earlier epic because it reads the route table. A new Space-scoped route gets parity cells
     without anyone writing a row.
   - Vacuity guards:
     - the sweep has at least as many routes as the Host maps under `/api/v1/spaces/{spaceId}` (minus the
       Session-only ones, which are asserted separately);
     - at least one `403` cell per Role below Owner;
     - at least one allowed cell per capability.

3. **The parity sweep reads the isolation case list, and a one-surface case is a reported gap** (AD-4; R17/T6; ledger
   `:432`).
   - A **gap report** over `IsolationCases.All`. Every non-pending row's `Session` and `ApiToken` expectations must be
     equal. The exceptions are rows on a narrowing-list route whose Token cell is `NoCredential`, and rows of the
     Token-specific vectors (`TokenOwnOtherSpace` and rows that test the Token itself: `ISO-WRITE-TOKEN`,
     `ISO-TOKEN-BOUND-ELSEWHERE`, `ISO-TIMING-TOKEN-ELSEWHERE`). Each exception is named by a rule, not by a hand list of
     ids.
   - Any other difference is a test failure that names the row and both expectations.
   - The report also runs against **synthetic rows**: a row whose Token cell differs, and one with no Token cell. Both
     must be caught. This is the oracle pattern of GATE-003 (`IsolationCaseListTests.cs:150-163`).
   - `SurfaceGaps` (GATE-001), GATE-002 and the 3.4 Token gate (`IsolationCaseListTests.cs:325-349`) stay. They prove
     every row states both surfaces. This AC proves the states agree.

4. **The deliberate narrowings are a closed, named list, and position is the only one on Projects and Tasks** (FR-35
   `prd.md:605`; C1).
   - One declaration (for example `ApiNarrowings` in `Yello.Tests.Shared`, or beside `NotIsolationRoutes`) names every
     Space-scoped route a Token cannot reach, each with its reason:
     - `POST …/tasks/{taskId}/move` — **Board ordering: the FR-35 narrowing**;
     - `POST …/api-tokens` — a Token never mints a Token (1.8 Q5);
     - `GET`/`CONNECT …/sync` — the live channel is a browser session's (7.3); a script edits a description through
       `POST …/description/changes`, which a Token reaches.
   - The Session-only Account routes (switcher, Space creation, Token list and revoke, Account deletion, Invitation
     acceptance) are **not** narrowings of the Space API. They are outside it by AD-24, and ARCH-602 already pins them
     (`RefusalBoundaryGateTests.Move.cs:76-113`).
   - The parity sweep (AC2) and the gap report (AC3) read this one list.
   - A gate asserts that the set of `SessionOnly`-marked Space-scoped endpoints in the real Host equals the list. Read it
     from the Host's own endpoint data source, because `MapSync` is internal and ARCH-602's reflected table does not see
     it. A new Session-only Space route then fails until it is named with a reason.
   - Of the list, **only the move touches Projects or Tasks**. That is the reading under which "the single place the API
     is deliberately narrower" holds (C1, Q1). Record it in an additive dated note under AD-4 in `ARCHITECTURE-SPINE.md`.

5. **A Task's position is readable and not writable over the API** (FR-35 `prd.md:605`; AD-15 `:200`; C-5).
   - **Readable:**
     - `TaskResponse.PositionKey` is served to a Token on every read that carries it: Task read, Board, column page, List
       View page;
     - read in Board order, a Token gets the same Task order as the Session for the same Space. That is "a consumer can
       reproduce what a User sees". Assert the order of ids per column, not only the presence of the field.
   - **Not writable:**
     - the move route answers a Token as no credential (`ISO-*-MOVE` rows' Token cells, already present). Cite them;
     - every Token-reachable route whose body names a Task refuses a position member rather than ignoring it, with
       `400 invalid-task-edit` (the type the move body already uses for `positionKey`, `TaskMoveBody.cs:19`). That is
       Task create, Task edit (`PATCH …/tasks/{taskId}`), and the single and bulk cross-Project moves. A position member
       is `positionKey` or `afterTaskId`, in any letter case (ledger `:1140`). No Task's `PositionKey` changes. Q2 decides
       whether this is in scope: it is the recommended reading.
   - **Server-assigned placement is not a write.** A Status change through the edit, a cross-Project move and the bulk
     move all append the Task to the end of its destination column. The caller cannot choose where. State this in the
     spine note (AC4) and in the parity remarks, so a reviewer does not read it as a writable position (Q3).

6. **No API operation enumerates Spaces, Accounts or Memberships beyond the Token's Space** (FR-35 `prd.md:604`; AD-24).
   - **Structural:** a Token authenticates only on a Space-scoped route without the Session-only marker
     (`ApiTokenAuthentication.AdmitsTokens`, `ApiTokenAuthenticationHandler.cs:110-112`), and on any other route it is the
     no-credential `401`. Assert this as a gate on the real Host's endpoint table: every endpoint that admits a Token
     carries `{spaceId}` as its first segment after `/api/v1`, and none carries an AD-24 Account-scoped marker.
   - **Behavioural:** for each Token-reachable route that returns a list (Projects, Board, columns, List View, Statuses,
     Labels, assignees, Memberships, Invitations, ownership offers), a Token bound to Space A, held by an Account that also
     owns Space B (`IsolationWorld.OwnerOfTwoAsync`), gets no id, name or address from Space B. The 3.4 `TokenOwnOtherSpace`
     rows already cover the cross-Space read per route. The new assertion is that no list *answered in A* contains a B
     identity. Reuse the I-13 disclosure check (`CaseRun`) if it already covers that. If so, cite it and do not
     duplicate it.
   - **In-Space reads are not enumeration beyond the Space.** An Owner or Admin Token can read the Space's Memberships
     with email addresses (`MembershipResponse.EmailAddress`) and pending Invitations with addresses, exactly as the
     browser's settings surface can (UX-DR14, AR-28). This is within the Token's Space. Record it as a decision (Q5).
     Do not narrow it silently.
   - Ledger `:419`: 8.1 adds no Token-reachable route outside `/spaces/{spaceId}`, so the Token scheme is **not** widened.
     Close the entry with that decision and with the gate above as its guard.

7. **Every refusal on the API carries a machine-readable reason** (NFR-5 `prd.md:716-720`, "no client parses prose"; AR-34).
   - A gate over the sweep (AC2) and the isolation suite's Token cells: every non-2xx answer on the `ApiToken` surface is
     `application/problem+json` with a `type` from `ProblemTypes`. This covers `401`, `403`, `404`, `400`, `409`, `422`,
     `429` (credential routes only, today) and `503`.
   - **The unhandled `500` has no body today.** There is no `UseExceptionHandler`, `AddProblemDetails` or
     `UseStatusCodePages` in `Yello.Host`. Add the framework's own exception handler (no new package; it is in
     `Microsoft.AspNetCore.App`). It answers `500` as problem+json with a new stable type, for example
     `urn:yello:problem:unexpected-failure` in `ProblemTypes`. Its body carries **no** exception message, stack, Space
     name, resource title or id (AD-3, I-13, I-17), and its `detail` is fixed prose. Q7 decides this; it is the
     recommended option.
   - A slice case forces an unhandled exception on a Space-scoped route on both surfaces, and asserts the problem body, its
     `type`, the absence of any secret or content, and that the Host's log still records the exception. Use an existing
     forced-failure seam (several slice tests already assert `>= 500` on forced failures). Do not add a test-only
     production switch.
   - Those existing `>= 500` assertions keep passing. Tighten each to the new type where it is a one-line change.
   - Status codes the API never produces stay unproduced. Record that in the remarks:
     - `405`: the fallback answers `404 not-available`, `ProjectEndpointTests.cs:582`;
     - `415`: a wrong content type is the field's own `400`.

8. **A Token request and a browser request traverse the identical pipeline and slice** (AD-4; ledger `:432`).
   - The three readers of `ApiTokenPrincipal` stay exactly three (`RefusalBoundaryGateTests.cs:534-548`):
     - the handler;
     - `SpaceRequestEstablishment`;
     - `AntiforgeryRequirement`.
   - `No_Application_type_references_claims_HTTP_or_the_Host` (`ApiTokenGateTests.cs:139`) stays.
   - Add the one missing half: **no endpoint handler, endpoint body reader or Host service downstream of resolution**
     reads the authentication scheme, `AuthenticationType`, the `Authorization` header or the Session cookie. It reads the
     IL as the principal-readers gate does. The allowed set is the authentication, establishment and anti-forgery
     types, plus the Session-only surfaces that must read the cookie (sign-out, sessions/current, the sync upgrade). It
     has a planted synthetic type as its oracle.
   - Cite both gates in the spine note under AD-4.

9. **Records.**
   - `ARCHITECTURE-SPINE.md`: one additive dated note (story 8.1) under AD-4. It covers:
     - the narrowing list and its reasons;
     - "position not writable" = refused on every body plus Session-only move, with server-assigned placement not a
       write;
     - the in-Space Membership-address read (Q5);
     - the gates that hold each claim.
   - `tests/TESTING-CONVENTIONS.md`: a section "API parity" covers:
     - the sweep's generation;
     - the non-destructive targets and the cited-mutation list;
     - the gap report's rules;
     - the narrowing list;
     - the problem-type gate.
   - `deferred-work.md`: update the carried-in entries (below), dated: CLOSED, RE-OWNED or ACCEPTED, with the test or
     the reason. New deferrals get owners: **8.2**, **8.3**, **epic-8-retrospective**, **sweep** or **Lee**.
   - Comments follow `CLAUDE.md`: they explain why, with no story, AC, requirement or ledger ids in code. Test traits carry
     requirement ids (`FR-35`, `FR-16`, `AD-4`, `C-5`, `C-6`, `NFR-1`, `NFR-5`, `NFR-7`).

## Tasks / Subtasks

- [x] **T1. Narrowing list** (AC4)
  - [x] Declare the list (route pattern + method + reason) once, in `Yello.Tests.Shared` so Isolation and Architecture
    can both read it.
  - [x] Gate: Session-only Space-scoped endpoints in the real Host (endpoint data source, includes `MapSync`) equal the
    list.
- [x] **T2. Parity sweep** (AC1, AC2, AC7)
  - [x] A world with one Space holding an Owner, Admin, Member and Viewer, joined through the product (invitations, as
    `ViewerOfAFreshHostAsync` in `IsolationCases.ViewerSpace.cs` does). Each has a Session and a Token for the Space.
  - [x] Generate `route × Role × surface` from the Host route table and `RoleCapabilityMatrix`. Use non-destructive
    targets (random in-Space ids, `{}` bodies). Keep a named cited-mutation list with citations.
  - [x] Compare the surfaces on status, `type`, body bytes and `AccessRefusal` (kind, capability). Check expectations
    against `Decide`.
  - [x] Problem-type gate on every non-2xx `ApiToken` answer.
  - [x] Vacuity guards.
- [x] **T3. Gap report over `IsolationCases.All`** (AC3)
  - [x] Rule-based exceptions, with a failure message naming the row. Add a synthetic-row oracle.
- [x] **T4. Position** (AC5)
  - [x] Token read order equals Session read order, per column, on the Board and the List View.
  - [x] Refuse position members, in any case, on the Task create, edit, project move and bulk move bodies, with
    `400 invalid-task-edit`. Assert no `PositionKey` changed. Slices cases on both surfaces in the existing `TaskEndpointTests`
    / `ProjectMoveSliceWire` partials. Add isolation rows only if GATE-002 asks for one: no new route means it will not.
  - [x] Close or re-own ledger `:1140` (case-sensitive member names) for the position members. The rest of that entry
    (duplicate members, `spaceId`) stays with sweep unless it is the same one-line change.
- [x] **T5. Enumeration** (AC6)
  - [x] Gate: every Token-admitting endpoint is under `/api/v1/spaces/{spaceId}` with no Account-scoped marker.
  - [x] Behavioural: lists answered to a Token in A carry no identity from the same Account's Space B. Cite I-13 and 3.4
    where they already hold.
- [x] **T6. `500` as a problem** (AC7)
  - [x] Built-in exception handler, new `ProblemTypes` entry, fixed `detail`, no content. Check `ProblemTypes`-catalogue
    gates and the Contracts tests that enumerate types.
  - [x] Forced-failure slice case on both surfaces. Tighten the existing `>= 500` assertions where trivial.
- [x] **T7. One-path gate** (AC8)
  - [x] An IL gate that no Host type downstream of resolution reads the scheme, header or cookie. Planted oracle.
- [x] **T8. Ledger entries** (table below). Each is closed, re-owned or accepted, dated.
- [x] **T9. Docs** (AC9)
- [x] **T10. Verify**
  - [x] `dotnet build Yello.slnx`: 0 warnings, 0 errors.
  - [x] Architecture whole. Isolation whole (the sweep lives there). Revocation filtered to the Token rows only if
    anything in the shared harness changed. Slices filtered to `*TaskEndpointTests*`, `*ActiveSpaceEndpointTests*`, the
    project-move and bulk-move classes, and the forced-failure classes touched.
  - [x] Then **one** full run without the browser suite (`-p:YelloSkipBrowserSuite=true`, `--max-parallel-test-modules 1`),
    in the background, logged to `artifacts/test-runs/8-1-read-and-write-projects-and-tasks-over-the-api-develop.log`.

### Review Findings

Code review 2026-12-13 (Blind Hunter, Edge Case Hunter, Acceptance Auditor; diff `6029cc8..bd934ac`). 44 raw findings,
31 after de-duplication: 6 patched, 18 deferred as low, 7 dismissed, no decisions.

- [x] [Review][Patch] A body Kestrel cannot read to its end (over its size limit, or cut short) now reached the new exception handler as `500 unexpected-failure` instead of Kestrel's `400`/`413`; every Host body reader now answers it as the route's own `400`, as `AntiforgeryRequirement` already did [Yello.Host/Endpoints/ProjectEndpoints.cs:211, TaskEditBody.cs, TaskProjectMoveBody.cs, TaskMoveBody.cs, TaskAssigneeEndpoints.cs, TaskDescriptionBody.cs:56, OwnershipOfferEndpoints.cs, ApiTokenEndpoints.cs; new tests/Yello.Tests.Slices/Tasks/UnreadableBodyTests.cs]
- [x] [Review][Patch] The parity sweep passed a cell where both surfaces crashed alike, because the unexpected-failure type is catalogued; a `5xx` now fails the cell [tests/Yello.Tests.Isolation/SurfaceParityTests.cs:239]
- [x] [Review][Patch] The parity sweep did not fail an allowed write that succeeded on a random id or `{}`, so a new route acting on its own world would pass unnamed; it now fails until named in `CitedMutations` [tests/Yello.Tests.Isolation/SurfaceParityTests.cs:239]
- [x] [Review][Patch] The unhandled-`500` case's secret probes could not catch a handler that echoed EF's exception message; the body is now pinned whole (members, title, detail) [tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.ApiParity.cs:216]
- [x] [Review][Patch] The surface-branch IL gate missed `Headers[HeaderNames.Authorization]` (a field load) and the raw `Cookie` header; both are caught, with three new oracle shapes [tests/Yello.Tests.Architecture/SurfaceBranchGateTests.cs:47, PlantedSurfaceReader.cs]
- [x] [Review][Patch] Comments the diff added or changed carried ids or ledger references: "MOV-14 (FR-35, C-5)", "GATE-001", "the sweep entries of the deferred ledger", "(open question 5 (a))" [TaskEndpointTests.Move.cs:703, IsolationCaseListTests.Parity.cs:16, SurfaceParityTests.cs:33, TaskEditBody.cs:19]
- [x] [Review][Defer] The 500 answer loses HSTS (`Response.Clear` wipes it), routing exceptions still escape bodiless, and the comment "outside everything that can throw" overstates [Yello.Host/Program.cs:353] — deferred, low severity
- [x] [Review][Defer] The assignee and description-change bodies still ignore a position member (the AC names four bodies; the spine's wording reads wider) [Yello.Host/Endpoints/TaskAssigneeEndpoints.cs:112] — deferred, low severity
- [x] [Review][Defer] Read members (`projectId`, `title`, ...) match exactly while forbidden members match in any case; create binds case-insensitively [Yello.Host/Endpoints/TaskProjectMoveBody.cs:93] — deferred, low severity
- [x] [Review][Defer] The sweep strips a `traceId` no body carries, and the 500 case's comment still says the bodies may differ by one [tests/Yello.Tests.Isolation/SurfaceParityTests.cs:56] — deferred, low severity
- [x] [Review][Defer] The rewritten Token Status-PATCH gate keeps a vacuous `Assert.NotEqual(chosen, key)` and checks only the Doing column after the refusal [tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.Move.cs:753] — deferred, low severity
- [x] [Review][Defer] The problem-type gate's vacuity guard needs only one non-2xx answer [tests/Yello.Tests.Isolation/SurfaceParityTests.cs:137] — deferred, low severity
- [x] [Review][Defer] A cited mutation's citation is checked by row id only; the leave cites one Viewer row for all four Roles [tests/Yello.Tests.Isolation/SurfaceParityTests.cs:224] — deferred, low severity
- [x] [Review][Defer] The IL gate exempts whole namespaces and classes (`Yello.Host.ApiTokens`, `AccountEndpoints`, `Program`) by prefix [tests/Yello.Tests.Architecture/SurfaceBranchGateTests.cs:34] — deferred, low severity
- [x] [Review][Defer] The gap report's "the-Token-itself" rule is keyed on the Token cell's shape, and no synthetic row proves the narrowing rule bites on a non-narrowing route [tests/Yello.Tests.Isolation/IsolationCaseListTests.Parity.cs:169] — deferred, low severity
- [x] [Review][Defer] The Token-admission gate checks the test's copy of the admission rule, not `ApiTokenAuthentication.AdmitsTokens`; the Account-route Token rows are the behavioural guard [tests/Yello.Tests.Isolation/HostRouteTable.cs] — deferred, low severity
- [x] [Review][Defer] The enumeration case's foreign list omits the other Space's Status ids and the Owner's own Membership there [tests/Yello.Tests.Isolation/SurfaceParityTests.cs:176] — deferred, low severity
- [x] [Review][Defer] Two sweep vacuity guards hold by construction (`routes.Count == cells.Count`; per-capability only for the Owner) [tests/Yello.Tests.Isolation/SurfaceParityTests.cs:328] — deferred, low severity
- [x] [Review][Defer] The problem-type gate covers the sweep, not the isolation rows' Token cells [tests/Yello.Tests.Isolation/SurfaceParityTests.cs:113] — deferred, low severity
- [x] [Review][Defer] The eight tightened `500` assertions check the type by substring [tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.SpaceDefaults.cs] — deferred, low severity
- [x] [Review][Defer] The Development exception path (handler inside the developer page) is untested and not recorded as untested [Yello.Host/Program.cs:353] — deferred, low severity
- [x] [Review][Defer] The 500 case counts the framework's generic log line, not the exception's type [tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.ApiParity.cs:226] — deferred, low severity
- [x] [Review][Defer] The problem-type theory lacks the `AR-34` trait [tests/Yello.Tests.Isolation/SurfaceParityTests.cs:112] — deferred, low severity
- [x] [Review][Defer] An `Idempotency-Key` request with a cut-short body still answers `500` from the fingerprint's body hash [Yello.Host/Spaces/IdempotentResponses.cs:75] — deferred, low severity

Dismissed (7): create's position refusal reusing `invalid-task-edit` (decided by Q2 (a)); ledger owners `epic 8` and `UX`
(valid owners for this cycle); `EnvelopeLoadTests`' ledger references (pre-existing sentence, one word added); the
conventions heading "added by story 8.1" (the document's own convention); analyzer-required `<param>` docs; "(AD-4)" in
an assertion message (not a comment); `Deserialize` throwing other than `JsonException` (not reachable for the contract).

The rewritten Token Status-PATCH gate matches Q2 (a): the Session-only Board move (`TaskMoveBody`) is untouched, and the
client sends `afterTaskId` only on that move.

## Ledger entries carried in (`deferred-work.md`, line numbers as of `d32ddff`)

**Owned by story 8.1.** Each must be closed or explicitly re-owned here.

| Ledger line | Severity | Entry | What 8.1 does |
|---|---|---|---|
| `:419` | low | "A future non-Space route that should accept Tokens must widen the Token scheme on purpose" (`ApiTokenAuthenticationHandler.AdmitsTokens`) | **Close** (AC6). 8.1 adds no Token route outside `/spaces/{spaceId}`. The scheme stays confined, guarded by the new Token-admission gate. If 8.2's versioning adds a non-Space API route, it reopens this. Note that in the closure. |
| `:432` | low | "The FR-35 parity sweep reads the isolation case list" | **Close** (AC3). The gap report reads `IsolationCases.All`. The sweep reads the route table and the narrowing list. |

**Not owned by 8.1, but naturally inside its scope.** Take each only as the AC named. Otherwise leave it untouched.

| Ledger line | Owner | Entry | 8.1's relation |
|---|---|---|---|
| `:1140` | sweep | Move body matches member names case-sensitively, so `"PositionKey"` is ignored rather than refused | **Take the position half** (AC5). Re-own or leave the remainder. |
| `:966` | sweep | Offer body reader catches only `JsonException`; member names case-sensitive (shared by `TaskEditBody`, `TaskMoveBody`, assignee) | Touch only if AC5's position refusal lands in the same reader. Otherwise leave it. |
| `:1141` | sweep | `TaskProjectMoveEndpoints` maps every unnamed outcome to the boundary `404` | Leave it, unless the sweep (AC2) shows a surface difference. It will not: both surfaces share the handler. |
| `:934`, `:943` | sweep | `Yello-Role` echoed on any `403`; not proven absent on `MembershipLost` `404` or bound `409` | The sweep compares bodies, not headers. **Leave**, but note in the sweep's remarks that headers are not compared, so this stays with sweep. |
| `:483` | Epic 1 retrospective | No case presents a Token while the database is unavailable | Optional. One `503` case on the Token surface would close it if the forced-failure seam (AC7) makes it a one-liner. Otherwise leave it. |
| `:868` | sweep | No case sends a Token's leave with an `Idempotency-Key` | Idempotency is 8.3's. **Leave.** |
| `:1146` | Epic 6 retrospective | The bulk move into an empty set answers `200` with the source `statusId` | An API response-contract oddity. **Leave.** It belongs to 8.2's snapshot, if anywhere. |
| `:667` | Lee | The List cursor carries a Label name in the query string | **Leave** (Lee's). |
| `:1205` | Lee | `GET …/description/state` serves every deleted character to editing Roles | **Leave** (Lee's). Parity holds: both surfaces get the same. |

**Owned by story 8.3** (rate limiting, idempotency: out of scope, do not touch): `:333`, `:368`, `:398`, `:404`, `:415`,
`:479`, `:488`, `:507` (+ note `:510`), `:701`, `:890`. **Owned by 8.2:** none.

## What already exists — do not rebuild it

| Concern | Where | What 8.1 does |
|---|---|---|
| Token authentication | `Yello.Host/ApiTokens/ApiTokenAuthenticationHandler.cs`: policy scheme `Yello.Credential` picks the bearer if present (:89-94); `AdmitsTokens` (:110-112); unknown, revoked or malformed gives `NoResult`, so no credential. `ApiTokenPrincipal` (three claims, no Role). | Unchanged. Gate it (AC6). |
| The one differing step | `Yello.Host/Spaces/SpaceRequestEstablishment.cs:27-36`: SpaceId from the route; AccountId from the Token row or the Session claim. A route Space other than the Token's bound Space is a recorded `CrossSpace` `404` (`ActiveSpaceResolution.cs:159-180`). | Unchanged. Cite it (AC8). |
| Anti-forgery | `AntiforgeryRequirement.cs:120-124`: a Token principal is exempt. | Unchanged. |
| Role matrix | `Yello.Domain/Memberships/Capability.cs` (15 capabilities), `RoleCapabilityMatrix.cs:36-53` (`Decide` :154; Qualified authority :90, :128). Endpoints declare `.RequiresCapability(...)` (`Yello.Host/Spaces/RequiredCapability.cs`). The check is in `ActiveSpaceResolution.Authority.cs:41`. | The sweep's oracle (AC2). |
| Problem types | `Yello.Contracts/ProblemTypes.cs` (URNs `urn:yello:problem:*`); `Yello.Host/Spaces/BoundaryProblems.cs` (401/403/404/409); `DatabaseAvailability` (503); `CredentialHashingRateLimit` (429). | Add one type for `500` (AC7). |
| Isolation suite | `tests/Yello.Tests.Isolation`: `IsolationCases*.cs` (about 226 rows, 19 partials, none pending), `IsolationCase` record (`IsolationCases.cs:2058`), surfaces `Session`/`ApiToken`/`Sync` (`Yello.Tests.Shared/IsolationSurface.cs`), `Http(onBoth, sync)` (:1015). Gates: GATE-001 to GATE-004 and the 3.4 Token gate (`IsolationCaseListTests.cs`). `HostRouteTable.cs` reads the real Host's routes in process. `CaseRun` applies I-13 and I-17. | Extend: sweep, gap report, narrowing list. Keep the row-as-data shape. |
| Isolation world | `IsolationWorld.cs` (`NewActorAsync`, `OwnerOfTwoAsync`, `OwnerElsewhereAsync`, `WireDatabase` helpers), `IsolationWorldFixture` (:307), `SqlServerEngine` assembly fixture. `ProductActor.SendAsync(surface, …)` (`Yello.Tests.Shared/ProductActor.cs:339-384`). | Reuse. |
| Viewer rows | `IsolationCases.ViewerSpace.cs`: a Viewer joined through the product, refused per write route on both surfaces (C-6 cited). | The sweep generalises it to every Role and route. Keep the rows; they also check "nothing changed". |
| Session-only gates | ARCH-601/602 (`RefusalBoundaryGateTests.Move.cs:44`, `:76-113`); principal readers (`RefusalBoundaryGateTests.cs:534-548`); `ApiTokenGateTests.cs`; AR-9 `{spaceId}` gate (:261); exactly-one-capability (:303). | Keep. Add the narrowing-list gate on the real Host (AC4). |
| Token slice tests | `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Tokens.cs` (`MigratedDatabaseFixture` partial): cross-Space refusal (:200), current Role (:318), every refused Token = no credential (:570), no Session-only surface (:647), bearer beats cookie (:758). Bearer helpers in `WireSession.cs:250-353`. | Cite (AC1). Add the forced-`500` case here or in the slice that owns the seam. |
| Position | `TaskResponse.PositionKey` (`Yello.Contracts/Tasks/TaskResponse.cs:23-29`), embedded in Board, column and List pages. Move is Session-only (`TaskMoveEndpoints.cs:34-37`); `TaskMoveBody` refuses `positionKey` (`:46-50`); `TaskProjectMoveBody.ForbiddenMembers` (`:29`), case-sensitive; `EditTaskRequest` has no position member and the edit reader ignores unknown members. | AC5 closes the silent-ignore paths. |
| Revocation Token rows | `RevocationCases.cs` (Token narrowing rows `REV-ROLE-CHANGED-BY-OWNER`, `REV-DEMOTED-TO-VIEWER-BY-OWNER`, `REV-OWNERSHIP-TRANSFERRED`, traits FR-36, NFR-2). | Cite (AC1). |
| NFR-5 latency | `EnvelopeLoadTests` (Weekly, P-1), `BoardScaleTimingTests`, `ListScaleTimingTests` (Nightly). Decision: NFR-5 is measured warm (`docs/operations.md` §7). | Q8. |

## Dev Notes

### Dominant finding: parity is already structural, so the audit is about agreement and naming, not coverage

Every isolation row already states what `Session`, `ApiToken` and `Sync` get. The gates fail any row missing a surface
(GATE-001) and any mapped route missing a row (GATE-002). No row is pending. So "a case existing for one surface and not
the other" cannot happen today **by construction**.

What is not proven:

1. **The two surfaces' states agree.** A row may legally say `Session: 200, ApiToken: NoCredential`. That is right for
   the move and wrong anywhere else, and nothing tells the two apart. AC3 and AC4 make the difference a named decision.
2. **The Role matrix is enforced per route on both surfaces.** Role refusals are hand rows (about 50 `RoleRefused` uses),
   mostly Viewer and a few Admin and Member. Nothing crosses **every** route with **every** Role. AC2 generates that
   cross-product from the matrix itself (C-6). It is the only way "every capability" is falsifiable.
3. **"The single place the API is narrower" is not literally true.** See C1.
4. **"Every refusal carries a machine-readable reason" has a hole: the unhandled `500`.** See AC7 and Q7.

### Contradictions found (recorded; resolve only as stated)

- **C1. "The single place the API is deliberately narrower" (`prd.md:605`, `epics.md:2785`) against four Token-unreachable
  Space-scoped routes.** Those routes are the move, Token issue, `/sync`, and (not Space-scoped) Invitation acceptance.
  Resolution (Q1 (a)): the PRD clause is scoped to FR-35's subject, Projects and Tasks. Of the four, only the move
  touches a Project or Task. Token issue and Invitation acceptance are credential and Membership acts that a Space-bound
  Token must never perform (1.8 Q5, 4.3 Q7). `/sync` is the browser's live channel, and its write
  (`POST …/description/changes`) is Token-reachable. Record this in the spine note. Do not change the PRD.
- **C2. FR-35's title says "Expose Spaces, Projects and Tasks"; the consequence says "Projects and Tasks"
  (`prd.md:598-600`).** A Token can read its own Space (`GET /api/v1/spaces/{spaceId}`, id, name, Role) and act on it
  at its Role: rename, delete, Statuses, Labels, Memberships, Invitations, ownership. That is consistent with "everything
  a person can do in the browser against a Space" (`prd.md:594`). It never reads another Space. No change.
- **C3. AC "every case in the isolation suite … executes against both surfaces"** against rows whose Token cell is
  `NoCredential`. A `NoCredential` cell **executes** (it sends the bearer and asserts the 401 bytes). It is not skipped.
  The AC holds, and AC3 adds the agreement check.
- **C4. NFR-5's latency clause is in 8.1's coverage row (`epics.md:394`)**, but NFR-8 moves verification to the
  NFR-evidence audit (`prd.md:880`), and 2.9 decided NFR-5 is measured warm (`docs/operations.md` §7). See Q8.

### Open questions

Each has a recommendation, which is the default. The dev phase decides each as a reversible, recorded decision in the
Completion Notes and the Change Log. None needs Lee before work starts. None requires a new NuGet package or project.

1. **Reading "the single place the API is narrower"** (C1, AC4).
   - **(a) Recommended:** scope it to Projects and Tasks. Name the full list of Token-unreachable Space routes with
     reasons, and gate it.
   - (b) Make Token issue and `/sync` Token-reachable to make the sentence literally true. Cost: a Token minting Tokens
     defeats AD-6's bound-at-issue story. A Token on `/sync` needs a new lease credential path. Both reverse earlier
     decisions by Lee (1.8 Q5, 7.3).
2. **Refuse a position member on Token-reachable Task bodies** (AC5, ledger `:1140`).
   - **(a) Recommended:** refuse `positionKey` and `afterTaskId`, in any letter case, with `400 invalid-task-edit` on
     Task create, edit, single and bulk project move. Applies on both surfaces (no branching). The client never sends
     these members on those routes; verify by grep before changing.
   - (b) Leave them ignored, and prove only that `PositionKey` does not change. Cost: a script that sends a position
     believes it wrote it. "Not writable" becomes silent rather than stated, against NFR-5's "no client parses prose".
   - Note: (a) narrows accepted input. That is allowed now, because 8.2's snapshot does not yet exist. After 8.2 it would be a
     breaking change. Do it here.
3. **Server-assigned placement as a side effect** (AC5).
   - **(a) Recommended:** not a position write. The caller cannot choose the position, and placement is always "append
     to the destination column". State it in the spine note.
   - (b) Make Status changes and project moves Session-only too. Cost: removes core Task editing from the API, against
     FR-35's "read and write Tasks".
4. **No single-Project read** (`GET …/projects/{projectId}` does not exist; only list, create, rename, delete).
   - **(a) Recommended:** no new route. The list (`ProjectResponse` with `TaskCount`) reads every Project. The browser has
     no single-Project read either, so parity holds. A new route would need isolation rows, a Token gate row and 8.2's
     snapshot.
   - (b) Add it. Cost: scope beyond the AC.
5. **In-Space Membership and Invitation addresses to an Owner or Admin Token** (AC6).
   - **(a) Recommended:** keep. It is inside the Token's Space, the same as the browser's settings surface (UX-DR14,
     AR-28's "Owners and Admins of a Space the Account is a Member of"). Record it in the spine note as within "the
     Token's Space".
   - (b) Strip `EmailAddress` for Token callers. Cost: a slice branching on calling surface, which AD-4 forbids. A
     separate contract per surface defeats parity.
6. **OpenAPI document or package** (none exists; `Directory.Packages.props` has none).
   - **(a) Recommended:** none in 8.1. FR-35 requires behaviour, not a document. 8.2's snapshot contract is the published
     shape. A new package (for example `Microsoft.AspNetCore.OpenApi`) needs Lee's approval: record the option for the
     epic-8 retrospective or 8.2.
   - (b) Add `Microsoft.AspNetCore.OpenApi`. Cost: a new NuGet package (needs Lee), a `PackageVersionPinTests` change,
     and no AC requires it.
7. **The unhandled `500`** (AC7).
   - **(a) Recommended:** the framework's built-in exception handler (`AddProblemDetails` + `UseExceptionHandler`, both in
     the shared framework, no package). It gives one new `ProblemTypes` entry and a fixed, content-free body. It is
     placed before the route group so it covers every route.
   - (b) Accept that a `500` is not a refusal, and leave it bodiless. Cost: a script must branch on a status without a
     `type`, which is exactly what NFR-5 forbids. The two readings of "refusal" are arguable; (a) removes the argument.
   - (c) Also catch inside the pipeline filters. Cost: duplicates the handler.
8. **NFR-5 latency on the Token surface** (C4).
   - **(a) Recommended:** add a Token-surface read class and write class to the Weekly `EnvelopeLoadTests` mix (no new
     class, no PR-tier cost). The only extra work on the Token path is one indexed hash lookup in place of cookie
     decryption. Do not add a PR-tier timing test. If the envelope's shape makes this more than a small change, take
     (b) and record it.
   - (b) No new measurement. Cite AD-4 (identical pipeline after establishment) and the existing envelope. Re-own
     Token-path latency to the NFR-evidence audit.
9. **Where the sweep and the gap report live.**
   - **(a) Recommended:** the gap report is a pure test over `IsolationCases.All` in `IsolationCaseListTests` (no
     database). The sweep is one new class in `Yello.Tests.Isolation` with `IClassFixture<IsolationWorldFixture>`. That is
     one more database and Host on the process's one engine, **not** a new container
     (`ContainerTopologyGateTests` budget unchanged).
   - (b) Generate sweep rows into `IsolationCases.All`. Cost: GATE-002 and GATE-004 then count generated rows, and
     generated rows need the hand-row machinery (anchors, `Then` checks) for no gain.
10. **What the sweep compares on an allowed cell.**
    - **(a) Recommended:** status, `type` and body bytes for both surfaces with the same non-destructive request. A
      not-found and a `400` are deterministic, so the bytes agree. The `traceId`, if present, is excluded by a named rule.
      Headers are not compared (ledger `:934` stays with sweep).
    - (b) Status only. Cost: hides a differing `type`.

### Architecture compliance (must)

- **AD-4:** no slice, handler or body reader branches on calling surface. AC5's refusal and AC7's handler apply to both
  surfaces identically.
- **AD-3 / AR-10:** the boundary `404` stays byte-identical for a non-member and a Token bound elsewhere. The new `500`
  body discloses nothing.
- **AD-6:** no Role in a Token claim. No cache: `AuthorisationStateGateTests` (7.8) must stay green.
- **AD-20 / NFR-7:** the sweep's refusal cells assert one `AccessRefusal` per refusal on both surfaces, same kind and
  capability.
- **AD-24:** no new Account-scoped surface. The Token never reaches one.
- **AR-34:** problem+json with a stable `type`. Logs carry no Token, password, cookie or content. Every new case keeps
  the I-17 log-slice check (`CaseRun`).
- **No new NuGet package, project, route, frame or migration.** If one becomes necessary, stop and record it as a
  decision for Lee.

### Traps

- **T1. The sweep must not destroy its own world.** Allowed Owner cells on Space deletion, leave and ownership answers
  would mutate even with an empty body. Name them in the cited-mutation list. Never let the sweep reach them with a
  valid target.
- **T2. Qualified capabilities** (`ChangeMembershipRole`, `RemoveMembership` for Admin). The pipeline admits the Admin,
  and the target rule decides in the store. A random Membership id is the in-Space `404` on both surfaces. Do not try to
  encode target rules in the sweep. `QualifiedAuthority.Permits` is the pipeline's half.
- **T3. `NoCredential` re-sends without the row's body** (`Expectation.cs:143-151`). Fine for the 401 bytes, but do not
  copy it into the sweep for allowed cells.
- **T4. `NotAvailableFloor`** holds every Space-scoped `404` at 50 ms. About 70 routes × 4 Roles × 2 surfaces is roughly
  560 requests, about half on the floor, so the sweep takes tens of seconds. Do not lower the floor. Parallelise only within the
  class's one Host if needed.
- **T5. Development environment exception page.** `WebApplication` adds the developer exception page automatically in
  `Development`. Tests run the Host as `Production` (`HostProcess.cs:239`), but `./run.ps1` runs Development. Make the
  handler's body the same in both, or test Production only and record that Development may show more. Never let an
  exception message reach a Token caller in Production.
- **T6. An exception after the response started** cannot be rewritten. The handler covers the normal case. Do not chase
  streamed responses.
- **T7. Case-insensitive member matching** must not refuse a legitimate member that merely contains "position"
  (`StatusResponse.Position` is a Status field on Status routes, not a Task body). Match whole member names only.
- **T8. `--no-build` runs stale binaries.** Rebuild after every change. A leftover `Yello.Host.exe` locks the build
  (`Get-Process Yello.Host`).
- **T9. Plants** (the AC3 synthetic rows, the AC8 IL oracle, any one-off plant) are restored from saved content in a
  `finally`, never with `git checkout`, `git restore` or `git reset`.
- **T10. Pending rows fail at `review`.** Leave no isolation row pending.

### Testing requirements

| Case group | Suite | Level | Priority | Requirement traits |
|---|---|---|---|---|
| Parity sweep: route × Role × surface, matrix-derived expectations, `AccessRefusal` agreement | Isolation | INT | P0 | FR-35, FR-16, AD-4, C-6, NFR-1, NFR-7 |
| Gap report over `IsolationCases.All`, with synthetic-row oracle | Isolation (no DB) | UNIT | P0 | FR-35, AD-4, SM-1 |
| Narrowing list equals Session-only Space routes on the real Host | Isolation (in-process route table) or Architecture | ARCH | P0 | FR-35, AD-4 |
| Token-admitting endpoints all under `/spaces/{spaceId}`, no Account-scoped marker | Architecture / Isolation | ARCH | P0 | FR-35, AD-24 |
| Lists answered in A carry no identity of the same Account's B | Isolation | INT | P0 | FR-35, NFR-1 |
| Position readable; Token order equals Session order | Slices | INT | P0 | FR-35, C-5, AD-15 |
| Position members refused on every Task body, both surfaces | Slices | INT | P0 | FR-35, C-5 |
| Every non-2xx Token answer is problem+json with a catalogued `type` | Isolation (sweep) | INT | P0 | NFR-5, AR-34 |
| Unhandled exception is a content-free `500` problem, both surfaces | Slices | INT | P1 | NFR-5, AR-34, I-13, I-17 |
| No Host type downstream of resolution reads scheme, header or cookie (planted oracle) | Architecture | ARCH | P0 | AD-4 |

- **The suite is slow.** Slices takes about 23 min, and a full run with the browser suite about 45 min. Any new
  container-backed test class **must reuse the existing fixtures**:
  - `IsolationWorldFixture` (one more instance is one more database and Host on the process's one engine);
  - `MigratedDatabaseFixture` / `HostPool` for slice cases, as partials of existing classes;
  - `SqlServerEngine` as the assembly fixture.

  Add no `SqlServerContainerFixture` and no new engine (`ContainerTopologyGateTests`).
- **ATDD:** build, then confirm the new scaffolds are discovered with a filtered run or `--list-tests`. No full run.
- **Develop:** affected classes while iterating; Architecture and Isolation whole; then one full run without the browser
  suite, in the background.
- **Review:** one final full run including the browser suite.
- Never run two `dotnet test` processes at once. Always pass `--max-parallel-test-modules 1` to a full run.

### Previous story intelligence (7.8)

- 7.8 is a proof story of the same shape: **measure and gate; change production only when a gate finds a defect, and
  never loosen the assertion.** Follow that.
- 7.8 added `AuthorisationStateGateTests` (no mutable static or singleton state on the authorisation path), reading IL
  with a planted oracle. AC8's gate follows the same pattern, so reuse its IL-reading helpers.
- 7.8's review found that a gate skipping a member shape (auto-property backing fields) let a plant through. Every new
  gate here needs an oracle that exercises **each** shape it claims to catch.
- 7.8's review also found an oracle that could pass vacuously. Each vacuity guard in AC2 and AC3 must be able to fail.
- 7.8 kept I-17 on every row. Keep it on the sweep.
- Plants that were never run were found at review in 7.7. Run every plant this story names and record its log.
- Analyzers (S3776, S1541, S109, S8949) refused large plants in 7.7. Keep plants and generated-row builders small.

### Git intelligence

- `165839d`, `b4df01f` (7.8): `AuthorisationStateGateTests`, the HTTP/2 extended-`CONNECT` anti-forgery exemption
  narrowed to the sync endpoint (`AntiforgeryRequirement.cs:131`). The narrowing list must name `CONNECT …/sync` too.
- `d32ddff`: epic 7 closed. The ledger's epic-7 entries were re-owned to the retrospective. Leave them alone.

### Latest technical specifics

- No version changes: .NET 10.0.11, xunit.v3 4.0.0, TngTech.ArchUnitNET 0.13.3.
- ASP.NET Core 10: `builder.Services.AddProblemDetails()` plus `app.UseExceptionHandler()` (no arguments) writes an
  RFC 9457 body through `IProblemDetailsService` for unhandled exceptions. Customise `type`, `title` and `detail` with
  `AddProblemDetails(o => o.CustomizeProblemDetails = ctx => …)` or an `IExceptionHandler`. Never put
  `ctx.Exception.Message` in the body. `UseExceptionHandler` must come before routing, and before the route group's
  filters, to cover them. In .NET 8 and later, `ExceptionHandlerOptions.StatusCodeSelector` and
  `SuppressDiagnosticsCallback` exist. The exception is still logged by the diagnostics middleware unless suppressed.
  Keep the log line, because I-17 already forbids content in it.
- `AddProblemDetails` also makes `UseStatusCodePages` and the developer page emit problem bodies if they are added. Add
  neither.
- No OpenAPI package is used (Q6).

### Project Structure Notes

- **New (expected):**
  - `tests/Yello.Tests.Isolation/SurfaceParityTests.cs` (AC2, plus the problem-type gate);
  - `tests/Yello.Tests.Shared/ApiNarrowings.cs` (AC4: one declared list);
  - an Architecture gate file for AC8 (for example `tests/Yello.Tests.Architecture/SurfaceBranchGateTests.cs`).
- **Changed:**
  - `tests/Yello.Tests.Isolation/IsolationCaseListTests.cs` (gap report, narrowing-list gate, Token-admission gate);
  - `Yello.Host/Program.cs` (exception handler and problem details);
  - `Yello.Contracts/ProblemTypes.cs` (one new type);
  - the Task body readers (`Yello.Host/Endpoints/TaskProjectMoveBody.cs`, the edit and create readers in
    `TaskEndpoints.cs` or their body type) for AC5;
  - Slices partials (`TaskEndpointTests.*`, `ActiveSpaceEndpointTests.Tokens.cs`, the project-move wire);
  - `tests/TESTING-CONVENTIONS.md`, `ARCHITECTURE-SPINE.md`, `deferred-work.md`.
- Ring rule (`AllowedReferenceEdges.cs`): `Yello.Tests.Shared` already references `Yello.Contracts`. The narrowing list
  names routes by `Yello.Contracts` pattern constants, never literals (conventions `:794-796`).

### References

- `_bmad-output/planning-artifacts/epics.md:328`, `:394`, `:489-497`, `:2751-2794`
- `_bmad-output/planning-artifacts/prds/prd-YelloBMAD-2026-08-15/prd.md:118-119`, `:315-345`, `:592-614`, `:716-720`,
  `:854`, `:864`, `:880`
- `_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md:75`, `:92-97`,
  `:100-104`, `:118-124`, `:200`, `:237`, `:262-271`, `:342`, `:486`
- `_bmad-output/planning-artifacts/ux-designs/ux-YelloBMAD-2026-08-18/EXPERIENCE.md:55`, `:87`, `:191`, `:274`
- `_bmad-output/planning-artifacts/implementation-readiness-report-2026-08-22.md:279-284`, `:514`, `:542`, `:544`
- `_bmad-output/test-artifacts/test-design-qa.md:317`, `:359`, `:555-568`
- `_bmad-output/test-artifacts/test-design-architecture.md:231`, `:279`, `:313`
- `_bmad-output/specs/spec-yello/SPEC.md:214`
- `tests/TESTING-CONVENTIONS.md:792-914` (isolation and revocation suites)
- `docs/operations.md` §7 (NFR-5 measured warm)
- `_bmad-output/implementation-artifacts/deferred-work.md:419`, `:432`, `:1140` and the table above

### ATDD artifacts - red-phase scaffolds already in the tree

- **Checklist:** `_bmad-output/test-artifacts/atdd-checklist-8-1-read-and-write-projects-and-tasks-over-the-api.md`. It
  lists every placeholder, the open-question dependencies and the run-time estimate.
- **Scaffolds:**

  | File | Cases | ACs | Today |
  |---|---|---|---|
  | `tests/Yello.Tests.Isolation/SurfaceParityTests.cs` | 9 once active: the sweep theory (4 Roles), the problem-type theory (4 Roles), the enumeration fact | AC1, AC2, AC6, AC7 | skipped |
  | `tests/Yello.Tests.Isolation/IsolationCaseListTests.Parity.cs` | 11: the gap report, its 7-row oracle, the narrowing gate, only-the-move, the Token-admission gate | AC3, AC4, AC6 | **green**: standing regression gates |
  | `tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.ApiParity.cs` | 10: read order (1), the position refusal theory (8), the unhandled `500` (1) | AC5, AC7 | read order **green** (standing gate); the other two skipped |
  | `tests/Yello.Tests.Architecture/SurfaceBranchGateTests.cs` (+ `PlantedSurfaceReader.cs`) | 2: the gate and its planted oracle | AC8 | **green**: standing regression gates |

  Supporting test code: `tests/Yello.Tests.Shared/ApiNarrowings.cs` (the T1 list), `HostRouteTable.ReadEndpointsAsync`,
  `IsolationCases.ParityWorldAsync`, `WireDatabase.RefusalsAsync`.
- **Activation order** (riskiest assumption first):
  1. the sweep theory in `SurfaceParityTests` (non-destructive targets and the cited-mutation list);
  2. the problem-type theory in `SurfaceParityTests`;
  3. the position refusal theory in `TaskEndpointTests.ApiParity.cs` (Q2);
  4. the unhandled-`500` case in `TaskEndpointTests.ApiParity.cs` (Q7). Then tighten the `>= 500` assertions that the
     checklist lists;
  5. the enumeration case in `SurfaceParityTests`, after it seeds an Invitation and an offer in the other Space.
- Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected
  and the correction recorded in the Debug Log, not deleted.

## Dev Agent Record

### Agent Model Used

Claude Opus 5.5 (claude-opus-5-5), bmad-dev-story, unattended.

### Debug Log References

Scaffold activations, in the story's order. Each plant was restored from saved content in a `finally`.

1. **Sweep theory** (`SurfaceParityTests`). Activated as written; green on the first run (4/4, about 1 min). No route
   acted on `{}` or a random id, so `CitedMutations` stays at its two entries. A diagnostic dump of every cell (removed)
   confirmed 54 swept routes: Owner 52 cells sent (Space deletion and leave not sent, cited), Admin 53 with 6 `403`,
   Member 53 with 25, Viewer 53 with 37; every allowed cell answered `200`/`204`, the in-Space `404` or the route's own
   `400`. Plant: the narrowing rule disabled (`ApiNarrowings.Names` replaced by `false`): all 4 Roles red, naming
   `POST …/api-tokens` and `POST …/tasks/{taskId}/move` (Session `400` / ApiToken `401`). No correction.
2. **Problem-type theory.** Activated as written; green (4/4, about 1 min). No correction.
3. **Position refusal theory** (`TaskEndpointTests.ApiParity`). Client grep first: the client sends `afterTaskId`
   only on the Session-only move (`MoveChoice.ToRequest`), and `positionKey` on no body. Implemented, then plant: the
   member comparison made never to match: 8/8 red (create `201`, edit `200`, project move `200`, bulk move `200`);
   restored: 8/8 green. No correction. The first create change pushed `TaskEndpoints` past S1200's 30 dependencies, so
   the create body reader moved to `TaskCreateBody`.
4. **Unhandled-`500` case.** Plant: `UseExceptionHandler` removed: red at the content-type assertion (a bodiless
   `500`). With the handler: red at the log count (0 of 2). **Scaffold corrected:** the `AFTER UPDATE` trigger makes
   EF's `OUTPUT`-clause `UPDATE` fail with "target table cannot have enabled triggers" before the trigger's own `THROW`
   runs, so "Forced failure after the Task row write." never reaches the log. The case now counts the framework's
   "An unhandled exception has occurred while executing the request." line (2, one per surface). The body and the
   no-secret assertions were already green and are unchanged. The `UnexpectedFailureType` stand-in was replaced by
   `ProblemTypes.UnexpectedFailure`. Then the eight listed `>= 500` assertions were tightened to `== 500` and the
   type, and pass (8/8). `DeleteSpace.cs:309` asserts a status dictionary only, so it was left; `ProbeTests.cs:90`
   answers a dead database and was left.
5. **Enumeration case.** **Scaffold corrected (placeholder 4 and the anchor):** the world is now
   `IsolationCases.EnumerationWorldAsync`, which seeds a pending Invitation and an offer to a joined Member in **both**
   Spaces; the foreign list gains the second Space's Invitation address and id, Member address, name and Membership id
   and offer id; the per-list anchor accepts `204` (the declined and mine offer reads answer `204` for the Owner); and a
   new anchor requires every first-Space identity to appear in what was read. The I-17 log check was added. Green.
   Plant: the first Space's identities used as the foreign list: red (`DoesNotContain` found them).

6. **Regression from Q2 (a), intended.** `TaskEndpointTests` filtered run: 329 passed, 1 failed, 1 skipped. The failure
   was 2.6's standing gate MOV-14, `A_Token_Status_PATCH_carrying_a_position_key_appends_and_ignores_the_key`, which
   pinned the silent ignore that Q2 (a) replaces. Rewritten as
   `A_Token_Status_PATCH_carrying_a_position_key_is_refused_and_without_it_appends`: the keyed `PATCH` is
   `400 invalid-task-edit` and the Doing column is unchanged; the same `PATCH` without the key still appends to the end
   (the placement half of the original gate kept). Green.

Other: the vacuity guard "at least as many routes as the Host maps" is structural here, because the sweep's routes are
the Host's Space-scoped routes (`routes.Count == cells.Count` and the Project list route present).

### Completion Notes List

**Decisions** (each reversible; cut a line to reverse it):

- Q1 (a): "the single place the API is narrower" is scoped to Projects and Tasks; the four Token-unreachable Space
  routes are named with reasons in `ApiNarrowings` and gated. Reason: Token issue and `/sync` stay Session-only by Lee's
  earlier decisions (1.8 Q5, 7.3).
- Q2 (a): `positionKey` and `afterTaskId`, in any letter case, are refused `400 invalid-task-edit` on Task create, edit
  and the single and bulk project move, on both surfaces. Reason: a script that sends a position must learn it was not
  written; narrowing input is cheap before 8.2's snapshot exists. Create uses the same type, with its own title.
- Q3 (a): server-assigned placement (append to the destination column) is not a position write. Recorded in the spine
  note and the slice's remarks.
- Q4 (a): no single-Project read route. The list reads every Project and the browser has none either.
- Q5 (a): an Owner or Admin Token keeps reading in-Space Membership and Invitation addresses. Reason: within the Token's
  Space and identical to the browser; stripping them would branch on surface (AD-4).
- Q6 (a): no OpenAPI package. Re-owned to epic 8 in the ledger.
- Q7 (a), adjusted: the framework's own `UseExceptionHandler` with a fixed `ExceptionHandler` delegate
  (`UnexpectedFailure`), and **no `AddProblemDetails`**. Reason: registering the problem-details service routes every
  `Results.Problem` through it and adds a per-request `traceId` to every refusal, breaking the byte-identical refusals.
  New type `urn:yello:problem:unexpected-failure`; the exception is still logged. Placed before every other middleware
  after the forwarded headers, and inside the Development exception page, so Development answers the same body.
- Q8 (a): one Token write class (`edit-token`) added to the Weekly `EnvelopeLoadTests` beside the existing `board-token`
  read. Not run here (Weekly, Explicit); ledger entry for its first figures.
- Q9 (a): gap report in `IsolationCaseListTests`, sweep in `SurfaceParityTests` on `IsolationWorldFixture`.
- Q10 (a): status, `type`, body with `traceId` removed, and refusal rows; headers not compared.

**What was implemented:** the position refusal (`TaskPositionMembers`, `TaskCreateBody`, the edit and project-move
readers), the unhandled-`500` problem (`UnexpectedFailure`, `ProblemTypes.UnexpectedFailure`, `Program.cs`), every
red scaffold activated, the enumeration world, the Token write class in the envelope, the spine note under AD-4, the
"API parity" section of `TESTING-CONVENTIONS.md`, and the ledger.

**AC1 "current Role"** is cited, not duplicated: `ActiveSpaceEndpointTests.A_Token_acts_with_the_current_Role_read_on_each_request`
and the Token rows of `RevocationCases` (`REV-ROLE-CHANGED-BY-OWNER`, `REV-DEMOTED-TO-VIEWER-BY-OWNER`,
`REV-OWNERSHIP-TRANSFERRED`). **AC5** move-route Token cells are the existing `ISO-*-MOVE` rows.

**Parity finding:** the sweep found no disagreement between the Session and Token surfaces outside the declared
narrowings, on any route or Role. The product defects were the two the story expected: the silently ignored position
members and the bodiless `500`.

**Verification:** `dotnet build Yello.slnx` 0 warnings, 0 errors. Architecture whole 652/652. Filtered: the sweep, the problem-type theory, the enumeration case, the position theory (8), the `500` case, the eight tightened forced-failure cases, `TaskEndpointTests` (331), MOV-14, and the Client classes `RefusalSurfaceTests` and `RealHostRefusalNoiseTests` (3/3). **One full run** without the browser suite: 3,328 total, 3,315 passed, 0 failed, 13 skipped, 30 min 57 s (`artifacts/test-runs/8-1-read-and-write-projects-and-tasks-over-the-api-develop.log`). Isolation took 5 min 45 s in it, against its earlier ~6 min, with the sweep, the problem-type theory and the enumeration case added.

**Ledger:** `:419` CLOSED (no Token route outside a Space; the Token-admission gate guards it; reopens if 8.2 adds a
non-Space API route). `:432` CLOSED (the gap report reads `IsolationCases.All`). `:1140` partly CLOSED (position
members refused everywhere, the project move's forbidden members case-insensitive); duplicate members and the
Session-only move's case-sensitive `positionKey` stay with sweep. `:483` left (optional, not a one-liner).

### File List

New:

- `Yello.Host/Endpoints/TaskPositionMembers.cs`
- `Yello.Host/Endpoints/TaskCreateBody.cs`
- `Yello.Host/UnexpectedFailure.cs`

Modified (production):

- `Yello.Contracts/ProblemTypes.cs`
- `Yello.Host/Program.cs`
- `Yello.Host/Endpoints/TaskEndpoints.cs`
- `Yello.Host/Endpoints/TaskEditBody.cs`
- `Yello.Host/Endpoints/TaskProjectMoveBody.cs`

Modified (tests; the ATDD scaffolds were already in the tree):

- `tests/Yello.Tests.Isolation/SurfaceParityTests.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.Parity.cs`
- `tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.ApiParity.cs`
- `tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.Move.cs`
- `tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.ProjectMove.cs`
- `tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.StatusBulkMove.cs`
- `tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.SpaceDefaultRemovalRace.cs`
- `tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.SpaceDefaults.cs`
- `tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.StatusRemovalRace.cs`
- `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.AssignTask.cs`
- `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.IssueInvitationOutbox.cs`
- `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.OfferOwnershipOutbox.cs`
- `tests/Yello.Tests.Slices/Boards/EnvelopeLoadTests.cs`

Modified (records):

- `tests/TESTING-CONVENTIONS.md`
- `_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md`
- `_bmad-output/implementation-artifacts/deferred-work.md`
- `_bmad-output/implementation-artifacts/sprint-status.yaml`
- `_bmad-output/implementation-artifacts/8-1-read-and-write-projects-and-tasks-over-the-api.md`

## Change Log

- 2026-12-13: Developed. Position members refused on every Token-reachable Task body; unhandled exceptions answered
  as a content-free `500 unexpected-failure` problem; parity sweep, problem-type gate and enumeration case activated;
  spine note under AD-4; "API parity" conventions; ledger `:419` and `:432` closed, `:1140` partly closed.
- 2026-12-13: Code review. Six patches: an unreadable body is each reader's own `400`, not a `500` (new
  `UnreadableBodyTests`); the sweep fails a `5xx` cell and an allowed write that succeeded; the `500` body is pinned whole;
  the IL gate catches `HeaderNames` field loads and the raw `Cookie` header; four comments cleaned. 18 low findings
  ledgered. Full run with the browser suite: 4,056 total, 4,037 passed, 1 failed, 18 skipped
  (`artifacts/test-runs/8-1-read-and-write-projects-and-tasks-over-the-api-review.log`); the one failure, a sync `4403`
  browser timeout, passed alone with its class (68/68, `...-review-rerun.log`). Status done.
