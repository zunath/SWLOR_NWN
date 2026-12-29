# NUI Layout Rules for SWLOR GUI Windows

NWN:EE's NUI layouts are solved client-side by a Cassowary constraint solver. When a
layout is unsolvable the client shows `NuiSetLayout failed: The constraint can not be
satisfied` in an "Error layoutupdate" window — with **no indication of which element or
window caused it** — and the window renders empty or collapsed. These rules exist so
that authoring mistakes are caught (or at least flagged with a widget path) at server
boot instead.

Every rule below states its enforcement level: **throws** (build/boot fails or the
call raises a descriptive exception), **warns** (a structured `[NUI layout warning]` Server-log entry
at boot), or **doc-only** (not statically detectable — follow the prescription).

Enforcement lives in:
- `Service/GuiService/GuiLayoutValidator.cs` — invoked from `GuiWindowBuilder.Build()`
  for every window at boot; findings are written as structured `[NUI layout warning]` entries. The
  validator flags **only shapes confirmed to fail in-game** via the DebugNuiGallery
  hazard harness (`/nuigallery`), so **zero warning lines for your window is a hard
  authoring gate — every warning is a real defect.** The bar for adding a new rule is
  a confirmed-failing hazard/probe partial in the gallery first.
- `Service/GuiService/Component/GuiTable.cs` (`GuiTableBuilder.Build`) — hard throw for
  fixed zero-width table columns (R1).
- `Service/GuiService/GuiViewModelBase.cs` (`WatchOnClient`) — hard throw with a
  descriptive message when watching a never-assigned property (R3).

All "verified in-game" stamps below come from the July 2026 DebugNuiGallery
verification sessions; the gallery keeps every confirmed-failing and verified-working
shape loadable as regression exhibits on its Hazards tab.

## How the solver sees the wrapper components

Verified against `Core/Beamdog/Nui.cs` and the engine's layout source:

