# Procedural Arena — SBU AI Game Jam

**A 3D top-down survival shooter built in Unity, combining procedural world generation, Game AI, and wave-based combat.**

Procedural Arena began as a team project for the Shahid Beheshti University (SBU) AI Game Jam and has since been expanded with a habitat-aware procedural environment, three zombie archetypes, new environmental assets, and a collectible flamethrower.

![Zombie encounter in the procedural arena](docs/screenshots/zombie-encounter.webp)

## Gameplay

Explore a stylized low-poly arena, survive increasingly challenging enemy waves, and develop your character through experience and upgrades. The environment is populated dynamically around the player, with meadows, clay patches, ponds, trees, rocks, flowers, cabins, and destructible supply crates.

![Cinderwake flamethrower in action](docs/screenshots/cinderwake-combat.webp)

## Key features

- **Procedural Content Generation (PCG):** seeded habitat generation, player-centered chunk streaming, and spatially constrained prop placement.
- **Object pooling:** independent pools for large props, small props, and terrain meshes.
- **Enemy diversity:** standard zombies, MireBrutes, and MireRunners, with configurable wave composition and progression.
- **Combat:** rifle combat, rolling, destructible crates, and the fuel-limited Cinderwake flame projector.
- **Character progression:** health, experience, levels, configurable stats, modifiers, and upgrades.
- **Visual and audio feedback:** procedural zombie animation, hit reactions, animated flame geometry, updated ground materials, and distance-based spatial audio.

## Procedural world generation

The environment separates deterministic terrain layout from dynamic scenery placement. Terrain remains consistent when a player revisits a cell, while recyclable props can be redistributed as the player explores.

### 1. Seeded habitat layout

`ArenaGroundLayout` maps world-space XZ coordinates to integer grid cells. A coordinate hash and a configurable seed determine each cell's habitat, position, rotation, and scale. Every 3 × 3 region contains one lake, three clay patches, and five meadow cells.

This produces spatial variation without consuming Unity's global random state when querying a habitat.

### 2. Streaming and terrain rendering

`ArenaGroundscape` maintains a moving window of habitat meshes around the player, with an additional one-cell margin around the prop window. Departing meshes return to habitat-specific pools. A compact RGBA habitat map is supplied to the floor shader, keeping ground shading anchored to world coordinates even as the legacy floor follows the player.

### 3. Scenery distribution and reuse

`PoolTeleportTester` tracks occupancy in the active grid and computes the deficit against independent large- and small-prop density targets. `ChildPoolTeleporter` samples reusable candidates and falls back to a pool scan when random attempts fail.

Ground decoration selection is habitat-aware: moisture rules influence which plants and ground details are eligible. Placement checks reject lake intersections, scenery conflicts, and unsuitable supply-crate positions. Lake tests use transformed mesh bounds, including neighboring cells that have not yet streamed in.

| Parameter | Demo configuration |
| --- | --- |
| Cell size | 15 Unity units |
| Active prop window | 3 × 3 cells |
| Terrain margin | 1 cell on every side |
| Habitat distribution | 5 meadow / 3 clay / 1 lake per region |
| Terrain seed | 53 |
| Prop recycling distance | More than 17 Unity units from the player |

### Design trade-offs

Seeded terrain is repeatable, but random prop relocation does not guarantee identical scenery on revisits. A finite pool and placement constraints can leave some cells below their density targets. Distance-based recycling is not equivalent to camera-frustum culling. Lake exclusion uses conservative bounding boxes rather than exact shoreline geometry.

## Enemy AI and wave progression

The arena features three zombie variants: standard zombies, heavy MireBrutes, and MireRunners. The wave controller introduces heavier enemies early and runners from the second wave, then varies their placement through randomized sampling without replacement from the planned enemy mix.

The demo starts with waves of 2, 3, 4, and 5 enemies, followed by incremental growth capped at 16. Spawn markers are checked against the procedural lake layout, with a dry-position fallback when necessary.

