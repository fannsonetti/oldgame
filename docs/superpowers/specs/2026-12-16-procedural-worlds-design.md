# Procedural worlds: design

Status: approved 2026-12-16. Since 2026-12-17 the world's shape, terrain and networking follow `2026-12-17-looping-planet-design.md`; the rest still holds.

Items marked **(decided)** came from the owner. Items marked **(my call)** are proposals that can be changed.

## 1. Purpose

Players can create a new world from a seed and a set of sliders instead of always playing the one handcrafted map. The handcrafted map stays, unchanged, as a preset.

**Goals**
- The same seed, settings and generator version always give the same base world, on every machine in a party.
- The preview in the menu is the real world, not an approximation drawn by other code.
- Every world is playable: a grassland start with water, food, wood, flint and room to build.
- Worlds look designed: large landmasses, connected mountain ranges, rivers that run downhill.

**Not goals**
- New wildlife, items or mechanics for unfinished biomes **(decided)**.
- Dungeons or boss encounters. Only their placement rules are supported **(decided)**.
- Digging or other terrain editing. The game has none today, so there is nothing to save.
- Any change to the handcrafted map's terrain, scatter or saves.

**It would be a failure if** an existing save changed in any way, if two players in a party stood on different ground, or if a world could trap a new player without water or flint.

## 2. Decisions from the owner

| Topic | Decision |
| --- | --- |
| Unity | Stay on 2022.3.62f3 |
| World size | 4 to 64 km² |
| Biomes | Generate them without new gameplay content |
| Dungeons and bosses | Extensible placement rules only; none appear yet |
| Landmarks | The current landmarks also appear in generated worlds |
| Console | `locate` command for structures and biomes, like Minecraft |
| Single terrain | Replaced by a shared world interface |
| Existing saves | Open as the preset map |
| Early Access frontier | Removed in procedural worlds, kept on the preset map |
| Start | Players always start in grassland |

## 3. Approaches considered

1. **Shared interface, whole-world plan, streamed tiles (chosen).** A coarse plan of the entire world is computed first. Detailed tiles are built around players from that plan. Costs the most work up front, because existing systems must stop asking for "the terrain".
2. **One large terrain generated at load.** Least code. It fails the streaming requirement, and an 8 x 8 km terrain at 1 m detail needs about 67 million height samples in memory.
3. **A separate set of procedural-only systems.** Leaves current code alone, but duplicates harvesting, scatter, wildlife and weather, which the request rules out.

## 4. How it fits together

```
WorldSettings (seed + sliders + version)
      |
      v
WorldPlan  - whole world, coarse, background thread, no Unity objects
  landmass -> mountains -> rivers and lakes -> climate -> biomes -> sites -> validation
      |                                   |
      v                                   v
Menu preview                        ProceduralWorld : IWorld
                                          |
PresetWorld : IWorld  ------------>  World.Current  <---- scatter, grass, water, map,
(handcrafted map)                                         weather, wildlife, farming, building
```

### 4.1 The world interface

`World.Current` answers these questions. Existing systems ask it instead of `Terrain.activeTerrain`, `WaterMap`, `WorldRegions.Map` or `GrasslandPlan.Current`.

- Bounds, sea level and start position
- Ground height and steepness at a point
- Ground paint weights at a point (the 20 existing `Biomes` layers)
- Biome region at a point, and the region grid the map uses
- Fresh water at a point (surface height, flow speed, open or margin), and the nearest fresh water
- Landmark and zone plan
- Whether the ground at a point is physically loaded
- Whether the Early Access frontier applies

`PresetWorld` wraps today's code and data and returns the same values as now. `ProceduralWorld` answers from the plan, so it works anywhere in the world even where no tile is loaded.

Sea level stays at -36 in both. The Sea Level slider moves the land, not the sea, so swimming, weather, farming and the shaders need no new constant.

### 4.2 Scenes (my call)

Procedural worlds use a new light scene, `GameProcedural.unity`, holding the session, camera, lighting and sea but not the handcrafted world. `Game.unity` is about 500 MB, so loading it only to hide the map would waste load time and memory. An editor menu item builds the light scene from `Game.unity`, so the two setups do not drift apart. `Game.unity` itself is not modified.

