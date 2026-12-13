# Arena

**A top-down survival shooter where zombie formations and a shifting woodland arena make positioning matter.**

[Play the WebGL demo](https://amirg03.github.io/SBU-AI-GameJam-Procedural-Arena/) · **Unity 6 / C#** · **In active development**

Arena began at the Shahid Beheshti University AI Game Jam. I’m [Amir Ghaemi](https://github.com/Amirg03), and I’ve continued developing it as a portfolio project in gameplay systems, game AI, and procedural content generation.

![Kaveh fires the flame projector during a zombie encounter by the lake](docs/screenshots/arena-flamethrower.png)

## Game design and gameplay systems

- **Movement under pressure.** The rifle and dodge roll give the player tools to open an escape route. Approaching enemies, terrain obstacles, and temporary spore walls make that route change during a fight.
- **A temporary power spike.** Breaking a supply crate can give the player a fuel-limited flame projector. Fuel is spent while firing, so the player can use short bursts or commit to clearing a crowd. The rifle returns when the fuel runs out.
- **Wave and enemy variety.** The wave system varies the mix of standard zombies, MireBrutes, MireRunners, and Mirecap. Runners telegraph a charge, and Mirecap warns the player before raising a wall ahead of their movement. The tells give the player time to change direction while preserving pressure from the rest of the wave.

## Game AI and procedural generation

- **Group tactics.** Melee zombies distribute approach angles around the player. They sometimes attempt a wider flank and try closer reachable positions when the NavMesh blocks the route. [Enemy movement](Assets/Scripts/EnemyController.cs) · [Enemy abilities](Assets/Scripts/ArenaEnemyTactics.cs)
- **Encounter direction.** Wave size and enemy composition are configurable. Spawn selection accounts for the player’s movement and avoids placing enemies in water. [Wave controller](Assets/1_Amir/Scripts/AmirEnemyController.cs)
- **Streamed terrain.** Seeded habitat generation places meadows, clay terrain, ponds, and occasional large lakes. Terrain and scenery stream around the player through object pools. Placement checks keep props out of lake footprints and reduce scenery overlap. [Terrain layout](Assets/1_Amir/Scripts/ArenaGroundLayout.cs) · [Scenery placement](Assets/1_Amir/Scripts/ChildPoolTeleporter.cs)

## Current build and next design pass

The WebGL preview includes the Kaveh character with aim-relative movement animations, main and pause menus, and the updated combat encounters. Pick a device on the opening screen.

- **Mobile.** The left touch stick moves and the right stick aims and fires. Use the on-screen Roll and Pause buttons.
- **Laptop.** Use **WASD**, the **mouse**, **Space**, and **Esc**, or play with a standard gamepad. Move with the left stick, aim and fire with the right stick, roll with the bottom face button, and pause with Start.

My next design pass will focus on how waves teach enemy tells before combining them, how much time a player has to react to a closing escape route, and how often the flame projector changes a player's decision. Run length, causes of death, and weapon use are the first things I want to track in playtests.

![Arena main menu](docs/screenshots/arena-main-menu.png)

## Open the project in Unity

Open the repository in **Unity 6000.6.12f1**, then load [Amir's Scene(haha).unity](Assets/1_Amir/Scenes/Amir%27s%20Scene%28haha%29.unity) and enter Play Mode.
