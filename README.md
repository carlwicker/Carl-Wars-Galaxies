# Carl Wars Galaxies

A player-driven 3D sandbox MMO prototype inspired by Star Wars Galaxies (Pre-NGE), built in Unity with **primitive cube geometry** instead of high-poly models. Players, vehicles, droids, structures and items are all assembled from scaled cubes, which keeps rendering light and the world modular.

[Download the multiplayer server test](./CWG-MPServerTest-v4.zip)

## Design pillars

- **Player-driven economy** – weapons, armor, vehicles, droids and buildings are meant to be crafted by players from shifting resource spawns.
- **Skill-box freedom** – no rigid classes; mix skill trees up to a 250 skill point cap.
- **Interdependence** – combatants need medics and entertainers, crafters need scouts, cities need merchants.
- **Modular primitive look** – e.g. a 1x1x4 hover bike or a 5x15x5 heavy droid, with physical Engine and Power cube slots.

## Tech stack

| Area | Technology |
| --- | --- |
| Engine | Unity 6 (`6000.6.8f1`) |
| Rendering | Universal Render Pipeline 17.6 |
| Input | Unity Input System 1.20 |
| Networking | Netcode for GameObjects 2.14 + Unity Relay + Anonymous Authentication |
| Persistence | Host-local JSON (`HostInventoryStore.cs`) |

The prototype supports roughly 1–8 players per session. The long-term target is sharded dedicated servers with area-of-interest culling and a central database.

## Current features

- **Player & camera** – camera-relative WASD movement, orbiting/zooming camera, named characters and unified nameplates.
- **Chat** – networked text chat with overhead speech bubbles.
- **Inventory** – 24-slot grid with stacking, pick up, drop, split, combine and use.
- **Selection** – a yellow glowing orb appears above the selected world object.
- **Waypoints** – select an object and enter `/way` in chat to save a waypoint. Its translucent beam, rings and rising ground particles surround the object's footprint with one meter of clearance. The inventory's Waypoints tab shows each waypoint's scene and coordinates and lets you select or delete it. Older waypoints without a recorded scene show "Unknown".
- **Combat** – Health/Action/Mind (HAM) pools, wounds that reduce pool maxima, battle fatigue that reduces healing, five pistol actions on keys `1`–`5`, targetable NPCs, training dummies, vehicles and world terminals, range and line-of-sight checks, cooldowns, muzzle flash, laser bolt and laser sound. Wounds persist for players until treated at a medical terminal; battle fatigue recovers outside combat. NPC wounds and fatigue reset when they respawn. Each terminal and its light cube share integrity, damage smoke and random sparks. When destroyed, they explode for 25 Health or integrity damage within a 10-meter sphere, including through walls, and can trigger other terminals. They return after 60 seconds with a three-second fade-in; the terminal cannot be used until it returns.
- **NPCs** – the red cube enemy spawns southeast of the central area at (200, -200), glows red and slowly follows players within 50 meters, and loses aggro outside that range. NPCs display names, can be targeted and damaged by any player, and respawn after defeat. The enemy's HAM bars appear when selected; it does not attack yet.
- **Vehicles** – cube-built vehicles with Engine and Power cube slots, cargo, hover physics, collision and damage.
- **Crafting** – crafting terminal and schematics for engine and power cubes; power cube vendor.
- **World** – uneven terrain, starport, a row of five enterable skyscraper-style city buildings with distinct floorplans (Cantina, Medical Center, Bank, Bazaar, City Hall), scheduled shuttles, street lights, housing terminals and structures, garage terminals.
- **Weather** – Coronet has intermittent rain and changing wind; showers and wind are synchronized using server time. Rain is visual only, collides with world geometry, and is hidden while inside a building.

## Getting started

1. Install Unity Hub and Unity **6000.6.8f1** (or a compatible Unity 6 version).
2. Clone the repository:
   ```
   git clone https://github.com/carlwicker/Carl-Wars-Galaxies.git
   ```
3. Open the folder in Unity Hub and let it import packages.
4. Open `Assets/Scenes/SampleScene.unity`.
5. Link the project to a Unity Cloud project (Project Settings > Services) so Relay and Authentication work.
6. Press Play. One player hosts; others join with the join code.

## Controls

| Input | Action |
| --- | --- |
| `W A S D` | Move |
| Mouse | Orbit camera / select targets |
| Scroll | Zoom |
| `1`–`5` | Combat actions (target an NPC, dummy, vehicle or world terminal first) |
| Right-click | Radial context menu |

## Project layout

- `Assets/` – game scripts (`Player*.cs`, `Vehicle*.cs`, `Housing*.cs`, `Crafting*.cs`, …), scenes, prefabs and shaders.
- `Assets/Tests/` – automated tests (combat, movement, shuttles, vehicles).
- `Packages/` – Unity package manifest.
- `*.md` – design and implementation notes (vehicles, collisions, nameplates, housing).

## Roadmap

1. **Prototype stabilization** – finish the vehicle refactor, verify hover physics, power cube spawner.
2. **Resource & crafting loop** – resource concentration maps, survey tool, harvesters, full crafting UI.
3. **HAM combat depth** – wounds, battle fatigue, medic items, entertainer buffs.
4. **Dedicated servers & persistence** – headless shards, database persistence, player structures, vendors and skill-box progression.

## Contributing

Issues and pull requests are welcome. Unity generates the `.csproj` files, so don't edit them by hand; they are regenerated when you open the project in Unity.