## 5. World settings

Stored in the save as `SaveData.world`. A missing value means preset, so existing saves need no conversion and the save version does not change.

| Setting | Range | Default |
| --- | --- | --- |
| World Seed | text or number | random |
| World Size | 4-64 km², whole steps | 16 |
| Sea Level (share of water) | 15-80 % | 45 % |
| Continent Scale | 0-100 % | 50 % |
| Terrain Roughness | 0-100 % | 40 % |
| Mountain Density | 0-100 % | 40 % |
| Temperature | 0-100 % | 50 % |
| Humidity | 0-100 % | 50 % |
| Vegetation Density | 25-200 % | 100 % |
| River Density | 0-100 % | 50 % |
| Island Frequency | 0-100 % | 35 % |

Worlds are square. The side is rounded to the nearest 64 m so it lines up with the existing scatter chunks, and the menu shows the true dimensions. The edge of every world is open sea, with the existing boundary walls.

## 6. Create World menu

```
Create World

[ Preset Map ]  [ Procedural ]

World name  [ Untamed Valley    ]        +---------------------------+
Seed        [ 482913377 ] [Random]       |                           |
                                         |                           |
World size          ----o------  16 km²  |      top-down preview     |
Sea level           ------o----  45 %    |                           |
Continent scale     -----o-----  50 %    |                           |
Terrain roughness   ----o------  40 %    |                           |
Mountain density    ----o------  40 %    +---------------------------+
Temperature         -----o-----  50 %    [Natural][Elevation][Biomes][Temperature]
Humidity            -----o-----  50 %    Land 55 %   Water 45 %   4.03 x 4.03 km
Vegetation density  -----o-----  100 %   [Regenerate preview] [Reset to defaults]
River density       -----o-----  50 %
Island frequency    ---o-------  35 %    Survival: Abundance / The Hunt / Long Winter

[ Create World ]   [ Back ]
```

- With Preset Map chosen, the sliders are hidden and the page works as it does today.
- A slider change recomputes the preview on a background thread after a short pause. A newer change cancels the older run.
- The start position is marked on the preview.
- The menu keeps its current fonts, colours and controls. The preview uses hard pixels, like the in-game map.
- The finished plan is handed to the game, so entering the world does not compute it twice.

## 7. Generation

Everything here is plain C# with its own integer-hash noise. It avoids `Mathf.PerlinNoise`, `System.Random` and functions such as sine and exponent whose last digits can differ between machines. Heights are rounded to fixed steps.

The plan uses a 16 m grid, at most 512 x 512 cells.

1. **Landmass.** A few continent cores, stretched and warped, plus finer coastline noise. Continent Scale sets their number and size. Islands are placed in offshore groups and along shelves with irregular shapes, not as circles. The sea threshold is picked from the height distribution, so the Sea Level slider gives close to the share it shows.
2. **Mountains.** Ranges are drawn as long warped spines across the land with side ridges, and height falls away from them. Mountain Density sets how many spines there are. Foothills, plateaus and plains come from a separate low-frequency "character" map, so rough areas and flat areas are different regions.
3. **Rivers and lakes.** Pits are filled to their lowest outlet, which gives lakes. Water is then routed downhill from every cell and accumulated, weighted by rainfall. Cells above a threshold become rivers. Every river therefore runs downhill to a lake, a larger river or the sea. Valleys are carved along them, width grows with flow, and steep drops become waterfalls.
4. **Climate.** Temperature comes from a north-south gradient, elevation and broad noise. Moisture comes from distance to water, wind direction, rain shadow behind mountains, and rivers.
5. **Biomes.** See below.
6. **Sites and start.** See section 10.

Detailed height at 1 m combines the plan with finer noise, river channels, banks, beaches and cliffs. It is a function of world position only, so neighbouring tiles always agree along their shared edge.

### 7.1 Biome rules

