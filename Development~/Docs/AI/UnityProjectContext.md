# Unity project context

Inspected 2026-09-25, starting commit `7825bcd`.

Open `Development~` in Unity. The repository root now contains the UPM
manifest and library assemblies, loaded by this project as a local dependency.

- Confirmed: Unity 2022.3.62f2; URP 14.0.12 with an assigned render pipeline;
  legacy Input Manager (`activeInputHandler: 0`). The enabled build scene is
  `Assets/Scenes/SampleScene.unity`; no gameplay startup system was identified.
- First-party library: `Runtime` and `Editor` at the repository root. Serializable plain C#
  `IComponent` instances live in a `Components` container via `SerializeReference`.
  Unique concrete types, group/order/type sorting, optional DI bridges. No ECS
  Entities package or confirmed networking framework.
- Assemblies: runtime `Anvelop.Components`; editor-only
  `Anvelop.Components.Editor`; runtime examples `Anvelop.Components.Samples`;
  EditMode NUnit tests `Anvelop.Components.Tests`. Keep UnityEditor out of runtime.
- Editor UI uses UI Toolkit with a shared `ComponentsEditor.uss`. The existing
  drawer also supports IMGUI hosts. Component edits go through SerializedObject
  and ApplyModifiedProperties for Undo and serialization.
- Asset requirements are independent editor-only profiles selecting a
  ScriptableObject or MonoBehaviour script, serialized container path, and concrete component type
  names. The validator is read-only; the window exposes explicit repairs.
  Container fields are discovered by type (including inherited/nested fields);
  stale names resolve automatically when unambiguous. The Components drawer links
  to matching profiles. Requirements share the existing searchable component picker.
  MonoBehaviour scans cover prefabs under Assets, loaded scenes and current Prefab
  Mode (including inactive children); closed scenes are not opened. Repairs on
  scene prefab instances use SerializedObject to preserve Undo and overrides.
  Profiles can reference a Parent: effective requirements merge the ancestry with
  local types, deduplicate shared types and report their defining profile. Target
  script/container stay local. Cycles and broken ancestry are validation errors;
  the inspector rejects cyclic choices. RequiredTypes stays local; GetRequirements
  resolves the effective contract. Parent changes support Undo/Redo.
  Components drawers show missing requirements as tinted rows before existing
  components, with Add buttons and Undo support. Profile errors remain separate;
  inherited requirements and target/profile changes are reflected in the inspector.
- Multi-selection matches components by concrete type rather than array index.
  Editor-only transient ComponentEditBuffer objects provide a common serialized
  field path for mixed values; edits commit separately to each real owner through
  SerializedObject, preserving other fields and prefab overrides. Add fills only
  missing instances; removal is confirmed and grouped in Undo. Partial components
  display N/M counts; required-component repairs target only applicable owners.
  UI Toolkit and IMGUI use the same editing session and operations.
  Edit buffers use HideInHierarchy | DontSave: HideAndDontSave includes NotEditable
  and disables bound input fields. Regression coverage includes keyboard entry in
  a normal InspectorElement for 100 saved assets, mixed values, and Undo/Redo.
  The Requirements window supports multiple selection and All/None/Invert over
  visible results. Its group editor reuses ComponentsMultiEditor with the active
  profile as the requirements source. Refresh preserves selection by object
  identity, drops hidden rows, and respects explicit None without selecting a
  replacement after a filtered repair. Group editor controls survive value edits.
  Single and multiple window selection share the same grouped component editor.
  Profile configuration starts collapsed, the list/editor divider is resizable,
  and component context menus expose script/requirement navigation. Components
  toolbars wrap below the heading and include Validation, which opens a matching
  profile and transfers the current selection. IMGUI exposes Validation too.
  ComponentsMultiEditor.CreateGUI is shared by normal inspectors, the requirements
  window and the table's Inspector pane; hosts that already are the table pass
  showTableButton false so the pane never offers to reopen its own table.
- Tests: Unity Test Framework 1.1.33, EditMode tests in `Tests/Editor`.
- Unity MCP/Pipeline unavailable: no project package or callable Unity MCP tools
  found. Installed Unity 2022.3.62f2 can run a temporary project in batch mode.
- Preserve serialized names, GUIDs, and assets; do not edit generated csproj,
  Library, Temp, or package dependencies for routine library work.
