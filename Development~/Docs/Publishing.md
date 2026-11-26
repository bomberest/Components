# UPM publishing

The repository root is the UPM package. Consumers install it with
`https://github.com/bomberest/Components.git`. Open `Development~` in Unity
to work on the library and run its tests.

```text
Components/
  package.json
  Runtime/                 Anvelop.Components assembly
  Editor/                  Anvelop.Components.Editor assembly, UI and styles
  Integrations/            optional DI bridges
  Samples/                 Anvelop.Components.Samples assembly
  Samples~/Basic/           opt-in component examples
  Samples~/TableExtensions/ opt-in public API examples
  Documentation~/manual.md  existing offline manual
  CHANGELOG.md
  LICENSE.md
  Third-Party Notices.txt
  Development~/            Unity development project and packaging tools
```

The fixtures and tests under `Development~/Assets` are available in the
development project. The samples under `Samples~` retain their original GUIDs
and can be imported from Package Manager. Unity skips `Development~` when it
imports the package, and the tarball builder skips it when it creates an archive.

## Build

From the repository root:

```sh
python3 Development~/Tools/Packaging/build_upm.py --check
python3 Development~/Tools/Packaging/build_upm.py
```

The builder validates the manifest, sample folders and asset metadata, then writes
`Development~/Artifacts/com.anvelop.components-0.1.0.tgz`. The archive contains one `package/`
root and can be installed using Package Manager's **Add package from tarball…**.
It includes only the package source, not the surrounding Unity project.

## Before submission

- Confirm the technical package name with the namespace assigned in the UPM
  Publisher Portal. Publisher is `Anvelop`, display name is `Components` and the
  initial version is `0.1.0`. The technical package name is
  `com.anvelop.components`.
- Confirm the author/contact information and the intended Asset Store license.
- Test an installed release archive in clean projects, import both samples and
  test a player build. Record the actual supported Unity versions before widening
  the declared minimum (currently 2022.3.62f2).
- Run the development EditMode tests. The tests deliberately remain in this host
  project and are not a dependency of consumer projects.
- Validate and upload using Unity's Asset Store Publishing Tools and complete
  the listing, images and required AI-assistance disclosure in Publisher Portal.

The table's **Open in New Inspector** command uses a dedicated EditorWindow
with public `Editor.CreateEditor` and `InspectorElement` APIs. It keeps a
serialized selection snapshot instead of accessing the native Inspector's private
lock API. The shipped code has no reflected access to internal Unity Editor APIs;
reflection used to read serialized component fields belongs to user-defined data.

The packaging work is not an Asset Store approval or an upload.

## Verified on 2026-10-02

- Package validation passed; the archive contains 179 files under one `package/`
  root, including four palette license files and both optional samples.
- All 67 tracked metadata GUIDs of the moved core files were preserved.
- Unity 2022.3.62f2 installed the final `.tgz` through the public Package Manager
  Client API in an isolated consumer project. Runtime and Editor compiled before
  importing samples; tests and sample assemblies were absent at that stage.
- Both samples imported and compiled. Base and custom UI styles loaded from the
  installed package's `Anvelop/Components/Editor` folder.
- A macOS Player build with a serialized sample component succeeded. Editor and
  extension assemblies were excluded from Player compilation.
- The isolated development host passed 44 EditMode tests covering injection,
  shared values, requirements, table extensions and asset-name editing.
- After replacing native Inspector reflection, six focused EditMode tests passed:
  clicked and pinned asset menus, multi-selection, bound field editing with Undo,
  selection serialization, mixed types and custom inspectors without multi-edit.
- The updated release archive installed in the isolated consumer project. A real
  script assembly reload restored both selected assets and the bound multi-object
  Inspector. The 72 C# files in the archive contain no native Inspector reflection
  or UnityEditorInternal references.

References:

- [Package layout](https://docs.unity3d.com/2022.3/Documentation/Manual/cus-layout.html)
- [UPM publishing](https://marketplace.unity.com/publishing/upm-publishing)
- [Submission guidelines](https://assetstore.unity.com/publishing/submission-guidelines)
