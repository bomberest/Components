# Unity project context

Inspected 2026-09-25, starting commit `7825bcd`.

- Confirmed: Unity 2022.3.62f2; URP 14.0.12 with an assigned render pipeline;
  legacy Input Manager (`activeInputHandler: 0`). The enabled build scene is
  `Assets/Scenes/SampleScene.unity`; no gameplay startup system was identified.
- First-party library: `Assets/Anvelop/Components`. Serializable plain C#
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
- Tests: Unity Test Framework 1.1.33, EditMode tests in `Tests/Editor`.
- Unity MCP/Pipeline unavailable: no project package or callable Unity MCP tools
  found. Installed Unity 2022.3.62f2 can run a temporary project in batch mode.
- Preserve serialized names, GUIDs, and assets; do not edit generated csproj,
  Library, Temp, or package dependencies for routine library work.
- Sources: ProjectVersion, manifest/packages-lock, GraphicsSettings,
  ProjectSettings, EditorBuildSettings, library README, runtime/container/editor
  sources, samples, asmdefs and tests. No AGENTS.md was found in the project.
