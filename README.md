# SBU AI Game Jam — Procedural Scenery with Object Pooling

A team-built arena shooter prototype with **procedural content generation (PCG)**, enemy waves, player combat, and experience-based upgrades. The procedural demo repopulates the space around a moving player by recycling existing scenery props across grid cells.

## Chunk-based prop placement

How do you maintain scenery density around a moving player without instantiating a fresh set of props for every chunk? A spatial grid decides **where props are needed**. Two object pools decide **which existing props can be reused**.

1. **Locate the active cells.** Convert the player's world position to an XZ grid coordinate and periodically check a window of cells around it.
2. **Fill each cell's deficit.** Count large and small props separately and sample a random destination inside the cell for each missing prop.
3. **Recycle a prop.** Select an object whose current position is sufficiently far from the player. Try a bounded number of random candidates, then scan the pool if needed. Move the object to the sampled XZ position while preserving its height.
4. **Update occupancy.** Remove the object from its previous cell's count and record it in the new cell, so later refreshes can identify which cells still need scenery.

| Demo setting | Value |
|---|---|
| Active window | 3 × 3 grid cells |
| Cell size | 15 Unity units |
| Refresh interval | 0.25 seconds |
| Target per cell | 2 large props and 2 small props |
| Eligibility for recycling | Prop's current position is more than 17 Unity units from the player |

A fixed pool can leave a cell below its target when no prop qualifies for reuse. The distance rule does not check camera visibility. Enemy waves run separately from the scenery grid and choose randomly among configured spawn points.

## What the team built

| Contributor | Systems |
|---|---|
| **Amir Ghaemi** | Player-centered procedural scenery, separate pools for large and small props, distance-based prop recycling, enemy wave progression, and enemy audio volume that varies with distance. |
| **Ahmad** | Player movement and weapon handling, health and experience UI, and configurable stats, modifiers, and upgrades. |
| **Mohammadali** | Melee and ranged enemy prototypes, pooled NPC spawning, and hostage rescue behavior. |
| **Nima** | Enemy decision prototype with a shared state–action table and reward-based updates for choosing between attacking and fleeing. |

## Explore the implementation

| Source | What to look for |
|---|---|
| [PoolTeleportTester.cs](Assets/1_Amir/Scripts/PoolTeleportTester.cs) | World-to-cell mapping, active window traversal, density targets, and cell membership. |
| [ChildPoolTeleporter.cs](Assets/1_Amir/Scripts/ChildPoolTeleporter.cs) | Reuse eligibility, bounded random selection, fallback scanning, and prop relocation. |
| [AmirEnemyController.cs](Assets/1_Amir/Scripts/AmirEnemyController.cs) | Configurable enemy counts and progression after a wave clears. |
| [EnemyDistanceVolume.cs](Assets/1_Amir/Scripts/EnemyDistanceVolume.cs) | Distance-based volume for looping 3D enemy audio. |
| [EnemyBrain.cs](Assets/Scripts/EnemyBrain.cs) | State–action selection and reward updates. |
| [StatsGuide.html](StatsGuide.html) | Guide to the stats and modifier system. |

## Run the procedural demo

1. Clone this repository and open it in **Unity 6000.3.2f1**.
2. Let Unity restore the project dependencies.
3. In the Unity Editor, open the [procedural demo scene](Assets/1_Amir/Scenes/Amir%27s%20Scene%28haha%29.unity) and enter Play Mode.
4. Move across several cells. Select the large or small object pool in the Hierarchy to watch existing props move to new positions in the Scene view.
