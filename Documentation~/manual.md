# Asset component requirements

Open **Tools → Anvelop → Components → Asset Requirements**. Create a profile
(prefer an `Editor` folder outside `Resources`), or select an existing one.
Profiles are editor-only ScriptableObjects; do not reference them from runtime
assets or include them in Addressables/build content.

For the sample weapon assets:

1. Select **Weapon Asset** in the **Type** dropdown. It lists only concrete
   ScriptableObject and MonoBehaviour types with a serialized Components field.
   Types are sorted by name; duplicate names include their namespace. Use
   **Profile role → Requirements only** for shared parent profiles without a target.
2. **Container** is detected by the serialized field's `Components` type. Empty
   and outdated names recover automatically when there is one matching field,
   including inherited private fields and nested serializable data. If several
   fields match, select one from the dropdown; property getters are not containers.
3. Use **+ Add** to select the mandatory component types, for example
   `Cost` and `TitleLocalization`.

Adding a requirement uses the same searchable picker as adding a component to an
asset. Existing requirements are marked **Added** and cannot be added twice.
This records the type in the profile without constructing a component instance.

The **Requirement** button in a ScriptableObject or MonoBehaviour's Components toolbar
opens Component Validation directly on its **Requirements** tab. **Validation** opens
the **Inspector** tab with the current objects selected. Both buttons keep all
project profiles visible in the left list, keeping the current matching Validation
profile or selecting the first matching one. Other profiles remain available for
manual selection. No profile chooser or creation dialog
interrupts opening the window. If no profile exists, create one through **File → New
requirements profile…**; its script and container are already configured. The IMGUI
drawer exposes the same actions. The toolbar wraps in narrow inspectors.
When no profile exists, Validation still lists the objects opened from the inspector
and lets you edit their components. The list and Inspector show **No requirements**
instead of claiming the objects passed validation. Refreshing or clearing the
selection keeps these objects in the list; filters still apply.

The Components inspector checks matching profiles (including inherited requirements).
Its header shows a missing-component count. The expanded container lists missing
types before existing components, with a subtle red background and an **Add** button
for each type. Add creates a default instance through the normal serialized editing
workflow and supports Undo; repeated clicks cannot create duplicates. Missing rows
participate in search and the **Missing** status filter. Invalid profiles show a
separate error, regardless of filters. Results update after component edits,
parent-profile changes, asset imports and Undo/Redo. Without a matching profile
there are no required-component rows. When several profiles match, each missing
type is displayed and counted once.

## Editing multiple objects

The **Asset Requirements** window also supports multiple selection (Ctrl/Cmd-click
or Shift-click). **All**, **None** and **Invert** operate on the visible results,
respecting search and **Only problems**. The right panel edits the selected objects
together and shows missing requirements for the open profile. Add repairs only
selected objects lacking that component. Selection survives refreshes; None stays
empty. Objects hidden by filters leave the selection, and repairing the last
visible problem does not automatically select another object. Batch edits and
repairs support Undo/Redo.

Select several assets or MonoBehaviours of the same type to edit their Components
together. Components are matched by concrete type, even when their lists have
different lengths or ordering. Fields show Unity's mixed-value indicator; changing
a field preserves other values and references on each object. A component present
on only some objects is labelled **N/M objects**: its fields edit those objects,
and **Add** supplies a default instance to the remaining objects. The component
picker marks a type as Added only when every selected object already has it.

Required components remain above existing components, with the number of objects
missing each type. Their **Add** buttons repair only objects requiring that type.
Removal asks for confirmation with the affected object count. Edits, additions
and removals support Undo/Redo across the selection and record prefab instance
overrides. Both UI Toolkit and IMGUI inspectors support this workflow. Custom
owner inspectors must opt into Unity multi-object editing with
`[CanEditMultipleObjects]`.

For a MonoBehaviour such as `WeaponBehaviour`, use the same button on the scene
object or prefab, or select **Weapon Behaviour** in the profile's **Type** dropdown.
The container is detected automatically. Profiles apply to the owner type and
container, so `WeaponAsset` and `WeaponBehaviour` have separate profiles.

MonoBehaviour validation scans prefab assets under `Assets`, all open loaded
scenes (including unsaved scenes), and the current Prefab Mode contents. Inactive
objects and components in prefab children are included. Closed scenes are not
opened or scanned. Each component instance is checked separately, with its asset
or scene/hierarchy path shown in the detail panel and row tooltip. Search also
matches that path. **Select object** locates the owning GameObject. Adding or
editing components on prefab instances records overrides and supports Undo/Redo;
the prefab source is not changed by repairing an instance. Save modified scenes
or prefabs through the usual Unity workflow.

The Component Validation window lists matching assets under `Assets`, including derived asset types
and sub-assets, with Ready/Missing/Error status. Search by name/path or enable
**Only problems**. Select an asset to see every required component and every
missing type. **Selection → Select in Unity** locates the selected owners. Single and multiple selection
use the same grouped component cards, missing rows, filters and editing toolbar.
Open the **Requirements** tab to edit profile settings; drag the divider to resize the object
list and editor. Right-click a component to open its script or the profile defining
its requirement. Script navigation requires an unambiguous source file. Use
**Add** to create it with default values, then configure its fields. Add and field
editing support Undo. Scanning never adds components or saves assets.

