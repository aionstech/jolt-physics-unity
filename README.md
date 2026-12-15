# Jolt Physics for Unity (Unofficial)

Runs [Jolt Physics](https://github.com/jrouwe/JoltPhysics) 5.7 inside Unity on Windows x64 (Editor and Windows standalone builds).

**Unofficial.** This package is not made, reviewed or endorsed by the authors of Jolt Physics.

**Tested** in Unity 6000.0 (Unity 6) on Windows x64: the included play mode tests pass, covering resting contact, impulses, capsule orientation and mesh fallback. [Report problems here](https://github.com/aionstech/jolt-physics-unity/issues).

## Install

In Unity: **Window > Package Manager > + > Add package from git URL**, and enter:

```
https://github.com/aionstech/jolt-physics-unity.git#v0.1.1
```

Or add this line to `Packages/manifest.json` under `dependencies`:

```
"com.aions.jolt-physics": "https://github.com/aionstech/jolt-physics-unity.git#v0.1.1"
```

Unity sets `JoltUnity.dll` to Editor + Windows x86_64.

## Use

1. Put a **Box, Sphere, Capsule or Mesh collider** on a GameObject.
2. Add **JoltBody** and choose its motion:
   - **Static**: never moves (floors, walls, level meshes).
   - **Kinematic**: follows its Transform, which you move from your own scripts, and pushes dynamic bodies.
   - **Dynamic**: simulated by Jolt; its Transform is written after every physics step.
3. Press Play. A **Jolt World** object is created automatically, or add a `JoltWorld` yourself to set gravity, the body limit and collision steps.

Don't also add a Unity `Rigidbody`: PhysX and Jolt would both move the object.

From scripts:

```csharp
var body = GetComponent<Jolt.JoltBody>();
body.AddImpulse(Vector3.up * 5f);   // NÂ·s
body.AddForce(transform.forward * 200f); // N, over the next step
body.Velocity = Vector3.zero;
body.Teleport(spawnPoint.position, spawnPoint.rotation);
```

## What maps to what

| Unity | Jolt |
|---|---|
| BoxCollider (size, center) | BoxShape |
| SphereCollider (radius, center) | SphereShape |
| CapsuleCollider (radius, height, direction, center) | CapsuleShape, rotated for X/Z directions |
| MeshCollider, Convex ticked | ConvexHullShape (can be dynamic) |
| MeshCollider, Convex off | MeshShape (static or kinematic; dynamic falls back to static) |
| Transform scale | Baked into the shape when the body is created |

Mesh colliders need **Read/Write** ticked in the mesh's import settings.

## Limits of this first version

- Windows x64 only. Other platforms get a `DllNotFoundException`; rebuild the DLL for them from `Native~`.
- Moves happen at the fixed timestep with no interpolation, so fast objects can look slightly stepped at high frame rates.
- No collision callbacks, triggers, raycasts against Jolt bodies, joints or vehicles yet. The C API in `Native~/JoltUnity.cpp` is where to add them.
- Scale is read once, when the body is created. Disable and re-enable the JoltBody after changing it.
- Jolt's default linear damping (0.05) applies, so bodies lose a little speed over time, unlike a Unity Rigidbody with zero drag.

## Tests

Play mode tests live in `Tests/Runtime`. To run them, add `"testables": ["com.aions.jolt-physics"]` to your project's `Packages/manifest.json`, then open Window > General > Test Runner > PlayMode.

## Rebuilding the DLL

`Native~` holds the wrapper source. Unity ignores folders ending in `~`. With a JoltPhysics checkout:

```
cmake -S Native~ -B build -DJOLT_ROOT=C:/path/to/JoltPhysics -DCMAKE_BUILD_TYPE=Distribution
cmake --build build --config Distribution
```

Copy the resulting `JoltUnity.dll` over `Runtime/Plugins/x86_64/JoltUnity.dll` with Unity closed, because Unity locks loaded native plugins. On Linux, the same build also produces `selftest`, which checks the C API.

The included DLL targets baseline x86-64 (SSE2), so it runs on any 64-bit Windows PC. For more speed on newer CPUs, add `-DCMAKE_SYSTEM_PROCESSOR=x86_64` (MinGW) or build with MSVC, which turns on Jolt's default AVX2 code; that build won't start on CPUs older than about 2013.
