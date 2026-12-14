# Testing conventions

Established by story 1.1, which is the first code in the repository. There was no prior
convention to inherit, so these are the conventions — later stories follow them rather than
re-deciding them.

## The five suites, and which are gates

| Project | Covers | Release-gating |
|---|---|---|
| `Yello.Tests.Isolation` | SM-1 — every isolation case on both surfaces (HTTP and API token) | yes |
| `Yello.Tests.Revocation` | SM-2 — FR-34 | yes |
| `Yello.Tests.Merge` | AD-12 merge conformance | yes |
| `Yello.Tests.Architecture` | AD-21 — the dependency rule, the Role-API ban, the version pins | yes |
| `Yello.Tests.Slices` | use-case slice tests | **no** |
| `Yello.Tests.Client` | the rendered client in a real browser — AD-29's two client-only invariants, NFR-9, and that the application starts at all | yes |

Four gates across the Structural Seed's five projects. The readiness report says "the four test
suites" in one section and "all five test projects" in another; both are correct, and this table
is the reconciliation.

`Yello.Tests.Client` is the **sixth project and the fifth gate**, added by the framework run on
2026-09-07 rather than by the Structural Seed. See "The browser level" below for why it exists
and what conversation preceded it.

`Yello.Tests.Shared` is a sixth project but **not a suite**: it holds the shared
Testcontainers SQL Server fixture and no test cases. It is the one declared variance from the
spine's Structural Seed.

**Later stories add cases to these existing suites rather than creating suites** (AC5). If a
new suite seems necessary, that is a conversation about the architecture, not a project
template.

**Where a `Yello.Client` unit test goes, and why it is not obvious.** The ring table gives
`Yello.Tests.Slices` no edge to `Yello.Client`, and `Yello.Tests.Client` sees only
`Yello.Contracts` — deliberately, because a compile-time edge to the thing under test would let a
case assert against a type instead of against what the browser actually received, which is the
defect that suite exists to catch. So the only suite that can see the client's types is
`Yello.Tests.Architecture`, which references all eight production projects because it has to load
their assemblies. Story 1.4 put `SessionSeamTests` and `ClientStorageBanTests` there for that
reason rather than widening a ring row for a unit test. Widening one is available and is an
architecture edit; it should be taken deliberately, by a story that needs it, not as a side effect.

## Trait vocabulary

CI tiering selects on these filters, so they exist from story 1.1 rather than being
retrofitted. Six names, and only these six (`Tier` added by story 2.9, open question 13 (a); `BurnIn` used by story 7.3):

| Trait | Values | Meaning |
|---|---|---|
| `Suite` | `Architecture`, `Isolation`, `Revocation`, `Merge`, `Slices`, `Client` | which suite the case belongs to |
| `Priority` | `P0`, `P1`, `P2` | selection tier. `P0` is release-gating |
| `Requirement` | e.g. `AR-1`, `AR-2`, `AR-4`, `NFR-1`, `FR-34` | the requirement the case traces to |
| `Assumption` | e.g. `PRD-12-2` — source document, then location within it | the assumption the case hardens into an assertion |
| `Tier` | `Nightly`, `Weekly` | the scheduled stage that runs the case; absent for the PR stage. A tiered case is also `Explicit = true` |
| `BurnIn` | e.g. `100x` | an ordering case to be repeated that many times before it is trusted (story 7.3); it selects nothing on its own |

`Assumption` was unused until story 1.3, which carries the first one: `PRD-12-1`, on
`RegisterAccountHandlerTests.The_Space_is_named_through_the_naming_port_from_the_display_name`.
That assumption — that an Account has a display name its Personal Space is named from — was
**confirmed rather than revised** by Lee on 2026-08-28, which is what readiness issue 5 asks for.
Twelve of the thirteen remain open; the story that confirms one tags its test with this trait.

**The value must name its source document.** The test design documents the selective run
`dotnet test --filter "Assumption~PRD-12"` to find "every test resting on an unconfirmed
assumption", and a trait valued `A-3` never matches it — the tests would be unfindable by the
one command written to find them. This convention previously gave `A-3` as its example, which
was the divergence. `TestingConventionTests` asserts the format now, so a copied-and-adapted
trait cannot drift back.

Cite the `AR` id **and** the `AD` id where one exists. `AR-1 … AR-40` and `UX-DR1 … UX-DR42`
exist only in `epics.md`; the architecture spine numbers `AD-1 … AD-29` and the mapping is not
one-to-one (`AR-21` carries `AD-15`). Story 1.1's gates trace: AR-1 → Stack + Structural Seed,
AR-2 → AD-21, AR-4 → AD-1, AR-35 → Consistency Conventions.

### Selecting on a trait

Verified against the built suite:

```
Yello.Tests.Architecture.exe -list traits          # list every trait pair in the assembly
Yello.Tests.Architecture.exe -trait "Priority=P0"  # simple filter
Yello.Tests.Architecture.exe -filter "/*/*/*/*[Requirement=AR-4]"   # query filter
```

Simple, query and VSTest filtering **cannot be mixed** in one invocation.

## Rules

**One behaviour per test, named for the behaviour.** Test names are sentences with
underscores. The coding standard permits this without a local exemption:
`Opinionated.DotNet.CodingStandards` sets `CA1707` to `none` solution-wide, and its naming
rules report `IDE1006` at `suggestion`, so neither fails a build. Both rules police a public
API surface, and a test method is not one — it is never called by anything but the runner.
The repository no longer carries an `.editorconfig`; the standard is the
`GlobalPackageReference` in `Directory.Packages.props`.

**No `Task.Delay` as a synchronisation mechanism.** Ever. Wait on the condition, not on the
clock — a Testcontainers wait strategy, a completion signal, a polled predicate with a
deadline. The test design calls this "cheaper to enforce as a convention from story 1.1 than
to unpick later".

**A race is controlled, never hoped for - added by story 2.2.** A case about two requests that race
(a creation bound, a key's first use) holds the contended range itself and lets the requests queue on
it: the test opens a connection under the Space's session key, begins a transaction, takes the same
lock the product takes (since story 2.9 the scope's application lock - see below; before it a
`SELECT COUNT(*) ... WITH (UPDLOCK, HOLDLOCK)` range), sends both requests, polls
`sys.dm_exec_requests` with a deadline until both are blocked on any `LCK_M_%` wait
(`TaskWire.WaitUntilBlockedOnALockAsync`), then commits. Wait on "blocked on a lock", not on one wait
type, so a plant that drops the product's hint is caught at the insert instead. Make every racing
Account present in the Space first: an Account's first request in a Space inserts its
`SpacePresence` row, and the second Account's presence count waits on it, which serialises the pair
before they reach the race at all - why story 2.1's case caught its plant only 2 times in 3. Firing two
requests with `Task.WhenAll` and asserting on whatever happened is not a race case.

**When the race is about a read, the test does the other write - added by story 2.3.** Holding the range
proves both writers queue, but a writer that reads without the lock may still be serialised by the
other writer's exclusive key locks and get the right answer by luck (story 2.3's two race cases caught a
removed `UPDLOCK, HOLDLOCK` only one run in three). So the deterministic case holds the range, sends the
one request, waits until it is blocked, then writes in its own transaction what the competing writer would
(`A_Status_edit_reads_the_last_key_of_its_new_column_only_under_the_lock` places a Task at the column's
next key) and commits: a request that read before the lock computes the same key and collides, three runs
in three.

**A race about a lock held between two statements holds the request between them - added by story 2.4.**
When the guarded interleaving is "the request read X, then something changed X before it wrote", holding X
itself cannot show it: a locking read already waits on the other writer's uncommitted change and reads
the right answer (since story 2.9's RCSI, only a read hinted `READCOMMITTEDLOCK` or taken under a lock
waits - an unhinted read sees the last committed version), so removing the hint is caught zero runs in three (story 2.4's
`An_application_racing_a_deletion_that_commits_first_answers_400_invalid_task_labels`). Hold something the
request touches *after* its locked read instead (`A_deletion_racing_an_application_that_has_read_its_Labels_waits_and_answers_409`
holds an uncommitted application of another Label to the same Task), send the competing request, and wait
until it is blocked **or has answered** (`LabelWire.WaitUntilBlockedOrAnsweredAsync`): a product that holds
its lock makes it wait; one that does not lets it through, and the assertions after the release report it.
That case also found a real deadlock the first time it ran - the two writers' locking reads chose
different indexes of one table (a covering alternate key and the clustered key), so their U locks never
met. Name the index in a lock hint that two writers must share (`INDEX(1)`).