- Sources: ProjectVersion, manifest/packages-lock, GraphicsSettings,
  ProjectSettings, EditorBuildSettings, library README, runtime/container/editor
  sources, samples, asmdefs and tests. No AGENTS.md was found in the project.
- ComponentsAsset is a runtime source container for defaults and shared values.
  SharedComponentReference lives in the existing SerializeReference list; public
  reads resolve its exact type to a directly owned component in the source.
  No reference chains; old field names and asset schemas remain valid. Runtime
  Add<T> keeps constructor semantics. Editor ComponentDefaults stores the project
  preset in ProjectSettings; editor additions clone serialized defaults, including
  nested managed data, without duplicating Unity object references. Picker modes
  support new/copy/shared, and context menus replace/detach existing entries.
  Shared displays are read-only; mixed shared/local selections are conservatively
  read-only for that type. Edit sessions independently reject write-through.
  Validator resolves shared types and reports broken sources; missing repairs
  replace broken links with local defaults. Undo and prefab overrides use the same
  serialized operations as local components. Runtime consumers receive shared
  instances, not immutable objects; injection also visits resolved shared values.
- ComponentsTableWindow provides a UI Toolkit MultiColumnListView for exact
  ScriptableObject types under Assets, including sub-assets. Components toolbars
  expose Table for SO owners in UITK and IMGUI. Column discovery reads serialized
  component fields; cells use single-owner ComponentMultiEditSession buffers and
  are recycled/disposed with the virtualized view. Complex values route to the
  existing ComponentsMultiEditor in the optional inspector. Cell edits affect one
  asset; selection-pane edits affect selected owners only. Name/path filter and
  All/None/Invert operate on visible rows. Stable value refresh preserves cells;
  structural changes rebuild them. Shared-reference fields stay read-only.
- Table cell selection is always active and stores owner/type/field identities.
  Asset-name dragging selects row ranges in native and pinned views. Ctrl/Cmd-drag
  unions the range with the initial row selection, and edge holding scrolls while
  dragging. Pointer capture starts after a movement threshold on the stable root,
  not a recycled label; release suppresses the native list's single-row selection.
  Capture loss, Escape, filtering/reordering, GUI recreation and close stop the
  scheduled scrolling. Native click and modifier-click selection stay in the list.
  Ctrl/Cmd toggles arbitrary cells; Shift/drag selects rectangles over visible
  columns. Field headers select columns; arrows/Tab navigate, F2/double-click opens
  inline input, Enter focuses the common-value bar. Cells render bound native Unity fields, including ColorField and ObjectField.
  The full component inspector is optional; complex fields open it on demand.
  ComponentTableCells resolves targets afresh and preflights exact types, editability
  and Min/Range before applying a batch with one Undo group. Shared values are never
  written through. Each owner uses one SerializedObject, including multiple fields.
  The top value bar stages edits in a temporary buffer. Clipboard TSV supports
  rectangles and scalar fills for numeric/string/bool/enum fields with quoted text;
  parsing and validation complete before writes. Filtering prunes hidden cell keys.
  UI tests exercise keyboard editing, selection, clipboard atomicity and disposal.

- Table context menus manage shared sources and local copies for selected owners.
  Readable shared cells can be selected/copied but never enable value writes.
  ComponentTableClipboard uses an explicit versioned JSON clipboard envelope with
  a component snapshot and GlobalObjectId for its source. It supports local/reference
  paste with exact-type validation, no reference chains/self-links and grouped Undo.
  Plain field-value copying remains TSV. Ctrl/Cmd+Shift+C copies a component link;
  Ctrl/Cmd+Shift+V exposes Paste Special. Default copy/paste of a shared cell preserves
  its link. Component-level operations are explicitly labelled as whole-component.

- The table File menu offers separate Export selected rows as TSV and Export all
  visible rows as TSV commands (ExportRows in ComponentsTableWindow.Clipboard.cs).
  Selected export is disabled without selected visible rows and never falls back
  to all rows. Visible export ignores selection and respects the filter. Both write to the
  system clipboard as TSV for Excel: a header from the visible column titles, the
  asset name first, then each field through ComponentTableCells.Read with
  Convert.ToString(boxedValue, InvariantCulture) so local, shared and complex values
  export the same way the cell displays them, and missing fields stay empty. Cells are
  escaped with the same EscapeCell helper the cell clipboard uses.