1. **`group` and `list` never advertise a size to their parent.** (`Nui.Group`'s own doc
   comment: "Will not advise parent of size, so you need to let it fill a span
   (col/row) as if it was an element.") `Nui.List` emits `row_template`/`row_count`/
   `row_height` but no `width`/`height` of its own. The solver derives their extent
   entirely from context: an explicit `SetWidth`/`SetHeight`, or the space left over in
   their span.
2. **The window root is externally bounded; nested partials are not.** The root layout
   (`%%WINDOW_MAIN%%`) is swapped into the special `_window_` group, which is hard-bound
   to the window's `Geometry` rect. A named partial applied via `NuiSetGroupLayout` to
   an ordinary element (an `AddPartialView` group) has no such bound of its own.
3. **Rows/columns position children with REQUIRED-strength constraints** (sequential
   placement, `span_size >= child_size + margins` on the cross axis) while "children
   fill the span" is only a MEDIUM-strength suggestion. Hard sizes always win over fill
   behavior — and hard sizes that cannot coexist *within one row's cross axis* fail the
   whole layout update.
4. **List template cells** are `[element, width, variable]` triplets. `width > 0` +
   `variable: false` = hard fixed column; `width: 0` + `variable: true` = fill column.
   A fixed cell (`variable: false`) with no width of its own is also solvable when its
   inner element declares a positive width (e.g. a button with `SetWidth(32f)`) — and
   in-game testing showed even a fixed cell with no width anywhere renders (see
   "Verified-working shapes" below).

## Authoring rules

### R1 — Never declare a fixed table column without a positive width (throws)
In `AddTable`, a column is only variable when you pass `isVariable: true` **or** it is
the last declared column. Any other column resolves to fixed and must have `width > 0`.
`GuiTableBuilder.Build` throws at boot naming the offending column.

### R2c — Never give a row an explicit height equal to its margined children's height (warns; CONFIRMED)
The engine's cross-axis constraint is REQUIRED-strength: `row_height >= child_height +
child margins`, and **most widget families carry a nonzero default margin**. A row with
`SetHeight(32f)` containing such a widget with `SetHeight(32f)` is mathematically
unsolvable and blanks the whole window.

Margin map, verified in-game 2026-07 via the gallery's margin-map probes:

| Widget family | Default margin? | Fixed-height row + same-height child |
|---|---|---|
| Button / ButtonImage / ToggleButton | YES | **FAILS** (H1, original root cause) |
| CheckBox | YES | **FAILS** (P1) |
| TextEdit | YES | **FAILS** (P2) |
| ComboBox | YES | **FAILS** (P3) |
| SliderInt / SliderFloat | YES (float inferred: same engine widget) | **FAILS** (P4) |
| ProgressBar | YES | **FAILS** (P6) |
| Options | no | renders (P5) |
| Toggles (tabbar) | no | renders (CharacterSheet tab rows) |
| Label | untested; fixed-height labels in unheighted rows ship everywhere | — |

Fix: **don't set a height on rows that contain fixed-height margined widgets** — let
the row derive its height from children + margins. The only sanctioned equal-height
pairings are `Toggles`/`Options` (the margin-free families), or controls that
deliberately call `SetMargin(0f)` for a tightly packed grid such as Slicing tiles.
The validator reads the explicit margin and keeps those layouts warning-free.

### R3 — Assign a property before watching it (throws)
`WatchOnClient(model => model.X)` serializes the property's **current** value.
`GuiViewModelBase.WatchOnClient` now throws a descriptive `InvalidOperationException`
if the property was never assigned. Always assign first:

```csharp
TabToggleValue = 0;                               // Set first
WatchOnClient(model => model.TabToggleValue);     // then watch that property
```

History: before this guard existed, watching an unset property NRE'd mid-`Initialize`
AND left a poisoned null-valued entry that made **every subsequent reopen of the
window throw** for that player until a server restart (confirmed via gallery hazard
H6). `Bind` also now skips null-valued entries defensively during its reopen rebind.

### R4 — Keep toggle widgets and tab-content orchestration on separate properties (doc-only)
Bind the `AddToggles` widget to a plain value property synchronized through
`GuiToggleGroupSync`, and drive partial swaps from a separate selected-tab property via
`GuiTabGroup`. Binding the swap-triggering property directly to the widget re-enters
the swap logic on every client echo (client pushes re-run property setters — only the
echo push is suppressed, not the setter body).

In `Initialize`, set the toggle value with `TabToggles.SyncTo(...)`, never by assigning the
property: a plain assignment runs the tab swap before the tabs' own properties exist, which
throws and leaves the window half-bound (blank bound labels, dead tabs).

The client draws each toggle about 150 wide (154 with its gap) whatever width the widget is
given, so size the widget for its option count (two options: 310f) and split more than four
across rows in a 700f panel. A setter that refuses a client change must send the old value
again after the client update ends (`OnClientPropertyUpdated`), because a correction made
inside the update is not sent and the control keeps showing the refused value. A label with
no width of its own is cut to the narrowest row of its column; give long bound lines a width.
(All four seen in the Area Editor, 2026-12.)

### R5 — Use the standard root layout shape (doc-only; helper-enforced)
Only ONE root layout shape has been proven to track window geometry correctly as the
client resizes a window (CharacterSheet's shape):

```text
root column
  └── single row ("main row")
        ├── variable-width CONTENT column
        │     ├── optional fixed-height borderless Auto-scroll group holding the
        │     │   tab-bar rows (28f rows of Toggles — the margin-free pairing)
        │     └── borderless Auto-scroll group hosting AddPartialView(contentElement)
        └── side column(s) — e.g. an event log or actions rail
```

`GuiWindowBuilder` normalizes every authored window into the shared outer root shape.
For a window with tabs, swappable content, or rails, call
`GuiStandardLayout.AddStandardLayout(...)`
(`Service/GuiService/Component/GuiStandardLayout.cs`) instead of hand-rolling that
inner structure. Deviating — most notably putting tab rows as siblings of the body
row — froze the content region at a constant width regardless of window resizing.
The all-window corpus test builds every definition through this normalizer and rejects
unexpected validator findings.

Side rails may be fixed-width (`fixedWidth: 280f`) or variable (`fixedWidth: null`);
both verified working in-game 2026-07 (the gallery ships a variable-width event log).

Tab partials themselves should be **fixed-width borderless `Scrollbars(None)` panels**
(CharacterSheet uses 250–460f; the gallery uses 560f). Scrolling comes from the
content column's Auto-scroll host group, which keeps every partial compressible when
a player's persisted window geometry is small. `Gui.CreatePlayerWindows` discards
only non-positive persisted dimensions; legitimate compact HUD windows are as small
as 72x52 and must retain their saved positions.

A page whose fixed-height content can be taller than the window (the crafting and gathering
minigame windows: Forge, Circuit, Fabricator, Kitchen, Reaction, Line, Prospecting, Search,
Research Experiment) makes its panel `Scrollbars(Auto)` instead. The host group only hands a
flexible panel the viewport height, so a `None` panel clips at 1280x720 (Forge: 660 high)
and nothing scrolls; the Auto panel is then what scrolls. Keep the action buttons inside
that scrolled content, and wrap result sentences in a borderless `AddText` instead of a
one-line label (`CraftWindowLayoutTests` guards both).

The minigame pages (Prospecting, Forge, Circuit, Fabricator, Kitchen, Reaction, Line,
Search) are made mostly of sentences that run past one line, such as an action's summary
beside its button. They leave the panel's width unset, so the panel fills the content column
and the wrapped text reflows when the player resizes the window. Every such sentence is a
borderless `AddText` tall enough for its lines at the default window width (a text in a list
cell takes the list's row height); a label clips at the panel edge however wide the window
is. In such a panel, verified in the client 2026-11: when several labels share a row, give
each one a width (otherwise the first takes the whole row and the rest are cut to nothing),
and give every list a height (otherwise it collapses to a sliver). The text boxes are sized for the
default width, so a narrower window cuts text off: these windows keep their default width
as a minimum (`CraftMinigameViewModel.MinimumWindowWidth`, the way Settings keeps its
minimum size).

### R6 — Re-select the current tab after any modal closes (framework hook)
Closing `ShowModal`/`ShowInputModal` swaps `%%WINDOW_MAIN%%` back into the root with
every group layout assigned through `ChangePartialView`/`SetGroupLayout` already
composed in (R7), so the selected tab's content comes back on its own. The
`OnModalClosedRestore` hook runs afterwards; tabbed windows override it to re-select
the tab so its refresh action picks up anything the modal's action changed:

```csharp
protected override void OnModalClosedRestore() => Tabs.Select(this, TabContentElement, SelectedTabId);
```

The hook fires after every modal close (confirm and cancel, both modal kinds).

### R7 — Partial-view element rules (verified in the real client 2026-10)
- **Group layouts are sent inside the root layout.** NUI only draws a group's
  replacement layout when it arrives while the window root is being rebuilt. A group
  layout sent on its own to a window that has already drawn stays blank, with or
  without the geometry nudge, and a re-apply that lands after the rebuild blanks
  content that was showing. That is how the Settings Identity/Chat tabs and the
  Character Sheet tabs went blank (Sept–Oct 2026); a client probe using the Character
  Sheet's exact layout reproduced it. `ChangePartialView(groupId, partial)` and
  `SetGroupLayout` therefore remember the group's layout and send the whole window as
  one root layout built by `GuiLayoutComposer`. Never call `NuiSetGroupLayout` on a
  group directly and never schedule delayed re-applies (`GuiGroupLayoutSourceTests`
  enforces the single root call). `SwapNestedPartialView` is `ChangePartialView` with
  before/after callbacks.
- **A layout change waits for the player to let go of the mouse button.** NUI fires a
  button's `click` on the press. A root layout that arrives before the release replaces
  the pressed control, the window never sees the release, and it then ignores every
  press, close button included, until the player relogs (Player List "Send Tell", Nov
  2026, reproduced in the live client). `Gui.HandleNuiEvents` records `click`/`mousedown`
  and `mouseup` on the view model, and `ApplyRootLayout` holds the layout until the
  release (`GuiPressLayoutHold`, with a 3-second fallback when no release is reported).
  Binds sent while the layout is held are re-sent after it.
- **Every group-layout change rebuilds the whole window.** Controls outside the
  changed group are recreated too, so scroll positions reset. Rebuilt controls do not
  send watch events, and values pushed while their controls were on screen survive.
- **Push input values after the swap.** The client drops a bind value that arrives
  before any control uses it, which happens when a heavy tick delivers the layout
  late. After each root layout the base class re-sends the display binds it uses
  (labels, lists, visibility). It does not re-send input values (`textedit`, `check`,
  `combo`, `slider`, `options`, toggles, `color_picker`) or watched binds, because
  that would overwrite what the player typed. Set those after the swap, for example
  in `onAfterApply`. A watched input built without its value reports the control's
  default (a slider reports its minimum), and saving that report corrupts player data:
  the Hotbars window saved every bar at one slot (Nov 2026). Such windows send the
  values again and only then start watching, one tick after the swap
  (`ExtraHotbarSetupViewModel.Listen`).
- **A group that is not on screen keeps its layout until it is.** While a modal is
  showing, or when the group belongs to a partial that is not displayed, the layout
  is remembered and nothing is sent. A mistyped element id therefore shows nothing and
  raises no client error. Keep element-id constants in the ViewModel and reference
  them from the definition.
- **Groups inside assigned partials compose too.** Window root → main view →
  Appearance Editor armor tab → color palette renders and swaps palettes in the real
  client. `Bind` clears assigned group layouts when a window opens.
- After a partial makes the whole window layout fail (e.g. loading an R2c shape), the
  remembered layout fails every rebuild — close and reopen the window.

### R8 — Windows do not follow a game window resize (verified in the real client 2026-11)

NUI windows sit at fixed screen pixels. NUI has no screen anchors (the window's
`edge_constraint` only keeps margins) and raises no event when the game window is
resized. `GetPlayerDeviceProperty` `GuiWidth`/`GuiHeight` do update live. When the game
window shrinks, the client pushes each window that would leave the screen back on by
the smallest amount and reports that spot through the `Geometry` watch, which
`Gui` saves. Nothing moves a window back when the game window grows again.

- A HUD window the player cannot move works out its spot from the screen size on
  each refresh (`PlayerStatusViewModel`, `PlayerStatusPortraitViewModel`).
- A window the player places keeps the spot they chose plus the screen it was chosen
  on, and moves with the screen edges it sits nearest when the screen changes
  (`ExtraHotbarViewModel.FollowScreen`). Treat a `Geometry` report that arrives with a
  new screen size as the client's push, not a drag.

- A click on a window's `[X]` also presses the button of a window underneath. The button's `click`
  arrives when the mouse button goes down, the window's `close` when it comes up, and the button's
  `mouseup` with or just after the `close`. The DM toolbar, which other windows open over, therefore acts on the
  release, and `Gui.HandleNuiEvents` drops the click if a window closed since the press.

### R9 — Never put a tooltip on a combo box (verified in the real client 2026-11)

A combo box with `SetTooltip` shows its tooltip but never opens its list when clicked.
Put the explanation on the combo's caption label instead (Settings `Time Zone for Event
Times`). `GuiLayoutValidator` flags a combo with a set or bound tooltip, so the
every-window layout test fails on it. A disabled tooltip is allowed, since a disabled
combo never opens. There is no DebugNuiGallery hazard for this rule: it was confirmed
on eight shipped pickers in the client (2026-12) instead.

### R10 — A window opens no larger than the screen, and never grows by itself (verified in the real client 2026-12)

The client pushes a window larger than the screen until its bottom edge fits (R8), which leaves
the title bar and close button above the top where the player cannot reach them. Until December
2026 windows grew into that state by themselves: the redraw nudge changed `Geometry`, the client
reported the nudged height after the undo, and that height was saved. A window left open for a
few seconds was corrected by a later report; one closed sooner kept the extra pixel every time.

- `GuiViewModelBase` shrinks an oversized window to the screen (`GuiScreenFit`). A window that
  fits opens exactly where it was. Positions are screen pixels; sizes are UI-scale units.
- `GuiScale` is the player's setting, not the scale the client draws at. The client lowers it on
  a small game window: a setting of 200 is drawn at 100% at 1280x720, 120% at 1136x1020, 150% at
  1920x1080 and 200% at 2560x1440. It never draws below 100%. Never shrink a window because of `GuiScale`; `GuiScreenFit.Measure`
  reads the real scale from the client's push. The screen size can still be unknown when a window
  opens, so a pushed window is checked again until the client reports it.
- A view model that enforces a minimum size limits it with `HeightOnScreen` or `WidthOnScreen`,
  or it undoes the fit. This includes a minimum applied again after a delay.
- Save `GeometryToSave`, never `Geometry`, so a window shrunk for a small screen keeps the size
  the player chose on a large one. Once the player resizes the window, the earlier size is
  forgotten. To put a window back to its default, call `ResetGeometry`, which forgets it too.
- The redraw nudge (`GuiRedrawNudge`) sends a copy one unit taller and never changes `Geometry`.
  The client reports the taller window too, usually last. That exact rectangle is ignored; the
  taller height reported in another place is read as the real one.
- Default geometry is handed out as a copy (`GuiConstructedWindow.InitialGeometry`), so one
  player's window cannot change the default for everyone.
- A window that opens below the DM toolbar is at most 680 tall by default. The client can push a
  taller one up until its close button is behind the toolbar, where a click presses a toolbar button.

`GuiWindowGeometryTests` and `GuiGeometryReportTests` guard these; the second runs the view model
through recorded client reports.

## Verified-working shapes (do not fear these)

All verified in-game 2026-07 via DebugNuiGallery; each remains loadable on the
Hazards tab as a regression exhibit. The validator deliberately does **not** warn on
any of these:

- **Unbounded non-terminal list in a named partial** (W1; also ships in
  DMPlayerExamine NotesView, AppearanceEditor's part/color lists, Settings' Chat view).
- **Tall fixed-height stacks with no scroll wrapper** (W2: 12 × 120f groups) — the
  old "R2b" fear; keep partials compressible anyway per R5's scroll-host prescription.
- **Fixed list template cell with no width anywhere** (W3).
- **Fixed children wider than their fixed parent** (W4: two 150f buttons in a 200f
  group; P7: 150f button in a 100f group) — width conflicts clip/overflow rather than
  failing the solve. Only *cross-axis height* conflicts in rows (R2c) kill layouts.
- **Aspect + explicit width AND height on one image** (P8), **invalid image resref**
  (P8 — renders as blank), **zero dimensions** (P9), **negative dimensions** (P10).
- **Length-mismatched binding lists across one list's cells** (P11) and **empty bound
  chart/combo data** (P12) — render without failure.

## Diagnosing a client-side layout error

1. Check the Server log for `[NUI layout warning]` entries for that window. On dev/test the
   ONLY expected warnings are the gallery's six R2c canaries (enumerated in
   `DebugNuiGalleryDefinition.cs`'s header); anything else is a real defect.
2. Read the built-in wire-JSON dump: every window's root and partial JSON is logged as
   `[NUI JSON]` lines to the Server log group (`debugserver/app_logs/Server/`) on
   non-production boots, or anywhere with `SWLOR_NUI_DUMP_JSON=1`. Diff the failing
   window against a working one (`CharacterSheet`) rather than reasoning from the C#
   builders. Note: element ids for event-bound widgets are fresh GUIDs each boot —
   normalize them before diffing across boots.
3. If geometry is suspect, temporarily log the rect in `Gui.TogglePlayerWindow`'s
   open branch, `Gui.SaveWindowGeometry`, and `GuiViewModelBase.UpdatePropertyFromClient`
   (for `Geometry`) — this exposes degenerate client pushes and persistence poisoning.
4. Reproduce the suspect construct in DebugNuiGallery's hazard slot: add a probe
   partial + button (see the existing `DefineFixedRowProbe` pattern), verify in-game,
   then record the outcome here and — if it fails — promote it to a validator rule.