Each biome is one row of data: preferred ranges of elevation, temperature, moisture, slope and distance to water, the ground paint it uses, and its region id. Every cell scores all rows. The best few are blended, which makes borders gradual except where elevation changes suddenly.

| Requested | Existing paint used |
| --- | --- |
| Grasslands | Grassland, Dry Soil |
| Temperate forests | Temperate Woodland |
| Coniferous forests | Taiga |
| Swamps and wetlands | Swamp |
| Alpine regions | Alpine Meadow, Mountain Rock |
| Snow-covered regions | Snow, Tundra |
| Deserts | Desert Sand, Badlands |
| Coastal environments | Sand, Cliff |

Savanna, Rainforest and Limestone already have paint and plants, so they also get rows where the climate suits them **(my call)**. Volcanic Rock, Ash and Salt Flat are left out.

Adding a biome that uses one of the 20 existing ground paints means adding rows only. A new ground colour also needs a terrain shader change, because the shader holds exactly 20.

## 8. Streaming

- **Tiles** are 256 x 256 m Unity terrains at 1 m height detail, each covering 4 x 4 scatter chunks. They use the current terrain shader and paint.
- Tiles load around every player on the host, because the host simulates animals and felled timber near guests. Guests load only around themselves.
- Heights, paint and water are computed on background threads. Creating the Unity terrain must happen on the main thread, so it is limited to a few milliseconds per frame, nearest first.
- Tiles unload with a margin beyond the load distance, so walking along an edge does not reload them repeatedly. Terrain objects are reused.
- **Distance:** one low-detail mesh of the whole world, built from the plan, stands in beyond the loaded tiles.
- **Grass and water shaders** read one terrain's height and paint. A 1 km window around the camera is assembled from the loaded tiles and bound to them, so the shaders themselves need no change.
- **Vegetation** keeps the existing chunk streaming, tree LODs and far meshes in `WorldScatter`.

Memory depends on view distance rather than world size, except for the plan and the distant mesh, which are bounded by the 512 x 512 grid.

**Known hazard:** buildings test their support with physics raycasts, and dropped items and logs are physics bodies. Where no tile is loaded they would lose support or fall. Support checks will use the world interface when the ground is not loaded, and loose bodies will be held still until their tile arrives.

## 9. Water

- The current water shader and materials are reused. River ribbons, lakes and waterfall sheets are built per tile from the plan, with flow encoded the way the shader already expects.
- Swimming, underwater effects, drinking, washing, waterskins and farming all read `WaterMap` today. They will read the world interface and need no other change.
- Waterfalls reuse `WaterfallFx`.
- River margins create the same zone types the handcrafted rivers use (reed beds, sedge, gravel, driftwood, water lilies).

## 10. What is placed where

**Scatter.** `WorldScatter` keeps its rules, harvesting, regrowth and ids. It reads ground and water through the interface. The generated plan supplies the same zones the handcrafted one does: groves, thickets, berry patches, mushroom rings, flint and stone deposits, warrens and dens. Vegetation Density scales plants only, never flint, stone or sticks, so progression does not depend on it.

**Wildlife.** Existing species only. In procedural worlds each species may live in the biomes its own data already lists. For example, deer list woodland, and wolves list taiga, snow and alpine meadow. A species that lists biomes stays out of the others, and one that lists none (the rabbit) keeps to grassland. The preset map keeps its grassland-only rule.

**Landmarks.** The kinds placed in the current map appear by rule: tors, arches, split rock, erratics and giant marbles, glacial boulders with talus, rock shelters and overhangs, the wolf den, notable oaks, dead trees, fallen and uprooted trees, log bridges, river boulders and stepping stones. The existing models are used. Some of the map's copies were fitted to its ground individually, so generated worlds level the ground to the model instead. Each rule gives biomes, slope, distance to water, minimum spacing, number per km², and how far to level the ground underneath. Damage, felling and regrowth use the existing landmark code and save records. Unique names such as "Lookout Tor" stay with the preset map; generated ones use their kind's name.

**Artifacts and abandoned structures.** None are placed in the current map (checked in the scene file), and the project audit shows all research can be completed without them. They are left out of generated worlds too **(my call)**. The same placement rules can add them later.