- Table controls are compact: Select menu beside search, contextual cell actions,
  common-value bar below the grid, shortcut reference under ?, and a right-side
  Inspector tab. Every column has a header pin. Pins reorder the visual columns;
  range selection, navigation and clipboard use that display order. Frozen field
  views reuse CellBinding with independent disposable edit sessions and follow the
  virtualized native rows. Pin and inspector state are serialized on the window.
  The Inspector pane has Row inspector and Shared Inspector tabs
  (ComponentsTableWindow.Inspector.cs): rows are the selected assets, and the shared
  tab inspects the ComponentsAsset a shared component points at through the same
  editor. Picking rows or pressing Edit… selects the row tab; the cell arrow,
  Sharing / Open source in the cell menu and Open source in a shared row menu call
  ShowSharedSource remembers the source and component type and selects and pings the
  asset. ActivateCell forces the pane open for a shared cell only when the pointer
  event is a double click (clickCount >= 2, which in a real double click reaches both
  the already selected branch and the clickCount branch), passes reveal false for a
  single click, and starts an inline edit for editable cells. A single cell click
  never opens the pane: ShowCellInspector keeps the row selection, switches to the row
  tab, remembers the component in _inspectorReveal and reveals it once the pane is
  visible, which ShowDetails does after building rows.
  ComponentsEditorUI.SharedMenu routes its Open source action through an optional
  openSource callback, so normal inspectors, the requirements window and the IMGUI
  drawer keep selecting the source in Unity. The shared cell button is ChooseSharedSource
  (⇄), which opens ComponentPickerWindow.ShowReference for that cell's targets. In
  that mode the picker lists every Components Asset (AssetDatabase search, cached
  per focus, filtered by name/path in the shared search field) and each row carries a
  Has <Type> or Missing <Type> badge from Container.FindLocal, with owning assets
  sorted first, the current source badged Current and preselected, and a warning line
  plus a disabled button for a missing one. Use shared reference calls
  ComponentEditorOperations.FromAsset with shared and replace, so it swaps the link
  for the picked asset; assets that do not own the component cannot be applied.

- The table search accepts value conditions beside plain words: amount > 20,
  cost.amount <= 3, title ~ gun, prefab = Gun. ComponentTableFilter compiles the
  query, resolves field names against every column (hidden ones included) by path,
  component name or full type name ignoring case and separators, and evaluates the
  conditions per asset through the same SerializedObject and shared-reference
  resolution the cells use. A bare field name matches every component that owns it,
  conditions and words are ANDed, unknown or non-comparable fields are reported in
  a hint label beside the search box, and the plain word-only path stays free of
  SerializedObject work.

- The same search box completes what can come next. ComponentTableFilterCompletion
  reads the token at the caret and offers comparable column names (bare, then
  component-qualified), the operators that column type supports, and enum or
  boolean values; it shares normalization and operator support with the filter so a
  suggestion is always a valid condition. ComponentsTableWindow.Filter hosts the
  popup: Up / Down move, Enter or Tab complete at the caret, click completes,
  Escape closes it before TableEscape can clear the selection, and the caret is
  read and restored through ITextSelection on the field's "unity-text-input"
  element (Unity 2022 exposes no public text edition caret). Key releases are part
  of the contract: a release of a key the popup acted on must not refresh the list,
  and rebuilding only when the suggestion list actually changes keeps the
  highlighted row from jumping back to the first entry. Escape remembers the query
  it dismissed so refreshes keep the list closed until the text changes. Unity
  blurs the focused element on pointer down over anything that cannot take focus,
  which a suggestion row cannot, so applying a completion refocuses the field,
  restores the caret, and finishes the restore on the pointer release that follows
  the click.

- Table refreshes separate column layout from row content. The column signature
  (container, ordered component types, field paths, complex flag, title) is only
  recomputed when the set of component types changes, so a component added to one
  row never rebuilds the columns. Rows whose component list or link state changed
  rebuild their own cells through CellBinding.Rebuild; every other row keeps its
  bound fields and only syncs values. Genuine column changes still need
  columns.Clear plus per-column Add, and Unity rebuilds the whole list view
  synchronously for each of those; cell content is therefore suppressed until the
  header is complete, and a single Rebuild in ApplyFilter binds the grid once.