Requirements use exact concrete types, matching the container's unique-type
semantics. Additional components are allowed. Broken type references, invalid
or ambiguous containers, null entries and duplicate components are errors rather than a
successful validation. A type/assembly rename in a profile is reported explicitly;
remove the stale requirement and select the replacement. Profiles with no
requirements are allowed but clearly marked as unconfigured.

Results refresh on project/object changes, Undo/Redo and window focus. **Refresh**
also rescans manually. Profiles are independent: select the profile whose contract
you want to check. The public editor API
`ComponentRequirementsValidator.Scan(profile)` provides the same results for
future build/CI checks; no build blocking is enabled by default.

Validation uses the same compact layout and shared themes as Components Table.
Choose a profile in the **Requirements** list on the left. **Refresh** stays on
the right of the menu row; **File → New
requirements profile** creates a profile. The **Requirements** tab in the right
pane edits the current profile's Parent, own required components, target Type
and Container. **+ Add** opens the component picker; **−** removes a local
requirement. Inherited requirements show **From…**, which selects their defining
profile in the window for editing. Changes support Undo/Redo and refresh results.
The **Inspector** tab edits the selected objects; selecting object rows returns
to this tab. Both tabs keep their state while switching. **View → Profile
settings** also switches tabs. Search and **Only problems** sit below the menu; search matches
all space-separated words in the object name and location. Filters survive window
recreation, and rows use natural name order (`Weapon 2` before `Weapon 10`).
**Selection → All objects / No objects / Invert objects** operates on the visible
results. **Select in Unity** selects the owners in the Project or Hierarchy.
Object counts, issue counts and selection counts appear in the bottom status bar.
The list remains virtualized; refreshing status preserves an open component editor.
The Requirements list shows project profile assets, keeps the current profile on
refresh, and updates when profiles are created, renamed or deleted. Both list
panes can be resized by dragging their dividers.
The **Requirements › Parent › Current profile** path above the results shows the
inheritance chain. Click any ancestor to select it in the left list and validate
its objects. The current profile is bold; broken parents and inheritance cycles
are marked with a warning. The path updates after profile changes and Undo/Redo.

## Inheriting requirements

**Profile role** determines whether a profile applies directly to objects:

- **Validation** uses the selected Type and Container to validate matching objects.
- **Requirements only** provides its own and inherited requirements to children.
  Its target type and container are ignored, and it never scans or validates objects
  independently. Existing target settings are retained when switching roles.

Existing profiles retain the Validation role by default. For a `Gun → Weapon`
chain targeting the same script, set Gun to **Requirements only** and Weapon to
**Validation**. Only Weapon is discovered by the inspector, table and Validation
navigation, and its effective requirements include Gun's requirements. Multiple
Validation profiles can still target the same type deliberately.

Assign another requirements profile in **Parent**. The effective contract combines
all ancestors with **Own requirements**, with each component type required once.
The inspector displays inherited rows separately with a button to the defining
profile. Edit shared requirements in that parent; inherited requirements cannot
be removed or overridden in the child. Removing Parent removes only inherited
requirements. Existing local duplicates remain editable but are checked once.

For example, if Weapon needs Gun's common requirements plus its own additions,
select `GunRequirements` in the **Parent** field of `WeaponRequirements`. Put shared components in Gun,
and unique components in Weapon. Parent/child direction is determined by this
reference, not by asset names or C# inheritance.

Only the component requirements are inherited: each validated profile keeps its
own Type and Container. A parent can also act purely as a shared requirements
list with role set to Requirements only; select a configured child when validating objects. This
allows sharing the same common contract between ScriptableObject and MonoBehaviour
profiles. Parent edits affect children immediately; requirements are not copied.

Self-parenting and ancestry cycles are rejected by the picker. Serialized cycles,
missing parent references and lost inherited component types are reported as
validation errors. The component picker marks inherited requirements as Added.
Parent changes support Undo/Redo. `RequiredTypes` remains the profile's local list;
`GetRequirements(out error)` returns the merged types and their defining profiles.

# Dependency injection

Implement `IInjectableComponent` on components that need dependencies. It is a
marker extending `IComponent`; the dependencies themselves use the chosen DI
framework's normal field, property, or method injection attributes.

The core `Anvelop.Components` assembly has no references to DI frameworks.
Optional bridges are separate assemblies under `Integrations`;
framework packages are installed by the consuming project, not bundled here.

## Zenject / Extenject

1. Install a distribution exposing the `Zenject` assembly in your project.
2. Add `ANVELOP_COMPONENTS_ZENJECT` to the project's Scripting Define Symbols.
   This enables only `Anvelop.Components.Zenject`, not the core assembly.
3. Reference `Anvelop.Components` and `Anvelop.Components.Zenject` from your game
   asmdef, along with `Zenject` if your code uses its types. Keep **Override
   References** disabled for the auto-referenced `Zenject-usage.dll` attributes.

```csharp
using System;
using Anvelop.Components;
using Anvelop.Components.Zenject;

[Serializable]
public sealed class DamageComponent : IInjectableComponent
{
    [global::Zenject.Inject] private IDamageService _damageService;
}

// Register IDamageService in the container first.
// _components is the existing serialized Anvelop.Components.Components instance.
container.InjectComponents(_components);
```

Remove the define before removing Zenject. A distribution using a different
assembly name needs a project-owned bridge using the generic callback below.

## VContainer

1. Install the `jp.hadashikick.vcontainer` UPM package. Its presence automatically
   enables `Anvelop.Components.VContainer` via an assembly-local Version Define.
   For an installation under Assets instead, add `ANVELOP_COMPONENTS_VCONTAINER`
   to Scripting Define Symbols; remove it before removing that installation.
