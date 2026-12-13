# Arena

**A top-down survival shooter set in a procedurally generated, low-poly woodland.**

Fight escalating zombie waves with a rifle, roll out of danger, and break supply crates for a fuel-limited flamethrower. Keep moving as enemies try to cut off your escape routes.

![Kaveh fires a stream of flame at zombies near a waterfall in Arena](docs/screenshots/arena-flamethrower.png)

## Gameplay

- **Fight and reposition.** Aim with the mouse, fire with the left mouse button, move with **WASD**, and dodge with **Space**. Earn XP and level up as you survive.
- **Watch the horde.** Standard zombies, MireBrutes, MireRunners, and Mirecap threaten different escape routes. Enemies can approach from multiple sides, and Mirecap can raise temporary spore walls.
- **Make the fuel count.** Break a supply crate to collect the flame projector. Fuel drains while firing, and the rifle returns when it runs out.
- **Read the terrain.** The arena streams meadows, clay patches, ponds, and scenery around the player. A large lake can occasionally change the routes available in a run.

## Development

Arena began at the Shahid Beheshti University AI Game Jam. [Amir Ghaemi](https://github.com/Amirg03) continued developing the game after the jam.

The project is in active development. These screenshots show the current development version, including the updated Kaveh player model and main menu.

![Arena main menu with Play, Settings, Controls, and Quit](docs/screenshots/arena-main-menu.png)

## Open in Unity

1. Clone this repository and open its project folder in Unity Hub.
2. Use **Unity 6000.6.12f1** and wait for the assets to import.
3. Open [Amir's Scene(haha).unity](Assets/1_Amir/Scenes/Amir%27s%20Scene%28haha%29.unity) and enter Play Mode.

## Implementation

- [Ground layout](Assets/1_Amir/Scripts/ArenaGroundLayout.cs) and [terrain streaming](Assets/1_Amir/Scripts/ArenaGroundscape.cs) handle seeded habitat generation, terrain pooling, and lake-aware placement.
- [Wave progression](Assets/1_Amir/Scripts/AmirEnemyController.cs) and [enemy tactics](Assets/Scripts/ArenaEnemyTactics.cs) control enemy composition and positioning.
- The [flame projector](Assets/1_Amir/Foundry/EmberProjector.cs) handles the flame stream, fuel, and continuous damage.
