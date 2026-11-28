# Procedural Arena — SBU AI Game Jam

**Procedural content generation (PCG) · Chunk-based prop placement · Object pooling**

Procedural Arena is a team-built Unity arena shooter prototype from the SBU AI Game Jam. Its scenery system maintains prop density around a moving player by relocating existing objects across a spatial grid. The project also includes configurable enemy waves, combat and progression systems, and NPC behavior prototypes.

## Design question

How can a moving player encounter newly placed scenery while the scene reuses a fixed set of props? The design separates placement from reuse. The grid identifies cells that need props, and the object pools decide which props can move. Large and small props have independent density targets.

## Algorithm

1. **Find the active cells.** Map the player's world position to an integer XZ grid coordinate. Refresh a window of cells around that coordinate at a fixed interval.
2. **Compute the deficit.** Compare the number of active props in each cell with the target for each size category. Sample an XZ position within the cell for each missing prop.
3. **Select a reusable prop.** Check the distance between the player and the prop's current position. Try a bounded number of random candidates, then scan the pool if those attempts fail. Move the selected prop to the destination while preserving its height.
4. **Update occupancy.** Remove the prop from the previous cell's count and record it in the new cell. This lets later refreshes identify which cells still need props.

| Demo parameter | Value |
|---|---|
| Active window | 3 × 3 cells |
| Cell size | 15 Unity units |
| Refresh interval | 0.25 s |
| Density target | 2 large and 2 small props per cell |
| Reuse threshold | Current prop position is more than 17 Unity units from the player |

### Design trade-offs

A fixed pool can leave a cell below its target when no prop is eligible for reuse. Distance provides a simple eligibility rule and can still permit visible relocation because it does not test camera visibility. Random placement can produce a different arrangement on subsequent visits to the same cell. Enemy waves use a separate controller that samples from predefined spawn points.

## Team contributions

| Contributor | Work |
|---|---|
| [**Amir Ghaemi**](https://github.com/Amirg03) | Player-centered procedural scenery, separate pools for large and small props, distance-based prop recycling, enemy wave progression, and spatial enemy audio with volume tied to player distance. |
| **Ahmad** | Player movement and weapon handling, health and experience UI, and configurable stats, modifiers, and upgrades. |
| **Mohammadali** | Melee and ranged enemy prototypes, pooled NPC spawning, and hostage rescue behavior. |
| **Nima** | Enemy decision prototype with a shared state–action table and reward-based updates for attack and flee decisions. |

## Explore the implementation

| Source | Responsibility |
|---|---|
| [PoolTeleportTester.cs](Assets/1_Amir/Scripts/PoolTeleportTester.cs) | Grid coordinates, active window, density targets, and occupancy tracking |
| [ChildPoolTeleporter.cs](Assets/1_Amir/Scripts/ChildPoolTeleporter.cs) | Pool eligibility, bounded sampling, fallback scan, and relocation |
| [AmirEnemyController.cs](Assets/1_Amir/Scripts/AmirEnemyController.cs) | Enemy spawn points, wave size, and wave progression |
| [EnemyDistanceVolume.cs](Assets/1_Amir/Scripts/EnemyDistanceVolume.cs) | Distance-based volume for looping 3D enemy audio |
| [EnemyBrain.cs](Assets/Scripts/EnemyBrain.cs) | State–action selection and reward updates |
| [StatsGuide.html](StatsGuide.html) | Stats and modifier system guide |

## Run the procedural demo

1. Clone this repository and open the project with **Unity 6000.3.2f1**. Allow Unity to restore its packages.
2. In the Editor, open the [procedural demo scene](Assets/1_Amir/Scenes/Amir%27s%20Scene%28haha%29.unity) under **Assets → 1_Amir → Scenes** and enter Play Mode.
3. Move across several cells. Select a prop pool in the Hierarchy and watch its existing child objects move in the Scene view.

The demo scene is opened directly in the Editor. The repository's default build configuration points to a separate scene.