2. Reference `Anvelop.Components`, `Anvelop.Components.VContainer`, and
   `VContainer` from your game asmdef.

```csharp
using System;
using Anvelop.Components;
using Anvelop.Components.VContainer;

[Serializable]
public sealed class DamageComponent : IInjectableComponent
{
    [global::VContainer.Inject] private IDamageService _damageService;
}

// Register IDamageService in the scope first.
resolver.InjectComponents(_components);
```

Both bridges can coexist. They call the supplied container's normal injection
operation for each existing `IInjectableComponent`; components are not created,
registered or replaced. Without the frameworks and their enabling symbols, the
bridge assemblies are excluded from compilation. The core and Editor continue
to work without either framework, and the core asmdef never needs editing.

### Migration from the previous hooks

Replace `container.Inject(_components)` with `container.InjectComponents(_components)`
(or `resolver.InjectComponents(_components)` for VContainer), add the bridge's
namespace and reference its assembly. Remove framework references previously
added to `Anvelop.Components.asmdef`.

Do not add `[Inject]` to the serialized `_components` field: inject its existing
value explicitly. Injecting the collection itself or its owning MonoBehaviour /
ScriptableObject does not automatically traverse the components. Call the bridge
from your owner's injection method or your composition root.

## Other containers

The framework-neutral API is unchanged and works without either bridge:

```csharp
_components.Inject(component => container.Inject(component));
```

## Behavior

- Only `IInjectableComponent` instances participate; ordinary components and null
  entries are skipped.
- Injection follows the existing group/order/type sort, using a snapshot taken
  before the first callback. Changes made during injection affect the next call.
- Every call performs injection again with the supplied container. `Add` does not
  inject automatically and the collection does not retain the container.
- Exceptions from the container propagate and stop the current pass.
- These are existing serialized instances: use field/property/method injection,
  not constructor injection. Dependency lifetime and disposal remain the caller's
  responsibility.

