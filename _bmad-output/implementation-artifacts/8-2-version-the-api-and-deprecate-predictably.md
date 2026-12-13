---
baseline_commit: 8a8f5ffbab7c02cf1da6e6434c27cf6abf8cdffb
---
# Story 8.2: Version the API and deprecate predictably

Status: done

Epic: 8, Drive Yello from a script (the second of three stories)
Story key: `8-2-version-the-api-and-deprecate-predictably`

**Requirements owned.** `epics.md:395` (Story Coverage Index): **FR-37**, **AR-26**. Also:

- **AD-19**: the API is versioned by URL path segment and its shape is contract-tested (`ARCHITECTURE-SPINE.md:231-236`).
- **AR-15**, last sentence: sync frames are versioned alongside the API (`epics.md:203`; spine `:341`, "Frames are
  versioned alongside the API (AD-19)").
- **AR-34** / **NFR-5**: refusals stay RFC 9457 problems with a stable `type`. An unserved version must not introduce a
  bare or uncatalogued body.
- **Test design**, all four contract scenarios:
  - **C-1**, P0, INT: the snapshot locks each served version's shape and accepted input (`test-design-qa.md:315`);
  - **C-2**, P0, INT: within a version, no field is removed, renamed or retyped and no input is narrowed. These are
    "4 separate assertions; a breaking change fails the build" (`:316`);
  - **C-3**, P1, INT: at most two versions are served at once, and a named version gets its own shape (`:376`);
  - **C-4**, P1, INT: deprecation is announced before withdrawal, and the version keeps serving throughout (`:377`).
  - Release gate: "Contract snapshots locked for every served version" (`test-design-qa.md:246`, `:531`).
- **UJ-7** failure path: "his script keeps working against `/api/v1` while `/api/v2` ships, and deprecation is
  announced before withdrawal" (`EXPERIENCE.md:539`; `prd.md:119`).
- **PRD §12 assumption 8** (`prd.md:899`, marked †): the version is a URL path segment, with exactly two versions
  supported at once. The readiness report says it is hardened into criteria but **not confirmed** (issue 5,
  `implementation-readiness-report-2026-08-22.md:650`; `SPEC.md:277`). This story builds to it. It does not confirm it.

**What 8.2 is.** It **publishes `v1`**. Until now every story was free to narrow `v1`, because no external consumer
existed. The 7.4 note under AD-19 took exactly that licence (spine `:236`). After 8.2 a breaking change inside `v1` fails
the build, and the only way to make one is a new version. 8.2 adds:

- **one declaration of the served versions** (`v1` only), from which every route prefix and the sync subprotocol are
  derived;
- **the route-shape gates**: version first, `{spaceId}` the first parameter after `spaces`, at most two versions;
- **the `v1` snapshot**: routes, response shapes, accepted input and the sync frames, held as committed data;
- **the compatibility rule**: removal, rename, retype and narrowing fail; growth passes;
- **the deprecation mechanism and record**: notice on the wire and in `docs/operations.md`, a minimum notice period, and
  a gate that refuses a withdrawal before the sunset.

**No `v2` is built.** No product change needs one (Q2). "A named version gets its own shape regardless of other
versions" is proven by the per-version machinery and an in-process synthetic second version, not by shipping a product
`v2`.

**Not in scope:**

- Rate limiting, `Retry-After`, `Idempotency-Key` (story 8.3: eleven ledger entries, plus the new `IdempotentResponses`
  one). Leave them alone.
- Any new product route, field, frame or migration, unless an open question below is decided that way.
- Any client (Blazor) change, beyond the route constants it already reads from `Yello.Contracts`.
- An OpenAPI document or package (Q7).
- Changing the PRD or the epics.

## Story

As someone whose script depends on Yello,
I want the shape I wrote against to keep working,
so that a Yello release is never an outage for me.

## Acceptance Criteria

1. **The served versions are declared once, and every route and the sync subprotocol derive from that declaration**
   (FR-37; AD-19; AR-15).
   - One catalogue in `Yello.Contracts` (for example `ApiVersions`, beside `ProblemTypes`) declares each served
     version with:
     - its number (`1`);
     - its path prefix (`/api/v1`);
     - its sync subprotocol (`yello.sync.v1`);
     - its state: `Current`, or `Deprecated` with the date it was announced and its sunset date (AC7).
   - Today it holds `v1`, `Current`, and nothing else.
   - Every route constant in `Yello.Contracts` (`*Routes.cs`, about 22 classes, including the `…Of(Guid …)` path
     builders and `ListRoutes`' query builder) builds its path from `v1`'s prefix. `SyncProtocol.Current` and the
     `welcome` frame's `protocol` come from `v1`'s subprotocol.
   - **Gate:** no production assembly except `Yello.Contracts`' catalogue carries an `/api/v<n>` literal or a
     `yello.sync.v<n>` literal. Read the string literals from IL, as `SyncChannelGateTests.No_close_reason_is_a_literal_outside_the_contract`
     does. The gate needs a planted oracle.
   - Doc comments and comments that say `/api/v1/…` in prose are not literals and stay. Do not rewrite them as a side
     task (`CLAUDE.md`, "Code comments").
   - The paths on the wire do not change. Every existing Slices, Isolation, Revocation and Client test passes unchanged.
     That is the proof that the refactor broke nothing.

2. **The version is the first path segment, and `{spaceId}` is the first parameter after it** (FR-37 AC2; AD-19;
   AR-9; spine `:336`).
   - **Gate on the real Host's endpoint table.** Read it with `HostRouteTable.ReadEndpointsAsync`. It needs no database,
     because it boots `Program.cs` in process against an unused connection string. The gate checks that every endpoint
     under `/api`:
     - has `v<n>` as its first segment after `/api`, and that `n` is a served version in the catalogue;
     - if it is Space-scoped, continues with exactly `spaces/{spaceId:guid}`, so `{spaceId}` is the first route
       parameter after the version.
   - The unmatched fallback (`/api/{**path}`, `UnmatchedApiEndpoint`) and the health probes (outside `/api`) are the
     named exceptions. Name them by rule, not by a hand list.
   - **Reading recorded (C1):** "with `spaceId` the first segment after it" (`epics.md:2810`) is read as "the first
     route parameter after the version". The literal segment after `v1` is `spaces`, and the spine's own naming row
     writes `/api/v1/spaces/{spaceId}/…`.
   - **An unserved version is the unmatched path.** `/api/v2/…`, `/api/v0/…`, `/api/V1/…` (if routing is
     case-insensitive, record what it does) and `/api/x/…` each answer the existing `404 not-available` problem,
     byte-identical to a Space-boundary refusal, with no `AccessRefusal` row. Use a Slices case in an existing class:
     `ProjectEndpointTests.cs:582` already holds the fallback. Do **not** answer an unknown version with a new `400` or
     a new problem type (Q1, trap T3).
   - Planted oracle: a synthetic pattern list with an unversioned `/api/spaces/{spaceId}`, an `/api/v3/…` that is not
     in the catalogue, and a `{spaceId}` not first. Each must be reported.

3. **At most two versions are served at once, and a named version gets its own shape** (FR-37 AC5; AD-19; C-3).
   - **Gate:** the set of distinct version segments in the real Host's endpoint table equals the catalogue's served
     set, and that set has at most two members. A version in the catalogue with no routes fails. So does a routed
     version not in the catalogue.
   - The catalogue refuses a third served version where it is declared: a test constructs a synthetic three-version
     catalogue and expects the refusal. Prefer a check the production code runs at startup, beside
     `SpaceScopedRouteCheck.EnsureEveryRouteIsResolved` (`Program.cs:728`). A Host serving three versions then refuses
     to start, and the test reads `ProblemsIn`-style output with no Host.
   - **"Regardless of what other versions exist":** prove it once with an in-process synthetic second version (Q2 (a)).
     A minimal `WebApplication` in the test maps a `v1` route and a synthetic `v2` route through the production mapping
     helper, if 8.2 introduces one, or through the same prefix derivation. The `v1` response bytes must be identical
     with and without `v2` mapped. This is test code. Never add a production switch that maps a second version
     (8.1 trap: "Do not add a test-only production switch").
   - The snapshot (AC4) is **per served version**. It is parameterised by the catalogue, so a second version gets its
     own snapshot file without any change to the test.

4. **A snapshot locks `v1`'s routes, response shape, accepted input and sync frames** (FR-37 AC3; AD-19; C-1).
   - **One committed snapshot file per served version**, for example `tests/Yello.Tests.Architecture/ContractSnapshots/v1.json`.
     It is human-diffable, sorted and stable. It holds:
     1. **Routes:** every `(method, pattern)` the real Host maps under the version, plus its surface (Token-reachable,
        or Session-only from `ApiNarrowings`, or Account-scoped), and the query parameters it reads (`ListRoutes`' sort,
        filters and cursor; the Board column cursor).
     2. **Response shapes:** every `Yello.Contracts` type an endpoint answers with, including nested types and
        `ProblemResponse`. For each type, every JSON member as System.Text.Json web defaults name it (camelCase), its
        JSON type and format (`string`/`uuid`, `string`/`date-time`, `integer`, `array` of …), and whether it can be
        `null`. `System.Text.Json.Schema.JsonSchemaExporter` is in the shared framework (.NET 9 and later) and needs no
        package. Use it with `JsonSerializerOptions(JsonSerializerDefaults.Web)`, the options both ends use.
     3. **Accepted input:** for every write route, the members it accepts, each with JSON type and nullability, and
        whether it is required. Also the closed vocabularies it accepts (Role names, `ListSorts`, `LabelColours`,
        culture names if any route takes one) and the input limits (`TaskTitle.MaxLength` 200, `SpaceName`, Project,
        Label and Status name limits, `TaskEditBody.MostLabelIds` 500, and others). Read each from its source constant,
        never a copied number. See C2: the Host reads most bodies **as JSON documents by member name**, not bound to the
        `Contracts` record. So the record alone does not state accepted input. The snapshot's input entry must come from
        whatever the reader actually accepts (Q3).
     4. **Sync frames:** the `yello.sync.v1` frame vocabulary and each frame's shape. These are the shapes
        `SyncChannelGateTests.Every_frame_serialises_to_its_locked_shape` already pins exactly. Move them, or
        cross-reference them, into the `v1` snapshot under the same rule (AC6).
   - **The snapshot is generated from the code**, never typed by hand, through one re-baseline path (AC5). The gate
     compares the code's current contract with the committed file.
   - **Where it runs:** the type, vocabulary and limit parts run in `Yello.Tests.Architecture` (no database, seconds).
     The route part needs the real Host's table, which `HostRouteTable` reads in `Yello.Tests.Isolation` with no
     database. Put that comparison beside the existing route gates in `IsolationCaseListTests`, or move the reader into
     `Yello.Tests.Shared` if Architecture should own it. Either is fine (Q8). **No new container-backed class.**
   - **Vacuity guards:** the snapshot holds at least as many routes as the Host maps under `/api/v1`, at least one
     member of `TaskResponse` (`positionKey`), at least one input limit, and all 16 frame types.

5. **A breaking change inside a live version fails the build, and growth passes** (FR-37 AC3, AC4; C-2).
   - The comparison is a **compatibility rule**, not equality. Each of the four breaking kinds is its **own assertion**
     with its own message (C-2's "4 separate assertions"):
     1. **Removed:** a route or method no longer mapped, a response member gone, an accepted request member no longer
        accepted, a frame type or frame member gone, or a vocabulary value no longer accepted.
     2. **Renamed:** reported as a removal paired with an addition of the same JSON type on the same type or route. It
        fails as a rename, with both names in the message.
     3. **Retyped:** the JSON type or format of a member changed. Also a response member that was never `null` and
        now can be, because a consumer that did not expect `null` breaks.
     4. **Narrowed input:** an optional request member is now required, a nullable request member no longer takes
        `null`, a limit is lower, a vocabulary value is refused, or a query parameter value is no longer accepted.
   - **Permitted, and passing:**
     - a new route;
     - a new response member;
     - a new optional request member;
     - a widened limit or a new vocabulary value;
     - a response member that could be `null` and now never is;
     - a new frame member or frame type. Q5 decides this: it is a growth for frames too, while today's frame lock is
       exact equality.
   - **A pure test of the rule** (no Host, no database) runs synthetic snapshot pairs: one per breaking kind, each of
     which must fail with its kind named, and one per permitted growth, each of which must pass. This is the oracle.
     Every shape the rule claims to catch needs a pair (7.8 lesson: a gate that skips a shape lets a plant through).
   - **Re-baselining is additive only.** One explicit path regenerates the committed file, for example an
     environment variable read only by the test (`YELLO_CONTRACT_SNAPSHOT=update`) or a small `dotnet test` filter.
     It **refuses** to write any breaking difference, so a breaking change cannot be blessed by regenerating. A
     growth that is not yet in the file fails a separate "the snapshot is current" fact. Its message names the
     re-baseline command. This keeps every added member protected from the moment it ships (Q4 records this reading
     of "permitted").
   - **The plants are run**, and their output is recorded in the Debug Log. Plant 1 removes `TaskResponse.ProjectId`.
     Plant 2 renames a member of `ProjectResponse`. Plant 3 retypes a member. Plant 4 lowers `TaskTitle`'s limit or
     makes `EditTaskRequest.DueDate` required. Plant 5 adds a member. Plants 1 to 4 must fail and plant 5 must pass the
     gate. Each plant is restored from saved content in a `finally`, never with `git checkout`, `git restore` or
     `git reset`.

6. **Sync frames are versioned alongside the API, not independently** (FR-37 AC7; AR-15; spine `:341`).
   - The subprotocol is derived from the API version in the catalogue (AC1): `yello.sync.v<n>` for API `v<n>`. A gate
     asserts that the served subprotocols are exactly the served versions' subprotocols. There is one today.
   - The frame shapes are part of `v1`'s snapshot (AC4 item 4) under the same compatibility rule (AC5). A frame shape
     change that breaks is a new API version, which brings a new subprotocol with it. There is no separate frame
     version.
   - The upgrade's existing refusal of a subprotocol the server does not speak stays as it is
     (`SyncEndpoints.RefuseUnacceptableUpgradeAsync`). Today one subprotocol is offered and accepted. With two served
     versions, the server would accept either subprotocol. That is out of scope until a second version exists. Record
     it in the remarks.
   - `SyncChannelGateTests.Every_frame_serialises_to_its_locked_shape` either becomes the snapshot's frame part or
     stays and cites it. Do not keep two exact pins that disagree on whether growth is allowed (Q5).

7. **Deprecation is announced before withdrawal, and a deprecated version keeps serving throughout** (FR-37 AC6;
   AD-19; C-4).
   - **The model.** A version's state in the catalogue is `Current`, or `Deprecated` with `AnnouncedOn` and `SunsetOn`
     where `SunsetOn - AnnouncedOn` is at least the **minimum notice period** (Q6: recommended 90 days). It is declared
     once, as a named constant in the catalogue.
   - **Announcement on the wire.** Every response under a deprecated version carries these headers, in the pipeline
     once (as `ApiNoStore` sets `Cache-Control`), not per endpoint:
     - `Deprecation: @<unix-seconds of AnnouncedOn>` (RFC 9745);
     - `Sunset: <HTTP-date of SunsetOn>` (RFC 8594);
     - `Link: <…>; rel="deprecation"` pointing at the record (Q6).
   - A response under a `Current` version carries none of them. Assert `v1` carries none today. Add it to the
     existing Slices `ActiveSpaceEndpointTests.CacheControl` case or its neighbour; do not add a new class.
   - **Announcement in the record.** `docs/operations.md` gains a section "API versions and deprecation". It covers
     the served versions and their states, the notice period, the headers, the rule that a deprecated version serves
     unchanged until its sunset, and that withdrawal means its routes answer the unmatched `404 not-available`. A test
     already reads `docs/operations.md` (`OperationsRecordTests`). Extend it, so that the record's served-version list
     equals the catalogue.
   - **Serves throughout.** Deprecation changes headers only. No body, status or behaviour changes. Prove it with the
     in-process synthetic setup of AC3: the same `v1` route answers the same bytes with its state `Current` and
     `Deprecated`, plus the three headers.
   - **Withdrawal before the sunset fails the build.** A version leaves the catalogue's served set only by moving to a
     `Withdrawn` entry kept in the catalogue, whose withdrawal date is on or after its `SunsetOn` and whose
     `Deprecated` state was declared. A gate fails on:
     - a served version that disappears from the catalogue with no `Withdrawn` entry;
     - a `Withdrawn` entry with no prior `Deprecated` dates;
     - a withdrawal before the sunset;
     - a notice period shorter than the minimum.
     Synthetic catalogues form the oracle, one per failure.
   - **The header middleware takes the catalogue as its input**, so the test drives it with a synthetic deprecated
     catalogue. No production configuration switch deprecates a version.
   - No version is deprecated by this story.

8. **Ledger entries carried in are closed or re-owned** (see the table below).
   - `:1446` (owner **story 8.2**): the Token-admission gate checks the test's copy of the rule
     (`HostEndpoint.AdmitsTokens`), not `ApiTokenAuthentication.AdmitsTokens`. **Close.** Make the gate evaluate the
     Host's own predicate over every real endpoint. Two ways: build a `DefaultHttpContext` whose endpoint is set and
     call the real method (needs `InternalsVisibleTo` for the reading test project; the Host grants only
     `Yello.Tests.Slices` today, `Yello.Host.csproj:25`), or drive it over the wire. If neither is a small change, keep
     the copy and add a test that pins the copy to the real predicate over the real endpoints. In every case the gate
     must fail if the two disagree. Plant it.
   - `:419` (closed by 8.1, "reopens if 8.2 adds a non-Space API route that should take a Token"): 8.2 adds **no**
     route at all. Versioning is a prefix, not a route. State in the Completion Notes that `:419` stays closed, citing
     AC2's gate and the Token-admission gate.
   - `:1431` (owner **epic 8**, OpenAPI): decide per Q7 and close or re-own, dated.
   - `:1438` (owner **epic 8**, assignee and description-change bodies still ignore `positionKey`/`afterTaskId`):
     **decide before the baseline** (Q9). Refusing them later would narrow `v1` input, which AC5 then forbids.
   - Do not touch the others. They are listed below with the reason.

9. **Records.**
   - `ARCHITECTURE-SPINE.md`: one additive dated note (story 8.2) under AD-19. It covers:
     - `v1` is published from this story on, so the 7.4-style narrowing licence ends;
     - the catalogue, the derivation and the route-shape gates;
     - the snapshot's four parts and the compatibility rule, including the nullability rules;
     - the deprecation model, headers, notice period and the withdrawal gate;
     - an unserved version is the unmatched `404 not-available`;
     - frames are versioned through the subprotocol derived from the API version;
     - the Asp.Versioning.Http decision (Q1).
   - `tests/TESTING-CONVENTIONS.md`: a section "The contract snapshot". It covers what is in the snapshot, the
     compatibility rule, the additive re-baseline and its command, and that a breaking change means a new version,
     never a regenerated snapshot.
   - `docs/operations.md`: AC7's section.
   - `deferred-work.md`: update the carried-in entries, dated: CLOSED, RE-OWNED or ACCEPTED, with the test or the
     reason. New deferrals get owners: **8.3**, **epic-8-retrospective**, **sweep** or **Lee**.
   - Comments follow `CLAUDE.md`: they explain why, with no story, AC, requirement or ledger ids in code. Test traits
     carry requirement ids (`FR-37`, `AD-19`, `AR-26`, `AR-15`, `C-1` … `C-4`).

## Tasks / Subtasks

- [x] **T1. Version catalogue and derivation** (AC1)
  - [x] Declare `ApiVersions` (or similar) in `Yello.Contracts`: number, prefix, subprotocol and state for `v1`
    (`Current`). Add the minimum notice period constant.
  - [x] Rewrite every `Yello.Contracts/*/*Routes.cs` path and path builder to use `v1`'s prefix. Make
    `SyncProtocol.Current` and `SyncRoutes` derive from it. Check `Yello.Client` and `Yello.Host` for any
    `/api/v1` string in code (not comments) and route it through the constants. `ApiNoStore`'s `/api` and the
    fallback `/api/{**path}` are unversioned on purpose and stay.
  - [x] IL literal gate with a planted oracle.
  - [x] Build: 0 warnings. Run Architecture whole, then Slices filtered to one route-heavy class to confirm the paths
    did not change.
- [x] **T2. Route-shape and version-count gates** (AC2, AC3)
  - [x] Gate on `HostRouteTable.ReadEndpointsAsync`: version first, served version, `spaces/{spaceId:guid}` next on
    Space-scoped routes, served set equals catalogue, at most two. Synthetic-pattern oracle.
  - [x] Startup check (beside `SpaceScopedRouteCheck`) refusing more than two served versions, with a pure test.
  - [x] Slices case in an existing class: an unserved version prefix answers the unmatched `404 not-available`, with no
    refusal row.
- [x] **T3. Snapshot generator and `v1.json`** (AC4)
  - [x] Generate routes (with surface and query parameters), response type shapes (via `JsonSchemaExporter`, web
    defaults), accepted input per write route (Q3), vocabularies, limits from their source constants, and frames.
  - [x] Commit `v1.json`, sorted and stable. Add the vacuity guards.
- [x] **T4. Compatibility rule** (AC5)
  - [x] Four breaking assertions and the permitted growths, as a pure function over two snapshots.
  - [x] Synthetic-pair oracle, one pair per shape claimed.
  - [x] Additive-only re-baseline path, plus the "snapshot is current" fact.
  - [x] Run plants 1 to 5 and record them in the Debug Log.
- [x] **T5. Sync frames under the version** (AC6)
  - [x] Subprotocol gate. Fold or cite the frame lock (Q5).
- [x] **T6. Deprecation** (AC7)
  - [x] Catalogue states, the notice rule and the withdrawal gate, with a synthetic-catalogue oracle.
  - [x] Header middleware driven by the catalogue, in the pipeline once. `v1` carries no deprecation header (existing
    wire case). In-process synthetic proof that a deprecated version answers the same bytes plus the headers.
  - [x] `docs/operations.md` section, with `OperationsRecordTests` extended to match it to the catalogue.
- [x] **T7. Ledger** (AC8): `:1446` close (Host predicate, planted), `:1431` per Q7, `:1438` per Q9, `:419` stays
  closed (note).
- [x] **T8. Docs** (AC9): spine note under AD-19, the "contract snapshot" conventions section, operations section.
- [x] **T9. Verify**
  - [x] `dotnet build Yello.slnx`: 0 warnings, 0 errors.
  - [x] Architecture whole. Isolation filtered to `*IsolationCaseListTests*` (route gates, no database), then
    Isolation whole once, because the route constants changed under every row. Slices filtered to the classes touched
    (`*ProjectEndpointTests*` for the fallback case, `*ActiveSpaceEndpointTests*` for the header case). Client filtered
    to one sync class and one routing class, because the constants changed under the client.
  - [x] Then **one** full run without the browser suite (`-p:YelloSkipBrowserSuite=true`, `--max-parallel-test-modules 1`),
    in the background, logged to `artifacts/test-runs/8-2-version-the-api-and-deprecate-predictably-develop.log`.

### Review Findings

Code review 2026-12-13 (Blind Hunter, Edge Case Hunter, Acceptance Auditor; diff `88510d9..d144238`). 44 raw findings,
33 after merging: 6 patched, 20 deferred as low, 7 dismissed.

- [x] [Review][Patch] Frames the client sends were compared with the response rule, so a new required member or a member that stops taking `null` on `join`/`changes`/`present`/... passed [tests/Yello.Tests.Architecture/ContractCompatibility.cs:21]
- [x] [Review][Patch] A contract type nested in a request body (`SpaceStatusDestinationRequest` in `RemoveSpaceStatusRequest.exceptions`) was named but never described, so removing or retyping its members narrowed `v1` unseen; now `inputShapes`, compared as input [tests/Yello.Tests.Architecture/ContractInputs.cs:60]
- [x] [Review][Patch] Account input limits (display name, password and sign-in email maximums) were missing from the snapshot's limits [tests/Yello.Tests.Architecture/ContractInputs.cs:107]
- [x] [Review][Patch] The version-literal gate missed a relative `api/v1/...` and a format string `/api/v{0}/...`; regex widened, two plants added [tests/Yello.Tests.Architecture/ApiVersionGateTests.cs:297]
- [x] [Review][Patch] A `Withdrawn` entry with sunset or withdrawal dates still to come passed every gate and stopped serving at once; `ApiVersions.ProblemsOn` refuses it at Host start-up (TimeProvider) and in the Architecture suite [Yello.Contracts/ApiVersions.cs:108]
- [x] [Review][Patch] A code comment added by the diff carried a requirement id (`NFR-8`) [tests/Yello.Tests.Architecture/ContractInputs.cs:36]
- [x] [Review][Defer] The generator ignores the version for every part but routes, though the conventions say a second version needs no test change [tests/Yello.Tests.Architecture/ContractSnapshots.cs:87] — deferred, low severity
- [x] [Review][Defer] Input type, nullability and required-ness come from the request record, and a reader's `AcceptedMembers` list is not bound to its parsing code [tests/Yello.Tests.Architecture/ContractInputs.cs:169] — deferred, low severity
- [x] [Review][Defer] Query parameters: the handler scan counts five scalar types, ignores `[FromHeader]`/`[FromQuery(Name)]`, and the List and Membership list read their parameters from contract constants [tests/Yello.Tests.Isolation/RouteSnapshot.cs:117] — deferred, low severity
- [x] [Review][Defer] The response scan does not follow enums or dictionary values, and the `ProblemTypes` URIs are not a snapshot vocabulary [tests/Yello.Tests.Architecture/ContractShapes.cs:34] — deferred, low severity
- [x] [Review][Defer] The snapshot does not link a route to the response type or status it answers with [tests/Yello.Tests.Architecture/ContractSnapshot.cs:32] — deferred, low severity
- [x] [Review][Defer] The catalogue rules accept contradictory entries (a Current entry with dates, a Deprecated entry with `WithdrawnOn`, a number below 1, non-midnight dates) [Yello.Contracts/ApiVersions.cs:120] — deferred, low severity
- [x] [Review][Defer] `PolicyLink` is hard-coded and untested; nothing checks it equals the operations record's anchor [Yello.Host/ApiDeprecation.cs:30] — deferred, low severity
- [x] [Review][Defer] The Isolation route writer copies the writer settings its remark says it shares, and the route-break rule is implemented twice [tests/Yello.Tests.Isolation/RouteSnapshot.cs:35] — deferred, low severity
- [x] [Review][Defer] The re-baseline command in the failure message uses bash `VAR=value` syntax and runs `--no-build` binaries [tests/Yello.Tests.Architecture/ContractSnapshots.cs:33] — deferred, low severity
- [x] [Review][Defer] The operations-record version check is a loose regex over the section and does not compare the dates [tests/Yello.Tests.Architecture/OperationsRecordTests.Versions.cs:66] — deferred, low severity
- [x] [Review][Defer] The deprecation wire test probes one 200 answer; no sibling prefix or non-200 answer through the real pipeline order [tests/Yello.Tests.Architecture/ApiVersionWireTests.cs:74] — deferred, low severity
- [x] [Review][Defer] `FrameTypeOf` invokes each frame constructor with null/default arguments, and frames have no name-collision assert [tests/Yello.Tests.Architecture/ContractShapes.cs:177] — deferred, low severity
- [x] [Review][Defer] The Space-first route rule recognises a Space-scoped route by the `{spaceId` parameter name [tests/Yello.Tests.Isolation/IsolationCaseListTests.Versioning.cs:426] — deferred, low severity
- [x] [Review][Defer] The subprotocol gate compares the catalogue with itself, not with what `SyncEndpoints` offers [tests/Yello.Tests.Architecture/ApiVersionGateTests.cs:149] — deferred, low severity
- [x] [Review][Defer] The "published version left the catalogue" rule rests on which `v*.json` files exist [tests/Yello.Tests.Architecture/ContractSnapshots.cs:74] — deferred, low severity
- [x] [Review][Defer] Nothing asserts `Program.cs` runs the start-up catalogue check, and the Isolation version-set gate hard-codes `2` instead of `ApiVersions.MostServed` [tests/Yello.Tests.Isolation/IsolationCaseListTests.Versioning.cs:380] — deferred, low severity
- [x] [Review][Defer] Numeric members are recorded as `integer|string` because the web defaults read numbers from strings [tests/Yello.Tests.Architecture/ContractShapes.cs:108] — deferred, low severity
- [x] [Review][Defer] Two Deprecated entries with one number throw from `ToDictionary` in the middleware before the start-up check names them [Yello.Host/ApiDeprecation.cs:47] — deferred, low severity
- [x] [Review][Defer] CORS does not expose `Deprecation`, `Sunset` and `Link` to a cross-origin browser caller [Yello.Host/Sessions/CrossOriginPolicy.cs:84] — deferred, low severity
- [x] [Review][Defer] Duplicate `(method, pattern)` endpoints throw from `ToDictionary` instead of a readable gate failure [tests/Yello.Tests.Isolation/IsolationCaseListTests.Versioning.cs:462] — deferred, low severity

Dismissed (7): a non-object description body cannot 500 (`TaskPositionMembers.AnyIn` checks the value kind); the
relaxed frame lock is sound (the client's `SyncInbound.DispatchAsync`/`AnswerAsync` skip unknown types, every reader
uses the web defaults with no `UnmappedMemberHandling`, and the relaxed gate still fails a removed, renamed or retyped
member); the conventions heading follows the file's own pattern; the vacuity floors are measured values; the assignee
refusal's problem type is Q9's decision; `MostServed` wrapping a const is style; the unobserved ATDD red run is recorded.

## Ledger entries carried in (`deferred-work.md`, line numbers as of `4d2f13f`)

**Owned by story 8.2.** Each must be closed or explicitly re-owned here.

| Ledger line | Severity | Entry | What 8.2 does |
|---|---|---|---|
| `:1446` | low | "The Token-admission gate checks the test's copy of the admission rule, not `ApiTokenAuthentication.AdmitsTokens`" (`tests/Yello.Tests.Isolation/HostRouteTable.cs`, `HostEndpoint.AdmitsTokens` at `:187`) | **Close** (AC8). The gate evaluates the Host's own predicate, or pins the copy to it over every real endpoint. Planted. |

**Owned by "epic 8" and naturally in 8.2's scope.** Take each only as the AC names it.

| Ledger line | Entry | 8.2's relation |
|---|---|---|
| `:1431` | No OpenAPI document; adding one needs a new package. "Decide at 8.2 or the epic-8 retrospective." | **Decide** (Q7). Recommended: no package. The `v1` snapshot is the published machine-readable contract. Close as decided, or re-own to Lee if Lee wants a document. |
| `:1438` | The assignee and description-change bodies still ignore `positionKey`/`afterTaskId` | **Decide before the baseline** (Q9). After 8.2, refusing them narrows `v1` input. |

**Reopen condition, not an open entry.**

| Ledger line | Entry | 8.2's relation |
|---|---|---|
| `:419` | Closed by 8.1: reopens "if 8.2's versioning adds a non-Space API route that should take a Token" | 8.2 adds no route. **Stays closed.** Note it in the Completion Notes. |

**Owned by "epic 8" but outside 8.2's ACs. Leave them; do not take them.**

| Ledger line | Entry | Why it is left |
|---|---|---|
| `:1432` | The Weekly envelope's `edit-token` class has not run yet | A measurement, not a contract. Epic-8 retrospective. |
| `:1451` | The Development exception path is untested | Not versioning. It is **not** a shape question: the `500` problem body is in the snapshot either way. |

**Related, owned elsewhere. Note only.**

- **Pending input narrowings owned by sweep:** duplicate JSON members (rest of `:1140`, and `:966`), and case-sensitive
  member matching (`:1439`, "Read members match exactly while forbidden members match in any case"). Making a
  reader **more** permissive (case-insensitive) is growth and stays legal after 8.2. Making one **stricter** (refusing
  duplicates) becomes a `v1` narrowing and needs a new version. Say this in the conventions section and in a dated note
  on those entries, so the owner knows the window has closed. Do not change the readers.
- `:1146` (Epic 6 retrospective): the bulk move of an empty Status answers `200` with the source `statusId`. This is a
  value oddity, not a shape. The snapshot does not care, and a fix stays legal. Leave it.
- `:1343` (epic 7): `join.version` is dead on the wire. It is in the frame snapshot as it is. Removing it later would
  break `v1`. Leave it, and add a dated note to the entry that the window to remove it has closed.
- **Owned by 8.3** (do not touch): `:333`, `:368`, `:398`, `:404`, `:415`, `:479`, `:488`, `:507` (+ `:510`), `:701`,
  `:890`, and the 8.1 review entry on `IdempotentResponses.FingerprintAsync`.

## What already exists - do not rebuild it

| Concern | Where | What 8.2 does |
|---|---|---|
| Route constants | `Yello.Contracts/*/*Routes.cs`, about 22 classes, each a literal `"/api/v1/…"` template plus `…Of(Guid …)` builders. `AccountRoutes.cs:16-20` records that the `v1` segment was laid down for 8.2. | Derive every prefix from the catalogue (AC1). The paths on the wire do not change. |
| Route group | `Yello.Host/ApiRouteGroup.cs`: `MapGroup(string.Empty)` with eight filters in a tested order. Every endpoint maps its own full pattern from the constants. | Unchanged. Do not change it to `MapGroup("/api/v1")` unless every pattern gate still compares equal (trap T2). |
| Unmatched `/api` | `Yello.Host/Endpoints/UnmatchedApiEndpoint.cs`: `MapFallback("/api/{**path}")` answers `404 not-available`, records nothing. | It already answers an unserved version. Prove it (AC2). |
| `no-store` | `Yello.Host/ApiNoStore.cs`: one pipeline middleware for every `/api` response. | The pattern for the deprecation headers (AC7). |
| Startup route check | `Yello.Host/Spaces/SpaceScopedRouteCheck.cs` (`ProblemsIn`, `EnsureEveryRouteIsResolved`, `Program.cs:728`). | The pattern for the version-count check (AC3). |
| Real Host route table | `tests/Yello.Tests.Isolation/HostRouteTable.cs`: boots `Program.cs` in process (Production, loopback port 0, unused connection string, no database) and reads `EndpointDataSource`. `HostEndpoint` (`:169-200`) carries `SpaceScoped`, `SessionOnly`, the capability, and the test copy `AdmitsTokens`. | The route source for AC2, AC3 and AC4's route part. Fix `:1446` here. |
| Token admission | `ApiTokenAuthentication.AdmitsTokens` (`Yello.Host/ApiTokens/ApiTokenAuthenticationHandler.cs:110-112`): `IsSpaceScoped && no SessionOnly marker`. `ActiveSpaceResolution.CarriesSpaceId` (`:122`) checks the `spaceId` parameter. | AC8 points the gate at it. |
| Narrowings | `tests/Yello.Tests.Shared/ApiNarrowings.cs`, which compares **raw patterns** to `Yello.Contracts` constants. | Stays equal through AC1, because the constants still produce the same strings. |
| Frame lock | `tests/Yello.Tests.Architecture/SyncChannelGateTests.cs`: `The_frame_vocabulary_is_exactly_the_contracts` (`:142`) and `Every_frame_serialises_to_its_locked_shape` (`:159`), exact JSON per frame with web defaults. `SyncProtocol.Current` = `"yello.sync.v1"` (`Yello.Contracts/Sync/SyncProtocol.cs:15`), used by `SyncEndpoints.cs:158` and `SyncSockets.cs:146`. Its remark already says "the subprotocol's number is the API's path version". | AC6 makes that remark a derivation and a gate. Q5 decides how the exact lock relates to the snapshot. |
| Problem types | `Yello.Contracts/ProblemTypes.cs` (URNs), `BoundaryProblems`, `UnexpectedFailure` (8.1). | No new type is expected. An unserved version reuses `not-available`. |
| JSON options | Web defaults everywhere (`JsonSerializerDefaults.Web` in the client and `SyncEnds.cs:29`). The Host has no `ConfigureHttpJsonOptions`, so minimal APIs use web defaults too. | The snapshot serialises with the same options. |
| Body readers | `TaskEditBody`, `TaskCreateBody`, `TaskProjectMoveBody`, `TaskMoveBody`, `TaskDescriptionBody`, `TaskAssigneeEndpoints`, `OwnershipOfferEndpoints`, `ApiTokenEndpoints`, `ProjectEndpoints` read `JsonDocument` by member-name constants. `EditTaskRequest`'s remark: "the Host reads the body as a document". | C2 and Q3: the accepted-input part must reflect these, not only the records. |
| Input limits | Domain value objects: `TaskTitle.MaxLength` (200, `Yello.Domain/Tasks/TaskTitle.cs:18`), `SpaceName`, and the Project, Label and Status names. `Domain/Bounds/BoundRegistry.cs` holds the NFR-8 bounds (those are capacity, not input shape: keep them out of the snapshot, see trap T6). | The snapshot reads the input limits from their sources. |
| Operations record | `docs/operations.md`, read by `tests/Yello.Tests.Architecture/OperationsRecordTests.cs`. | AC7's section, with the test extended. |
| Package pin | `Directory.Packages.props:68-70`: `Asp.Versioning.Http` 10.0.0, "first referenced by story 8.2". `PackageVersionPinTests.cs:66` asserts the pin, not a reference. | Q1. |

## Dev Notes

### Dominant finding: the version is a literal in about 22 files, and nothing locks the REST shape

- **The prefix is repeated, not declared.** Every route constant writes `"/api/v1/…"` by hand. So does about a hundred
  test files' worth of pattern constants and assertions (`RefusalBoundaryGateTests.*`, `BoardPagingGateTests`, Client
  tests). Production derives from one place after AC1. **Leave the test literals alone.** They are independent oracles
  of the wire path. If a test literal and a constant disagree, the test is right.
- **No REST snapshot exists.** The 7.4 note under AD-19 says "the snapshot gates are updated with it". The only shape
  lock in the tree is the sync frame lock (`SyncChannelGateTests`). Responses, routes and accepted input are not locked
  anywhere. 8.2 builds the first one.
- **Accepted input lives in the Host, not in `Contracts`.** Most write bodies are read as `JsonDocument` by member name
  so that an absent member and `null` stay distinct (`TaskEditBody` remarks). A reflection snapshot of the request
  records would therefore miss a reader that stops accepting a member. That is the narrowing C-2 cares most about. See
  C2 and Q3.

### Contradictions and readings found (recorded; resolve only as stated)

- **C1. "spaceId the first segment after it"** (`epics.md:2810`) against `/api/v1/spaces/{spaceId}`. Read it as "the
  first route parameter after the version". The spine's naming row (`:336`) and every route already have this shape.
  No change.
- **C2. "Accepted input" against how bodies are read.** Responses are `Contracts` records. Requests mostly are not
  bound. The snapshot's input part must be generated from what the readers accept (Q3), or the gap must be recorded.
- **C3. The 7.4 precedent** (spine `:236`) narrowed `v1` "because no external consumer exists yet (Epic 8 publishes the
  contract)". 8.2 is that publication. Say so in the spine note, so a later story cannot cite 7.4 as licence.
- **C4. AR-1 pins `Asp.Versioning.Http` "first referenced by story 8.2"**, but the product's routes, gates and
  byte-identical refusals are built around literal patterns and `Results.Problem` without `AddProblemDetails`. See Q1.
- **C5. "Exactly two versions supported concurrently"** (PRD assumption 8) against "at most two served concurrently"
  (AD-19, `epics.md:2822`). Today exactly one is served. Build to AD-19's "at most two". The PRD's "exactly two" is an
  unconfirmed assumption (readiness issue 5) and cannot hold until a `v2` exists. Record it. Do not change the PRD.

### Open questions

Each has a recommendation, which is the default. The dev phase decides each as a reversible, recorded decision in the
Completion Notes and the Change Log. None needs Lee before work starts. **No new NuGet package or project is needed
under any recommended option.** `Asp.Versioning.Http` is already pinned by AR-1, so referencing it would not be a new
package. Any other package needs Lee's approval and appears here only as an alternative.

1. **Use `Asp.Versioning.Http` or not** (C4; AR-1).
   - **(a) Recommended: do not reference it in production.** Keep the literal version segment, derived from the
     `Contracts` catalogue. Write the deprecation headers in one small middleware. Reasons:
     - its URL-segment reader expects `{version:apiVersion}` route templates, which change every endpoint's
       `RoutePattern.RawText`. `ApiNarrowings`, the gates and about a hundred test files compare raw patterns to the
       constants;
     - `AddApiVersioning` registers problem-details services. 8.1's Q7 found that `AddProblemDetails` adds a `traceId`
       to every `Results.Problem` and breaks the byte-identical refusals (AD-3, I-13). Verify this against 10.0.0 if
       you consider (b);
     - an unsupported version answers its own `400` with its own problem type, not the unmatched `404 not-available`.
       That is a second shape for "no such thing" and an uncatalogued `type` (NFR-5, AR-34);
     - with one or two literal versions, its value (version-neutral endpoints, sunset policy objects) is small.
       `Asp.Versioning.Abstractions` 10.0.0 does carry `DeprecationPolicy` and `SunsetPolicy`, but two headers are
       a few lines.
     - Leave the pin in place (`PackageVersionPinTests` asserts it). Add a ledger entry, owner **Lee**: keep the
       unreferenced AR-1 pin, or remove it (an architecture edit). Record the decision in the spine note.
   - (b) Reference it: `AddApiVersioning` with a URL-segment reader, `NewVersionedApi()`, `HasApiVersion(1.0)`, and its
     `Deprecation`/`Sunset` policies. Cost: every route pattern changes shape, or a custom reader is needed; problem
     details must be suppressed; the unsupported-version response must be remapped to `not-available`. Each needs proof
     against the existing byte-identity and pattern gates. This is a larger diff for no product gain.
2. **Build a `v2`?**
   - **(a) Recommended: no.** No product change needs one. Prove "a named version gets its own shape regardless of
     other versions" with an in-process synthetic second version in test code (AC3), and the per-version snapshot
     parameterised by the catalogue.
   - (b) Ship a token `v2` (for example a copy of one route). Cost: a second contract to maintain and snapshot, new
     isolation rows (GATE-002 requires a row per mapped route), parity cells, and a deprecation clock on `v1` for no
     reason.
3. **How the snapshot learns accepted input** (C2).
   - **(a) Recommended:** generate the input part from **the readers themselves**. Each document reader exposes its
     accepted members as data: name, JSON type, nullability and required-ness. Most already hold them as constants
     (`TaskEditBody.TitleMember` and the like). Then add a gate that each reader's declared members equal its
     `Contracts` request record's JSON members, where one exists. The snapshot reads the reader's declaration, so a
     reader that drops a member drops it from the snapshot, and AC5 fails it. Limits and vocabularies come from their
     source constants. Bound records (`CreateProjectRequest` and others read by the framework binder) come from
     `JsonSchemaExporter`.
   - (b) Add a behavioural corpus: per write route, the edge-valid bodies that must keep being accepted (max-length
     title, 500 label ids, each vocabulary value, optional members omitted, `null` where allowed). Replay it against
     the real Host in an **existing** Slices class on `MigratedDatabaseFixture`. Stronger, because it catches a
     narrowing in validation code that no declaration names. Cost: Slices time (the suite already takes about 23 min)
     and world setup per route. Take it as well as (a) only for the Task create and edit routes if it is cheap. Otherwise
     ledger it for **sweep**.
   - (c) Records only. Cost: misses reader narrowing, which C-2 names. Not acceptable without a ledger entry.
4. **"Adding a field is permitted" against "the snapshot is current"** (AC5).
   - **(a) Recommended:** the compatibility gate passes any growth. A separate fact fails until the committed file
     includes the growth, and its message names the re-baseline command. The re-baseline refuses breaking differences.
     So growth goes in, in the same change, by regenerating. A break cannot go in at all. Without this, an added member
     is unprotected until someone remembers to record it.
   - (b) Growth passes and the file is not checked for freshness. Cost: an unrecorded member can later be removed with
     no failure.
5. **Frames: growth allowed, or exact?** (AC6).
   - **(a) Recommended:** one rule for REST and frames. A new frame member or frame type is growth. The client's frame
     reader must then tolerate unknown members and unknown frame types: check `SyncInbound`/`SyncFrames` before
     deciding, and if the client would fail, record that and keep frames exact. Fold
     `Every_frame_serialises_to_its_locked_shape` into the snapshot, or keep it as the frame part's generator.
   - (b) Keep frames exact (today's lock). Cost: two rules under one version. Acceptable if the client cannot tolerate
     unknowns. Then record that a frame addition also needs a new subprotocol, and therefore a new API version.
6. **Notice period and the announcement link** (AC7).
   - **(a) Recommended:** a minimum of **90 days** between `AnnouncedOn` and `SunsetOn`, as one named constant. The
     `Link` target is the operations record section (a repository path or the docs URL, whichever the deployment
     serves; if it serves none, omit `Link` and record why). This is Lee's product number. Ledger an entry, owner
     **Lee**, to confirm it.
   - (b) 180 days. Cost: none until a deprecation happens. Either is reversible.
7. **OpenAPI** (ledger `:1431`).
   - **(a) Recommended: no package.** The `v1` snapshot is the published, machine-readable shape. Its type part is
     JSON Schema from `JsonSchemaExporter`, which needs no package. Close `:1431` as decided at 8.2, with a note that
     Lee may still ask for a document.
   - (b) `Microsoft.AspNetCore.OpenApi`. A new NuGet package, so it needs Lee's approval, plus a
     `PackageVersionPinTests` change. No AC requires it. If chosen, it waits for Lee; re-own `:1431` to **Lee**.
8. **Where the snapshot tests live.**
   - **(a) Recommended:** types, vocabularies, limits, frames, the compatibility rule and its oracle go in
     `Yello.Tests.Architecture` (seconds). The route part and the route-shape gates go beside
     `IsolationCaseListTests`' route gates, which read `HostRouteTable` with no database. Both write to, or read from,
     one committed file per version.
   - (b) Move `HostRouteTable` into `Yello.Tests.Shared` and keep everything in Architecture. Cost: Architecture would
     boot the Host in process, about a second, and it already references `Yello.Host`. Acceptable if cleaner.
9. **The assignee and description-change bodies' position members** (ledger `:1438`).
   - **(a) Recommended:** refuse `positionKey`/`afterTaskId` (any letter case) on both with `400 invalid-task-edit`,
     reusing `TaskPositionMembers`, **before** the `v1` baseline is taken. This matches the spine's "every body" and
     8.1's Q2 (a). Slices cases go in the existing `TaskEndpointTests` partials. Grep the client first: it should send
     neither member on these routes.
   - (b) Accept the silent ignore permanently for `v1`. Close `:1438` as accepted and note that refusing it now needs
     `v2`.

### Architecture compliance (must)

- **AD-19:** version as the first path segment, at most two served, snapshot per served version, deprecation before
  withdrawal.
- **AD-3 / AR-10 / I-13:** an unserved version is byte-identical to the boundary `404` and records nothing. The
  deprecation headers carry nothing Space-specific.
- **AD-4:** no slice or handler branches on version or surface. Versioning is a prefix and a header middleware.
- **AR-34 / NFR-5:** no uncatalogued problem `type` appears. 8.1's problem-type gate (`SurfaceParityTests`) stays
  green.
- **AR-9:** the existing `{spaceId}` gate (`RefusalBoundaryGateTests.cs:261`) stays. AC2 adds the position rule.
- **Ring rule** (`AllowedReferenceEdges.cs`): the catalogue lives in `Yello.Contracts`, which `Yello.Client` and
  `Yello.Host` may read.
- **No new NuGet package, project, product route, frame or migration** under the recommended options.

### Traps

- **T1. Do not change a wire path.** AC1 is a pure refactor. If any test literal fails after it, the refactor is wrong,
  not the test.
- **T2. Raw patterns are compared everywhere.** `ApiNarrowings.Names`, `HostEndpoint`, the gates and the isolation rows
  compare `RoutePattern.RawText` to the constants. `MapGroup("/api/v1")` with relative child patterns changes
  `RawText` composition. Keep full patterns per endpoint unless every comparison is proven equal.
- **T3. No new "unsupported version" response.** Asp.Versioning's default (`400` with its own problem type) and
  routing's empty `404` both break the one not-found shape. The fallback already answers. Prove it and keep it.
- **T4. `AddProblemDetails`** (directly or through a library) adds `traceId` to every `Results.Problem` and breaks
  byte-identical refusals. 8.1 found this the hard way (Q7 adjusted). Do not register it.
- **T5. Snapshot stability.** Sort every list (routes, members, vocabularies) with ordinal comparison. Write with a
  fixed indentation and `\n` line endings. Exclude anything that varies by machine or run (no timestamps, no absolute
  paths). Otherwise CI on Linux and local runs on Windows disagree.
- **T6. Do not put NFR-8 bounds into the input snapshot.** "Tasks per Project" and similar are capacity bounds the PM
  owns (story 2.4 Q6), not input shape. Raising or lowering one is not a version change. Input limits (title length,
  label-id array length) are input shape.
- **T7. Nullability on the wire.** `JsonSchemaExporter` reports nullable reference types only if
  `TreatNullObliviousAsNonNullable` is set and NRT annotations are present. `Nullable` is on through the coding
  standard. Check the exported schema of `TaskResponse.DueDate` (nullable) against `Title` (not) before trusting it.
  Members with a default (`LabelIds = []`, `AssigneeMembershipId`) must export as present.
- **T8. `init` members and positional records** both serialise. Make sure the exporter sees `TaskResponse.LabelIds`,
  `AssigneeMembershipId` and `ProjectId`, which are not constructor parameters.
- **T9. The 8.1 sweep reads the route table.** A prefix refactor that changes a pattern string silently would show up
  as a GATE-002 or narrowing gate failure in Isolation. Run Isolation whole once after T1.
- **T10. Plants** (the AC5 snapshot plants, every synthetic-catalogue oracle, the IL literal plant) are restored from
  saved content in a `finally`, never with `git checkout`, `git restore` or `git reset`. Run every plant and record its
  output (7.7 found plants that were never run).
- **T11. `--no-build` runs stale binaries.** Rebuild after every change. A leftover `Yello.Host.exe` locks the build
  (`Get-Process Yello.Host`). The Client suite republishes the client itself.
- **T12. Analyzers** (S3776, S1541, S109, S1200, S8949) refused large plants and builders in 7.7 and 8.1. Keep the
  generator and the rule small and split by part.

### Testing requirements

| Case group | Suite | Level | Priority | Requirement traits |
|---|---|---|---|---|
| No `/api/v<n>` or `yello.sync.v<n>` literal outside the catalogue (IL, planted) | Architecture | ARCH | P0 | FR-37, AD-19, AR-15 |
| Version first, served version, `{spaceId}` first parameter (real Host table, planted) | Isolation (no DB) | ARCH | P0 | FR-37, AD-19, AR-9, AR-26 |
| Served set equals catalogue, at most two; startup check refuses three | Isolation (no DB) + Architecture | ARCH | P1 | AD-19, C-3 |
| Unserved version is the unmatched `404 not-available`, no refusal row | Slices (existing class) | INT | P1 | FR-37, AD-3, NFR-5 |
| A named version's bytes unchanged with a synthetic second version mapped | Architecture (in-process) | INT | P1 | FR-37, C-3 |
| `v1` snapshot current; vacuity guards | Architecture + Isolation (no DB) | ARCH | P0 | FR-37, AD-19, C-1 |
| Compatibility rule: removal, rename, retype, narrowing each fail; growth passes (synthetic pairs) | Architecture | UNIT | P0 | FR-37, C-2 |
| Re-baseline refuses a breaking difference | Architecture | UNIT | P0 | C-2 |
| Reader-declared members equal the request records (Q3 (a)) | Architecture | ARCH | P0 | FR-37, C-1 |
| Subprotocols equal the served versions'; frames under the `v1` rule | Architecture | ARCH | P1 | AR-15, AD-19 |
| Deprecation model, notice period and withdrawal gate (synthetic catalogues) | Architecture | UNIT | P1 | FR-37, C-4 |
| `v1` carries no deprecation header; a deprecated version carries all three with the same body | Slices (existing case) + Architecture (in-process) | INT | P1 | FR-37, C-4 |
| Operations record lists exactly the catalogue's versions | Architecture | ARCH | P1 | FR-37 |
| Token-admission gate uses the Host's predicate (planted) | Isolation (no DB) | ARCH | P1 | FR-35, AD-24 |

- **The suite is slow.** Slices takes about 23 min, and a full run with the browser suite about 45 min. Any new
  container-backed test **must reuse the existing fixtures**:
  - `MigratedDatabaseFixture` / `HostPool` for slice cases, as partials of existing classes;
  - `IsolationWorldFixture` for isolation cases (one more instance is one more database and Host on the process's one
    engine);
  - `SqlServerEngine` as the assembly fixture.

  Add no `SqlServerContainerFixture` and no new engine (`ContainerTopologyGateTests`). Almost everything in this story
  needs **no database**. Keep it that way.
- **ATDD:** build, then confirm the new scaffolds are discovered with a filtered run or `--list-tests`. No full run.
- **Develop:** affected classes while iterating; Architecture whole; Isolation whole once after the route refactor;
  then one full run without the browser suite, in the background.
- **Review:** one final full run including the browser suite.
- Never run two `dotnet test` processes at once. Always pass `--max-parallel-test-modules 1` to a full run.

### Previous story intelligence (8.1)

- 8.1 was a proof story: **gate first, change production only where a gate finds a defect, never loosen an
  assertion.** 8.2 is partly a build (catalogue, middleware, snapshot), but its gates follow the same discipline.
- **The 8.1 sweep found no surface disagreement.** The narrowing list (`ApiNarrowings`) and the Token-admission gate
  hold the API surface's shape. 8.2 must keep both green through the prefix refactor.
- **8.1 refused position members on four Task bodies** (Q2 (a)) and noted "narrowing input is cheap before 8.2's
  snapshot exists". The two bodies it left are ledger `:1438` (Q9 here). This is the last cheap moment.
- **8.1's Q7 adjustment:** registering `AddProblemDetails` put a `traceId` on every refusal and broke byte-identity. It
  used `UseExceptionHandler` with a fixed delegate instead. The same trap applies to Asp.Versioning (Q1, T4).
- **8.1's review patches:** a cell where both surfaces crashed alike passed until `5xx` was failed outright. A gate
  that misses a shape (the `HeaderNames` field load) let a plant through. Every gate here needs an oracle per shape,
  and the compatibility rule needs a pair per breaking kind.
- **Unreadable bodies** answer each reader's own `400` (`UnreadableBodyTests`). Do not disturb the readers beyond Q3
  and Q9.
- 8.1 recorded that `405` is never produced (the fallback answers `404 not-available`) and that a wrong content type
  is the field's `400`, never `415`. An unserved version joins that list.

### Git intelligence

- `4d2f13f` (8.1 review): every Host body reader answers an unreadable body as its own `400`. The readers named in Q3
  were all touched there, so their member constants are fresh.
- `bd934ac` (8.1 develop): `TaskPositionMembers.cs` (reuse for Q9), `TaskCreateBody.cs`, `UnexpectedFailure.cs`,
  `ProblemTypes.UnexpectedFailure`. The spine's AD-4 note of 8.1 is the model for 8.2's AD-19 note.
- `4ba029b` (8.1 ATDD): `HostRouteTable.ReadEndpointsAsync` and `HostEndpoint` (`:1446` lives there),
  `ApiNarrowings`.
- `d32ddff`: epic 7 closed; its ledger entries were re-owned to its retrospective. Leave them, except the dated
  "window closed" note on `:1343`.

### Latest technical specifics

- **.NET 10.0.11**: `System.Text.Json.Schema.JsonSchemaExporter.GetJsonSchemaAsNode(options, type, exporterOptions)`
  is in the shared framework (since .NET 9). Pass `JsonSerializerOptions(JsonSerializerDefaults.Web)` and
  `JsonSchemaExporterOptions { TreatNullObliviousAsNonNullable = true }` so NRT annotations decide nullability (T7).
  Use `TransformSchemaNode` to drop descriptions and keep only type, format, nullability and required-ness. That keeps
  the snapshot about shape, not prose.
- **RFC 9745** (`Deprecation` header, March 2025): the value is a Structured Field Date, `@` followed by Unix seconds,
  for example `Deprecation: @1767225600`. A date in the future announces an upcoming deprecation.
  `Link: <uri>; rel="deprecation"` points to human-readable information.
- **RFC 8594** (`Sunset` header): an HTTP-date, for example `Sunset: Wed, 30 Jun 2027 23:59:59 GMT`. It may be paired
  with `Link: <uri>; rel="sunset"`.
- **Asp.Versioning 10.0.0** (pinned, unreferenced): `Asp.Versioning.Abstractions` 10.0.0 has `DeprecationPolicy`,
  `SunsetPolicy` and their builders. The `Asp.Versioning.Http` 10.0.0 package itself is not in the local NuGet cache,
  so a reference would restore it on first use. Not needed under Q1 (a).
- No OpenAPI package (Q7). No version changes to any pinned package.

### Project Structure Notes

- **New (expected):**
  - `Yello.Contracts/ApiVersions.cs` (catalogue, states, notice constant, withdrawal rule);
  - `Yello.Host/ApiDeprecation.cs` (header middleware driven by the catalogue), and a version-count check beside
    `SpaceScopedRouteCheck`;
  - `tests/Yello.Tests.Architecture/ContractSnapshots/v1.json` (committed data);
  - `tests/Yello.Tests.Architecture/ContractSnapshotTests.cs` (snapshot current, vacuity, re-baseline), with the
    compatibility rule and its oracle, split across partials or helpers to keep analyzers quiet;
  - `tests/Yello.Tests.Architecture/ApiVersionGateTests.cs` (IL literal gate, catalogue rules, deprecation oracle,
    in-process synthetic second version).
- **Changed:**
  - every `Yello.Contracts/*/*Routes.cs`, `Yello.Contracts/Sync/SyncProtocol.cs`;
  - `Yello.Host/Program.cs` (the deprecation middleware beside `ApiNoStore`, and the version-count check beside
    `SpaceScopedRouteCheck`);
  - under Q3 (a), the document body readers expose their accepted members as data;
  - under Q9 (a), `TaskAssigneeEndpoints.cs` and `TaskDescriptionBody.cs`;
  - `tests/Yello.Tests.Isolation/HostRouteTable.cs` (`:1446`), `IsolationCaseListTests` (route-shape gates and
    route snapshot part);
  - `tests/Yello.Tests.Architecture/SyncChannelGateTests.cs` (Q5), `OperationsRecordTests.cs`;
  - Slices partials: the unserved-version case beside `ProjectEndpointTests.cs:582`, the no-deprecation-header
    assertion beside `ActiveSpaceEndpointTests.CacheControl`;
  - `docs/operations.md`, `tests/TESTING-CONVENTIONS.md`, `ARCHITECTURE-SPINE.md`, `deferred-work.md`.
- `Yello.Tests.Architecture` already references `Yello.Host`, `Yello.Contracts` and `Yello.Client`. No new project
  reference is needed. An `InternalsVisibleTo` for one more test project (AC8) is a project-file change, not a new
  project or package.

### References

- `_bmad-output/planning-artifacts/epics.md:203`, `:214`, `:395`, `:489-497`, `:2751-2755`, `:2796-2830`
- `_bmad-output/planning-artifacts/prds/prd-YelloBMAD-2026-08-15/prd.md:119`, `:618-626`, `:899`
- `_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md:136-141`
  (AD-8 and the sync notes), `:231-236` (AD-19 and the 7.4 note), `:336`, `:341`, `:357`
- `_bmad-output/planning-artifacts/ux-designs/ux-YelloBMAD-2026-08-18/EXPERIENCE.md:539`
- `_bmad-output/planning-artifacts/implementation-readiness-report-2026-08-22.md:281`, `:516`, `:650`
- `_bmad-output/specs/spec-yello/SPEC.md:180-181`, `:277`
- `_bmad-output/test-artifacts/test-design-qa.md:75`, `:246`, `:315-316`, `:376-377`, `:531`
- `_bmad-output/test-artifacts/test-design-architecture.md:549-550`
- `_bmad-output/planning-artifacts/sprint-change-proposal-2026-09-13.md`: nothing for 8.2.
- `tests/TESTING-CONVENTIONS.md:964-1008` (sync channel), `:1138-1183` (API parity)
- `_bmad-output/implementation-artifacts/8-1-read-and-write-projects-and-tasks-over-the-api.md`: Q2, Q6, Q7, ledger
  closures, Review Findings
- `_bmad-output/implementation-artifacts/deferred-work.md:419`, `:1431`, `:1432`, `:1438`, `:1446`, `:1451`, `:1343`,
  `:1146`

### ATDD artifacts - red-phase scaffolds already in the tree

**Checklist:** `_bmad-output/test-artifacts/atdd-checklist-8-2-version-the-api-and-deprecate-predictably.md`. It also
lists every stand-in to replace, the Q dependencies and the findings.

| Scaffold | Cases once active | ACs | Today |
|---|---|---|---|
| `tests/Yello.Tests.Architecture/ContractCompatibilityTests.cs` | 35 (19 breaking pairs, 13 growth pairs, a removal beside a different-typed addition, 2 re-baseline) | AC5 | skipped |
| `tests/Yello.Tests.Architecture/ContractSnapshotTests.cs` | 6 | AC4, AC5, AC6 | 1 green (the schema exporter probe), 5 skipped |
| `tests/Yello.Tests.Architecture/ApiVersionGateTests.cs` | 15 (6 broken catalogues, 4 well-formed, 5 facts) | AC1, AC3, AC6, AC7 | 3 green (the literal-scan oracle, every route under `/api/v1/`, `yello.sync.v1`), the rest skipped |
| `tests/Yello.Tests.Architecture/ApiVersionWireTests.cs` | 3 | AC3, AC7 | skipped |
| `tests/Yello.Tests.Architecture/OperationsRecordTests.Versions.cs` | 1 | AC7 | skipped |
| `tests/Yello.Tests.Isolation/IsolationCaseListTests.Versioning.cs` | 24 (route-shape oracle 12, version-set oracle 6, Token admission 2, gates 4) | AC2, AC3, AC4, AC5, AC8 | 20 green (both oracles, the admission agreement and its plant), 4 skipped |
| `tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.Versioning.cs` | 4 (unserved `v2`/`v0`/`x`, upper-case `V1`) | AC2 | green |
| `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.CacheControl.cs` (one method added) | 1 | AC7 | green |
| `tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.PositionBaseline.cs` | 4 (two bodies x two surfaces) | AC8 (Q9) | skipped |

**Supporting test code.**

- `ContractSnapshot.cs` holds the model and the stand-ins for the rule, the generator and the re-baseline.
- `ApiVersionStandIns.cs` holds the stand-ins for the catalogue, the startup check and the middleware.
- `PlantedVersionLiteral.cs` holds the literal gate's plant.
- `HostRouteTable.ReadRouteEndpointsAsync` returns each `HostEndpoint` with its framework endpoint.

**No baseline file was generated.** `v1.json` must come from the dev phase's generator after Q9 lands, never by hand.

**Green today.** These are standing regression gates; keep them green:

- an unserved version is already the boundary `404` byte for byte, with no refusal row;
- `/api/V1` is routed as `v1`;
- `v1` carries no deprecation header;
- every contract route is under `/api/v1/`: 15 classes and 98 paths, not about 22 classes;
- the schema exporter reads nullability, formats and `init` members. Use `JsonSerializerOptions.Web`:
  `new JsonSerializerOptions(JsonSerializerDefaults.Web)` has no resolver;
- the Token-admission copy agrees with `ApiTokenAuthentication.AdmitsTokens`, run by reflection on every real
  endpoint. Ledger `:1446` can close on this gate with no `InternalsVisibleTo` change.

**Activation order.** The riskiest assumption is first.

1. `ContractCompatibilityTests`. The pure rule must tell the four kinds apart, rename from removal and the nullability
   directions, with no false break on growth.
2. `ApiVersionGateTests`, in this order:
   - the catalogue fact;
   - the literal gate, with the route refactor; then Architecture whole, and Isolation whole once;
   - the subprotocol fact;
   - the catalogue theories.
3. `IsolationCaseListTests.Versioning`: the route-shape and version-set gates.
4. `TaskEndpointTests.PositionBaseline` (Q9). It comes before the baseline.
5. `ContractSnapshotTests`:
   - the readers' members (Q3) first;
   - then generate `v1.json`; then compatible, current, vacuity and sorted;
   - then the two snapshot-route facts in Isolation;
   - then plants 1-5.
6. `ApiVersionWireTests` with the middleware, then `OperationsRecordTests.Versions` with the record.

Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected
and the correction recorded in the Debug Log, not deleted.

## Dev Agent Record

### Agent Model Used

Claude Opus 5.5 (claude-opus-5-5), bmad-dev-story, unattended.

### Debug Log References

- **Activation, red and green.** Scaffolds were activated in the checklist's order. `ContractCompatibilityTests` (35) and the `ApiVersionGateTests` catalogue theories went red on the stand-ins' `NotSupportedException` and green on the real rule and catalogue. `ContractSnapshotTests` went red on the missing `v1.json` (4 of 6), then green after the generator wrote it. `OperationsRecordTests.Versions` went red on the missing section, then green. `ApiVersionWireTests` went red on the stand-in middleware. **Q9 was implemented before `TaskEndpointTests.PositionBaseline` was un-skipped**, so its red run was not observed in this phase (the ATDD phase recorded it red while skipped). It is green now: 4 cases, plus the unserved-version, upper-case and no-deprecation-header Slices cases (9/9).
- **Scaffold corrections.**
  - `ApiVersionGateTests`, `ApiVersionWireTests`: the stand-in names `VersionDeclaration` and `VersionState` became `ApiVersion` and `ApiVersionState`. The dates became `DateTimeOffset` at midnight UTC instead of `DateOnly`: `RefusalBoundaryGateTests.No_Domain_or_Contracts_member_is_typed_DateTime_or_DateOnly` refused a `DateOnly` member in Contracts. The wire scaffold's `Midnight` helper became unnecessary and was removed.
  - `ContractSnapshotTests.DocumentReaders`: `TaskCreateBody` was removed (it binds `CreateTaskRequest`, so the record is its declaration). The offer reader is `OwnershipOfferBody`: it moved out of `OwnershipOfferEndpoints` because S1200 (at most 30 class dependencies) failed the build.
  - `IsolationCaseListTests.Versioning`: the two snapshot-route facts now compare the route with its surface and query parameters (`RouteSnapshot.Route`), and report through `RouteBreaks`. Added `Every_write_route_the_Host_maps_under_a_served_version_has_its_accepted_input_in_the_snapshot` and a 5-row oracle for the route check.
  - `SyncChannelGateTests` (existing lock, Q5 (a)): the vocabulary fact now requires every published frame type to remain declared. The shape fact requires every locked member with the same value and allows an added member.
  - `ContractShapes` (found by plant 1): a `[JsonIgnore]` property kept its `JsonPropertyInfo` with no schema, and was reported as "Retyped to any" instead of "Removed". Fixed; plant 1 now reports `Removed`.
- **Plants against the real `v1.json`** (each restored from saved content in a `finally`; the build was green after restore):
  1. `[JsonIgnore]` on `TaskResponse.ProjectId`: `Removed: response TaskResponse: member projectId is gone`. Compatible and current both failed.
  2. `[JsonPropertyName("label")]` on `ProjectResponse.Name`: `Renamed: response ProjectResponse: member name is renamed label`. Both failed.
  3. `ProjectResponse.TaskCount` as `double`: `Retyped: ... taskCount was integer|string and is now number|string`. Strict number handling on `TaskCount`: `Retyped: ... was integer|string and is now integer`. Both failed. The first form tried, strict number handling on the nullable `ProblemResponse.Limit`, was not seen: the exporter still states `integer|string`. The Host writes a number either way, so nothing changes on the wire.
  4. `TaskTitle` longest 200 to 100: `Narrowed: limit TaskTitle.MaxLength was 200 and is now 100`. Both failed.
  5. A new `TaskResponse.Archived`: compatible passed, and current failed with the re-baseline command.
- **Token admission (`:1446`).** `The_admission_agreement_check_reports_a_copy_that_ignores_the_Session_only_marker` is the plant: the narrowed copy disagrees on exactly `ApiNarrowings.All.Count` endpoints, the move among them. Green.
- **`.gitattributes`**: with `core.autocrlf=true` and `text=auto`, a Windows checkout would give `v1.json` CRLF, and the byte-for-byte fact would fail. The snapshot folder is pinned to `eol=lf`.

### Completion Notes List

- Ultimate context engine analysis completed - comprehensive developer guide created.
- **Implemented.** FR-37, AR-26, AD-19, and AR-15's last sentence.
  - `Yello.Contracts.ApiVersions` is the one catalogue. Every route constant and `SyncProtocol.Current` derive from `ApiVersions.V1`. No `/api/v1` literal remains in production code, and the IL gate holds that.
  - The Host refuses a catalogue that breaks a version rule at startup (`ApiVersionCheck`). It writes `Deprecation`, `Sunset` and `Link` on every answer under a deprecated version (`ApiDeprecation`, once in the pipeline). `v1` is `Current`.
  - `tests/Yello.Tests.Architecture/ContractSnapshots/v1.json` was generated by the generator (Architecture parts, then the Isolation route part), never by hand: 67 routes, the response shapes, 41 write inputs, 3 vocabularies, 16 limits and 16 frames. `ContractCompatibility` is the rule, and the re-baseline is additive-only.
  - The assignee and description bodies refuse position members (Q9).
- **Decisions.** Each is reversible and can be cut later.
  - Q1 (a): Asp.Versioning.Http is not referenced. The version is the catalogue's literal segment, and the headers come from one middleware. The AR-1 pin stays; removing it is Lee's call (ledger).
  - Q2 (a): no `v2`. A second version is proved in process in test code only (`ApiVersionWireTests`).
  - Q3 (a): document readers declare `AcceptedMembers`/`RequiredMembers`, gated equal to their records. Bound bodies (`TaskCreateBody` included) are their record. The behavioural corpus (b) goes to sweep.
  - Q4 (a): growth passes the compatibility gate. A separate "current" fact names the re-baseline, which refuses a break.
  - Q5 (a): frames follow the REST rule (growth allowed). `SyncInbound.DispatchAsync` skips an unknown `type`, and STJ ignores unknown members. The exact frame lock is relaxed to "every locked member, same value".
  - Q6 (a): the minimum notice is 90 days. `Link` points to the GitHub URL of `docs/operations.md` §12. Lee confirms (ledger).
  - Q7 (a): no OpenAPI; the snapshot is the published shape. `:1431` is closed.
  - Q8 (a), split: Architecture writes every part but routes; Isolation writes the routes from `HostRouteTable`. One file per version.
  - Q9 (a): `positionKey`/`afterTaskId` in any letter case on the assignee and description bodies is `400 invalid-task-edit`, taken before the baseline. The client sends neither.
  - ATDD readings kept: a dropped vocabulary value, a dropped query parameter and a Token route made Session-only are Narrowed. A dropped limit is Removed. A response member that becomes nullable is Retyped. Deprecation dates are midnight UTC (`DateTimeOffset`, because Contracts may not hold `DateOnly`).
- **Readings.** C1: no change; `{spaceId}` is the first route parameter after the version, gated. C2: Q3 (a). C3: the spine note ends the 7.4 licence. C4: Q1 (a). C5: built to "at most two"; the PRD's "exactly two" is ledgered to Lee.
- **Ledger.** `:1446` closed (Host-predicate agreement gate and its plant). `:1431` closed (Q7). `:1438` closed (Q9). `:419` stays closed (note). Window-closed notes were added to `:1140`, `:966`, `:1439` and `:1343`. New entries: the Asp.Versioning pin (Lee), 90 days and the Link target (Lee), the behavioural input corpus and record-derived nullability (sweep), PRD "exactly two" (Lee), and accepting either subprotocol once a second version exists (epic 8).

- **Tests.** Build: 0 warnings, 0 errors. Architecture 714/714. Isolation whole 947/947. Slices filtered: 9/9. Client, filtered: RealHostBrowserTests, RefusalSurfaceTests, RealHostRefusalNoiseTests and SpaceScopedFirstLoadTests (11/11), plus three DescriptionEditorTests sync methods (3/3). One full run without the browser suite: 3435 total, 3422 passed, 0 failed, 13 skipped (the existing nightly, timing and migration-bundle skips). Log: `artifacts/test-runs/8-2-version-the-api-and-deprecate-predictably-develop.log`.

### File List

- `.gitattributes` (modified)
- `Yello.Contracts/Accounts/AccountRoutes.cs` (modified)
- `Yello.Contracts/Accounts/SessionRoutes.cs` (modified)
- `Yello.Contracts/ApiTokens/ApiTokenRoutes.cs` (modified)
- `Yello.Contracts/Boards/BoardRoutes.cs` (modified)
- `Yello.Contracts/Invitations/InvitationRoutes.cs` (modified)
- `Yello.Contracts/Labels/LabelRoutes.cs` (modified)
- `Yello.Contracts/Lists/ListRoutes.cs` (modified)
- `Yello.Contracts/Memberships/AssigneeRoutes.cs` (modified)
- `Yello.Contracts/Memberships/MembershipRoutes.cs` (modified)
- `Yello.Contracts/Projects/ProjectRoutes.cs` (modified)
- `Yello.Contracts/Projects/ProjectStatusRoutes.cs` (modified)
- `Yello.Contracts/Spaces/OwnershipOfferRoutes.cs` (modified)
- `Yello.Contracts/Spaces/SpaceRoutes.cs` (modified)
- `Yello.Contracts/Sync/SyncProtocol.cs` (modified)
- `Yello.Contracts/Tasks/TaskRoutes.cs` (modified)
- `Yello.Host/Endpoints/OwnershipOfferEndpoints.cs` (modified)
- `Yello.Host/Endpoints/TaskAssigneeEndpoints.cs` (modified)
- `Yello.Host/Endpoints/TaskDescriptionBody.cs` (modified)
- `Yello.Host/Endpoints/TaskEditBody.cs` (modified)
- `Yello.Host/Endpoints/TaskMoveBody.cs` (modified)
- `Yello.Host/Endpoints/TaskProjectMoveBody.cs` (modified)
- `Yello.Host/Program.cs` (modified)
- `_bmad-output/implementation-artifacts/8-2-version-the-api-and-deprecate-predictably.md` (modified)
- `_bmad-output/implementation-artifacts/deferred-work.md` (modified)
- `_bmad-output/implementation-artifacts/sprint-status.yaml` (modified)
- `_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md` (modified)
- `docs/operations.md` (modified)
- `tests/TESTING-CONVENTIONS.md` (modified)
- `tests/Yello.Tests.Architecture/ApiVersionGateTests.cs` (modified)
- `tests/Yello.Tests.Architecture/ApiVersionStandIns.cs` (deleted)
- `tests/Yello.Tests.Architecture/ApiVersionWireTests.cs` (modified)
- `tests/Yello.Tests.Architecture/ContractCompatibilityTests.cs` (modified)
- `tests/Yello.Tests.Architecture/ContractSnapshot.cs` (modified)
- `tests/Yello.Tests.Architecture/ContractSnapshotTests.cs` (modified)
- `tests/Yello.Tests.Architecture/OperationsRecordTests.Versions.cs` (modified)
- `tests/Yello.Tests.Architecture/SyncChannelGateTests.cs` (modified)
- `tests/Yello.Tests.Isolation/IsolationCaseListTests.Versioning.cs` (modified)
- `tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.PositionBaseline.cs` (modified)
- `Yello.Contracts/ApiVersions.cs` (new)
- `Yello.Host/ApiDeprecation.cs` (new)
- `Yello.Host/ApiVersionCheck.cs` (new)
- `Yello.Host/Endpoints/OwnershipOfferBody.cs` (new)
- `tests/Yello.Tests.Architecture/ContractCompatibility.cs` (new)
- `tests/Yello.Tests.Architecture/ContractInputs.cs` (new)
- `tests/Yello.Tests.Architecture/ContractShapes.cs` (new)
- `tests/Yello.Tests.Architecture/ContractSnapshots.cs` (new)
- `tests/Yello.Tests.Architecture/ContractSnapshots/v1.json` (new)
- `tests/Yello.Tests.Isolation/RouteSnapshot.cs` (new)

## Change Log

- 2026-12-13: Story created (bmad-create-story, unattended). Status ready-for-dev.
- 2026-12-13: Developed (bmad-dev-story, unattended). Added the version catalogue, the route derivation, the startup check, the deprecation headers, the `v1` contract snapshot with its compatibility rule, and Q9's position refusals. Updated the spine note, conventions and the operations record. Decisions Q1-Q9 (a), all reversible. Status review.
- 2026-12-13: Code review (bmad-code-review, unattended). 44 raw findings, 33 after merging: 6 patched (inbound frames compared as input, nested request types in the snapshot, account input limits, wider version-literal gate, withdrawal refused by the clock, a requirement id in a comment), 20 deferred as low, 7 dismissed. One full run: 4165 total, 0 failed, 18 skipped. Status done.
