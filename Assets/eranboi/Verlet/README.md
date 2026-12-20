# eranboi.Verlet

A small verlet particle engine for ropes, cloth and soft creature bodies. The simulation is plain C# with no MonoBehaviours; Unity components only build shapes, step the world and draw it.

## Assemblies

| Assembly | What it holds | References |
| --- | --- | --- |
| `eranboi.Verlet` | `VerletWorld`, particles, distance and angle constraints, the `IVerletCollisionWorld` port, `BoxCollisionWorld` | Unity only |
| `eranboi.Verlet.Authoring` | `VerletWorldRunner`, `VerletRope`, `VerletCloth`, `VerletLinkRenderer`, `VerletBoxColliders` | Core |
| `eranboi.Verlet.PhysicsCore` | `PhysicsCoreCollisionWorld` adapter and `PhysicsCoreCollisionSource` component | Core, Authoring, Physics Core 2D |
| `eranboi.Verlet.Samples` | `VerletPointerDrag` debug tool | Authoring, Input System |
| `eranboi.Verlet.Tests` | Edit Mode tests for the core | Core |

## Scene setup

1. Add a `VerletWorldRunner` to an empty GameObject.
2. Add `PhysicsCoreCollisionSource` (collide with Physics Core 2D shapes) and/or `VerletBoxColliders` (simple boxes from transforms), and give them the runner.
3. Add a `VerletRope` (path of transforms) or `VerletCloth`, and give it the runner.
4. Add a `VerletLinkRenderer` (with a material on its MeshRenderer) and give it the rope or cloth.
5. Optional: `VerletPointerDrag` with the runner and the camera to drag particles with the mouse.

## Code

```csharp
var world = new VerletWorld { Gravity = new Vector2(0f, -9.81f), Iterations = 10 };
world.AddCollisionWorld(new BoxCollisionWorld());

var head = world.AddParticle(new Vector2(0f, 2f), radius: 0.2f, mass: 1f);
var neck = world.AddParticle(new Vector2(0.5f, 2f), radius: 0.15f, mass: 0.5f);
var tail = world.AddParticle(new Vector2(1f, 2f), radius: 0.1f, mass: 0.3f);
world.AddDistance(head, neck);
world.AddDistance(neck, tail);
world.AddAngle(head, neck, tail, -40f, 40f); // the body can bend 40 degrees at the neck

world.Step(Time.fixedDeltaTime);

foreach (var contact in world.Contacts) { /* grounded checks, sounds, damage */ }
```

Particles and constraints are addressed by `ParticleId` and `ConstraintId` handles. A handle stays safe after removal: `world.IsAlive(id)` turns false instead of pointing at a reused slot.

## Collision worlds

Solid geometry comes through `IVerletCollisionWorld`. Each one gets the particle's path for the step (start and current position), so fast particles don't skip thin geometry. To collide with something new (a tile grid, a custom level format), implement the four methods of the interface and add it with `world.AddCollisionWorld`.
