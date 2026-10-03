# Components

Publisher: **Anvelop**. Technical UPM name: `com.anvelop.components`.
Plugin code is located in `Anvelop/Components/Runtime` and
`Anvelop/Components/Editor` inside the package.

Serializable component containers, shared component values, requirements profiles,
and an extensible asset table for editing ScriptableObject configurations.

Requires Unity **2022.3.62f2 or newer**. The package uses Unity's built-in IMGUI,
JSON serialization and UI Toolkit modules. No render pipeline, DI framework,
test framework or third-party package is required for normal use.

## Installation

In **Window → Package Manager**, select **+ → Add package from disk…** and choose
this package's `package.json`. A release `.tgz` can be installed with
**Add package from tarball…**. Do not keep an older copy of the Runtime or Editor
scripts under `Assets`; remove it when migrating, preserving existing asset GUIDs.

When your own code uses assembly definitions, reference `Anvelop.Components` for
runtime code and `Anvelop.Components.Editor` for Editor extensions.

## Start here

Import **Component examples** from the package's **Samples** section. Create a
Weapon asset through **Assets → Create → Anvelop → Components → Weapon**, then open
**Tools → Anvelop → Components → Asset Table**. The table displays assets of the
selected exact type. The **Table extensions** sample demonstrates menu commands,
toolbar buttons and cell operations using the public Editor API.

Samples are optional and are copied into your project's `Assets` when imported.
Your own configurations, profiles and extensions belong in your project, outside
the installed package. The Runtime assembly is independent of the Editor assembly.

See the [offline manual](Documentation~/manual.md) for containers, shared values,
requirements, filtering, editing and extensions. For DI, the public
`Components.Inject(Action<object>)` callback works without modifying the package.
Optional bridges live in separate `Anvelop.Components.VContainer` and
`Anvelop.Components.Zenject` assemblies under `Anvelop/Components/Integrations`.
VContainer's UPM package enables its bridge automatically; Zenject uses the
`ANVELOP_COMPONENTS_ZENJECT` define. Reference the matching bridge assembly from
your game code and call `container.InjectComponents(components)`. No changes to
the core assembly or installed package are needed. See the manual for setup and
migration from the previous `container.Inject(components)` hooks.

See [CHANGELOG.md](CHANGELOG.md), [LICENSE.md](LICENSE.md) and
[Third-Party Notices.txt](Third-Party%20Notices.txt).
