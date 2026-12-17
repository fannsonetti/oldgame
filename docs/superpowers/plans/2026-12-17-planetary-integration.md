# Planetary worlds: integration plan

Status: **approved on 2026-12-17, in progress.** A light validation pass ran first (audit, section 10). Steps 1 to 3 are done: a planet played alone opens in `GamePlanet` with the real player, camera, inventory and survival, and an origin move carries the whole scene and every position a component remembers (`OriginShift`, `IOriginShift`). Step 4 is done: buildings, food, timber, loose stacks, animals and farm plots keep a canonical `Place` beside their position in the file (`PlanetRecords`), follow origin moves with their indexes, and move to their nearest copy when they come round the planet. Farm squares are 0.8 m on a planet so tiles and folds fall on whole squares; farming itself waits for the planet ground to show soil (step 8). Landmarks keep their state by id and do not exist on planets yet. Plants, rocks and resources wait for step 6.

**Goal.** Two choices in Create World: Preset Map, unchanged, and Procedural, which is a planet with the full game on it. Looping Planet stops being a choice.

## 1. The problem to solve

The game's systems assume one `Terrain`, one grid of regions and raw Unity positions that mean the same on every machine. On a planet there are many terrains, positions move with the origin, and each machine has its own origin.

Two rules carry the whole integration:
1. **Saved or sent means canonical.** A position leaves a machine only as a `Place`.
2. **Ask the world, not the terrain.** Code asks `World.Current` about a point and never reaches for `Terrain.activeTerrain`.

On the preset map both rules are the identity, so its behaviour and saves do not change.

## 2. Steps

Each step ends with the preset map playing as before.

| # | Step | Main files | Done when |
| --- | --- | --- | --- |
| 1 | Point queries on `World`: ground height, normal, region, water, terrain under a point. Move callers over | `World`, `WaterMap`, `WorldRegions`, `GameplaySession`, `BuildingWorld`, `Landmarks`, `AnimalField`, `WeatherSystem`, `MushroomMirages` | No gameplay file uses `activeTerrain` |
| 2 | Run `GameplaySession` in the planet scene, with the real player, camera, inventory and survival | `GameplaySession`, `PlanetPrototype`, `PlanetSession` | One player can play a planet alone |
| 3 | Origin moves and region changes reach every system that keeps positions: camera, projectiles, effects, ragdolls, held and carried things | `PlanetWorld.Shifted`, `ThirdPersonCamera`, effects | Nothing is left behind when the origin moves |
| 4 | Canonical records: buildings, timber, food, loose stacks, animals, farm plots, landmarks | Their record types, `SaveSystem` | Each is found again after a lap and after loading |
| 5 | Canonical messages for the same systems, by interest area | `SharedWorld`, `NetworkLobbyService` | Five players work on both sides of a seam |
| 6 | Real vegetation, rocks and resources per tile, from each biome's data | `WorldScatter`, `DenseGrass`, `GrasslandPlan` | The same plant has the same id on every machine |
| 7 | Animals by tile, simulated only near players | `AnimalField` | Herds cross seams |
| 8 | Final ground and water: the PS1 terrain shader with a control map per tile, depth colour, underwater view, waves in the vertex shader, sea ice and frozen rivers | `PlanetRegion`, `PlanetSea`, shaders | Looks like the game |
| 9 | Map on M: Mercator page and two polar pages from `PlanetMap` | `MapPanel` | Marks land on the right place |
| 10 | Create World: globe and Mercator previews in four views, the ten settings, area and land shares | `NewGamePage`, `WorldPreview` | Shows the world that will be made |
| 11 | Consolidate the modes (section 4) | `NewGamePage`, `MenuController` | Two choices |

Steps 1 to 5 must come in that order. Steps 6 to 10 can follow in any order. Step 11 is last.

**The riskiest step is 4**, because it touches save records. The second is 6: `WorldScatter` is the largest user of the single terrain, and its ids come from that terrain's grid.

## 3. Choices made in this plan

- **Records keep their types.** On a planet a record's position is stored beside a canonical `Place`, and converted when its ground loads. The preset map leaves the new field empty, so its old saves load as they are.
- **Source ids** for plants and deposits are canonical tile, layer and number within the tile, as trees on the prototype already are. They do not depend on origin, direction or load order.
- **One grid per tile**, not one for the world, for regions and fog of war.
- **Proximity voice** does not exist in the project. Distance between players across seams is available from `PlanetSurface.Distance`; voice itself would be a new feature and is left out.
- **Vehicles** do not exist either. Anything attached to a body that is registered with the world moves with the origin.
- **Orbital view:** `PlanetMap` already draws the globe from the same plan. Nothing more is built for it.

## 4. Consolidating the modes

| Today | After | Old saves |
| --- | --- | --- |
| Preset Map | Unchanged | Unchanged |
| Procedural, bounded (generator 1) | No longer offered | Stay playable |
| Looping Planet (mode 1) | No longer offered | Stay playable |
| Procedural planet (generator 2) | The only Procedural | New worlds |

- **Decision A, bounded Procedural worlds.** Decided: keep them playable, hidden from Create World. They cost one scene and the `Procedural` folder. Removing that code would make those saves unplayable.
- **Decision B, Looping Planet worlds.** Decided: keep them opening for now. They share the planet runtime, so they cost only their generator settings, but they would gain real gameplay along with it.

Deleted only after approval, and after validation: the Looping Planet tab, its notice text, and the prototype's stand-in trees, blocks and walkers once real ones replace them. The trials stay, since validation needs them.

## 5. Validation to run before full integration

1. Generation and previews at 4, 16, 64 and 128 km², many seeds, on two machines.
2. Streaming: frame times, memory and missing ground on long fast walks.
3. Laps both ways and over both poles at every size.
4. Terrain, water and physics over seams, with attached and carried things.
5. Distances and headings against the globe.
6. Projections measured against each other on finished terrain, fold points included.
7. Five players apart and together, seams between them, leaving and returning, with delay and loss.
8. Saves across seams; old Preset, bounded Procedural and Looping Planet saves.
9. Geography, previews, map and ground agree at the same places.
10. Performance and the existing check menus, to show nothing else changed.

## 6. Approvals

- Given on 2026-12-17: the order of work in section 2, and Decisions A and B as recommended.
- Still needed: the validation pass, and then approval of each deletion named in section 4.