**A deletion races every writer on its rows, from both sides - added by story 2.5.** `DeleteWire` plays each
competing writer in the product's own statement shape, so the test and the request meet on one key: the
Project's Tasks lock (since story 2.9 the application lock `Yello/ProjectTasks/{spaceId}/{projectId}`; it was
the range `SELECT COUNT(*) ... WITH (UPDLOCK, HOLDLOCK) WHERE ProjectId = @p`, the bound count's shape - the
name `HoldProjectRangeAsync` is kept), a Task or Project row (`WITH (UPDLOCK, HOLDLOCK, INDEX(1))`), a Status move, a creation's insert, and
the whole deletion held uncommitted. Write both directions for each pair. *The other writer holds, the request
is the deletion* (RACE-T1, T3 (a), T5, P1 (a), P2 (a)): this is where a lock-order cycle shows - RACE-T1 caught
a deletion that took the Task row before the range as a 1205, 3 runs in 3 (the order stands with the
application lock: the Project's lock, then the row). *The deletion holds, the request is
the other writer* (RACE-T2, T3 (b), T4, P1 (b), P2 (b)): this is where a writer answering `200` or `500` on a
row that has gone shows. For the Project, hold the creation **between its statements** - counted under the
range and read its Project, insert not yet sent - and wait until the deletion is blocked or has answered
(RACE-P1 (a)); a deletion that skipped the range commits under it and the test's insert meets 547, 3 runs in
3. A lock hint whose plant is caught 0/3 is recorded as masked with the reason, never deleted
(`deferred-work.md`, story 2.5).

**A move is a key placer that reads its neighbours, so its decisive race is the read race - added by story
2.6.** `MoveWire.HoldMoveAsync` plays a move in the product's shape (the Project's Task range in the count
shape - the Project's application lock since story 2.9 - then the Task row `INDEX(1)`, then the one `UPDATE`), and the existing writers are played by
`DeleteWire` and `LabelWire`, so every pair meets on one key. *The test holds, the request is the move*
(RACE-M1..M3, M4 (a)..M8 (a)); *the move is held, the request is the other writer* (M4 (b)..M8 (b), M4 (b) a
real Status `PATCH` in its own `MAX(CASE…)` range shape). The case
that decides the move's lock order is RACE-M2 (`A_move_reads_its_neighbours_keys_only_under_the_lock`): the
test holds the range, sends a move "after X", waits until it is blocked, then itself inserts a Task right after
X and commits - a move that read X's successor before the lock lands after the new Task or collides with it,
3 runs in 3, and the same case caught the range taken without its hints 3/3. Two moves into one gap held on the
range (RACE-M1) pass even with the range hint removed: the moves then queue on the index at their `UPDATE`, and
jitter keeps their keys apart - the jitter is the second line, so the read race, not M1, is the gate.

**Under RCSI a read that decides a write takes a lock, and the scope locks are application locks - added by
story 2.9.** `READ_COMMITTED_SNAPSHOT` is on in every database (migration `ReadCommittedSnapshot`): an unhinted
read no longer waits on an uncommitted writer, it reads the last committed version. So a check-then-write either
reads after its scope's application lock - every writer that could change what it read takes the same lock first,
so the read, a statement of its own, sees their commits - or carries `READCOMMITTEDLOCK` (`TaskStore.ApplyAsync`,
`ReplaceAsync`'s current set, `IdempotencyStore.FindAsync`). The key placers' and the bound counts' locks are
`sp_getapplock` resources owned by the transaction and named for the Space (`Yello/ProjectsPerSpace/{spaceId}`,
`Yello/ProjectTasks/{spaceId}/{projectId}`), not key ranges: a serializable range locks the first key past it,
which can be another Space's, and a name without the Space lets a request naming another Space's id queue on it
(`BoardPagingTests` PG-16, PG-17, PG-19). A race case holds one with `sp_getapplock` on a holder opened for the
Space (`DeleteWire.HoldProjectRangeAsync`, `HoldProjectsPerSpaceAsync`), and a waiter shows as `LCK_M_X` on
`APPLICATION:…` - `WaitUntilBlockedOnALockAsync` still sees it. The order keeps its shape: the scope's
application lock, then row locks. The Project's lock covers the whole Project, so a hold on it proves
Project-level serialisation, never a column's (`EditRace.HoldColumnAsync` takes the Project lock).

**Randomised data where identity does not matter; fixed where an assertion depends on it.**

**Never a shared email address.** FR-1 makes an Account's email unique, so a shared literal is
a cross-test collision waiting to happen — and it will surface as a flake in an unrelated
suite.

**Cleanup by transaction rollback or container disposal.** Never by delete statements: those
would themselves need an RLS session context to see the rows they are trying to remove, so a
cleanup that "works" may be evidence that isolation is broken.

**An absence assertion must be validated against a planted signal, or it is not a test.** Every
gate story 1.1 ships is an absence assertion against empty projects, so every one of them was
failed on purpose first. See the story's Dev Agent Record for the four results. Any later
story adding an absence assertion does the same.

**No coverage threshold.** None appears in the PRD, the architecture spine, the epics or the
spec kernel. The 80% figure in the test design is explicitly "offered as a proposal for Lee to
accept or drop", and is called "the weakest gate on this list". Do not invent one.

**Comments say why, not when.** In test code as in product code (CLAUDE.md, "Code comments"): a
comment explains why non-obvious code is the way it is - the race it controls, the plant it was
proved against, the framework quirk it works around. No story numbers, AC ids, review dates or
narrative history in a comment; those go in the commit message and the story file. The test's
name and its `Requirement` / `Assumption` traits already carry the traceability. No XML doc
comment that restates the member's name, and keep `<remarks>` to a few lines. This applies to
code you write or change; do not rewrite existing comments as a side task.

## The browser level — blocker B5

`Yello.Tests.Client`, added by the framework run on 2026-09-07. It is the fifth of the five test
levels the test design names and the only one it left unbound: UNIT, INT, ARCH and LOAD all had a
binding, and E2E read "browser, binding per B5".

**The binding is Playwright for .NET**, not a TypeScript `@playwright/test` project. The reasons
are about this repository rather than about Playwright: one `dotnet test` invocation, the same
four-name trait vocabulary CI tiers on, and a version that `Directory.Packages.props` states and
`PackageVersionPinTests` asserts. An npm lockfile would be a second toolchain that none of those
gates can read.

**Adding a suite required a conversation, and this was it.** The rule below — "if a new suite
seems necessary, that is a conversation about the architecture" — was followed rather than
sidestepped. `test-design-architecture.md:315` asks for "the browser-test binding decision, and a
sixth test project"; the alternative of folding the cases into `Yello.Tests.Slices` was considered
and rejected because this suite's entry criterion is a live dev-server process and a real browser,
which nothing else here needs. Decided with Lee on 2026-09-07; the record is in
`_bmad-output/test-artifacts/framework-setup-progress.md`.

### What it needs to run

```
pwsh tests/Yello.Tests.Client/bin/Debug/net10.0/playwright.ps1 install chromium
```

Once per machine, and once per cold CI agent — add `--with-deps` on a CI Linux agent to install
the shared libraries headless Chromium links against. **The browser is pinned by the
`Microsoft.Playwright` version**, so it is as fixed as every other dependency here; that is why
the bundled Chromium was chosen over `Channel = "msedge"`, which would run whatever Edge the
machine happened to have.

**No container.** `Yello.Client` is a standalone WebAssembly application served as static files,
so this suite needs no SQL Server for its own cases and belongs in the **PR tier** despite being a
browser suite. Cases that need a signed-in Session drive the API **faked at the network edge** - see
"Signed-in cases: the API faked at the network edge" below - so they still start no Host and no
engine. Only `RealHostCollection` starts the one engine.

**The published client, not the build output.** `ClientSurfaceFixture` runs `dotnet publish
Yello.Client` in the test assembly's configuration at start-up and serves the output through
`PublishedClientHost`, the way Static Web Apps serves it, with the deploy's
`appsettings.Production.json`. It is what ships, and trimmed it boots in about half the time of the
build output. The publish rebuilds the client when its sources changed, so a case never boots stale
client code, whatever was built before.

**One server, one browser, classes in parallel.** `ClientSurfaceFixture` is an assembly fixture.
Each test class is its own collection, and up to four run at once
(`[assembly: Parallelization(MaxThreads = 4)]` in `AssemblyInfo.cs`). Each case gets a fresh browser
context, which is the isolation boundary: its own cookies, storage and locale. Cases in one class
still run one at a time. So a case must not depend on another class's state, and a wait must name the
condition it needs: a neighbour's boot can delay any render. Cases that measure time, or what the page
holds, run in `BrowserTimingCollection` (`DisableParallelization = true`), after the parallel classes.
Four is measured: six ran the machine out of memory, because every context holds its own WebAssembly
runtime.

### What it asserts today

Eight cases: two claims across the four locales in `BrowserLocales`. That the application starts
and renders the routed page with no error banner, and that `<html lang>` is the culture the client
resolved — computed from `CultureSelection` against `SupportedCultures`, never a literal, so a
second translation moves the expectation on its own.

**Per locale, not once.** `SupportedCultures.All` has one entry, so iterating it would run each
case once under `en` — which is exactly the run that misses culture-conditioned startup defects.
The four locales are browser inputs chosen for the paths they take, not Yello's resource set.

### Signed-in cases: the API faked at the network edge

Story 1.7 (open question 5, option a). `FakeYelloApi` answers every `/api/v1/**` request the page
makes with `page.RouteAsync`, on any origin, with the CORS headers a credentialed cross-origin
request needs - so the WebAssembly client signs in, lists its Spaces, switches and signs out in a
real Chromium with **no Host, no database and no container**. The rules:

- **Bodies are `Yello.Contracts` types, paths are contract routes.** A contract change breaks the
  fake as well as the Host, rather than leaving a fake that answers a shape nobody serves.
- **Every request is recorded**, so a case can assert a request was *never* made (AC10: no
  Space-scoped request for an id the switcher did not list).
- **Hold an answer with a `TaskCompletionSource`, never with `Task.Delay`** (`HoldAsync` /
  `Release`), to assert what is on screen while a response is outstanding.
- **An optimistic edit is tested hold, assert, release, assert - added by story 2.3.** Arm the hold
  (`HoldTaskEditAsync` holds the *next* edit only), make the change, await the hold's arrival, assert the
  new value is already on the card and in the panel while the request is out (AC1's ordering, the one 2.1's
  non-optimistic rename rejected), then release it admitted, refused (`ReleaseTaskEditRefused`) or
  unanswered (`ReleaseTaskEditUnanswered`, a connection reset) and assert the value stays or reverts with
  its copy. A case about two attributes holds the first edit and lets the second be answered, so a revert
  is proved to go to the attribute's last *admitted* value, not to the display before either edit.
- **A browser plant needs no extra build step.** The suite publishes `Yello.Client` when it starts, and
  the publish rebuilds the client from its current sources, so a planted component is in the client the
  cases boot.
- **What it does not prove**, stated in its remarks: the real Session cookie across origins, the
  real preflight, and anything the Host decides. Those are story 1.9's.
- **Never wait for a client-side navigation with Playwright's URL wait.** Its default waits for
  the `load` event, which a history-API navigation never fires, and even with `WaitUntil = Commit`
  it hung intermittently on navigations that had already happened (story 1.7 measured it: the
  address and the DOM both on the destination, the wait still pending at 30 s). Poll the page's own
  `location.pathname` (`SpaceSwitchingTests.WaitForPathAsync`), or wait on what the destination
  renders.

### Drag: pointer and touch gestures - added by story 2.7

`DragTests` (pointer) and `TouchDragTests` (touch) drive the Board's drag; `DragHarness` holds what
they share.

- **A pointer drag is Playwright's mouse**: `Mouse.MoveAsync` to the grab point, `DownAsync`, a
  move past the drag-start distance (the 10px slop token), then `MoveAsync(x, y, new() { Steps = n })`
  to the target and `UpAsync`. Before releasing, **wait for the drop zone to be in the expected
  slot** (`DragHarness.WaitForDropZoneAsync`): the slot reaches the page through .NET, one render
  behind the pointer, and a release that races it drops into the previous slot.
- **A touch gesture is the Chrome DevTools Protocol.** Playwright's touchscreen only taps. Open the
  context with `hasTouch: true` (`ClientSurfaceFixture.OpenAsync(locale, timezoneId, hasTouch)`), then
  `context.NewCDPSessionAsync(page)` and `Input.dispatchTouchEvent` with `touchStart`, `touchMove`
  and `touchEnd` (`DragHarness.TouchAsync`, `SwipeAsync`). It runs through Chromium's real input
  pipeline, so a pan begun on a card really scrolls the column or the Board. A second finger is a
  `touchStart` naming both points. Chromium only - the only browser the suite runs.
- **Poll the drag state; never sleep.** A lift is waited for by polling the card's
  `task-card--lifted` class. "Never lifted" is asserted once the page's own `performance.now()` is
  past a window measured from the press (`WaitPastLastPressAsync`), against a `MutationObserver`
  installed before the press that records every element gaining the class (`ObserveLifts`, which
  also stubs `navigator.vibrate` to count haptic pulses).
- **A case that must move before the long-press threshold lengthens it first.** The module reads
  `--motion-long-press-threshold` at each press, so a style tag (`LengthenThresholdAsync`) gives the
  case a 1,000ms window instead of racing 320ms against a loaded machine. The lower bound of a lift
  is then measured on the page's clock (press to lift >= threshold).
- **Long-press cases run in `BrowserTimingCollection`** (`DisableParallelization = true`, the same
  `ClientSurfaceFixture`): they measure time, so nothing else in the process competes with them.

### Keyboard: the Board's composite - added by story 2.8

`KeyboardTests` drive the Board from the keyboard; `KeyboardHarness` holds what they share (and
`TextSpacingTests`' mid-carry case uses it too).

- **Wait for the keyboard module before the first key.** `js/board-keys.js` attaches after the
  Board's first render, asynchronously, and a key pressed before then is the browser's alone.
  `KeyboardHarness.WaitForKeysAsync` polls by dispatching a cancelable `ArrowUp` on the Board's one
  tab stop (the first card, top of its column, where `↑` moves nothing) until the module prevents
  it. Never a sleep.
- **Wait for the panel's single-line module before Enter in its title field.** `js/single-line.js` is
  imported after the Task panel opens, and an Enter pressed before then puts a line break in the
  textarea, which the field shows as a space. `KeyboardHarness.WaitForSingleLineAsync` polls a
  throwaway field outside the app until the module prevents its Enter. The panel-opening helpers call it.
- **Start each key sequence from a known focus.** Either `ResetFocusAsync` (blur, then focus the
  body - `BoardTests`' idiom) before a Tab sequence, or `FocusCardAsync(title)` before arrows. Then
  `PressAndFocusAsync(key, expected)` presses and polls where focus is, named by
  `FocusedAsync`: a card's title, `actions:{title}`, `column:{Status}`, or `TAG:{accessible text}`.
- **Assert `defaultPrevented` from a window listener.** `RecordKeys` adds a bubbling `keydown`
  listener on `window`, which runs after the Board's, and records whether each Space was prevented;
  it also counts each `Escape` that reaches the document, so a carry's Esc that escaped the Board is
  caught.
- **Force right to left with `dir="rtl"` on `<html>`** after the Board loads. No product locale is
  right to left, and the module reads the Board's computed direction at each key.
- **Observe announcements with a `MutationObserver`.** `RecordAnnouncements` records, in
  `window.__said`, each non-empty text a polite region changes to. A region set to the same sentence
  again does not change and records nothing - the defect `LiveAnnouncement` closes - so "said twice"
  is `WaitUntilSaidAsync(sentence, 2)`. Two sentences said before one render are joined in one entry,
  and the wait matches either.
- **Hold → assert → release → assert** for every keyboard drop, as for the picker and the drag.

### Viewport and the pager - added by story 2.11

`SmallViewportTests` drive the Board at each breakpoint; `TextSpacingTests` and `TouchDragTests` carry
the pager's 1.4.12 and touch cases.

- **State the viewport in every case** with `SetViewportSizeAsync`. The suite's sizes are 320×256
  (1280×1024 at 400% - Playwright cannot apply page zoom, and the CSS viewport is what 1.4.10
  measures), 375×667 (a phone), 1024×800 (the middle band, with five Statuses so the row scrolls) and
  1280×800 (the wide band). The default context is 1280×720. The breakpoints themselves are 48em and
  80em (768px and 1280px); `47.9375em` is 767px.
- **Wait for the tablist before acting below 768px.** The CSS hides every unselected column from the
  first paint, but the tablist and the `tabpanel`/`hidden` ARIA appear only once `js/board-keys.js`
  has measured the viewport and told the Board, after its first render. Wait for
  `main [role='tablist']`.
- **Select a tab before acting in a hidden column.** A hidden column is `display: none`: its cards
  have no box and cannot be clicked, focused or dragged to. Click its tab (or focus a tab and press
  the arrows, `Home` or `End`), then wait until `[role='tab'][aria-selected='true']` names it. An
  existing case that relied on a second column being visible at 320px must do this first. Reading a
  hidden column's titles with `AllTextContentsAsync` still works.
- **The 1.4.10 measurement** is `SmallViewportTests.Reflow`: `document.scrollingElement` must not be
  wider than its client, and no element in `main`, the context bar or an open dialog whose
  `overflow-x` is `auto` or `scroll` may be wider than its client. Run it in every tab and with the
  Task detail panel open.
- **Force right to left with `dir="rtl"`** on `<html>` after the Board loads, as for the keyboard: the
  pager's arrows and the drag's direction mirror; the Status order never does.

### Two tabs and an Account switch - added by story 3.2

`SpaceSwitchCarryOverTests` holds both shapes.

- **Two tabs are two pages in one `IBrowserContext`.** Open the second with `context.NewPageAsync()`,
  so the pages share cookies and storage as real tabs do. Two contexts share nothing by construction
  and prove nothing. Give each page its own `FakeYelloApi`, seeded with the same Space and Project
  ids, and install each on its own page: the fake records requests per page, so a case can assert
  that tab 2 never asked about the Space tab 1 left. Task ids differ per seed, so look a Task up in
  the fake of the page that shows it.
- **Each tab is its own WebAssembly runtime.** A `static` field is therefore per tab, and the two-tab
  case cannot catch one. What it proves is that nothing crosses tabs through the browser.
- **An Account switch is a sign-out and a sign-in on one page, with no reload.** Sign out through the
  bar and wait for `/sign-in`. Then change the fake's identity: clear and refill `Switcher` and
  `Roles` with the second Account's Spaces. Then sign in through the form. Take `api.Requests.Count`
  at sign-out, so the requests after it can be checked for order (the switcher before any
  Space-scoped request) and for any id of the first Account.
- **A listed Space that refuses its arrival** is `FakeYelloApi.ArrivalRefusals[spaceId] = 409` (the
  concurrent-Sessions bound), `403` (a capability refusal) or any other code (`404`).

### Why it exists

Story 1.3 shipped the first rendered surface and closed with 136 tests passing. The client did not
start, in any browser, in any locale. All 136 read a *file*; nothing loaded the page. That gap is
not at the margin of what a suite claims — it is the difference between an application that works
and one that cannot start.

### The plants, and the one that found a real hole

Run 2026-09-08, per the planted-signal rule below.

| Plant | Caught |
|---|---|
| The 2026-09-01 defect re-armed — culture assigned after the runtime booted | yes — all 8 |
| Routed heading demoted from `h1` to `h2`, which also breaks `FocusOnNavigate` | yes — all 8 |
| An exception after the first render, unhiding the framework error banner | yes — the 4 boot cases, and not the other 4 |
| `DocumentLanguage` writing `data-lang` instead of `lang` — the feature disabled entirely | **no, at first** |

The fourth is the one worth reading. `index.html` hard-codes `lang="en"`, every locale resolves to
`en` while there is one neutral resource set, so `"en" == "en"` held with the feature switched
off — a vacuous assertion of precisely the kind this suite exists to catch, sitting inside this
suite. The fix is in the test rather than the product: the served document's pre-boot `lang` is
rewritten to `und` before the page loads, so the asserted value can only have come from the
client. The plant fails now, and the case asserts that its own rewrite actually matched — an
inert rewrite would put the hole straight back.

## The Host process is served over HTTPS — added by story 1.4

`HostProcess.CreateStartInfo`, behind `HostProcess.RunAsync`, `RunningHost` and `HostPool`, starts
`Yello.Host` on `https://127.0.0.1:0`, not `http`. That is not a
preference and it is not about realism for its own sake.

AC5 requires the Session cookie to carry `Secure`, so the Host sets
`CookieSecurePolicy.Always` — and **ASP.NET Core's antiforgery system refuses outright to issue a
token when that policy is set and the request is not an SSL request**:

```
The antiforgery system has the configuration value AntiforgeryOptions.Cookie.SecurePolicy = Always,
but the current request is not an SSL request.
```

Found on 2026-09-18 by running story 1.4's endpoint tests over http, where it arrived as a `500`
with an empty body and took eleven of fourteen cases down with it. **The framework was right and
the test was wrong.** Weakening the policy to `SameAsRequest` would have made the suite pass by
removing `Secure` from a production cookie — AC5 traded for convenience.

Two consequences for anyone writing a case here:

- **It needs the .NET development certificate** (`dotnet dev-certs https`). It does **not** need it
  trusted: the client sets a `ServerCertificateCustomValidationCallback` scoped to the loopback
  address it started the Host on, so a cold CI agent needs the certificate created and nothing else.
- **The framework's cookie container is off** (`UseCookies = false`), and every cookie is attached
  by hand — `WireSession` does it. Two reasons: a container attaches the Session cookie invisibly,
  so a case asserting a request was authenticated could pass without anyone having said which cookie
  carried it; and .NET's `CookieContainer` refuses to store a `Secure` cookie at all when the
  response arrived over `http`, which is how this was going to fail next.
- **A Token request attaches no cookie** (story 1.8). `WireSession.GetWithTokenAsync`,
  `PostWithTokenAsync` and `DeleteWithTokenAsync` send `Authorization: Bearer` and nothing else —
  no cookie and no anti-forgery header, whatever the session holds — so a case asserting a Token was
  served cannot pass because the Session cookie rode along. The bearer value is sent unvalidated, so
  a malformed one reaches the Host as written. `GetWithTokenAndCookiesAsync` attaches both and exists
  only to prove a request carrying both is authenticated by the Token alone; use it for nothing else.

**A second lesson from the same run, and it was a product defect rather than a test one.** ASP.NET
Core binds an anti-forgery token to the identity it was issued to, so a token minted while anonymous
is refused once a Session exists. Three sign-ins in one Host process produced one processed log line
instead of three, because the second and third never reached the endpoint. `SessionState.SignedIn`
now drops the token so the next request fetches a fresh one, and
`SessionSeamTests.Signing_in_drops_the_token_that_was_issued_to_an_anonymous_caller` is the
regression test. A case that signs in and then posts again must re-fetch the token.

## Comparing two code paths' durations — blocker B3

`Yello.Tests.Shared/DurationIndistinguishability.cs`, added by story 1.3. Use it; do not
improvise a second one. `test-design-architecture.md:113` assigns B3 to "stories 1.3 and 1.6" and
it blocks P0 test I-7 — 1.3 needs it for AD-23 (a duplicate registration must be indistinguishable
from a new one *in duration*), 1.6 for AD-3 (a refusal must not reveal whether the thing refused
exists), and 1.9 reuses it on both surfaces.

The four things it fixes, so nobody re-decides them: **21 samples per arm**, the **median** (not
the mean — one GC pause moves a mean by more than the effect being measured), **20% of the slower
median** as the tolerance, and a **server-side** measurement point timing the operation and
nothing around it. Samples are **interleaved**, which matters more than it sounds: measured while
choosing story 1.3's password work factor, whichever arm ran first read about 2.5× too fast,
because the CPU is on turbo before sustained load pulls the clock down.

**What it cannot do, stated so nobody reaches for it wrongly.** It is not a side-channel analysis.
It is built for an enormous effect — a skipped password hash removes ~270 ms from a ~275 ms
operation — and a few microseconds of difference from an early string comparison passes it
comfortably.

**Its oracle is a permanent test, not a note in a story record.** `RegistrationDurationTests`
holds both the real assertion and a planted one that skips the hash and requires the method to
tell the two paths apart. Keeping the plant as a test is what stops a later story widening the
tolerance to quiet a flake and quietly disarming the assertion beside it.

**Story 1.4 reused it and kept the pattern**, in `PasswordVerificationDurationTests`: the real
assertion is that verifying against *no stored hash* costs what verifying against a wrong one
costs — AD-23 on the sign-in path — and the plant is a verifier that returns early when there is
no hash, which is `if (account is null) return Fail();` written one layer down. **That class takes
no database fixture, deliberately.** xunit builds a class fixture before any test in the class
runs, so a container-backed class fails entirely when the runtime is down, including cases that
never touch a database — and the whole of AC4's duration guarantee is decided by the hasher, which
needs no rows.

## Outbox and email - added by story 4.1

The Host sends mail through an outbox (AD-10): the row is written in the request's own transaction and sent after the
commit, at process start, or on the next authenticated request. There is no timer.

- **The recording sender is a folder, not a fake.** Every wire suite starts `Yello.Host` as a separate Production
  process, so no test can swap a service in it. The Host's file-drop sender is the recording sender instead. It is
  chosen whenever `Email:DropFolder` is set (story 4.1, Q13 (a)). A case that reads mail creates a `MailDrop` and passes
  `mail.With(settings)` to `HostProcess.RunAsync`. `MailDrop.WaitForEmailToAsync(address)` waits on the file system with
  a deadline, never a sleep. Each file is the exact JSON the Host would post to ACS. A case that reads mail stays on
  `HostProcess.RunAsync`: a pooled Host (`fixture.Hosts`) cannot take settings of the case's own.
- **Every Host has a sender.** The Host refuses to start without one, so `HostProcess.CreateStartInfo` sets
  `Email__DropFolder` to `MailDrop.Unread` and `Email__Sender` by default. An in-process Host (`HostRouteTable`) passes
  the same two settings as arguments.
- **Scope mail assertions to the case's own addresses.** Each Host sweeps the whole outbox of its database at start, so a
  row another case left unsent (a seeded claim, for example) can land in any later case's drop. Assert "one email to
  this address", never "one email".
- **Same-transaction enqueue.** Prove it with a forced rollback after the enqueue: an `AFTER INSERT` trigger on
  `IdempotencyRecord` that throws for the case's own key, dropped in a `finally`. Then assert no Invitation, no outbox row
  and no email, and anchor it with a later issue that is sent.
- **Seeding an unclaimed row.** `WireDatabase.AddOutboxRowAsync` writes a row as a crash leaves it, never claimed or
  claimed n minutes ago by the database clock. The table has no policy and no Space column (Lee's Q6), so it needs no
  session key. Seed it before the Host starts to test the process-start sweep, and after sign-in to test the piggyback
  sweep on the next authenticated request.
- **No timers.** `RefusalBoundaryGateTests.No_production_code_runs_on_a_timer_or_as_a_hosted_service` still holds. The
  dispatcher is a singleton started by a commit, by `ApplicationStarted` or by request traffic.
- **Never assert on the token or the address in a log except by absence.** Both are secrets in logs (NFR-6, I-17).

## Memberships, addresses and attribution - added by story 4.4

- **Addresses are shown in two lists and read by named types.** Only the Membership list and the Invitation list carry an
  email address in a response contract (`Only_the_Membership_list_and_the_Invitation_list_carry_an_email_address`), and
  only named stores read `Account.EmailAddress` or `NormalizedEmailAddress`
  (`Only_named_types_read_an_Accounts_email_address`). A new reader or a new carrier is a decision, not a test edit.
- **Attribution never reads a live Account name.** Authored content shows the name captured at authoring time
  (`Invitation.IssuerName`, `TaskDescriptionChange.AuthorName`). Resolving a current name globally would carry a later name
  change into a Space the reader no longer shares with that person (`EXPERIENCE.md:156`). Only the Membership list reads
  `Account.DisplayName` live, for current Members (Lee's 4.4 Q5 (a)). Two gates hold the readers:
  `Attribution_never_reads_a_live_Account_name` by type, and `Attribution_reads_a_live_Account_name_only_in_named_methods`
  by method, so a second reading method in an admitted type is caught.
- **Seed through the product where the case is about Membership.** An Admin, Member or Viewer joins through an Invitation
  at that Role, accepted (4.3). Seed directly (`WireDatabase.AddMembershipAsync`, `SpaceSeeding`) for bulk, for a
  `MembershipChanged` count (the accept publishes its own), and for a second Membership of one address (the mail drop
  returns the first email to that address). Record which.
- **`MembershipChanged` is observed through its log line**, `MembershipChangedPublished`, carrying the Account and the Space
  ids. Count lines that name the case's own ids.
- **S-2 after every Role operation.** `WireDatabase.SpacesNotHoldingExactlyOneOwnerAsync` over the case's own Spaces - the
  class database is shared, and earlier cases leave Spaces with no Owner on purpose.
- **The product-join helper has one copy per harness.** `ActiveSpaceEndpointTests.JoinedThroughTheProductAsync` (Slices,
  `WireSession`), `IsolationCases.JoinedThroughTheProductAsync` and `RevocationCases.JoinOwnersSpaceAsync` (`ProductActor`,
  which also hold each address, name and token as a secret for the row's log check). The shared parts are `InvitationWire`
  and `MailDrop`; reuse the helper of the harness you are in rather than adding a fourth.
- **The matrix is proven through the product** by one Slices theory,
  `ActiveSpaceEndpointTests.Each_matrix_row_governs_Memberships_that_arrived_through_the_product`: one representative route
  per capability some endpoint declares, an Owner who created the Space, an Admin, Member and Viewer who accepted
  Invitations and a Member demoted to Viewer, on both surfaces, with the expectation read from `RoleCapabilityMatrix.Decide`.
  `RefusalBoundaryGateTests.The_matrix_theory_covers_exactly_the_capabilities_endpoints_declare` reads the theory's route
  table (`new MatrixRoute(Capability.X, ...)`, one per line): the first endpoint for a capability with none today fails it
  until its route joins the table. `SpaceBoundaryPipelineTests` stays the fast, seeded pipeline-level proof.
- **The Role header (`RoleHeader.HeaderName`) is the pipeline's.** It carries the judged Role on every `2xx` and `403`, never
  on a `404`; `Exactly_one_production_type_writes_the_Role_header` holds the single writer. In the browser suite the fake
  echoes `Roles[space]` in it on every Space-scoped answer, so a case changes `api.Roles[space]` and lets the tab make one
  ordinary request to learn a drop; it never re-arrives to learn it. Order (narration before removal) is proven with a
  `MutationObserver` log, never by waiting. Selectors in such a log carry no ancestor (`.task-card__actions`, not
  `main .task-card__actions`): a removed node is detached by the time the observer reads it, so an ancestor never matches.

## Expiry is reached only by seeding the past (R12)

- **No clock a test controls makes a row expire.** The shared actionable predicate (`OfferPredicates`) compares
  `ExpiresAt` with `SYSDATETIMEOFFSET()` inside the statement itself. A fake `TimeProvider`, a `Task.Delay` or the
  browser's clock cannot move it, and waiting for a real expiry is days.
- **A case reaches expiry by writing a past `ExpiresAt` measured from the database clock**:
  `(await wire.DatabaseNowAsync()).AddMinutes(-1)`, never `DateTimeOffset.UtcNow`, which can disagree with the container's.
- **Prefer moving a product-made row**: `WireDatabase.SetInvitationExpiresAtAsync` and
  `WireDatabase.SetOwnershipOfferExpiresAtAsync`, each a raw `UPDATE` of `ExpiresAt` alone under the Space's own key. Insert
  a raw expired row (`AddOwnershipOfferAsync(..., "Pending", past)`, `AddInvitationAsync`) only when no product path can make
  it, and say so in the case. A raw row skips the guarded insert, so it proves less.
- **The helpers live in `Yello.Tests.Shared`**, outside the production assemblies the state-writer gates scan, and they
  write `ExpiresAt`, never `State`. Expiry is computed on read; nothing writes it, and a test must not either.
- **Such cases carry `Assumption = "PRD-12-3"`** (the seven-day window), or the Invitation counterpart.
- **Browser cases fake the `ReadAt`/`ExpiresAt` pair** the API sends and set Playwright's `Clock` far from it, so a case
  proves the client counts from the server's clock and never from its own.

## EF Core migrations need a hand-editing pass

`dotnet ef migrations add` scaffolds a migration that **fails this build**: `IDE0005`, `IDE0161`,
`MA0197`, `CA1861` and `S138` all fire on the generated file. Fix them by hand — a file-scoped
namespace, real documentation on the type instead of `<inheritdoc />`, composite index columns
lifted into static fields, and `Up` split so no method exceeds 80 lines. None of it changes an
executed statement.

Do **not** add `// <auto-generated />` to silence it. EF writes that marker into the
`.Designer.cs` and the model snapshot — which is why those two are exempt — and deliberately not
into the migration, because that is the file it expects a human to edit. Story 1.3's carries
hand-written row-level-security DDL, so claiming it is generated would be false. There is no
narrower lever either: this repository has no `.editorconfig` on purpose, so a per-folder
analyser exemption would mean forking the standard.

**Every migration must work with the revision before it (expand/contract, story 1.10).** The deploy
runs the migration job while the previous revision is still serving. So add columns as nullable or
with a default, and drop or rename only in a later release. A migration that breaks the running
revision is a defect. Migrations are applied by the bundle in Azure and by the AppHost's `migrate`
resource under `aspire run`. The Host never applies them: `MigrationAtStartupGateTests` fails the
build on a production call to `Migrate`, `EnsureCreated` or `IMigrator`.

## The shared container

`Yello.Tests.Shared` holds one Testcontainers SQL Server fixture. Never an EF Core in-memory
provider: it cannot exercise row-level security, which is what NFR-1 rests on. Never SQLite
either, including `:memory:` — no `CREATE SECURITY POLICY`, no `SESSION_CONTEXT`, so it fails
the ban's *reason* while passing its letter. The ban is enforced by a gate rather than a
convention: neither has a central version, so a project referencing one fails to restore.

The image comes from `Directory.Build.props` (`YelloSqlServerImage`), stamped into every
assembly as metadata and read by both the fixture and `Yello.AppHost`. It used to be a literal
in each, which let the suites and local orchestration run different engine builds with nothing
in the repository changing. A gate asserts no source file states it literally.

**One engine per test PROCESS, a database per test CLASS - settled by story 1.9.**
`SqlServerEngine` (`Yello.Tests.Shared`) is an xunit v3 **assembly fixture**: each suite that needs
SQL Server declares `[assembly: AssemblyFixture(typeof(SqlServerEngine))]` exactly once, and xunit
creates one instance per test assembly, which under Microsoft.Testing.Platform is one per process.
It starts the container on first use, not at assembly start, so the classes that need no database
(the inverted-guard cases, the probes, the gates) never wait for one. Each class then takes a
**database of its own** on it: `MigratedDatabaseFixture` (Slices) and the isolation and revocation
worlds call `CreateDatabaseAsync`, which creates `yello_{guid:N}` and hands back a connection string
whose `Initial Catalog` names it, and drop it at the end. Classes share the engine and nothing else;
`SharedEngineDatabaseIsolationTests` proves that rather than assuming it.

A full `dotnet test Yello.slnx` therefore starts **at most 5 SQL Server engines** - one each for
Slices, Isolation, Revocation and Client, plus at most one private engine kept where a test's
subject needs one - and `ContainerTopologyGateTests` holds that budget: no test class constructs
and starts `SqlServerContainerFixture` outside a named list, and each suite using the engine
declares exactly one assembly fixture. Every engine is capped at `MSSQL_MEMORY_LIMIT_MB` 2048.

**Keep one test class short enough to run in parallel.** xunit runs the cases of one class one after
another, and runs classes in parallel. A class that keeps growing becomes the critical path of its
suite: `ActiveSpaceEndpointTests` reached 464 wire cases, ran 20 of the 21 minutes of Slices alone, and
was split (2026-12-14) into an abstract base and nine sealed classes. The base,
`ActiveSpaceEndpointTests`, holds the fixture, constants and helpers, and its partial files keep their
names. The cases live in `ActiveSpaceInvitationTests`, `ActiveSpaceInvitationAcceptanceTests`,
`ActiveSpaceOwnershipOfferTests`, `ActiveSpaceOwnershipSettlementTests`, `ActiveSpaceMembershipTests`,
`ActiveSpaceRemovalTests`, `ActiveSpaceTaskAndRoleTests`, `ActiveSpaceSyncTests` and
`ActiveSpaceResolutionTests`, each with a database of its own on the same engine. Add a new case to the
class whose area it covers, put a helper that other classes need in the base, and when one class passes
about three minutes in the profile, split it again. To profile, run the suite's executable with
`-xml <file>` and add up the `time` of each class's tests.

**Measured, 2026-10-24.** Before: thirteen engines started concurrently (ten class fixtures, three
direct constructions), a 7.9 GB Docker peak, 0.63 GB of host memory left at the low point, and the
Rancher backend timing out mid-run ("timed out dialing Hyper-V socket"), which failed 62 Slices
tests. After: **four** engines (Slices, Isolation, Revocation, Client), a **3.4 GB** Docker peak,
and the full run green with the browser suite in the same run (504 total, 503 passed, 1 skipped).
Story 2.1 added no engine; its new cases ride the same four (see its Debug Log for the counts).
The Slices suite alone starts one engine and peaks at about 1 GB. Host memory is not the cleaner
measure on this machine - Chromium, the editor and the WSL VM move it more than the tests do - so
the Docker peak is the number to compare.

`MigratedDatabaseFixture` is still a **wrapper** for the reason it always was: xunit builds a class
fixture *before* any test in the class runs, so an unconfigured runtime is recorded as
`UnavailableReason` and each test opens with `Assert.SkipUnless(fixture.IsAvailable,
fixture.UnavailableReason)`. A runtime that is **configured but dead** is different and **fails**:
the engine pings the daemon first (`SqlServerContainerFixture.ProbeContainerRuntimeAsync`) and
throws with the probe's reason. Skipping SM-1 silently on a dead runtime would be a vacuous gate.

**The pooled-connection cases need no engine of their own.** SqlClient keys pools by the exact
connection string, so `Max Pool Size=1` on a class's own database is its own pinned pool on the
shared engine. Those cases (`Slices/PooledConnectionIsolationTests` and
`Isolation/PooledConnectionCaseTests`) run in a collection with `DisableParallelization = true`.

**Story 1.4 deliberately kept two classes away from the database**, and the reason still holds:
`PasswordVerificationDurationTests` and `AuthenticateAccountHandlerTests` need no rows, so they
take no fixture and run on a machine with the container runtime down.

**Startup is bounded.** The fixture fails after five minutes rather than hanging
(`YELLO_CONTAINER_STARTUP_TIMEOUT_SECONDS` raises it for a cold image pull), captures the
container log on failure, and exposes `IsContainerRuntimeAvailable()` so a suite can skip with
a reason instead of erroring when no container runtime is configured. Its wait strategy is
`MsSqlBuilder`'s own `sqlcmd` probe, deliberately not overridden: `WithWaitStrategy` *replaces*
the strategy list, so substituting a port check trades engine readiness for "1433 is bound",
and SQL Server binds the port well before it accepts logins. Measured on this repository's
image, the gap between the two is roughly 16 seconds.

`Yello.Tests.Shared` is also the mechanism for asserting a **migrated schema**. Story 2.6 owns
risk R7 — AD-15's `Latin1_General_100_BIN2` collation is irreversible, because
`ALTER DATABASE … COLLATE` is unsupported on Azure SQL — "with the schema assertion seeded in
1.1". Story 1.1 seeds the fixture and writes no schema assertion, because there is no schema.

## Runner

`xunit.v3` 4.0.0 depends on `xunit.v3.mtp-v2 [4.0.0]`: **Microsoft.Testing.Platform is the
only runner.** Test projects are `OutputType=Exe`. `Microsoft.NET.Test.Sdk` is deliberately
absent and a gate asserts it stays absent — there is no VSTest path, and on the .NET 10 SDK
the VSTest target refuses outright.

`dotnet test` is opted into MTP via `global.json`:

```json
"test": { "runner": "Microsoft.Testing.Platform" }
```

Not via `dotnet.config`. Without this, `dotnet test` fails before running an assertion.

### The zero-tests trap

MTP exit codes: `0` success, `2` at least one test failed, **`8` the test session ran zero
tests**, `9` minimum execution policy violated. MTP is strict by default where VSTest tolerated
an empty run.

Note the failure mode precisely: the **build succeeds** and `dotnet test` returns 8. The suites that are still
genuinely empty therefore carry:

```xml
<TestingPlatformCommandLineArguments>$(TestingPlatformCommandLineArguments) --ignore-exit-code 8</TestingPlatformCommandLineArguments>
```

`--minimum-expected-tests` is the wrong lever; it governs exit code 9.

**Remove that property from a suite the moment it gains its first test.** Left in place, it
also swallows a genuinely empty run — so a filter typo or broken discovery would pass silently
as "zero tests", which is exactly the signal it is masking on purpose.
`Yello.Tests.Architecture` does not carry it and must stay strict.

That is a gate, not a request: `TestingConventionTests` asserts that a project carrying the
switch contains no test methods, and that a test project without it has some. It used to be a
comment in each project file — one which named this exact risk and then did not prevent it,
in a repository whose stated bar is that "a rule that relies on discipline is not a rule here".
`Yello.Tests.Slices` has already come off the switch, having gained the shared-fixture smoke
test.

One quirk worth knowing: running a suite's `.exe` **directly** uses xunit's own console runner,
which returns 0 for zero tests and does not understand `--ignore-exit-code`. The exit-code-8
behaviour belongs to MTP mode under `dotnet test`. Verify exit codes the way CI will.

## Commands

```
dotnet restore
dotnet tool restore     # installs the pinned Aspire CLI (Aspire.Cli 13.6.5, local tool)
dotnet build Yello.slnx
dotnet test Yello.slnx --no-build --max-parallel-test-modules 1   # the gate: one module at a time
dotnet test --project <proj> --no-build -- --filter-class "<Namespace.Class>"   # while iterating
dotnet aspire run       # local orchestration, from Yello.AppHost
```

A full run takes 25-30 minutes on the development machine. Iterate on the affected classes of one
project and make one full run at the end; run it in the background, never two `dotnet test`
processes at once. CLAUDE.md ("Build, run, verify" and "Test memory budget") holds the policy and
the reason: each container-backed project starts a 2 GB SQL Server, and WSL is capped at 8 GB.

`dotnet test Yello.slnx` is the gate. As of story 1.9 it runs **504 tests: 503 passing, 1 skipped** (the
legacy-factor duration case): **187** architecture, **221** slice, **44** client, **35** isolation
and **17** revocation. Since story 7.1 Merge has cases too (the AD-12 conformance suite, below) and no
longer carries the `--ignore-exit-code 8` switch; `Yello.Tests.Architecture` asserts that only empty suites may.
Isolation, Revocation and Merge are strict (`ReleaseGatingSuiteTests`): no ignored exit code, so one
failing row fails the run with exit code 2. (Story 1.4 closed at 235; story 1.3 at 136.)

**A configured but dead container runtime FAILS fast; an unconfigured one SKIPS.** Story 1.9 made
the guard probe the daemon: `SqlServerEngine` pings it
(`SqlServerContainerFixture.ProbeContainerRuntimeAsync`, a 15-second deadline) before it starts an
engine, and fails every container-backed class with the probe's reason - including the Rancher
remedy - instead of letting each one time out against a dead socket. No runtime configured at all
is still a skip with a reason. The history below is why the split is where it is.

**Before story 1.9, 22 of the slice tests needed a container runtime, and with none reachable they
FAILED - they did not skip.** Measured on 2026-09-10 with Rancher Desktop stopped: `dotnet test` on the slice suite
reports **74 total, 52 succeeded, 22 failed, 0 skipped**, every failure a
`Failed to connect to Docker endpoint at 'npipe://./pipe/docker_engine'`.

> **Corrected at code review on 2026-09-10, and this is the second time this claim has been
> wrong in the same direction.** The text said a stopped runtime "reports 136 total with 22
> skipped, and stays green", while disclosing that the number came from reading the skip guards
> rather than from a run. The story's own baseline had already contradicted it — story 1.3 records
> that on this machine with the Rancher backend stopped, the baseline run was "83 total / 80
> passed, the 3 failures being container-dependent Slices tests". The mechanism is
> `SqlServerContainerFixture.IsContainerRuntimeAvailable()`, which only checks that
> `MsSqlBuilder…Build()` does not throw — a configuration-level check that performs no I/O. A
> configured-but-dead backend therefore reports available, the skip guard passes, and the
> container start fails afterwards. **Making the guard probe the daemon is the fix** - taken by
> story 1.9, as described above. A stopped runtime is still a red suite, now with a precise
> message, and that is still the honest expectation to hold.

Note that the 22 are not evenly distributed: xunit constructs a class fixture before any test in
the class runs, so a container-backed *class* fails entirely — including any test in it that never
touches a database. That is why `DurationIndistinguishabilityTests` is a separate class from
`RegistrationDurationTests`.

## The isolation and revocation suites - added by story 1.9

**Every case is a row of data, and every row states what every surface gets.**
`Yello.Tests.Isolation/IsolationCases.cs` and `Yello.Tests.Revocation/RevocationCases.cs` are single
declared lists. Each row names its route (a `Yello.Contracts` pattern constant, never a literal), and
an expectation for **each** member of `IsolationSurface` (`Yello.Tests.Shared`): `Session` is the
Session cookie plus the anti-forgery header on a state-changing request, exactly what the browser
sends; `ApiToken` is a bearer and nothing else. There is no "not applicable": a Token on a
Session-only route is the no-credential `401`, byte for byte, and the row says so. The theory data is
generated as `cases x surfaces`, each row named "case id / surface". A case never branches on the
surface; it reads its expectation from the row.

**Three gates hold the list.** A row with no expectation for a surface fails as a gap
(`SurfaceGaps`, both suites). Any `/api` route the real Host maps with no row fails as a gap,
except a short named list (registration, sign-in, sign-out, the current Session, the anti-forgery
token, the unmatched fallback), each with its reason, and each still mapped - **so a new Space or
Account route needs an isolation row on both surfaces before the suite goes green**, whatever its
parameter is called. The route table is read from the Host's own endpoint data source, in process,
not from a hand list, and a row must send a request on the route it names. A row pending a later story names that story and a reason, and fails the suite
once the story reaches `review` (it may stay pending while the story is `backlog`, `ready-for-dev` or
`in-progress`; any other status fails). Story 2.1 Q1 (c) corrected this from "leaves `backlog`", which
turned the suite red at the create-story commit, before anyone could convert the row. The gate's
oracle runs against synthetic rows, so it does not depend on how many real rows are pending.

**The harness is shared, and seeds through the product.** `HostProcess` and `WireSession` moved from
the slice suite into `Yello.Tests.Shared`, beside `RunningHost` (one Host process per test class, with
a log cursor that waits for the request-finished line of every request a case sent),
`ProductActor` (register, sign in, read the Personal Space, issue a Token - all over HTTP) and
`WireDatabase` (raw SQL only for what no endpoint does yet: the refusal record, a second owned Space,
Membership removal, Space and Account deletion, a Role change). Each class gets a world: a database
of its own on the process's one engine, migrated, and a Host on it.

**A slice case shares its class's Host by default.** Booting a Host takes about 3.3 s, and a process
per case was most of the slice suite's run time. `HostPool` (`fixture.Hosts` on
`MigratedDatabaseFixture`) starts the real `Yello.Host` once for each class and settings set, and
gives each case a fresh client with no cookie container. It is still the real process, so
`Program.cs` still runs. A case uses `HostProcess.RunAsync`, which starts a process per case, only
when it needs one of these:

- the Host's log (`HostPool` returns none);
- settings of its own (a `MailDrop`, a rate limit, a session lifetime);
- state that only a fresh process has: the process-start outbox sweep, the first-request refusal
  purge, or a cold start.

A pool holds at most two Hosts and throws on a third settings set, so per-case settings cannot leave
idle processes running until the class ends.

**A row that writes sends a body** (story 2.1). `ProductActor.SendAsync(surface, method, path, body,
headers)` carries JSON and any extra header - an `Idempotency-Key`, say - on either surface: the
Session surface still adds the anti-forgery header on an unsafe method, and the Token surface still
sends the bearer and nothing else. `HoldsProjectNamed` adds a Project name to the actor's secrets, so a
Project name in the Host's log fails I-17 like any other secret; seed Projects after the case's log
cursor, so the requests that create them are inside the checked slice.

**Every row ends with its own slice of the Host's log checked** for every password, Token plaintext,
Session cookie value and Space name the world has held (I-17, AC10), anchored on the Host's
request-finished line - the Hosts these suites start log those lines through configuration, which
the product's own level does not. Every refusal is compared as bytes against its anchor (an absent
Space on the same surface, or no credential), and every absence is anchored on the actor reading its
own Space first.

**Timing rows run alone and read the Host's own figure.** `DurationIndistinguishability` has one
method and two measurement points: the caller's round trip (`CompareAsync`) and a duration each arm
reports itself (`CompareMeasuredAsync`); the isolation timing rows feed it the elapsed time from the
Host's request-finished line. A permanent oracle (the boundary refusal against the unmatched-path
fallback, which records nothing) must read as distinguishable on both surfaces. The timing and
pooled-connection rows run in collections with parallelisation disabled.

**A Space-scoped not-found is held to a floor - added by story 2.2 (Q7 (a)).** The boundary `404`
writes an `AccessRefusal` and the in-Space not-found (an id that matches nothing in one's own Space)
writes nothing; measured on the Board route, the gap was 10.6-28.8% on a Session and 11.8-15.2% on a
Token, and one run in three failed the 20% tolerance. `NotAvailableFloor` now holds every `404` a
Space-scoped route answers to `SpaceBoundary:NotAvailableFloorMilliseconds` (50 ms by default), and
the gap measures 0.1-1.2%. The unmatched fallback is outside the floor, so the permanent oracle still
separates (93-99%). A timing row that passes only because both arms sit on the floor is the point:
the floor is the product's equaliser, and it is what the row proves is in place.

**The real browser against the real Host** is `Yello.Tests.Client`'s `RealHostCollection`: the dev
server first, then a Host with `ClientOrigin` set to the client's origin, on a database on the
suite's one engine, with `appsettings.Development.json` answered by `page.RouteAsync` carrying the
Host's address - the only fake there. Chromium keeps the Host's `SameSite=None; Secure` cookie from
`https://127.0.0.1` on an `http://127.0.0.1` page, so the client is not moved to https. A case that
needs the running client's session-end path navigates in-app (`Blazor.navigateTo`), because a reload
boots a client that never held the Session.

**One Account holding several Spaces - added by story 3.4.** `IsolationWorld.OwnerOfTwoAsync` registers
a fresh Account, creates its second Space through `POST /api/v1/spaces` (so the Space has its default
Statuses), issues a Token per Space, and populates both Spaces through the product with randomised
names. `IsolationWorld.OwnerElsewhereAsync(role)` makes an Owner of one Space a Member of another
Account's Space at a lesser Role, through `WireDatabase.AddMembershipAsync` (raw SQL, because
Invitations do not exist until Epic 4). `ProductActor.InSpace` is the same Account seen from its other
Space; it shares the Session and every secret, so I-17 checks both Spaces' names and Tokens. A row
whose Token is bound to another Space of the same Account uses `IsolationVector.TokenOwnOtherSpace`,
and a gate requires one such row for every Space-scoped route a Token reaches.

**A row can carry an assumption - added by story 3.4 (AC14).** `IsolationCase` and `RevocationCase`
have an optional `Assumption` (for example `PRD-12-2`). The generated theory row carries it as an
`Assumption` trait on every surface (`TheoryDataRow.WithTrait`), so
`dotnet test --project tests/Yello.Tests.Isolation/Yello.Tests.Isolation.csproj -- --filter "Assumption~PRD-12"`
selects `ISO-DELETE-SPACE-OWN` on both surfaces, and the same filter on Revocation selects
`REV-SPACE-DELETED-BY-OWNER`. `TestingConventionTests` checks a row's value as it checks a method's
trait.

**Account-scoped creation - added by story 3.1.** `POST /api/v1/spaces` runs on one unit of work holding
both session keys (`SpaceCreationScope`), so its cases live in `Yello.Tests.Slices` in the
existing `ActiveSpaceResolutionTests`, on the `ActiveSpaceEndpointTests` base (no new engine or fixture type).

- **Seeding N Memberships for the bound.** Register through the product, then add Memberships with
  `SpaceSeeding` - one block per Space, the `Space` row and its one `Membership` in the same unit of work
  under that Space's key (the `BLOCK AFTER INSERT` predicate), cycling the Roles, because every Membership
  counts (`SeedMembershipsAsync` in `ActiveSpaceEndpointTests.CreateSpace.cs`). The Personal Space counts,
  so "at 49" is the Personal Space plus 48 seeded. Count under the `AccountId` key with an explicit
  `WHERE AccountId` (`MembershipCountOfAsync`). `WireDatabase.AddOwnedSpaceAsync` seeds no Statuses (story
  3.1 open question 10 (b): `Yello.Tests.Shared` cannot read `DefaultStatusSet`); a case that needs a Space
  exactly as creation makes one creates it over the wire.
- **Making two creations overlap.** Take the product's own lock, `Yello/SpacesPerAccount/{accountId:D}`, on
  a connection of the test's own inside a transaction (`sp_getapplock`, Exclusive, Transaction owner; an
  application lock is not a row, so it needs no session context), send both creations, wait until both are
  blocked (`TaskWire.WaitUntilBlockedOnALockAsync`, which reads `LCK_M_%` waits), then commit. Planted by
  removing the product's lock: the race case and the other-Account case both fail.
- **Another Account never waits:** with A's lock held, B's creation must answer without anything being
  released (`LabelWire.WaitUntilBlockedOrAnsweredAsync`), anchored on A's own creation then waiting on it.

## The merge conformance suite - added by story 7.1

`Yello.Tests.Merge` is AD-12's contract for `ITextMergeStrategy`: what may sit behind the port is whatever passes it. It
needs no container and runs in seconds.

- **The binding point.** Every conformance fact takes its strategy from `Candidate.Strategy`, which calls
  `TextMerge.CreateStrategy()`. The case bodies live in `Conformance/MergeCases.*.cs` as static methods taking an
  `ITextMergeStrategy`, and no case names a production type. Admitting a different candidate changes the factory and no
  assertion.
- **Never assert an order the requirement does not fix.** Two concurrent inserts at one place must end in the same order
  everywhere; which comes first is the algorithm's choice. Workloads use unique glyphs (`Glyphs`) and count them
  (`Ledger`), so survival, duplication and resurrection are read without reading the merge's order.
- **The falsification double.** `Falsification/WholeFieldLastWriterWins` implements the port as whole-text,
  timestamp-wins. `LastWriterWinsFalsificationTests` runs the same case bodies against it: it must fail the different-region
  and offline cases on an assertion, and it must pass the lone-editor and refusal cases, so its failures are about merge
  semantics and not a broken double. It is a standing gate: a case that LWW starts to pass no longer discriminates.
- **The network harness.** `Network` holds per-replica inboxes the case drains as sent, reversed or shuffled, so a change
  can arrive before the one it depends on. Isolation loses traffic both ways; reconnection recovers it only through
  `ChangesMissingFrom(Version)`, never by copying text.
- **Seeds and replay.** `Properties/InterleavingHarness` generates seeded sessions of 2 to 10 replicas with inserts,
  deletes, replaces, partial deliveries, duplicates and partitions. A failure is shrunk to its minimal trace and its message
  names the seed. Add a failing seed to `InterleavingPropertyTests.RecordedSeeds` for good, and replay it alone with
  `A_recorded_seed_still_holds`.
- **Budgets.** The PR run explores 200 sessions (seeds 1-200). `InterleavingNightlyTests` explores 5,000 more as
  `Tier=Nightly`, `Explicit = true`, from `nightly.yml`. `MergeBudgetTests` (in `MergeTimingCollection`, a
  `DisableParallelization` collection) holds the native-runtime p95s: one remote change on a 20,000-character description
  within 16 ms, and a five-minute reconnection exchange within 1 s. The browser's figure is measured where the editor is.
- **Workload sizes** are an assumption recorded in `Workload`: a working description of up to 20,000 characters; five
  minutes offline is 1,500 edits per editor; ten editors make 200 concurrent edits each.
- **Later stories add cases here and never fork the suite.** A new merge-level behaviour (the log, compaction,
  reconnection, the editor's admit or reject) gets a case body in `MergeCases`, a fact bound through `Candidate`, and a
  `Requirement` trait. A second conformance suite, or a case written against a concrete merge type, defeats AD-12.

## A Task's description - added by story 7.2

- **One projector.** `Task.Description` is written only by `TaskDescriptionStore`'s projector, inside the transaction that
  appends to `TaskDescriptionChange` (`Only_the_projector_writes_a_Tasks_description`, and its raw-SQL half). A case never
  sets the column to arrange a state: it sends a batch made by a replica of the real strategy
  (`TaskDescriptionSliceWire.NewEditor`), so the log and the projection agree.
- **Changes, never text.** Every batch is encoded changes and a version (`TaskDescriptionWire.Body`). Compare a projection
  written by two editors with the text the log rebuilds to (`RebuiltText`), and assert each editor's text present, never
  its position.
- **The compaction threshold is a Host setting**, `TaskDescription__CompactionThreshold` (default 500). A case that crosses
  it lowers it on the class's second pooled settings set (`CompactionConfigured`), never a third.
- **M-11 is the compaction gate.** `Compaction_keeps_every_authored_change_row_and_its_time_and_the_projection_rebuilds_from_the_snapshot`
  asserts that every change row's bytes, author, name and time survive each crossing, that per-author counts hold, and that
  only the superseded snapshot is ever deleted.
- **Races hold the Task row** in the store's shape (`HoldTaskAsync`) and wait on `LCK_M_%`; the read race appends a
  competing change in the holding transaction, so an append that read the log before its lock is caught.
## The sync channel - added by story 7.3

- **A socket against `RunningHost`.** `SyncWire.ConnectAsync` opens a `ClientWebSocket` over loopback https with the
  same loopback-only certificate callback as `HostProcess.CreateClientHandler`, the held cookies attached by hand, the
  client's `Origin` (`SyncWire.ClientOrigin`) and the subprotocol. A Host the channel is opened against is started with
  `ClientOrigin` configured (`SyncWire.WithClientOrigin`); without it every upgrade is refused. A refused upgrade is read
  as an ordinary response with `SyncWire.RefusedAsync`. Every route, code, reason and problem type comes from
  `Yello.Contracts.Sync` and `ProblemTypes`, never a literal.
- **Nothing waits for time.** "Nothing was answered" is read by draining to the close (`SyncSocket.DrainToCloseAsync`);
  the idle case lowers `Sync__IdleLimit` rather than waiting 75 s. A receive carries a deadline only so a broken server
  fails the case instead of hanging it.
- **The upgrade's request-finished line is written only when its socket closes.** Close every socket before reading a log
  slice (`await using` does), and do not count socket upgrades as harness requests: they do not go through the
  `HttpClient`'s handler, so `RunningHost`'s log reads do not wait for them.
- **Orderings are forced by the Memberships lock.** The description append takes `Yello/Memberships/{spaceId}` Shared
  before the Task row, and a removal takes it Exclusive, so a case holds one side (`HoldTaskAsync`, or the lock in a test
  transaction) and waits on `LCK_M_%` (`TaskWire.WaitUntilBlockedOnALockAsync`) for the other; never on a delay. The three
  ordering cases carry `[Trait("BurnIn", "100x")]`.
- **A restart is a kill.** The harness stops a Host by killing its process, which sends no close frame; the `restarting`
  close on `ApplicationStopping` is held by `SyncLeaseRegistryTests` over a real loopback socket pair.
- **The registry's race is forced with its own hook.** `SyncLeaseRegistry.BeforeAdmission` runs between the editors count
  and the admission; the case starts the second join there and waits until it is queued on the gate
  (`SyncLeaseRegistry.Contending`) or done, never on time.
- **The third surface.** `IsolationSurface.Sync` is every isolation and revocation row's third member. `Http(onBoth, sync)`
  states the two HTTP surfaces and the channel separately; a loop that sends a request on every surface loops over
  `IsolationSurfaces.Http`. `ProductActor`'s body-carrying `SendAsync` and `GetDetachedAsync` throw for `Sync`. The
  contract's `SyncFrameCatalogue` names the REST route each inbound frame is equivalent to (`join` to the description
  state route since story 7.4, `changes` to the change route): a row on one of those routes runs a real socket (`SyncFrameRefused`,
  `SyncFrameServed`), and every other row's channel expectation is `NoFrameReaches`, checked against the catalogue and
  sending nothing. `Every_route_a_frame_reaches_is_mapped_and_its_rows_run_a_socket` keeps the two in step. A revocation
  row's Sync step holds two connections across its event (`SyncWatch`): a watched one that only reads, and a writer
  joined to a Task. After the event the writer's next `changes` frame is not persisted and not answered and the writer
  closes with the row's code. On a row whose event goes through the product (`SyncEnded.Pushed`) the watched connection
  is closed by the push before anything is sent on it; on a raw-SQL row (`SyncEnded.OnTheNextFrame`) nothing is pushed
  and only the next frame meets the change. The correctness theory asserts the close, never its time; the time is
  `RevocationTimingTests`' (see "Revocation timing" below).
- **An HTTP/2 upgrade is a second shape of the same request** (story 7.8). A browser that speaks HTTP/2 to the Host opens
  the socket with an extended `CONNECT` (RFC 8441), so the channel's route is mapped for `GET` and `CONNECT`.
  `SyncWire.ConnectOverHttp2Async` opens it that way, and
  `The_upgrade_over_HTTP_2_reaches_the_channel_as_the_HTTP_1_1_upgrade_does` holds it.
- **The browser suite fakes the channel with `page.RouteWebSocketAsync`** (`FakeYelloApi.Sync.cs`), installed by
  `FakeYelloApi.InstallWithSyncAsync` where a case needs it (a page load that unloads a routed socket breaks Playwright
  1.62's connection, so it is not installed for every case), and backs `join`, `changes` and `arrived` with the same per-Task replica
  of the real strategy the REST description routes use. Each fake socket serves its frames one at a time, in order.

## Several editors of one description - added by story 7.4

- **Two pages share one channel through `FakeSyncHub`.** A case makes one hub, installs each page's `FakeYelloApi` with
  `InstallAsync` (not `InstallWithSyncAsync`) and routes each page's socket to the hub with `hub.ConnectAsync(api, page)`.
  The hub holds one real-strategy replica per Task (seeded from the first API's `Descriptions`), editing leases per socket,
  admits strictly as the Host does and relays only what it appended. `Insert` and `Delete` play a third editor anywhere in
  the text, relayed or (`relay: false`) left for the next answer's `missing`; `EndTask` sends `task-deleted`;
  `HoldEveryChangesFrame` holds every `changes` frame until it is cleared. Single-page cases keep `FakeYelloApi`'s own
  channel.
- **Latency is injected by the hub, never by the test.** `Upstream` and `Downstream` delay each frame by its own due time
  (sent time plus the delay), keeping each socket's order both ways; a case never sleeps to make time pass.
- **The two NFR-3 budgets are measured on the page.** The local budget is a frame count (Lee's decision, 2026-11-30): a
  frame loop counts animation frames, and at p95 the first `requestAnimationFrame` after the `input` handlers must be the
  first frame after the `keydown`, over 100 keystrokes at 20,000 visible plus 20,000 deleted characters with every frame
  held. Milliseconds are printed beside the same keystrokes into a plain and an empty textarea, but not asserted: the wait
  for the next frame alone is ~16 ms at p95. The remote budget (300 ms at p95) is composed: the browser half is page
  to page on the hub with 25 ms each way (`timeOrigin + now()` on both pages), and the server half is `changes` sent to
  `arrived` received over the real Host in `DescriptionConvergenceTimingTests`. All are `Tier` Nightly and `Explicit`, in a
  `DisableParallelization` collection, and print their figures.
- **A refusal is planted, not timed.** Strict admission's refusals are reached by building a change on one the server
  never held; the origin binding by an exact copy of another editor's replica. Neither waits for anything.

## Who else is here (Presence) - added by story 7.5

- **The hub fans Presence out as the Host does.** `hub.ConnectAsync(api, page, membershipId)` names the page's person: the
  hub sends each page the Task's whole state with that Membership left out, a snapshot after the welcome, and
  `PresentElsewhere(taskId, ...)` adds people with no page. A single page uses `api.SendPresence(taskId, others...)` on
  `FakeYelloApi`'s own channel, which records `present` and `absent` with every frame and answers neither.
- **The debounce and the heartbeat are driven by Playwright's clock.** Install `page.Clock` before the page loads and
  advance it with `RunForAsync`; it drives Blazor's `Task.Delay` (the 5 s settle, the 3 s and 30 s heartbeat). Nothing
  sleeps. Install the announcement recorder after the panel opens, because the Presence region lives in the panel.
- **The P-8 bounds are asserted at default settings, by the clock, in a `DisableParallelization` collection**
  (`PresenceTimingTests` in `SyncTimingCollection`). A case may lower `Sync__PresenceSilence` to check behaviour, never
  the bound.
- **Absence is proved against a plant.** "No email in the panel", "nothing said for a card" and "no `presence` frame in
  the other Space" each first show their detector catching a planted address, announcement or same-Space signal.

## Across a disconnection - added by story 7.6

- **The channel is dropped through the fake, never by a navigation**, which would break Playwright's routed socket.
  On one page: `api.DropSync()` closes the routed socket without a close frame (the client sees close code 1001),
  `KeepSyncDown` refuses every reconnect until it is cleared, `CloseTheNextSocket` closes the next one with a code and a
  reason, `CloseSync` closes the open one, `SendRawSync` sends a frame verbatim and `AnswerPings = false` leaves pings
  unanswered. On the hub: `Drop`, `KeepDown` and `BringUp` per page.
- **Each way reconciliation fails has its own control.** `RefuseTheNextJoinAtTheBound` and
  `RefuseTheNextJoinAsNotAvailable` answer the next `join`; `RefuseEveryChangeInTheNextBatch` refuses every change of the
  next `changes`; `FailTheNextBatch` answers nothing and closes; `HoldChangesFrameAsync` and `ReleaseChangesFrame` hold one
  `changes` until released. The hub's `RelayACorruptChange` admits a change and relays bytes no replica can read, which is
  the only way to force a re-bootstrap: the merge holds a change that arrives before its cause (`RelayAheadOfItsCause`)
  and converges without one.
- **Other people's writes arrive as `tasks-changed`.** `api.SendTasksChanged(ids...)` and `hub.TasksChanged(ids...)` send
  it as the Host does, to every page, the writer's included.
- **Every window and debounce is crossed with `page.Clock`, never by sleeping**: the 1 s grace, the backoff, the 10 s
  answer deadline, the silence deadline, the 5-minute window and the 5 s summary debounce. Install the clock before the
  page loads. Where the next step waits on something the clock must reach, advance it in steps until a condition holds
  (`RunUntilAsync`), with a deadline in real time.
- **A read that fails without a refusal** is the held read released with another status (`HoldSpaceReadAsync`,
  `ReleaseSpaceRead`), and every such case has a control proving that a `404` still shows "Not available.".

## When access ends - added by story 7.7

- **Removal and Session end arrive as close codes, queued behind what was already sent.** `FakeSyncHub.Close(page, code,
  reason)` closes after the frames already queued, so a burst that ends in `4403 access-ended` is a real burst.
  `api.CloseSync(code, reason)` closes the one page's socket at once.
- **Removed while disconnected is `KeepSyncDown` plus `ArrivalRefusals[space] = 404`.** A browser socket hides the
  upgrade's status, so the client reads the active Space once per failed attempt before `welcome`; the `404` on that read
  is what resolves it. A case that wants a tab idle (no request at all) gives it a channel (`InstallWithSyncAsync`):
  without one, each failed attempt reads the Space.
- **A Task deleted under an open panel** is `api.SendTaskDeleted(taskId)` for a page that joined the Task and
  `api.SendTaskDeletedToThePresent(taskId)` for one only present on it (a Viewer, or a Member who never typed).
- **A Role from an older request** is `HoldSpaceReadAsync` with `ReleaseSpaceReadCarrying(role)`: only the held answer
  carries the older Role, so a read the client sends meanwhile is never made to look stale.
- **The order "purge, then announce" has a plant**: deferring `ActiveSpaceState.Purge` in `AccessEnding` by one macrotask
  past `AccessEnded.Show` turns `A_burst_ending_in_4403_discloses_nothing_of_the_Space_after_the_banner` red, through a
  `MutationObserver` that records the page's whole text at every mutation once the banner is in it. Swapping the two calls
  within the same synchronous turn stays green and is not a valid plant: Blazor renders the whole handler at once, so the
  observer never sees the banner beside Space content. What the case guards is that no render shows both.
- **Server races still wait on `LCK_M_%`**: the Invitation accept against a Space deletion, and a request past the
  boundary against a removal of its Member, never on timing.

## Revocation timing - added by story 7.8

- **The clock.** NFR-2's live-session clause (within 1 s of the transaction boundary) is measured by the case's own
  `Stopwatch`, started immediately before the event's mutating request (`SyncWatch.ActStartingAsync`, called by every
  product-driven event helper after its setup and anchors) and read when the watched connection's close has been
  received (`LiveSessionClause.MeasureAsync`). It measures more than commit to close, never less, so a pass is a true
  pass, and no clock is shared between processes. The limit is the fixed `RevocationCases.LiveSessionLimit`
  (`TimeSpan.FromSeconds(1)`): never a setting, never moved per row. The figure is written to the case's output.
- **Pushed rows only.** `RevocationCases.PushedRows` is every row whose Sync step is `SyncEnded.Pushed`: the nine
  product-driven rows. The raw-SQL rows publish nothing, so nothing could ever close an idle connection there; they keep
  the next-frame close and are never timed. `The_pushed_rows_are_the_product_driven_rows_and_include_the_ownership_transfer`
  holds the list. The watched connection must send nothing between the act and the close (`SyncSocket.SentCount`).
- **Alone.** `RevocationTimingTests` runs in `RevocationTimingCollection` (`DisableParallelization`) on a
  `RevocationWorldFixture` of its own. Its theory carries `[Trait("BurnIn", "100x")]`; the 100x run is made once, by
  hand, and recorded with its distribution (max, p99, median) and its failures, never as part of every run. No retry, no
  timeout tolerance and no "rerun once" in the suite: CLAUDE.md's rerun rule covers an engine that failed to start or a
  process killed for memory, never a timing failure.
- **Hold and send.** `A_held_edit_never_reaches_the_Space_once_the_event_ends_the_channel` runs every Sync row with an
  edit made in a replica of its own on a third connection before the event and sent only after it
  (`SyncWatch.HoldEditsAcrossAsync`, `SendHeldAsync`); on a pushed row the writer also has a change in flight at the act.
  After the event the held change is not answered and not persisted on the ended connection; a remaining Member's REST
  read never shows it (`SyncWatch.RemainsAfter`); a reconnect is refused at the upgrade (`404` for a lost Space, `401`
  for a Session end), refused `insufficient-role` for a Viewer, and admitted as a new write at a Role that still edits
  (an Admin made Member, an Owner made Admin). The rolled-back removal persists its held edit, which shows the machinery
  is not vacuous.
- **The real browser.** `RevocationLiveSessionTests` (Client, `BrowserTimingCollection`, its own `RealHostFixture`, real
  time, no `page.Clock`) routes the page's socket through `SyncProxy`: `page.RouteWebSocketAsync` with
  `ConnectToServer()`, forwarding every frame both ways and the server's close with its code and reason, and holding
  the page's `changes` frames so the typed text is provably unsynchronised. The clock runs from just before the
  removal or demotion request to the rendered effect ("Access ended." with the text `readonly`, or the field gone). Then
  the held frames are released: after a removal the server socket has closed and takes nothing; after a demotion they
  reach the reconnected Viewer socket and each is refused `insufficient-role` for the held Task, counted from the
  release. The evidence is the database and the Owner's REST read.
- **The two-Host oracle.** `A_second_Host_fails_the_live_session_clause_and_still_discards_the_next_frame` starts a second
  `RunningHost` on the timing world's database, holds the watched socket there and commits the removal through the first.
  The measurement must report no close within the limit (a check that can never fail is not a test), and still no close
  a full limit after the removal answered, so a slow removal cannot pass it. The next frame on the second Host is still
  discarded `4403`. It tests the measurement; one replica is the architecture.
- **The structural gates beside it.** A poller or a backplane is also refused by construction:
  `No_production_code_runs_on_a_timer_or_as_a_hosted_service`, `No_client_file_polls_on_an_interval` and
  `No_production_code_references_a_backplane` (SignalR, Redis, Web PubSub) stay green.
- **The HTTP/2 upgrade.** The channel's extended `CONNECT` is exempt from anti-forgery only on the channel's endpoint, so
  `The_upgrade_over_HTTP_2_is_refused_as_the_HTTP_1_1_upgrade_is` holds its refusals: a foreign or absent `Origin`
  `403`, a Space the Account is not a Member of `404`, no Session `401`. The isolation route gates fold the `CONNECT`
  into the `GET` rows.
- **Plants that turn it red** (each run once and restored from saved content in a `finally`): a poller deferring
  `SyncLeaseInvalidation` behind a 2 s timer turns the timing theory red; a static Role cache in the resolver turns
  `No_mutable_static_or_singleton_held_state_in_the_authorisation_path` and the Role rows on both HTTP surfaces red.

## API parity - added by story 8.1

- **The sweep is generated.** `SurfaceParityTests.Every_Space_scoped_route_answers_the_Role_identically_on_both_surfaces_as_the_matrix_decides`
  reads the real Host's route table in process (`HostRouteTable.ReadEndpointsAsync`, the endpoint data source, so
  `MapSync` is seen), keeps every Space-scoped route (the `CONNECT` folded into its `GET`), and crosses it with every
  Role and both HTTP surfaces. Nobody writes a row: a new Space-scoped route gets its cells. The world is
  `IsolationCases.ParityWorldAsync`, one Space per Role row with an Owner, Admin, Member and Viewer joined through
  Invitations, each with a Session and a Token. It runs on the class's own `IsolationWorldFixture` (one more database
  and Host on the process's one engine).
- **The expected cell comes from the matrix.** `RoleCapabilityMatrix.Decide` on the route's declared capability: a
  `Denied` cell is `403 insufficient-role` naming the capability, with exactly one `InsufficientRole` refusal row; an
  allowed cell (a `Qualified` one included, as `QualifiedAuthority.Permits` admits it) is never `401`, `403` or a
  refusal row. A route with no declared capability fails.
- **Nothing is destroyed.** Every route parameter but `{spaceId}` is a fresh random id (the in-Space not-found) and
  every `POST`/`PATCH`/`PUT` sends `{}` (the route's own `400`). The routes that would still act with no target and no
  body are in `CitedMutations` with their reason and the active isolation row that covers the allowed answer
  (`DELETE …/spaces/{spaceId}` cites `ISO-DELETE-SPACE-OWN`, `DELETE …/membership` cites `ISO-LEAVE-VIEWER`); their
  allowed cells are not sent, and a citation that is not an active row fails the cell. A new route that acts on `{}`
  goes in that list, never into the sweep.
- **What is compared.** Status, problem `type`, the body with `traceId` removed, and the refusal rows each request
  added (kind and capability, `WireDatabase.RefusalsAsync`). Headers are not compared, so the `Yello-Role` header on a
  refusal stays with the sweep entries of the ledger. On a narrowing the Token's answer must be the no-credential
  `401`, byte for byte, with no refusal row.
- **The narrowing list** is `Yello.Tests.Shared/ApiNarrowings`, one declaration with a reason per route.
  `The_Session_only_Space_scoped_endpoints_are_exactly_the_declared_narrowings` reads the Host's Session-only markers
  from the endpoint data source and fails on a new Session-only Space route that is not named;
  `Of_the_narrowings_only_the_move_touches_a_Project_or_a_Task` holds FR-35's reading.
- **The gap report.** `Every_active_row_states_the_same_answer_on_both_HTTP_surfaces_unless_a_named_rule_says_why_not`
  compares the `Session` and `ApiToken` expectations of every active row of `IsolationCases.All`. The exceptions are
  rules, never ids: `token-bound-elsewhere`, `narrowing`, `outside-the-Space-API` and `the-Token-itself`, and each must
  exempt at least one live row. Its oracle is seven synthetic rows (a differing Token cell and a missing one are
  reported).
- **The problem-type gate.** `Every_non_2xx_answer_to_a_Token_carries_a_catalogued_problem_type` sends every swept route
  per Role on the Token surface and requires `application/problem+json` with a `type` read from `ProblemTypes` by
  reflection. The isolation rows' Token cells compare fixed problem bodies already. A `405` is never produced (the
  fallback answers `404 not-available`) and a wrong content type is the field's own `400`, never a `415`.
- **Enumeration.** `Every_endpoint_that_admits_a_Token_is_under_its_Space_and_carries_no_Account_scoped_marker` is the
  structural half; `No_list_answered_to_a_Token_carries_an_identity_of_the_same_Accounts_other_Space` is the
  behavioural half, on `IsolationCases.EnumerationWorldAsync` (both Spaces hold a pending Invitation and an offer to a
  joined Member; the first Space's own identities are the anchor).
- **One path.** `SurfaceBranchGateTests` reads the IL of every Host and Infrastructure type for a read of the scheme,
  the `Authorization` header, the Session cookie or the authentication type, outside a named list; the planted
  `PlantedSurfaceReader` is its oracle, one method per shape.
- **Run time.** The sweep and the problem-type theory take about 1 min each for their four Roles; the enumeration case
  about 15 s.
- **The per-Token `429` is not a parity difference.** The per-Token rate limit counts Token requests only, so a Token
  over its limit answers `429 rate-limited` where the Session is served. That is the design (the browser surface has
  no rate limit), not a gap. The sweep never meets it, because `HostProcess` raises
  `RateLimiting__TokenPermitsPerWindow` out of the way for every wire suite (see "Rate limits and retries").

## The contract snapshot - added by story 8.2

- **One committed file per served version**, `tests/Yello.Tests.Architecture/ContractSnapshots/v<n>.json`, generated
  from the code and never typed by hand. It is sorted by ordinal comparison, indented by two spaces, ends lines with
  `\n` and holds nothing that varies by machine. It has these parts:
  - **Routes** (the Isolation suite's part, `RouteSnapshot`): every route the real Host maps under the version, read
    from `HostRouteTable` with no database, with its surface (`token`, `session-only`, or `account` outside any Space)
    and the query parameters it reads.
  - **Responses** (`ContractShapes`): every public `*Response` type in `Yello.Contracts` and every contract type it
    reaches, each member by its JSON name, type, format and nullability as `JsonSchemaExporter` states them under
    `JsonSerializerOptions.Web` with `TreatNullObliviousAsNonNullable`. An array's items and a nested object are named
    in `format`.
  - **Accepted input** (`ContractInputs`): every write route, a body-less one with no members. A body read as a
    document is described by its reader's `AcceptedMembers` and `RequiredMembers`, typed from the request record, and
    `Every_document_readers_declared_members_equal_its_request_records_members` holds the two equal. A bound body is its
    record. Also the closed vocabularies (`ListSorts`, `LabelColours`, `AssignableRoles`) and the input limits, each read
    from its constant. NFR-8 capacity bounds are not input shape and stay out. A contract type nested inside a request
    body (`inputShapes`) is held as the body's own members are.
  - **Frames**: every sync frame of the version's subprotocol, by its `type`. A frame the client sends
    (`ContractCompatibility.InboundFrames`) is compared as input; a frame the server sends, as a response.
  - **Problem types, the key length and headers** (added with the per-Token rate limit): every `ProblemTypes` URI as
    the `ProblemTypes` vocabulary, read by reflection; `Idempotency.MaxKeyLength` among the limits; and a `headers`
    part, the request headers the API reads and the response headers it promises, from `ApiHeaders.Read` and
    `ApiHeaders.Promised` in `Yello.Contracts`. A dropped problem type and a lower key length are Narrowed (the
    vocabulary and limit rules); a dropped promised response header is Removed; a request header no longer read is
    Narrowed. Like every part but the routes, these are generated from the code as it is, not per version.
- **The compatibility rule** (`ContractCompatibility.Breaks`) compares the committed file with the code. Each of the
  four breaking kinds is its own kind and message:
  - **Removed:** a route, response type, frame, member or limit gone.
  - **Renamed:** a member gone beside an added member of the same JSON type and format on the same shape.
  - **Retyped:** a member's JSON type or format changed, or a response member that was never `null` now can be.
  - **Narrowed:** a request member now required or no longer taking `null`, a new required request member, a lower
    limit, a vocabulary value or query parameter dropped, or a Token route made Session-only.

  Growth passes: a new route, response type, member, optional request member, frame member or frame type; a wider
  limit; a new vocabulary value or query parameter; a response member that could be `null` and now never is. Its
  oracle is `ContractCompatibilityTests`, one synthetic pair per shape. The Isolation suite applies the same route
  rule (`RouteBreaks`, with its own oracle).
- **Growth is recorded in the change that makes it.** `Every_served_versions_committed_snapshot_is_current` and
  `Every_route_the_Host_maps_under_a_served_version_is_in_its_snapshot` fail until the file holds the growth. The
  re-baseline is additive only. It refuses a break, so a break cannot be blessed by regenerating:

  ```powershell
  $env:YELLO_CONTRACT_SNAPSHOT = 'update'
  dotnet test --project tests/Yello.Tests.Architecture/Yello.Tests.Architecture.csproj --no-build -- --filter-class "*ContractSnapshotTests"
  dotnet test --project tests/Yello.Tests.Isolation/Yello.Tests.Isolation.csproj --no-build -- --filter-method "*_is_in_its_snapshot"
  Remove-Item Env:YELLO_CONTRACT_SNAPSHOT
  ```

  Run the Architecture command first: it writes every part but the routes and carries the committed routes through.
- **A breaking change means a new version**, never a regenerated snapshot. The new version gets its own file, which
  the facts pick up from `ApiVersions.Served` with no change to the tests.
- **Readers after `v1` is published.** Making a reader more permissive (matching member names in any letter case,
  accepting a value it refused) is growth and stays legal. Making one stricter (refusing duplicate members, refusing a
  member it ignored) narrows `v1` and needs a new version.
- **The version gates.** `ApiVersionGateTests` reads every production assembly's string literals from IL and fails on
  an `/api/v<n>` or `yello.sync.v<n>` literal outside `ApiVersions` (`PlantedVersionLiteral` is its oracle), and holds
  the catalogue rules over synthetic catalogues. `IsolationCaseListTests.Versioning` holds the route shape (a served
  version first, then `spaces/{spaceId:guid}` on a Space-scoped route) and the routed versions against the served
  ones. `ApiVersionWireTests` proves on an in-process application that a `v1` answer is the same bytes with a second
  version mapped beside it, and that a deprecated version answers the same bytes plus the three headers.

## Rate limits and retries - added by story 8.3

- **Both limits are raised out of the way for every wire suite.** `HostProcess.CreateStartInfo` sets
  `RateLimiting__PermitsPerWindow` (the credential limit) and `RateLimiting__TokenPermitsPerWindow` (the per-Token
  limit) to `1000000`. A case that is about a limit passes its own value in `settings`, which is applied after and wins.
  Such a case uses `HostProcess.RunAsync` (a Host of its own, which returns the log), never the class's `HostPool`:
  the pool caps a class at two settings sets and returns no log. The database is still the class's own, so no engine
  is added.
- **No case waits for a window.** The limit is lowered to a few permits, so a Token is exhausted in a few requests. A
  fixed window starts at its partition's first request, so every request of a short case falls in one window.
  `Retry-After` is asserted within `1..60`, never as an exact number. The refusal-line throttle is tested on its own
  with `ManualTimeProvider` (`tests/Yello.Tests.Slices/Deployment`), a small `TimeProvider` subclass, not a package.
- **Retry after a refusal: the two-Token technique.** The `Idempotency-Key` namespace is (Space, Account), so two
  Tokens of one Account bound to one Space share it while each has its own limit. Token A exhausts its limit and is
  refused `429`; the same keyed write on Token A2 is then a replay (if A's earlier attempt succeeded) or a first use
  (if A's only attempt was refused). This proves "a refused write applied nothing" without waiting for A's window
  (`ProjectEndpointTests.RateLimit.cs`).
- **A timed-out write: the lock-held technique.** A test connection takes the creation's application lock
  (`Yello/ProjectsPerSpace/{spaceId:D}`) inside a transaction, the keyed create is sent with a cancellation of its own,
  and the test waits on `TaskWire.WaitUntilBlockedOnALockAsync` (`LCK_M_%`), never on time. It cancels the request,
  releases the lock, waits until no request is blocked, and retries the same key a bounded number of times while the
  answer is `409 idempotency-key-in-flight`. Both outcomes (the abandoned attempt rolled back, or it committed and the
  retry replays) must end in `201` and exactly one row (`ProjectEndpointTests.RetryRaces.cs`).
- **Same-key races at the bound.** The second of two first uses of one key at one below the bound counts the first's
  creation; the pipeline looks the key up again on that refusal path only and replays. Below the bound the loser still
  loses on the record's unique index and is rolled back (`409 idempotency-key-in-flight`), so the rollback stays
  drivable. Both are held on the product's own application lock (`ProjectEndpointTests.RetryRaces.cs`,
  `ActiveSpaceEndpointTests.CreateSpaceRetry.cs`).
## CI: the PR stage - built by story 1.10

`.github/workflows/ci.yml` runs on every push and pull request to `main`. Its `test` job runs these
steps in order:

1. `dotnet restore`, then `dotnet tool restore`.
2. `dotnet build Yello.slnx -c Release`. Warnings are errors, and the NuGet audit runs here.
3. `dotnet dev-certs https` creates the certificate. It is not trusted.
4. `playwright.ps1 install chromium --with-deps`.
5. The migration bundle is built with `dotnet ef migrations bundle ... -r linux-x64`, and its path
   is exported as `YELLO_MIGRATION_BUNDLE`.
6. The architecture suite runs **first**, on its own, because it takes seconds and should fail
   before anything slower starts.
7. `dotnet test Yello.slnx -c Release --no-build -p:YelloSkipBrowserSuite=true`. This is the gate. A
   single failing case fails the run, and the deploy jobs `need` this job, so no deploy follows a red
   run. `--no-build` is safe here only because step 2 built the same configuration. The zero-tests
   trap above still applies anywhere else.
8. The browser suite (`Yello.Tests.Client`) runs alone. Run beside the SQL-backed suites on the
   runner, its Playwright waits ran past their 30s. The property in step 7 takes the project out of
   the solution run, rather than a trait filter, which would leave the module running zero tests.

The PR-stage target is under 15 minutes. `DeploymentShapeTests` holds the order and the
variables, and `actionlint` 1.7.12 reports no findings on the file.

**The CI environment variables.** Neither is set locally. On a developer machine an absent runtime
and an absent bundle are local conditions, so the classes skip with a reason.

| Variable | Effect |
|---|---|
| `YELLO_REQUIRE_CONTAINER_RUNTIME=1` | An **unconfigured** runtime FAILS every container-backed class instead of skipping. `SqlServerEngine.UnavailableReason` throws. Without this, a CI agent without Docker would pass SM-1 by skipping it. `ContainerRuntimeProbeTests` covers both settings. |
| `YELLO_MIGRATION_BUNDLE` | The path of the migration bundle that `MigrationBundleEquivalenceTests` runs. When it is unset, the class skips and says why. To run it locally, build `dotnet ef migrations bundle --project Yello.Infrastructure --startup-project Yello.Infrastructure --self-contained -r win-x64 -o artifacts/efbundle-win-x64/efbundle.exe`. |
| `YELLO_REQUIRE_MIGRATION_BUNDLE=1` | A missing bundle FAILS the equivalence test instead of skipping it. |

## CI: the Nightly and Weekly stages - built by story 2.9

The three-stage shape is complete: the PR stage (`ci.yml`), `nightly.yml` and `weekly.yml`. Do **not** build smoke, P0
or P1 tiers; the test design's checklist settled that in favour of the three stages.

- **Selection.** A case belongs to a stage by `[Trait("Tier", "Nightly")]` or `[Trait("Tier", "Weekly")]`, and every
  tiered case is declared `[Fact(Explicit = true)]`. Explicit is what keeps it out of a plain `dotnet test Yello.slnx`
  - the PR run and the local full run CLAUDE.md prescribes - so the default run stays inside the memory budget and its
  time. `ci.yml` also excludes both tiers by trait (`--filter-not-trait "Tier=Nightly" --filter-not-trait "Tier=Weekly"`).
  `DeploymentShapeTests` holds all of it: `Every_Tier_trait_is_Nightly_or_Weekly`, `Every_tiered_test_is_Explicit`,
  `The_PR_run_excludes_the_Nightly_and_Weekly_tiers` and the two workflows' shape.
- **Running a tier.** Per project, with the tier filter and `--explicit on`, one module at a time:

  ```
  dotnet test --project tests/Yello.Tests.Slices/Yello.Tests.Slices.csproj --no-build --max-parallel-test-modules 1 -- --filter-trait "Tier=Nightly" --explicit on
  ```

  Only the projects that hold the tier's cases are run: a filter that selects nothing exits 8 (the zero-tests trap
  above). Nightly: Slices (`BoardScaleTimingTests`), Client (`BoardRenderCostTests`, `RealHostBoardScaleTests`) and Merge (`InterleavingNightlyTests`). Weekly: Slices (`EnvelopeLoadTests`). The workflows run them per project
  for the same reason, which also keeps `dotnet test Yello.slnx` a single job for the promotion gate.
- **Local engines only** (R13): the scheduled workflows log in nowhere, read no secret and name no deployment target.
  Their figures are a local engine's, warm - never production evidence (R18) - and every report says so.
- **The scale collections.** Timed scale cases share `BoardScaleCollection` (`DisableParallelization`), each class on a
  database of its own on the suite's one engine; the browser's timed case uses `BrowserTimingCollection`. A p95 is the
  nearest rank of at least 100 samples (`Yello.Tests.Shared.Percentile`, with its own `PercentileTests`), measured by the
  Host's own request-finished figure (`RunningHost.ServerDurationOfAsync`) after a warm-up.
- **No timer touches the database** (AD-10), not even here: the envelope load runs a fixed number of iterations, never a
  duration.

## The deployment's own tests - added by story 1.10

These are wire tests in `Yello.Tests.Slices/Deployment/`. They run on the shared engine, and each
class uses a database of its own:

- **The migration bundle is equivalent to `MigrateAsync`** (`MigrationBundleEquivalenceTests`).
  The bundle and `MigrateAsync` each migrate a fresh database. The test compares the two catalogues:
  columns (with precision, scale, identity and computed flags), security policies and predicates,
  filtered indexes, foreign keys with their referential actions, default, check and key constraints,
  module text, `MAXDOP` and the history rows. A second run of the bundle must apply nothing and exit 0. The catalogue queries cast every
  string column to the database's collation, because `CONCAT` refuses mixed catalogue collations.
- **The production Host shape runs on plain `http://127.0.0.1:0`.** Behind ingress, the Host learns
  the scheme from `X-Forwarded-Proto`. `DeploymentHosts.BehindIngress` sets
  `ForwardedHeaders__Enabled`, and `DeploymentHosts.ForwardHttps` adds the header that the platform
  would append.
- **A fresh profile per Host process reproduces a container.** By default, ASP.NET Core keeps its
  key ring in the developer's profile, which every local Host process shares, so a cold start can
  never lose it. `DeploymentHosts.InAFreshContainer` points `HOME` / `LOCALAPPDATA` at an empty
  folder. With the key ring persisted to `dbo.DataProtectionKey`, a cookie from process 1 still
  works in process 2 on the same database, and it is refused on another database.
- **Probes answer from process state** (`ProbeTests`). Both probes answer `200` against an
  unreachable server, and their log slice shows no connection attempt.
- **Database unavailability is a `503`** (`DatabaseUnavailableTests`). This covers both the key-ring
  path and the revocation-read path. The revocation-read case takes a database of its own offline in
  the middle of the process. Only availability is mapped: `DatabaseUnavailability` in
  `Yello.Infrastructure` classifies SQL Server's connection and availability errors, and every other
  database error stays a `500` (UNIT-008). The same class proves that a sign-out still ends a Session
  issued at a sign-out instant ahead of the clock (SLC-018).
- **The published client calls the configured API** (`StaticHostFallbackTests`, Client suite). The
  committed `appsettings.Production.json` is empty, and it exists so the boot configuration lists it:
  the WebAssembly loader fetches no other appsettings file. The test overwrites the published copy as
  the deploy does, and asserts that the booted client calls that address and never its own origin.

**`RunningHost` counts only its own requests.** Every request its client sends carries
`yello-harness=1`, and only request-finished lines that carry the tag are counted. A browser on the
same Host therefore cannot satisfy a harness wait (`RunningHostCursorTests`).

**Counts when story 1.10 closed:** 550 cases. With `YELLO_MIGRATION_BUNDLE` set, 549 pass and 1 is
skipped (the legacy-factor duration case). Without it, the two bundle cases skip as well. There are
still four engines (Slices, Isolation, Revocation, Client). A full local run took about 2.5 minutes
of wall clock on the development machine.

**Counts when story 2.2's dev phase closed:** 743 cases - 740 passed, 0 failed, 3 skipped (the bundle
cases and the legacy-factor duration case, `YELLO_MIGRATION_BUNDLE` unset), in about 2 m 55 s of wall
clock. Still four engines; 2.2 added no engine and no fixture type.

**Counts when story 2.3's dev phase closed:** 841 cases - 838 passed, 0 failed, 3 skipped (the same three,
`YELLO_MIGRATION_BUNDLE` unset), in about 4 minutes of wall clock. Still four engines; 2.3 added no engine,
no fixture type and no serial collection - its race cases hold locks briefly and add no timing case.

**Counts when story 2.4's dev phase closed:** see the story's Dev Agent Record for the run's figures.
Still four engines; 2.4 added no engine, no fixture type and no serial collection. Its four race cases
hold locks briefly.

**Counts when story 2.5's dev phase closed:** 1077 cases - 1074 passed, 0 failed, 3 skipped (the bundle
cases, `YELLO_MIGRATION_BUNDLE` unset), in about 13 minutes of wall clock. Still four engines; 2.5 added no
engine, no fixture type and no serial collection. Its ten deletion race cases hold locks briefly.

**Counts when story 2.6's dev phase closed:** 1182 cases - 1179 passed, 0 failed, 3 skipped (the bundle cases,
`YELLO_MIGRATION_BUNDLE` unset), in about 13 minutes of wall clock with `--max-parallel-test-modules 1`. Still four
engines; 2.6 added no engine, no fixture type and no serial collection. Its twelve move race cases hold locks briefly.

**The Label palette's harness - added by story 2.4.** `tests/Yello.Tests.Architecture/CieDe2000.cs`
implements CIEDE2000 beside `WcagContrast.cs`, and `LabelPaletteGateTests` proves it against Sharma, Wu
and Dalal's (2005) published pairs to four decimal places **before** any palette figure is trusted (a
known-answer test first), then computes every `--label-*` fill against the AC4 rules in both themes. Its
oracle case is a permanent plant: the rule must pass the proposed fills and report a fill at the accent,
a fill at white and an ink at `text-primary`. The 30-token colour gates exclude the family by its named
`--label-` prefix (`CssCorpus.IsLabelPaletteToken`) and only by it.

## Not yet decided

**The browser binding (blocker B5) is decided** - Playwright for .NET, `Yello.Tests.Client`; see
"The browser level" above. This section used to say no browser project existed and B5 was open,
which contradicted that section from 2026-09-07 on; corrected by story 1.7. What remains open from
it is measurement rather than binding: AC13's text-spacing and 200%-zoom measurement, AC11's two
unmeasurable clauses and the `em`-relative-length parser gap, each owned in `deferred-work.md`.