API references: [VContainer method injection](https://vcontainer.hadashikick.jp/resolving/method-injection)
and [Zenject documentation](https://github.com/modesttree/Zenject#injection).

## Defaults and shared components

Create **Assets → Create → Anvelop → Components → Components Asset**. This is a
runtime ScriptableObject containing the same Components container and editor.
It can hold several component types and serve as both a preset and shared source.

Set **Project defaults** in its inspector or in the **+ Add** picker. The chosen
asset is stored in `ProjectSettings/AnvelopComponentDefaults.asset`; include that
file in version control to share the choice with your team. Adding a component
through the editor, including requirement repairs and bulk additions, deep-copies
its local value from this preset. Nested serialized data is independent; Unity
object references remain references. Missing types use constructor defaults.
Existing components never change when a preset is edited. Runtime `Add<T>()`
continues to use its constructor and does not depend on editor project settings.

In **+ Add**, choose one of three modes:

- **New component**: use project defaults, or constructor defaults.
- **Copy from asset**: select a Components Asset and copy one of its local types.
- **Shared reference**: select an asset and type; consumers read the same source
  component instead of storing a local copy.

For an existing component, right-click its card and choose **Use shared asset…**.
Replacement applies to the selection and supports Undo. Shared cards show their
source, an **Open** action, and read-only values that refresh after source edits.
**Make local copy** detaches the reference while preserving its current values.
Removing a reference removes only that consumer's entry, never the source data.

To transfer a whole component between objects, right-click its card and choose
**Copy component**, then right-click the destination's **Components** header and
choose **Paste component**. This works in Unity Inspector, the table's Inspector,
Validation and the IMGUI drawer, including empty containers. Existing components
of the copied type are replaced; other types are preserved. **Paste component
values** on a card restricts insertion to that card's type. Nested data is copied
independently, while Unity object references remain references. Paste applies to
all selected objects in one Undo step and rejects a read-only or incompatible
target before making changes. Copying a mixed multi-selection is disabled; select
one object or components with identical values to copy.

Copying a shared card normally captures a local snapshot without modifying its
source. The component clipboard is compatible with the table's cell menu. If the
table explicitly copied a shared reference, **Paste component** preserves that
link; **Paste as local copy** uses the captured values instead.

A selection containing both local and shared versions of one type displays that
row read-only. Select local objects separately to edit them, or make the shared
entries local first. Batch copy, reference, detach and remove support Undo and
prefab instance overrides. References satisfy requirements using the resolved
component type; broken sources produce validation errors and missing requirements.
Repairing a broken required reference with **Add** replaces it with a local default.

Sources must be `ComponentsAsset` assets that directly own the selected type.
Self-references and chains of references are rejected. Other ScriptableObject and
MonoBehaviour containers can consume those sources. The runtime API `TryGet<T>()`,
`Has<T>()`, `Items`/`IComponents.Components`, sorting and injection resolve shared
values. `Components.AddReference(source, typeof(MyComponent))` also creates one
at runtime. Each entry reserves its concrete type, even if its source breaks;
`Count` includes broken entries and resolved enumeration returns null for them.
Read-only is an editor rule, not C# immutability: runtime code receives the shared
instance, so use shared components for configuration rather than per-object state.

## Asset table

Open **Table** from the Components toolbar on a ScriptableObject (single or
multiple selection), or **Tools → Anvelop → Components → Asset Table**. The window
selects the current type and Components field automatically. The **Asset type**
dropdown lists only concrete ScriptableObject types with a serialized Components
field, including inherited or nested fields. Unrelated scripts and MonoBehaviours
are excluded. Types are sorted by name; duplicate names include their namespace.
Switching types clears the previous filter and selection, and the chosen type
survives window recreation. **Container** chooses between multiple fields.
The table includes assets and sub-assets of that exact type under `Assets`.

**Simple view** is enabled by default and highlighted in yellow when active. The
table remembers your choice for this project across window closes and Editor
restarts. This mode displays lightweight text previews instead of a bound editor
in every cell, reducing the cost of scrolling. Double-click a cell or press **F2**
to open its normal editor; **Enter** or **Escape** returns it to a preview. Selection,
clipboard operations, pinned columns and the Inspector remain available. Complex
fields use **Edit…** to open the Inspector. Long text previews are limited to 256
characters; editing and copying still use the full value.
Color and Color32 fields use color swatches across the cell width instead of RGBA text. A
checkerboard shows transparency; hover the cell for RGBA values. The swatches are
recycled with rows and create no native ColorField or editing buffer while browsing.
Double-click or F2 opens the normal color editor when needed.

Choose **View → Theme** to change the table's colors. Options are **Unity Editor**
(the default), **VS Code Dark**, **VS Code Light**, **Dracula**, **Nord** and **One Dark**.
The checked item is active; changes apply immediately to the table, its Inspector
and the guide. Your choice is saved for this project across window closes and
Editor restarts. Switching colors keeps sorting, selection and cell editors.
These are UI adaptations of the original palettes:
[VS Code](https://github.com/microsoft/vscode/tree/main/extensions/theme-defaults/themes),
[Dracula](https://spec.draculatheme.com/),
[Nord](https://www.nordtheme.com/docs/colors-and-palettes/),
[One Dark](https://github.com/atom/one-dark-syntax/blob/master/styles/colors.less).

Rows are assets; columns are serialized component fields, with two-line headers
showing component and field names. Resize or hide columns using the native header
controls; wide tables scroll horizontally. Each heading has a sort button:
click it to sort ascending, then click again to reverse. The active column shows
**↑ / ↓**. Rows start in name order using natural number comparisons, so
`w 11` comes before `w 109` and `w 111`. Text comparisons ignore letter case;
numeric fields compare their values. Shared cells use the source value, arrays
sort by item count, and missing fields stay at the bottom in either direction.
Equal values are ordered by asset name. Filtering, refresh and Undo preserve the
chosen sort; row and cell selections continue to refer to the same assets.

Hover an asset name to see its path;
double-click an asset name to open that asset alone in the Inspector pane.
Right-click the **Asset** cell and choose **Open in New Inspector** to open a new
asset Inspector window bound to all selected assets when several rows are
selected. It hosts standard Unity inspectors through public Editor APIs,
supporting multi-object editing. Custom inspectors without multi-object support
are shown separately for each asset. With zero or one selected row it opens
the clicked asset. Each invocation creates a separate
window; changing the table or Project selection does not retarget it. This also
works in the pinned Asset column.
The filter matches name/path/GUID (full or partial), ignores case, and requires every space-separated
word to match. The **Selection** menu contains **All assets / No assets / Invert assets** and **Select in Project**, which
transfers selected assets to Unity. Hidden rows are removed from both kinds of selection.
Separators distinguish asset-row selection, cell selection and navigation to Project.

Use the **Filters** rail on the left or **View → Saved filters** to open a list of
named searches. Enter a query in the usual search field, click **Add** in the
panel and give it a name and an optional group. Choose an existing group from
the arrow beside the Group field or type a new name. Filters without a group appear
as **Ungrouped**, which is always visible, even when empty. Use **Add Group**
to create an empty named group without entering a search query.
**File → Save current filter…** opens the same inline
form when the panel is hidden. Click a saved filter to apply it immediately;
**All assets** clears the search. Saved filters use the existing syntax, including
value comparisons, names, paths, GUIDs and `is:missing`.

Right-click an entry to **Rename…**, **Duplicate filter**, **Move to group**,
**Update from current filter**, **Copy filter** or **Delete**. Updating preserves the entry's name; deleting keeps the current
query. Conflicting names receive **(2)**, **(3)** and so on when saving,
renaming or moving; another filter is never overwritten. Group renaming uses
the same suffixes. Groups and entries use natural name sorting. Groups can be
collapsed by clicking their name or arrow; right-click a group to add the current
filter there, rename it, duplicate it with all its filters, or delete it.
Deleting a populated group also deletes its filters in one Undo step.
Ungrouped can be duplicated into a named group but cannot be renamed or deleted.
Drag a filter onto a group or one of its entries
to move it there. Hover over a collapsed group to expand it; drag near the list
edges to scroll. Dropping on **All assets** removes its group. Moving a filter
keeps the current table query. Press **Escape** to cancel a drag before dropping;
use **Edit → Undo / Redo** or Unity's usual shortcuts to undo a completed move.
Adding, renaming, duplicating, updating and deleting filters and groups also support Undo/Redo.
Named groups remain available when their last filter is moved or deleted,
including after reopening the Editor, and accept new filters and drops.
Drag the divider to resize the panel freely or hide it with the left rail.
Panel visibility and saved filters survive window closes and Editor restarts.
Filters are personal settings stored locally per project and available for all
asset types and Components fields. Switching types keeps the same saved filters.
A query is evaluated against the current table; it does not switch the asset type.

**Selection → Math** and the cell context menu offer **Sum**, **Average**,
**Minimum**, **Maximum**, **Median** and **Count** for selected numeric cells.
Each operation opens this table's console with the result and the number of
numeric cells used. Integer and floating-point fields, including shared values,
are read without changing assets. Other types, missing fields and NaN/infinite
values are excluded; the message reports how many cells were skipped. Count counts
the numeric cells used. With no usable numeric cells, these commands are disabled.
Right-clicking within the cell selection uses the full selection; right-clicking
elsewhere uses only that cell. Selecting asset rows alone does not select cells.

Use **is:missing** to show only rows missing at least one required component.
**Validation → Show rows with missing required components** adds this keyword to the
search field while preserving the rest of the query. Repeating the command keeps the
existing filter; remove the keyword from the search field to show all rows again. Combine it with names, paths
and value conditions. Requirements come from valid profiles matching the exact
asset type and Components field, including parent profiles. Valid shared references
satisfy requirements; broken references count as missing. Required missing cells
have an amber border and **Add required** / **Repair required…** actions. A required
type gets a Status column even if absent from every asset. Adding or repairing a
component and Undo update the filtered rows. Optional missing components are not
included in this filter.

**Validation → Add missing required components to visible rows** adds all missing
requirements to the current filtered rows. **Add missing required components to
selected assets** limits the operation to the selected asset rows. Both include
inherited requirements and use project defaults for new local components. Existing
values and valid shared links stay unchanged; broken links are replaced with local
components without modifying their sources. Read-only assets are skipped. A single
Undo restores the entire operation, including broken links; the `is:missing` filter
updates after adding, undoing or redoing components.

Drag through names in the **Asset** column to select a row range; dragging back
shrinks it. **Ctrl/Cmd-drag** adds the range to the current selection. Holding near
the top or bottom edge scrolls through more rows. This also works with pinned names;
ordinary click, Ctrl/Cmd-click and Shift-click remain available.

**File → Export selected rows as TSV** copies selected asset rows to the clipboard
and is disabled when no rows are selected. **File → Export all visible rows as TSV**
copies every row matching the current filter, regardless of selection. Clear the
search to export every asset of this type. Both produce tab-separated text ready
for Excel. A header line names
the visible columns, the first column holds the asset name, and every field is
written with its `ToString` (numbers use the invariant culture, shared values export
their resolved value and missing fields stay empty), so plain and complex values both
survive the trip.

A word can also be a value condition on a component field, for example
`amount > 20`, `ammo.amount <= 3`, `title ~ gun` or `prefab = Gun`. Conditions and
words are combined with AND. The operators are `=`, `!=`, `>`, `>=`, `<`, `<=` for
values and `~` (contains) or `!~` (does not contain) for text, enums and object
references. Field names match the column header, either as the field alone or with
the component name in front, so `amount` covers every component that owns an
`amount` field while `cost.amount` selects one of them; `==` is accepted for `=`
and quoted values keep spaces. A row only matches a condition when the component
that owns the field exists on it, shared components are compared through their
resolved value, and fields that cannot be compared — or that match no column — are
reported below the search box.

Short names are available directly in the search field: **cost > 20**,
**title ~ gun**, **power.min >= 5**. When a component has one comparable field,
you can use its short name without the field name. Components with several fields
use `component.field`. Suggestions omit namespaces, leading underscores and
unnecessary component-name words. They only offer unambiguous component aliases;
when short names collide, they include more of the component name. Existing full
component names and serialized field paths remain accepted. Hover a suggestion to
see the actual column it filters, including all columns covered by a bare field
name such as `amount`.

While the search box is focused it suggests what can come next: field names, then
the operators the field supports, then its enum or boolean values. **Up / Down**
picks a suggestion, **Enter** or **Tab** completes it at the caret, a click does the
same, and **Escape** closes the list before it would clear the table selection.

Every column header has a pin button. Pinned columns move to the left and remain
visible while scrolling; click the pin again to release a column, or use
**Columns → Unpin all columns**. Names are pinned by default. Pin choices and the
Inspector state survive an editor reload.

**Help → Table controls** opens a separate, resizable guide with topic navigation,
short instructions, filter examples and keyboard shortcuts. Keep it open next to
the table while working.

The common-value bar appears below the table only while cells
are selected, keeping the grid steady during range selection.
Asset counts, selected row/cell counts and clipboard messages appear in the bottom
status bar. A single toolbar puts search first, followed by a compact asset-type
picker, the container choice (when needed), Refresh and Simple view. Filter warnings
appear below it only when a condition cannot be used.

### Table console

Click **Console** in the bottom status bar or **View → Console** to show the panel.
It starts hidden and keeps collecting messages while hidden. Enable
**Settings → Show console on log** to open it automatically when a message arrives;
this option is off by default. **×** returns the space to the table. Drag the
handle above the console toolbar to change its height. Height, visibility and both
console settings are remembered per project. Each window owns its own history,
preserved during UI/domain reloads.
**Clear** removes that window's messages. Clipboard/export/repair results, batch
cell edits and extension command failures are also recorded here.
The compact toolbar and severity icons follow Unity Console styling. Counts on the
right show messages, warnings and errors; exceptions and asserts count as errors.

The first message appears at the bottom; new messages stay below older ones and
move them upward. Messages wrap and preserve multiple lines. Their rows are virtualized and batches
of writes update the list together. When the scrollbar is within two pixels of the
bottom, the panel follows new output. Scrolling up stops following; returning to
the bottom resumes it. Select message text and use **Ctrl/Cmd+C** or **Copy selected
text**, or use toolbar **Copy** / right-click **Copy message** to copy the full message
without its timestamp. Text is displayed literally, including rich-text-like tags.

The public API is available on both `ComponentsTableContext` and
`ComponentsTableWindow`, on Unity's main thread:

```csharp
context.Log("Balance check complete.");
context.Log("A config needs review.", UnityEngine.LogType.Warning);
context.Log("Validation failed.\nSee the affected asset.", UnityEngine.LogType.Error);
context.ShowConsole();       // Optional when Show console on log is enabled.
context.ShowConsole(false);  // Hide while keeping messages.
context.ClearConsole();
```

This console receives explicit table API output; `Debug.Log` continues to write to
Unity's Console. Extension callbacks already receive the correct table context:

```csharp
ComponentsTableExtensions.Register("Tools/My reports/Counts", context =>
{
    context.ShowConsole();
    context.Log($"Visible rows: {context.VisibleAssets.Count}");
});
```

### Extending the table from your own Editor code

The window has a menu bar with **File**, **Edit**, **Selection**, **Columns**, **View**, and **Help**. Register
commands from any external Editor script; no changes to the plugin are needed.
Paths such as `Selection/LogSum`, `File/My export`, or `Tools/Reports/Validate`
add items, submenus, and new top-level menus. Built-in commands remain available.

```csharp
using System.Linq;
using Anvelop.Components.Editor;
using UnityEditor;
using UnityEngine;

public static class MyTableCommands
{
    [InitializeOnLoadMethod]
    private static void Register()
    {
        ComponentsTableExtensions.Register("Selection/MyLogSum", context =>
        {
            double sum = 0;
            foreach (var cell in context.SelectedCells)
                if (cell.TryGetNumber(out var number)) sum += number;
            context.Log($"Sum: {sum}");
        }, context => context.SelectedCells.Any(cell => cell.TryGetNumber(out _)));
    }
}
```

Place this in an `Editor` folder outside the plugin. If you use an asmdef, make
it Editor-only and reference `Anvelop.Components.Editor`. The project includes
an independent example in the Table extensions sample
(`Samples~/TableExtensions/Editor/TableSelectionCommands.cs`)
that adds **Custom / LogSum** and a **Log sum** toolbar button. They sum selected numeric cells (including shared
values), ignore other field types, and log the sum and numeric cell count to
the table console (open **Console** in the bottom bar). With no numeric cells selected, the item is disabled. Selecting asset
rows alone does not select their cells.

#### Adding cell operations to both menus

Use `RegisterCellCommand(path, execute, validate = null, priority = 100,
refreshAfterExecute = true)` for operations on selected cells. Its path is relative
to **Selection**: `Math/Range` adds **Selection → Math → Range** and **Math → Range**
in the cell context menu. A simple path such as `My operation` works too. The same
command, validator and priority are used in both menus. Cell operations are grouped
together before **Select in Project**. Existing `Register` commands appear only in
the menu bar; toolbar registration is unchanged.

Register from `InitializeOnLoadMethod` in an Editor script outside the plugin:

```csharp
using System.Globalization;
using System.Linq;
using Anvelop.Components.Editor;
using UnityEditor;

public static class MyCellOperations
{
    private static bool Finite(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value);

    [InitializeOnLoadMethod]
    private static void Register()
    {
        ComponentsTableExtensions.RegisterCellCommand("Math/My range", context =>
        {
            var values = context.SelectedCells
                .Select(cell => cell.TryGetNumber(out var value) ? value : double.NaN)
                .Where(Finite).ToArray();
            if (values.Length == 0) return;
            var range = values.Max() - values.Min();
            context.ShowConsole();
            context.Log($"Range: {range.ToString(CultureInfo.InvariantCulture)} " +
                $"({values.Length} numeric cells)");
        },
        validate: context => context.SelectedCells.Any(cell =>
            cell.TryGetNumber(out var value) && Finite(value)),
        refreshAfterExecute: false);
    }
}
```

The callback and validator receive the effective cell selection: right-click
inside the selection uses all selected cells; outside it uses only the clicked
cell. Opening a context menu alone does not change the selection. Missing fields
are still addressed by `Owner`, `ComponentType` and `PropertyPath`; value reads
return false. Without any cells selected, the menu-bar command is disabled even
when no validator was supplied. Validators should be fast and free of side effects.

For an operation that modifies cells, use `context.SetSelectedValues` to preserve
type checks, shared-value restrictions, constraints and grouped Undo. For example:

```csharp
ComponentsTableExtensions.RegisterCellCommand("My tools/Double floats", context =>
{
    var error = context.SetSelectedValues(cell =>
    {
        cell.TryGetValue(out var value);
        return (float)value * 2f;
    });
    if (error != null) context.Log(error, UnityEngine.LogType.Warning);
}, validate: context => context.SelectedCells.All(cell =>
    cell.CanEdit && cell.ValueType == typeof(float)));
```

Keep the returned `IDisposable` to remove a command from both menus. Registration
and disposal update every open table window; register again after a domain reload.
Cell commands share the menu-path registry with `Register`, so duplicates and
conflicts with built-in menu/context commands are rejected. Set
`refreshAfterExecute: false` for calculations and reports that only read values.
The Table extensions sample's `Editor/TableSelectionCommands.cs`
registers **Math → Range** through this public API. Built-in Math commands use the
same cell-command handling for selection, validation and execution.

`Register(path, execute, validate = null, priority = 100)` returns an
`IDisposable` handle. Keep and dispose it if the command should be removed later;
otherwise it stays registered until domain reload. Use `InitializeOnLoadMethod`
to register again after compilation/reload. Registration and removal update all
open table windows immediately. Smaller priorities appear first within a menu;
equal priorities sort by path. Empty path segments, duplicate paths, and built-in
paths are rejected, as are paths that would make a command and submenu share a
name. Registration and callbacks run on Unity's main thread.
Keep validators fast and free of side effects. Callback exceptions are logged;
validator exceptions disable the item.

Use `RegisterToolbarButton(id, label, execute, validate = null, priority = 100,
tooltip = null)` to add a button before **Simple view**. The type selector, Components
field selector and **Refresh** sit on the right of the menu row. For example, register from
an `InitializeOnLoadMethod` in your own Editor assembly:

```csharp
ComponentsTableExtensions.RegisterToolbarButton("MyTools.LogSum", "Log sum", context =>
{
    var sum = context.SelectedCells.Sum(cell => cell.TryGetNumber(out var value) ? value : 0);
    Debug.Log($"Selected sum: {sum}");
}, context => context.SelectedCells.Any(cell => cell.TryGetNumber(out _)),
    tooltip: "Log the sum of selected numeric cells");
```

Button IDs are unique within the toolbar registry; labels may repeat. Smaller
priorities appear first, with equal priorities sorted by ID. Keep the returned
`IDisposable` to remove a button later. Registration and disposal update every open
table immediately without rebuilding the search field or other built-in controls.
The button's enabled state follows its own window's selection and table refreshes;
execution validates again and receives a fresh context. If validation depends on
state outside the table, call `context.Refresh()` after that state changes. Callbacks
use the same refresh and exception handling as menu commands. Register again after
a domain reload, just as with menu extensions. Buttons inherit the table's theme.

Each callback gets a fresh `ComponentsTableContext` for the window used:

- `AssetType`, `ContainerPath`, `Assets`, `VisibleAssets`, `SelectedAssets`,
  and `SelectedCells` describe the table and its current selection. Collections
  are read-only snapshots; asset objects themselves are Unity objects.
- Each cell exposes `Owner`, `ComponentType`, `PropertyPath`, `ValueType`,
  `CanEdit`, `TryGetValue(out object)`, and `TryGetNumber(out double)`.
  Reads resolve the current component or shared source without retaining
  `SerializedProperty` handles. Missing fields and broken links return false.
- `SetSelectedValues(cell => newValue)` edits the captured cell selection. Return
  the same boxed type as `TryGetValue`; Unity boxes enums as numeric values.
  The callback must only calculate a value. All values are prepared and validated
  before writing, constraints such as Min/Range are enforced, and the operation
  is one Undo step. Shared/read-only fields reject the entire edit. The return
  value is null on success or a readable error string; callback exceptions propagate
  to the menu's error handler. Successful writes queue a table refresh.
- `Refresh()` queues a value refresh; `Refresh(true)` also rescans assets.
  Commands queue a value refresh after execution. For custom changes made directly
  to asset objects, use Unity's SerializedObject/Undo APIs yourself, then refresh.
- `Window.GetContext()` captures an updated context when needed. Prefer using a
  context within its synchronous command invocation; its selection is a snapshot.

For example, a command can increment selected integer fields and report validation
errors without writing directly to the assets:

```csharp
ComponentsTableExtensions.Register("Selection/Increment integers", context =>
{
    var error = context.SetSelectedValues(cell =>
    {
        cell.TryGetValue(out var value);
        return checked((int)value + 1);
    });
    if (error != null) Debug.LogWarning(error);
}, context => context.SelectedCells.Count > 0 && context.SelectedCells.All(cell =>
    cell.CanEdit && cell.ValueType == typeof(int)));
```

### Working with cells

**Selection → Text** (also in the cell context menu) offers **Replace…**, **Trim**,
and **Add prefix and suffix…**. Select editable string cells only. Replace is
literal and case-sensitive; an empty replacement deletes matches. Trim removes
whitespace at both ends. Prefix and suffix can be added together or individually.

**Selection → Math** also includes **Multiply…**, **Add or subtract…**, **Clamp…**,
**Round…**, **Normalize…** and **Randomize…** for editable numeric cells. Use 1.15
to multiply by +15%, a negative amount to subtract, and minimum/maximum bounds to
clamp or randomize. Round supports 0–15 decimal places or a positive step such as
0.5, 5 or 10. Integer results round to the nearest whole number with halves away
from zero; Clamp and Randomize keep whole values inside the interval. Field types
are preserved and overflows are rejected.

Normalize is available for **float/double** cells to preserve fractions. Range mode
maps the minimum to 0 and maximum to 1; equal values become 0. Sum mode scales
nonnegative values to a sum of 100%, requiring a positive finite total. Randomize
uses the same generated values for preview and Apply; **Reroll preview** generates
another set. Integer endpoints are inclusive.

Parameter windows show the first three before/after values and the total number
of changed cells. They keep the selection captured when opened. Cancel changes
nothing; Apply rechecks the current values and commits the entire batch as one
Undo step. Shared, missing and incompatible cells disable these operations.
Existing Min/Range constraints are enforced; a failure cancels the whole edit and
is shown in the window and table console. Operation results are logged to that
table's console. These built-in operations use the same cell-command handling as
`RegisterCellCommand` extensions.

- Click a value to select it; **Ctrl/Cmd-click** adds/removes individual cells. The
  selected asset rows stay selected and the panel keeps pointing at the clicked
  component; a single click never opens the panel by itself, while double-clicking a
  read-only shared cell forces the Shared Inspector open on its source.
- **Shift-click** or drag selects a rectangle across visible rows and columns.
- Click **Asset** to select all visible assets; **Escape** clears asset or cell selection.
- Click a field header or **Selection → Select column** to select that field across visible assets.
- Arrows and **Tab** move between cells; Shift+arrows extend the selection.
- **Double-click / F2** edits an individual cell. Cells show native Unity fields,
  including color previews, object pickers, checkboxes and enum menus.
- **Enter** focuses the common-value input below the table. **Apply to N cells**
  assigns that value to all selected fields. **Selection → Clear cells** clears the cell selection; **Escape** clears both selections.

The common-value input supports fields with different names, including several
fields on one asset, when their serialized and declared C# types match. Supported
values include numbers, strings, booleans, enums, colors, vectors and object
references. Mixed types are explained without automatic conversion.

**Ctrl/Cmd+C** copies a rectangular selection; **Ctrl/Cmd+V** pastes tab-separated
rows, including blocks copied from Excel. A single clipboard value fills selected
cells. A block starts at the selection anchor and must fit within visible rows and
columns. Clipboard editing supports numbers, strings, booleans and enum names;
quoted text preserves tabs, newlines and quotes. Numbers use invariant formatting
(decimal point). Missing, linked, unsupported or invalid fields reject the entire
paste. Clipboard insertion never creates assets or components implicitly.

Apply and paste validate every target, including read-only state, compatibility
and Min/Range constraints, before writing. Each operation is one Undo action.

### Components and complex fields

The table uses the full width by default. Click the narrow **Inspector** tab on the right to open the regular
Components editor for selected assets, or double-click an asset name to open that
single asset there. Click asset names with Ctrl/Cmd or Shift,
or use the Select menu, to edit those assets together in the inspector.
**Edit…** opens complex fields and arrays in that panel while preserving a selected
group when the clicked asset belongs to it. Missing components have an **Add
component** button, using the normal defaults and Undo. Linked values show a small **S** (Shared) badge
in the cell, show their source in the tooltip and remain read-only. The badge is also visible in Simple view and on complex fields. The panel keeps the
Requirement, Validation and Add actions but not the **Table** button, because the
panel already is the table.

The panel has two tabs. **Row inspector** edits the selected assets, exactly as
before, and any row selection or **Edit…** moves back to it. **Shared Inspector** shows
the source asset a shared component points at, with the same components editor. A
double-click on a read-only shared cell opens the panel on that source and selects
the source in Unity. **Sharing → Open source** in its context menu and **Open source**
in a shared row's menu do the same, and **Edit…** does it for rows. The **S** badge in a shared cell does the other half of the job and
opens **Choose Shared Source**: that window lists the project's Components Assets,
searchable by name or path, and marks each one **Has `Cost`** or **Missing `Cost`**,
so it is obvious which assets can act as the shared source. Assets that own the
component are listed first and only they can be applied; the current source carries
a **Current** badge, and picking a row replaces the link without leaving the table.
Each available source previews the component's field names and values below its
path, for example **Amount: 81** or **Min: 10 · Max: 20**. Hover over the preview
to read all fields when the text is shortened. These previews are read-only and
cached when the source list refreshes; scrolling only reuses labels.
The last tab and source survive a window reload, and a deleted source falls back to
the selected rows.

The table virtualizes rows and releases temporary edit buffers when recycled or
closed. Value refreshes preserve cells; structural changes rebuild columns. The
filter, selected assets and selected cell identities survive window UI reloads.
Changing the asset type or Components field clears cell selection.

### Shared components in the table

Right-click any component cell for **Sharing → Use shared source / Change source**,
**Open source** or **Make local copy**. These actions work on selected assets/cells
of that component type. The **S** badge in a shared cell opens **Choose Shared
Source**, the same window as **Change source**: instead of an asset field it lists the
project's Components Assets with a per-asset **Has / Missing** badge for the
component, so it is clear which of them may be referenced. Shared
values use the usual Unity controls in read-only mode; selecting them never enables
bulk writes to their source.

Copy and paste offer distinct operations:

- **Ctrl/Cmd+C** on a shared cell copies its component reference; normal cells use
  field-value copying. **Copy → Field values** explicitly copies resolved scalar
  values as TSV, including values from shared components.
- **Ctrl/Cmd+Shift+C** or **Copy → Component as shared reference** copies a live
  reference to a saved ComponentsAsset. Local components on other owner types can
  be copied as local snapshots or assigned a shared source first.
- **Copy → Component as local copy** captures a complete component snapshot.
- **Ctrl/Cmd+V** preserves the copied component mode. **Ctrl/Cmd+Shift+V** opens
  Paste Special; the context menu also offers **Whole component as local copy**
  and **Whole component as shared reference**.

A shared reference applies to the **whole component**, not an individual field.
Component paste replaces that component on each selected target; other components
are preserved. Local paste uses the captured snapshot; reference paste reads the
source's current values. The operation preflights all targets, rejects self-links
and invalid sources, and has one Undo step. These explicit component clipboard
payloads are intended for Unity; use Field values for Excel/TSV exchange.
