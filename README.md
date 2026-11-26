# Components

Publisher: **Anvelop**. Technical UPM name: `com.anvelop.components`.
Plugin code is located in `Runtime` and `Editor` inside the package.

Serializable component containers, shared component values, requirements profiles,
and an extensible asset table for editing ScriptableObject configurations.

Requires Unity **2022.3.62f2 or newer**. The package uses Unity's built-in IMGUI,
JSON serialization and UI Toolkit modules. Unity Package Manager resolves the
declared Unity Localization dependency automatically.

## Installation

In **Window → Package Manager**, select **+ → Add package from git URL…** and paste
the repository URL.

```text
https://github.com/bomberest/Components.git
```

For a local checkout, use **Add package from disk…** and choose `package.json`
at the repository root. Use **Add package from tarball…** to install a release
`.tgz`. When migrating from scripts under `Assets`, remove the old scripts
while keeping your project assets and their GUIDs.

When your own code uses assembly definitions, reference `Anvelop.Components` for
runtime code and `Anvelop.Components.Editor` for Editor extensions.

## Start here

Import **Component examples** from the package's **Samples** section. Create a
Weapon asset through **Assets → Create → Anvelop → Components → Samples → Weapon**, then open
**Tools → Anvelop → Components → Asset Table**. The table displays assets of the
selected exact type. The **Table extensions** sample demonstrates menu commands,
toolbar buttons and cell operations using the public Editor API.

Package Manager copies the optional sample assets into your project's `Assets`.
The package includes the `Anvelop.Components.Samples` assembly used by those assets
and by projects that reference its components.
Your own configurations, profiles and extensions belong in your project, outside
the installed package. The Runtime assembly is independent of the Editor assembly.

See the [offline manual](Documentation~/manual.md) for containers, shared values,
requirements, filtering, editing and extensions. For DI, the public
`Components.Inject(Action<object>)` callback works without modifying the package.
Optional bridges live in separate `Anvelop.Components.VContainer` and
`Anvelop.Components.Zenject` assemblies under `Integrations`.
VContainer's UPM package enables its bridge automatically; Zenject uses the
`ANVELOP_COMPONENTS_ZENJECT` define. Reference the matching bridge assembly from
your game code and call `container.InjectComponents(components)`. No changes to
the core assembly or installed package are needed. See the manual for setup and
migration from the previous `container.Inject(components)` hooks.

See [CHANGELOG.md](CHANGELOG.md), [LICENSE.md](LICENSE.md) and
[Third-Party Notices.txt](Third-Party%20Notices.txt).

## Development

Open [Development~](Development~) as a Unity project. Its package manifest loads
Components directly from the repository root. See the
[publishing guide](Development~/Docs/Publishing.md) for the archive build.
