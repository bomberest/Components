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
