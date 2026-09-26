# Asset component requirements

Open **Tools → Anvelop → Components → Asset Requirements**. Create a profile
(prefer an `Editor` folder outside `Resources`), or select an existing one.
Profiles are editor-only ScriptableObjects; do not reference them from runtime
assets or include them in Addressables/build content.

For the sample weapon assets:

1. Use the **Target Script** object picker to select `WeaponAsset.cs` (or drag the
   script onto the field).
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
inspector selects its matching requirements profile. If several profiles describe
the same type and container, it offers a choice. If none exists, it offers to
create a profile with the asset script and container already configured. Canceling
leaves the project unchanged. The IMGUI drawer also exposes this button.
**Validation** opens the Component Validation window with the matching profile and
current objects selected. Multiple profiles offer a choice; absent profiles can
be created through the same workflow. The toolbar wraps in narrow inspectors.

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
object or prefab, or select `WeaponBehaviour.cs` as the profile's **Target Script**.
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
missing type. **Select** locates its owner in Unity. Single and multiple selection
use the same grouped component cards, missing rows, filters and editing toolbar.
Profile settings are collapsed by default; drag the divider to resize the object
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

## Inheriting requirements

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
own Script and Container. A parent can also act purely as a shared requirements
list without a Script; select a configured child when validating objects. This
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

## Zenject / Extenject

1. Install your DI framework in the consuming Unity project.
2. Add `Zenject` to the assembly references of `Anvelop.Components.asmdef`.
   Keep **Override References** disabled so the auto-referenced `Zenject-usage.dll`
   containing its attributes remains available. If your distribution uses
   different assembly names, use those instead.
3. Add `ANVELOP_COMPONENTS_ZENJECT` to the project's Scripting Define Symbols.

```csharp
[Serializable]
public sealed class DamageComponent : IInjectableComponent
{
    [Zenject.Inject] private IDamageService _damageService;
}

// _components is the existing serialized Anvelop.Components.Components instance.
container.Inject(_components);
```

## VContainer

1. Install VContainer in the consuming Unity project.
2. Add `VContainer` to the assembly references of `Anvelop.Components.asmdef`.
3. Add `ANVELOP_COMPONENTS_VCONTAINER` to Scripting Define Symbols.

```csharp
[Serializable]
public sealed class DamageComponent : IInjectableComponent
{
    [VContainer.Inject] private IDamageService _damageService;
}

container.Inject(_components);
```

The `Components` injection method receives the current `DiContainer` or
`IObjectResolver` and calls that same container's `Inject` for each existing
`IInjectableComponent`. Register their dependencies in that container as usual.
Components are not instantiated or replaced. Both integrations can be enabled;
each container recognizes only its own attribute.

DI packages are optional. Merely installing a package does not enable the bridge:
the matching reference and define must both be configured. Remove the define and
references when removing the DI package. Do not add `[Inject]` to the serialized
`_components` field: inject its existing value explicitly. Injecting the owning
MonoBehaviour or ScriptableObject does not automatically traverse its fields.

## Other containers

Pass their injection operation explicitly without adding any dependency to the
Components assembly:

```csharp
_components.Inject(component => container.Inject(component));
```

Automatic `container.Inject(_components)` support for another framework requires
an equivalent framework-specific method injection hook.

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
selects the current script and Components field automatically. The **Asset type**
script picker switches types; **Container** chooses between multiple fields.
The table includes assets and sub-assets of that exact type under `Assets`.

Rows are assets; columns are serialized component fields. Available columns are
combined across the type's assets, so a missing component appears as **—**.
Columns can be resized and hidden with the native column header controls. Use
horizontal scrolling for wide tables. The asset-name tooltip shows its path.
The filter matches name and path, ignores case, and requires every space-separated
search word to match. **All / None / Invert** operate only on visible results.
Filtering removes hidden objects from the selection; clearing a filter does not
silently select them again. **Select in Project** transfers the selection to Unity.

Edit simple fields directly in cells to change that individual asset. Select rows
with Ctrl/Cmd-click or Shift-click to edit multiple objects in the **Edit selection**
panel on the right. Its component fields show mixed values and apply changes to
all selected objects that contain that component; missing components can be added
there. **Edit…** cells open complex fields, arrays and managed references in that
same panel, preserving an existing selection when the clicked row belongs to it.
These operations use the normal Components editor, including defaults, requirements,
shared references, per-field edits and Undo/Redo. Shared values remain read-only.

The table virtualizes cells and releases their temporary edit buffers when recycled
or closed. Value refreshes preserve the current cell and keyboard focus; structural
changes rebuild columns. The filter and selected assets survive window UI reloads.

### Selecting individual cells

Enable **Select cells** in the table toolbar. Click to select one editable cell,
**Ctrl/Cmd-click** to add/remove arbitrary cells, or **Shift-click** to select a
range in the same column. **Select column** selects that field across the filtered
assets. **Clear cells** clears the cell selection. Blue borders mark selected cells;
selection is independent of row selection and survives virtualization/scrolling.

The right panel shows a **Value** field and **Apply to N cells**. This can update
fields with different names and from different component types, including several
fields on the same asset. Selected fields must have the same serialized and declared
C# type; mixed int/string selections are explained and cannot be applied. Supported
scalar values include integers, floating-point numbers, strings, booleans, enums,
colors, vectors and object references. Complex fields continue to use Edit… in row
editing mode. Shared references and missing components cannot be selected.

Apply preflights every target, including read-only state, type compatibility and
Min/Range constraints, before writing. Only selected field values change; all writes
are grouped into one Undo action. Filtering drops hidden cells from the selection.
Switch off Select cells to resume inline editing and the existing row-selection
editor. Changing the asset type or Components field clears the cell selection.