- The table exposes an editor-only extension API: ComponentsTableExtensions.Register
  adds path-based commands to its File/Edit/Selection menu bar (and custom roots).
  IDisposable registration handles remove commands from all open windows; external
  InitializeOnLoadMethod hooks restore registration after reload. Each validation
  and execution gets the invoking window's fresh ComponentsTableContext. Read-only
  selection snapshots expose cells with fresh value/shared-source resolution;
  SetSelectedValues delegates to ComponentTableCells.ApplyValues for preflight,
  constraints, shared protection and grouped Undo. External commands must calculate
  values without side effects or handle their own SerializedObject/Undo operations.
  Assets/TableExtensions/Editor is a separate assembly demonstrating Selection/LogSum
  using only public editor API, outside the plugin directory.

- Table virtualization retains CellBinding, PropertyField and the single-owner
  ComponentMultiEditSession on unbind; Rebind updates the owner and buffer instead
  of reconstructing the controls. Missing/complex cells reuse their buttons too.
  A change between local/shared/missing/broken representations rebuilds that cell.
  Unbound cells cannot commit, sync, or receive keyboard editing. Selection addresses
  are immutable across recycling; callbacks use the current Target. Destroy/close
  releases both visible and pooled buffers. The 200-row recycling test verifies
  shared-to-local transitions, correct edit/Undo targets, missing-component actions,
  stable selection and bounded buffer lifetime.

- Simple view defaults to true and persists in EditorPrefs under a key scoped to
  Application.dataPath. The toolbar toggle uses an amber active class. It renders
  text labels, with per-row component references and precomputed field paths, so
  scrolling creates no component editing buffers. Native PropertyFields and buffers
  exist only while a cell is edited (double-click/F2); Enter/Escape or unbind releases
  them. Refresh, Undo, commit and structural changes invalidate cached references;
  shared values resolve their current source. Complex fields open the Inspector.
  Color/Color32 previews use a recycled SimpleColorPreview (cell width × 18) with Painter2D:
  opaque colors draw one rectangle; translucent colors add a small checkerboard.
  The preview ignores picking so cell selection/editing keeps working; RGBA values
  appear in the cell tooltip. It creates no native color control or editing buffer
  and requests repaint only when its color changes. Integration tests cover editing,
  Undo, pinned/shared colors and color preview reuse across 200 rows.

- Table actions live in the window menu bar: File has explicit TSV export scopes;
  Edit groups history and clipboard; Selection separates rows, cells and Project
  navigation. Columns/Unpin all columns manages pins and View/Theme changes colors.
  Built-in roots have a stable order; external roots precede Help/Table controls.
  A single toolbar contains search, a compact unlabelled script picker, the optional
  container choice, Refresh and Simple view. Search takes the remaining width;
  filter diagnostics appear below the toolbar only when needed. A persistent bottom
  status bar hosts clipboard feedback separately from asset and cell counts, so
  clearing/replacing feedback does not remove the counters.

- Help/Table controls opens ComponentsTableHelpWindow, a modeless utility window
  with topic navigation and a scrolling content pane. It replaces the large modal
  DisplayDialog. The selected topic survives an Editor reload; guidance uses current
  menu paths and includes Simple view, Undo, filter examples and shared-value editing.

- Table sorting uses serialized _sortColumn/_sortDescending and a button in every
  native and pinned header. Default Asset order is case-insensitive natural name
  order (numeric runs compare by significant digits without integer parsing).
  ApplyFilter sorts filtered rows before rebuilding; selected object/cell addresses
  survive reordering. Sort values are read once per row, with shared resolution,
  arrays by length, numeric/vector values by value and missing cells last in both
  directions. Reordering finishes active editors and focuses the table before
  recycled controls are rebound, preventing typing into a different owner.

- View/Theme provides Unity Editor (default), VS Code Dark/Light, Dracula, Nord and
  One Dark adaptations. ComponentsTableThemes persists the id in per-project
  EditorPrefs and notifies table/help windows. Applying colors only changes root
  classes and attaches ComponentsTableThemes.uss; native cells/buffers stay bound.
  Scoped palette selectors also override variables on nested acmp-root inspectors,
  without changing standalone component inspectors. Theme commands skip the normal
  command refresh and show dynamic checked status. Pinned header backgrounds/icons
  are updated after style resolution. Integration checks verify actual text contrast,
  editor identity, unchanged values/selection, help synchronization and reopening.
  Group tint is scoped to group headers so cells retain opaque row backgrounds
  across every palette. Simple view's inner toggle input stays transparent; the
  outer control owns its amber highlight. Regression checks cover all rendered
  row/group combinations and the toggle's internal backgrounds.
