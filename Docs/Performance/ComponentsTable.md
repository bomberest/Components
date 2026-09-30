# Components Table scrolling

Measured 2026-09-30, baseline commit `afce06b`, Unity 2022.3.62f2 on macOS arm64.
The benchmark used a temporary project containing copied project assets and a
small set of synthetic fixtures: 199 exact-type WeaponAsset rows, 16 columns,
a 1200 × 700 table window and the Inspector collapsed. Original assets were
not modified.

After 20 warm-up editor updates, the probe assigned 20 evenly spaced vertical
scroll positions, yielding an editor update between steps. Stopwatch timings cover
synchronous `verticalScroller.value` processing (including recycled row binding),
not total frame time or a promised frame rate. Temporary counters counted full
cell content construction. Both runs used the same data and procedure.

| Metric | Before | After |
| --- | ---: | ---: |
| Median scroll step | 46.58 ms | 27.56 ms |
| 95th percentile scroll step | 68.38 ms | 50.76 ms |
| Full cell content constructions during scrolling | 2985 | 316 |
| Live component buffers at the end | 168 | 168 |

The main cost was discarding and recreating PropertyFields, temporary component
buffers and their bindings whenever Unity recycled a row. The table now keeps
these controls and buffers and rebinds them to the new owner. Missing-component
and complex-field buttons are retained as well. Representation changes (such as
local to shared) still rebuild the individual cell.

Refresh still scans the asset set and serializes visible component values. Its
measured median remained approximately 28–33 ms; this change specifically targets
scrolling. Shared sources remain read-only, selection addresses do not follow
recycled visuals, and editing still uses the existing serialized Undo path.

`ComponentsTableRecyclingTests` creates 200 assets and exercises recycling,
field identity reuse, shared/local transitions, edits and Undo after scrolling,
selection stability, missing-component buttons, and buffer disposal. Timing limits
are deliberately not asserted in CI because they depend on the machine and editor.

## Simple view

A follow-up comparison used the same 199 rows, 16 columns and scroll procedure,
with the current code in both modes. Simple view is enabled by default; its amber
toolbar toggle remembers the last choice per project through EditorPrefs.

| Metric | Native editors | Simple view |
| --- | ---: | ---: |
| Median scroll step | 24.59 ms | 10.95 ms |
| 95th percentile scroll step | 40.87 ms | 15.10 ms |
| Median refresh | 30.18 ms | 16.56 ms |
| Live component buffers while browsing | 168 | 0 |

Simple cells keep text labels and reuse a row cache of component references.
Field access paths are resolved once per cell; refresh populates the row cache
while performing its existing structural scan. Commit, Undo, refresh and mode
changes invalidate references. Shared values resolve their current source.
Double-click/F2 creates a native editor and buffer for that cell; Enter/Escape
or recycling releases it. Complex fields continue to open in the Inspector.

Tests cover default and persisted choices, resolved active background color,
200-row scrolling in both modes, selection stability across mode changes,
clipboard edits, pinned cell editing, shared source updates and broken references.