Zombie visuals use movement-driven joint animation, interpolated gait cycles, timed melee contact, and damped hit reactions. The repository also retains the original shared state–action table and reward-based enemy decision prototype; this is distinct from the direct pursuit behavior used by the updated arena zombies.

## Cinderwake — collectible flame projector

Destructible supply crates drop a hovering weapon pickup. Collecting it temporarily equips the flame projector, adds fuel, and displays the remaining firing time in the HUD. Fuel is consumed while firing, and the rifle returns automatically when fuel is depleted.

The flame implementation combines animated mesh frames, shader-based stream clipping, obstruction checks, capsule overlap queries, and accumulated damage ticks. Multiple colliders belonging to the same damageable target are deduplicated during each query. Cover and supply crates can obstruct the stream.

## Technical implementation

| Component | Responsibility |
| --- | --- |
| [ArenaGroundLayout.cs](Assets/1_Amir/Scripts/ArenaGroundLayout.cs) | Deterministic habitat generation, lake footprint tests, dry spawn selection |
| [ArenaGroundscape.cs](Assets/1_Amir/Scripts/ArenaGroundscape.cs) | Terrain streaming, mesh pooling, habitat texture updates |
| [PoolTeleportTester.cs](Assets/1_Amir/Scripts/PoolTeleportTester.cs) | Active grid, density targets, occupancy tracking |
| [ChildPoolTeleporter.cs](Assets/1_Amir/Scripts/ChildPoolTeleporter.cs) | Prop reuse, moisture rules, placement constraints |
| [AmirEnemyController.cs](Assets/1_Amir/Scripts/AmirEnemyController.cs) | Wave progression, enemy composition and spawn selection |
| [MireWardenVisual.cs](Assets/Scripts/MireWardenVisual.cs) | Procedural locomotion, melee animation and hit reactions |
| [EmberProjector.cs](Assets/1_Amir/Foundry/EmberProjector.cs) | Continuous flame rendering, collision and damage |
| [SupplyCrate.cs](Assets/1_Amir/Foundry/SupplyCrate.cs) | Destructible, recyclable supply crates |
| [EnemyBrain.cs](Assets/Scripts/EnemyBrain.cs) | Original state–action decision prototype |
| [StatsGuide.html](StatsGuide.html) | Stats and modifier system documentation |

## Team contributions

The original game jam was a collaborative project. The subsequent arena expansion is documented separately to distinguish it from the original team work.

| Contributor | Original game jam contributions |
| --- | --- |
| [Amir Ghaemi](https://github.com/Amirg03) | Player-centered procedural scenery, large/small prop pooling, enemy wave progression, distance-based enemy audio |
| Ahmad | Player movement, weapons, health and experience UI, configurable stats and upgrades |
| Mohammadali | Melee and ranged NPC prototypes, pooled NPC spawning, hostage rescue behavior |
| Nima | Shared state–action enemy decision prototype and reward-based updates |

**Post-jam expansion:** habitat-aware procedural terrain, lake-safe placement and spawning, updated environment visuals, three zombie variants, procedural enemy animation, destructible supply crates, and Cinderwake combat integration. See the [December 2026 update](https://github.com/Amirg03/SBU-AI-GameJam-Procedural-Arena/commit/9468a91deb8eb15b99242b147779ec1154251ff2) for the implementation changes.

## Getting started

**Engine:** Unity 6000.6.12f1 · **Language:** C# · **Platform:** Unity Editor

1. Clone the repository:

   ```bash
   git clone https://github.com/Amirg03/SBU-AI-GameJam-Procedural-Arena.git
   ```

2. Open the cloned project through Unity Hub with the specified editor version and allow package restoration and asset import to finish.
3. Open [Amir's Scene(haha).unity](Assets/1_Amir/Scenes/Amir%27s%20Scene%28haha%29.unity) under `Assets/1_Amir/Scenes`.
4. Enter Play Mode, explore multiple grid cells, fight enemy waves, and destroy supply crates to collect Cinderwake.

The updated procedural arena is intended to be opened directly in the Editor; this README does not assume the default build scene points to it.

---

Developed as part of the SBU AI Game Jam and expanded as a Game AI and procedural generation portfolio project.