**Dungeons and bosses.** They use the same rule format, with two extra site kinds. No such rules are active, so nothing appears and no land is reserved. Each rule draws from its own random stream and is placed after all others, so adding one later does not move anything already in a world. A test-only rule proves that the feature works.

### 10.1 Start and validation

The start is the best grassland site on the largest suitable landmass: gentle slope, open ground, fresh water nearby, away from dens and steep land.

A world is accepted only if all of these hold:

| Check | Requirement (my call) |
| --- | --- |
| Start biome | At least 0.4 km² of connected grassland |
| Building land | A 60 m circle under 8° at the start, and at least five more sites within 1 km |
| Fresh water | Within 250 m, reachable on foot |
| Wood, sticks, berries | Within 200 m |
| Flint and stone deposits | Within 400 m |
| Landmass | The start's landmass holds at least a third of all land |
| Routes | Walkable paths from the start to every large region on that landmass |
| Danger | No wolf den within 350 m |

Repairs run in a fixed order: move the start, adjust climate locally to grow the grassland, extend a stream or add a spring-fed pond, add deposits, cut a pass through blocked ridges. If that fails, the plan is recomputed with the next number derived from the seed. The result is still the same on every machine.

## 11. The `locate` command

```
locate biome swamp          Nearest Swamp: 412, -1180 (1.3 km south-east)
locate structure arch       Nearest Arch: -110, 385 (402 m north-west)
locate arch                 The kind can be left out when the name is clear
locate                      Lists what can be located
```

It works in both preset and procedural worlds, completes names while typing, and runs on the player's own machine. Coordinates can be passed straight to the existing `tp` command. Future dungeon and boss rules become locatable without further work.

## 12. Saves and multiplayer

- The save gains the settings and the generator version. Buildings, harvested resources, regrowth, food, animals, farms, landmarks and dropped items already persist by position or stable id, and keep their current format.
- If a save's generator version is not supported, the world refuses to open with a clear message. Silently changing the land under someone's base would be worse. After release, terrain changes must keep the older version available.
- Guests already receive the host's save when they join, so they receive the settings and generate the same land themselves.
- The host also sends a checksum of its plan. A guest whose plan differs is stopped with an explanation instead of playing on mismatched ground.
- The Steam protocol number goes up, so older builds cannot join.
- The host stays authoritative for all world changes, as now.

## 13. Stages

Each stage ends with checks run in Unity and something to look at.

1. **Plan and preview.** Settings, generator, menu page, save fields, determinism checks across many seeds and extreme sliders.
2. **World interface and tiles.** `PresetWorld` first, with proof that the preset map answers exactly as before. Then `ProceduralWorld`, streamed tiles, light scene, start position, map and frontier.
3. **Distribution.** Scatter, grass, wildlife.
4. **Water.** River, lake and waterfall meshes, banks, drinking and swimming.
5. **Gameplay placement.** Landmarks, site rules, validation and repair, `locate`.
6. **Persistence, multiplayer and performance.** Save and reload, two-client test, long travel test, memory and frame-time measurements.

### Checks
- Same settings give the same checksum when run twice, on different threads, and after a restart.
- 200 seeds at default settings and every slider at both ends pass validation.
- Heights and paint match along shared tile edges.
- No river runs uphill or ends on dry land.
- The preset map gives identical heights, water, regions, scatter items and ids before and after the interface change.
- Existing saves load and save without differences other than the new field.

## 14. Risks

- **Interface change touches about a dozen systems.** The before-and-after comparison on the preset map is there to catch regressions.
- **Creating terrain can stall a frame.** If 256 m tiles are too slow in testing, the fallback is 128 m tiles.
- **Plan time at 64 km² is unmeasured.** If it is too slow for a live preview, the preview can show land and height first and add rivers and biomes a moment later.
- **Unfinished biomes will feel emptier than grassland.** That follows from the decision not to add content.

## 15. Left to the builder

Noise formulas, tuning values, class layout, tile pooling, exact load distances and menu spacing.
