# Planetary worlds: integration plan

**This is the primary roadmap.** Read it before changing planet code. Other agents work from it; keep it current when a step lands.

Status: **approved on 2026-12-17, in progress.** Confirmed by commit history: steps 1 to 4 are done. Step 1 is `b5032d0`, step 2 `a5252fd`, step 3 `85024ed`, step 4 `35adb30`. The step 4 tip is on `origin/dagsi/planet-integration` and in local `main`. Steps 5 (canonical messages) and 6 (scatter per tile) are commit `48b75fc` on `dagsi/planet-messages` (from `origin/main` `ff657ea`), pushed, in PR #12. Step 7 (animals by tile) is `9158a87` on the same branch, also in PR #12. Steps 8 (final ground and water) and 9 (map on M) are implemented and checked on the same branch, also in PR #12. See section 10 for all five. Step 10 (Create World previews) shipped in the original integration. The live solar formation revision is implemented in this working tree and awaiting visual approval. See section 9. Step 11 is pending.

The integration is being done by another agent on a separate computer. Its unpublished work is not in this checkout. Confirmed, experimental, planned and unverified items are labelled in sections 7 to 10. The orbital view is experimental work outside the 11 steps (section 9).

**Goal (direction, 2026-12-18).** Looping Planet becomes the only world mode, using generator 2, the hybrid planetary generator. Until step 11 is approved, Preset Map and bounded Procedural are temporary legacy modes. They are not removed, and their saves stay playable. Create World still offers its current choices. Step 11 defines the end state.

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
| 10 | Create World: globe and Mercator previews in four views, the ten settings, area and land shares. **Revised 2026-12-19:** pressing "Create planet" opens the form and forms the planet at the same moment the settings sliders appear. The forming planet carries the same step 10 content: globe and Mercator previews in four views, the settings, and the area and land shares. The planet is not made on "Form planet". Each slider change runs the same resonance effect the player has when spawning and growing (`PlanetaryResonance`, `Vestige` / `SoulLobbyGlobe`). Form planet then saves the planet from that preview | `SolarMenuPage` (`CreateForm`, `Setting`, `CreatePlanet`), `SolarOrbits`, `PlanetaryResonance`, `Vestige`, `WorldPreview` | Shows the world that will be made. The planet is already visible and reacting while the sliders are open |
| 11 | Consolidate the modes (section 4) | `NewGamePage`, `MenuController` | Two choices |

Steps 1 to 5 must come in that order. Steps 6 to 10 can follow in any order. Step 11 is last.

**The riskiest step is 4**, because it touches save records. The second is 6: `WorldScatter` is the largest user of the single terrain, and its ids come from that terrain's grid.

Step 11 wording: "Two choices" is the intermediate target from 2026-12-17. The 2026-12-18 direction (section 4) supersedes it. Step 11 is to be re-approved before it starts.

## 3. Choices made in this plan

- **Records keep their types.** On a planet a record's position is stored beside a canonical `Place`, and converted when its ground loads. The preset map leaves the new field empty, so its old saves load as they are.
- **Source ids** for plants and deposits are canonical tile, layer and number within the tile, as trees on the prototype already are. They do not depend on origin, direction or load order.
- **One grid per tile**, not one for the world, for regions and fog of war.
- **Proximity voice** does not exist in the project. Distance between players across seams is available from `PlanetSurface.Distance`; voice itself would be a new feature and is left out.
- **Vehicles** do not exist either. Anything attached to a body that is registered with the world moves with the origin.
- **Orbital view** is not one of the 11 steps and does not use `PlanetMap`. It is the runtime renderer (`OrbitalView`, `PlanetGlobe`) added by `PlanetScene`. See section 9 and `docs/superpowers/specs/2026-12-18-orbital-altitude.md`.

## 4. Consolidating the modes

| Today | Direction (2026-12-18) | Old saves |
| --- | --- | --- |
| Preset Map | Temporary legacy. Kept until step 11 is approved | Unchanged |
| Procedural, bounded (generator 1) | Temporary legacy, not offered in Create World | Stay playable |
| Looping Planet (mode 1, generator 1 in Create World today) | The only world mode, eventually. Target generator 2 | Stay playable. Their migration to generator 2 is undecided |
| Procedural planet (generator 2, hybrid; not reachable from Create World, only from the editor fallback and the prototype's `procedural` option) | Becomes the Looping Planet generator | New worlds |

- **Decision A, bounded Procedural worlds.** Decided: keep them playable, hidden from Create World. They cost one scene and the `Procedural` folder. Removing that code would make those saves unplayable.
- **Decision B, Looping Planet worlds.** Decided on 2026-12-17: keep them opening. Revised on 2026-12-18: they become the only world mode and use generator 2. Implementation belongs to step 11, owned by the integration agent.

Deleted only after approval, and after validation: the Looping Planet tab, its notice text, and the prototype's stand-in trees, blocks and walkers once real ones replace them. The trials stay, since validation needs them. Preset Map and bounded Procedural are deleted only by a later, separate approval.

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

- **Given on 2026-12-17:** the order of work in section 2, and Decisions A and B as recommended at that time.
- **Given on 2026-12-18 (owner):** Looping Planet as the eventual only mode on generator 2; Preset Map and bounded Procedural as temporary legacy modes; `GamePlanet` as the primary planetary gameplay scene; `PlanetPrototype` to be retired after its multiplayer code is migrated; `GlobeStart` kept at 0.15 **as an experimental value for visual testing**.
- **Not approved:** any final orbital threshold; any scene rename or deletion; any menu removal (step 11 and the deletions in section 4); the validation pass.

## 7. Scene roles and status

Labels: **confirmed** = in the repository and checked; **planned** = decided but not built; **experimental** = working, not approved.

| Scene | Role | Status |
| --- | --- | --- |
| `MainMenu.unity` | Title screen, world list, Settings, Credits. Build index 0; `LoadScene(0)` returns here | Confirmed. Settings and Credits were redesigned on `dagsi/orbital-altitude` in the working tree, uncommitted |
| `Game.unity` | Preset Map (handcrafted). Large (about 500 MB) | Confirmed. Legacy, kept |
| `GameProcedural.unity` | Bounded Procedural worlds (generator 1). `ProceduralScene` builds one Unity `Terrain`, water and landmarks | Confirmed. Legacy, kept |
| `GamePlanet.unity` | **Primary planetary gameplay scene.** `PlanetScene` (seed build, record restore, camp and spawn placement, `OrbitalView`), `GameplaySession`, `Playable Campsite`, inventory and survival. Solo planets | Confirmed: steps 1 to 4 applied. Experimental: `OrbitalView` added at runtime. Planned: shared planets (step 5) |
| `PlanetPrototype.unity` | Outdated prototype. Holds the `PlanetPrototype` component plus Eye, Sun and a prototype. Hosts shared-planet multiplayer (`PlanetSession`, `PlanetTogether`, `LocalLobby` hooks, trials) | Confirmed outdated. To be retired after migration (section 8). Do not rename or delete |

Updated 2026-12-19. Main at `bcba20d` contains work through step 10. The celestial change requires `GamePlanet` for all planet saves in `MenuController.SceneOf`. A missing scene reports a configuration error. Bounded Procedural still opens `GameProcedural` and Preset Map opens `Game`. The remaining step 11 consolidation and prototype retirement are pending. Earlier branch tables and migration notes below are historical.

The solar catalogue accompanies the existing host offer and live join. SharedWorld already owns the live GamePlanet connection and replicates WorldClock. PlanetSession remains the prototype and trial owner. See the celestial section in [orbital altitude](../specs/2026-12-18-orbital-altitude.md) before modifying either path.

## 8. Seed generation, scene loading and terrain streaming

**Creating a world (confirmed).** `NewGamePage.Begin` calls `SaveSystem.Create(name, seed, difficulty, land)`.
- Looping Planet: `WorldSettings.Planet()` with `generator = WorldGenerator.Version` (1). This uses the old land stage, not `PlanetLand`.
- Procedural (bounded): `NewGamePage.Settings` with `generator = WorldGenerator.Version` (1).

**Opening a world (confirmed).** `MenuController.SceneOf` picks the scene from `SaveData.IsPlanet` (`Round`: mode Planet or Hybrid), then `IsProcedural`, then `Game`.

**Generating a planet (confirmed).** `PlanetScene.Prepare(save)` starts `WorldGenerator.Build(SaveSystem.SeedToInt(save.seed), settings)` in the background while the menu fades. `PlanetScene.Awake` takes that plan, opens `PlanetWorld`, and prepares the ground around the start. When the save has no `land` checksum, one is written. The land checksum is checked before entering a planet, so a machine that generates different land refuses the world.

**Editor fallback (confirmed).** Without a save, `PlanetScene` builds `WorldSettings.ProceduralPlanet()` (generator 2) from its `seed` and `sizeKm2` fields, so the hybrid generator is reachable only this way today.

**Terrain streaming (confirmed).** `PlanetWorld` streams tiles around the player through `PlanetRegion`s (`PlanetRegion.Reach` = 224 m). Origin moves (step 3) keep everything in place. Streamed tiles are built from the plan, not from a Unity `Terrain`.

## 9. Orbital view (experimental, outside the 11 steps)

Three systems are separate. Do not conflate them.

1. **Create World globe preview** (`WorldPreview`, `Menu/WorldPreview.cs`). Menu only. Step 10's live solar creation form is implemented and awaiting visual approval. Create planet immediately frames a temporary orbital body that can be turned by dragging. Seed, preset, area, temperature, sea level and ruggedness feed one debounced generator-2 request. Natural, Elevation, Biomes and Temperature use the same accepted WorldPlan on the sphere and the Mercator map. The form reports area and land, ocean and lake shares. Form planet writes the accepted settings and checksum and hands the plan to GamePlanet's existing preparation path. Cancel discards the draft. See [Solar selection](../specs/2026-12-18-solar-selection.md) for renderer ownership and survivor integration. The legacy Create World preview still uses `PlanetMap.GlobeTurning` for its turning globe and keeps the bounded flat view.
2. **In-game Mercator map** (`MapPanel`, `Gameplay/MapPanel.cs`). Step 9: on a planet its pages come from `PlanetMap` (`MapPanelPlanet.cs`).
3. **Orbital rendering** (`OrbitalView`, `PlanetGlobe`, `OrbitalAltitude`). Runtime view of the planet from above. Experimental.

`PlanetMap` (`WorldGen/PlanetMap.cs`) is projection and colour code. Its callers are the map on M and the editor check tool `Editor/Checks/PlanetPictures.cs`. The earlier statement that `PlanetMap` "draws the globe" for orbital view was wrong and is removed.

**How the orbital view works (confirmed in code, not visually approved).** `OrbitalView.LateUpdate` measures height above the ground under the player, smoothed. It derives `Blend` and `Space` from `OrbitalAltitude`, and decides `GlobeShown` and `TilesShown`. `PlanetGlobe` is always a sphere; only a flat middle around the player is drawn, shrinking to nothing between `BlendStart` and `SpaceStart`. The far ground and flat sea are hidden while the globe shows, and the player camera's far plane is raised. `F9` starts a debug flight that moves the player's own body.

**Heights, in planet diameters (experimental values).**
- `BlendStart` 0.25 and `SpaceStart` 1.0: provisional defaults from the 18 Dec decision note.
- `GlobeStart` **0.15**: experimental, kept for visual testing per the owner. The committed default in `5857319` is 0.02. The working tree here has 0.15, uncommitted. Not an approved threshold.
- `TilesEnd` 0.15, `FlatRadius` 0.3: provisional.

**Known limitations.**
- No visual approval has been given at any size.
- At `GlobeStart` the sphere replaces the flat far ground, which is drawn out to `PlanetWorld.FarRadius` (up to about 1.4 km). The change is visible as the far ground curving away; this was the reason for raising `GlobeStart`. It is not yet verified that the drop is gone.
- The walking loop is about 20% shorter than the sphere's equator (decision note). Geography must line up; unmeasured.
- Physics stays flat. The globe is visual only.
- The orbital view runs only inside `PlanetScene`, so shared planets in `PlanetPrototype` have none.
- Heights are in diameters, so a 16 km² planet (diameter about 2.25 km) reaches the same fractions at a different metre height than a 128 km² planet.
- Saves made before the height fields existed hold zeros; `OrbitalView.Open` substitutes the defaults.

## 10. Outstanding multiplayer migration (before retiring `PlanetPrototype`)

Before step 5, shared planets opened in `PlanetPrototype` (`SceneOf` with `Together`). The following live there or depend on it, and must move into `GamePlanet` (step 5, plus the parts of steps 2 and 4 that are solo-only today):

- `PlanetSession` (shared world, `StateFile` in `PlanetPrototype.Folder`), `PlanetTogether`, `LocalLobby` hooks, `PlanetTrials`, `PlanetMenuTrial`.
- `PlanetPrototype.Settings()` and `Begin` (the `procedural` option and the trial and host/guest options). These depend on `PlanetPrototype.Option(...)` and `Folder`.
- The shared path has no `OrbitalView` and no `PlanetScene` setup (record restore, camp and spawn placement).

Requirements before retirement:
1. Shared planets open in `GamePlanet` and run `PlanetSession`, with five players across seams (step 5 validation).
2. `OrbitalView` and `PlanetRecords.Restore` run on the shared path too (unverified whether they are needed there; check before deciding).
3. `PlanetTrials` and `PlanetMenuTrial` are updated to the new scene and keep their checks.
4. `PlanetPrototype.unity` is deleted only after 1 to 3 and an explicit approval. Do not rename it into `GamePlanet`.

### Step 5 as implemented (2026-12-18, branch `dagsi/planet-messages`)

- **Routing** opens every planet, alone or shared, in `GamePlanet`. The shared path runs all of `PlanetScene` (seed build, `PlanetRecords.Restore` from the host's save copy, camp and spawn, `OrbitalView`). The former prototype fallback was removed on 2026-12-19.
- **Sharing is the game's `SharedWorld`, not the prototype's `PlanetSession`.** This replaces requirement 1's "run `PlanetSession`". `PlanetSession`'s interest rules were carried over in simpler form.
- **One region per machine** (user's choice). `PlanetWorld.Shared` makes every machine keep one region round its own player. `PlanetScene` registers the other players' bodies (`AddBody`/`Forget`), and the host streams ground round all of them. `PlanetWorld.KeepsRegion` makes a teleport (`Send`) in the game scene keep that region and recentre by an ordinary origin move.
- **Wire format:** `World.Send`/`Receive` (identity on the preset map, so the bytes are unchanged), `HalfTurn`, `World.Outgoing`/`Incoming` (rigid moves for records), and `World.Beside` (a sent point is placed beside the player nearest it). On a planet, the three floats of a point are the canonical x, height and z. Float precision is a few millimetres at tens of kilometres.
- **Converted messages:** player state (position, heading and motion directions, gather point), shots, throws, hits and their reports, animal blows, resource uses, item and log drops, item spawns, timber rests, landmark regrowth, building operations and states (`BuildOp`, `BuildingRecord`), food operations and states (`FoodOp`, `FoodRecord`, including its loose points), farm requests and pages (soil cells by canonical cell, crops by place), and the animal stream.
- **Interest:** on a planet, players more than 780 m apart hear each other's state every 0.5 s. Each player hears only the animals within 300 m of them. The preset map is unchanged.
- **Separate fix:** the orbital shaders (`Primal/Orbital Surface`, `Primal/Orbital Atmosphere`) are now always included in builds. Without this, any build of `GamePlanet` threw in `PlanetScene.Awake`.
- **Validated:** `PlanetSharedTrial` (`-locallobby NAME -sharedtrial RUN -out FOLDER`, built by *PRIMAL/World/Build Shared Planet Trial*) ran five programs through the real menu into `GamePlanet`, standing on both sides of the z = Period/2 seam.
  - Each saw the other four at their canonical places, beside them and facing the right way on the half-turned copy.
  - The host had ground under every guest.
  - Stones dropped by the host and by a guest on the turned side were found by place and heading. They were found again after everyone crossed the seam and after a forced origin move.
  - Result: 65 and 4 × 52 checks, no failures. On the preset map, building operations write the same bytes as before.
- **Not yet covered:** joining a running planet (`SendJoinState` replays history in canonical form, but this is untested); weather and mushroom messages (none carries a position); wild-plant keys in farm pages (planet farming waits for step 8).
- **Still to do for retirement:** `PlanetMenuTrial` and `PlanetTogether` still drive the prototype. With the new routing, `PlanetMenuTrial`'s checks would now land in `GamePlanet`, so they must be moved to `PlanetSharedTrial` or rewritten (requirement 3). `PlanetSession` is unused by the game scene.

### Step 6 as implemented (2026-12-18, branch `dagsi/planet-messages`)

- **One `WorldScatter`, with a planet mode** (`Gameplay/WorldScatterPlanet.cs`, a partial of the same class). `GameplaySession` starts it with `BeginPlanet` when the world is a `PlanetaryWorld`. The preset map keeps its terrain path.
- **Stable ids:** on a planet, the 64 m chunk grid is local to the player's frame. It is aligned to the region's bay, moves with origin moves, and is never rebuilt. Each local chunk finds the canonical chunk it shows (`canon = cz × Period/64 + cx`, and whether it is half-turned) from its centre. Ids, random draws, noise, the distance to the camp and the biome all come from the canonical chunk and canonical coordinates. The same plant therefore has the same id and the same canonical place on every machine, on every lap and after every origin move. The id layout (`IdBase` + chunk × 512 + slot, clusters at `ClusterIdBase`) is unchanged and fits planets up to 128 km² (about 32k chunks).
- **Biome data:** what grows comes from the planet's own ground (`Ground.Height`/`Paint` at canonical points, a 16 × 16 weight map per chunk). Height and slope come from `World.GroundAt`. There are no authored regions and no meadow plans on a planet.
- **Sharing:** uses travel by id as before. Mushroom strains are requested and sent by canonical chunk (`WireKey`). Gathered plants are remembered by canonical place to the decimetre. Bush removal on a planet is by id only. `ResourceField`'s origin move skips the scatter's sources, which move with their chunks.
- **The planet's stand-in trees** (`PlanetRegion` cylinders) are off in `GamePlanet` (`PlanetWorld.StandIns = false`). The prototype keeps them.
- **Separate fix:** strains that reach a guest for a chunk already standing now place their mushrooms at once. Before, the job waited behind every queued far mesh (about 270 jobs on a planet), so guests showed mushrooms late. This also applies on the preset map.
- **Validated:**
  - `PlanetSharedTrial` now also compares every machine's scattered sources within 90 m of the seam by id and canonical place. It ran with five programs: 86 sources, all present on every machine, same ids, 0 m apart, same kinds.
  - p2, on the half-turned side, picked up a scattered stick, flint or stone, and it was gone on every machine.
  - Result: 77 and 4 × 57 checks, no failures.
  - On the preset map, the scatter round the spawn (878 sources and 1491 objects: ids, kinds, positions, headings, sizes) is byte-identical to the committed code.
- **Known limitations:**
  - Dense grass (`DenseGrass`) is not on planets yet.
  - Beside a fold point, where the same ground shows twice, its plants stand only on the first copy raised.
  - The far mesh and the grass use the same canonical placement, but have not been checked, on screen or across machines.

### Step 7 as implemented (2026-12-18, branch `dagsi/planet-messages`)

- **Planets only.** The host keeps animals per canonical 128 m tile (`Wildlife/AnimalFieldPlanet.cs`, a partial of `AnimalField`). Guests mirror the host as before. The preset map keeps its per-species counts round the players.
- **Quotas:** each tile holds whole groups of each species. The groups are drawn from the planet's seed, the tile and the species, so they are the same on every run. The species' biome rule is taken at the tile's centre. Quotas are sized so that the tiles within 200 m of one player hold about the species' `count`.
- **Near players only:**
  - Every second, sleeping animals within 200 m of a player wake.
  - Tiles whose centre is within 200 m are stocked: at once the first time, after that by the species' `respawnSeconds`. New animals appear on dry ground of their biome, beyond `spawnMin` of everyone.
  - An animal more than 320 m from every player sleeps. Guests are sent only animals within 300 m, so they never see one vanish.
  - The preset map's "left behind, move up" does not run on planets.
- **Remembered (user's choice):** a sleeping animal is an `AnimalRecord` with its canonical place, wounds, fleece, pack and home tile (new `tile` field), kept under the tile it lies in. It wakes at the copy of its place nearest the player who comes. Saves hold the sleeping animals too, and the tiles stocked so far (`PlanetState.animalTiles`). A hunted-out tile therefore refills on its timer, not on reload.
- **Seams:** animals walk in the local frame, whose ground runs on across seams.
- **Validated:**
  - `PlanetAnimalTrial` (alone, in `GamePlanet`), 23 checks, no failures:
    - 50 animals round a lone player.
    - Sent 2.1 km away, all 50 slept and others lived there. Back again, all 48 within waking reach came back within 5 cm of where they slept, with the same wounds and fleece, and nothing new was stocked over them.
    - A herd of four sheep crossed the z = Period/2 seam without a jump (0.2 m per frame at most) and kept together. It slept, then woke exactly where it slept (0.000 m) at the copy beside a player standing on the other side.
  - Save: 4 awake and 67 sleeping animals were captured. After a save round trip and stamping, every sleeping animal's place was within 0.1 mm, and every home tile was kept.
  - `PlanetSharedTrial` (five programs) now also drives a herd across the seam on the host. Every guest saw all four sheep where the host had them, at most 0.17 m off. Result: 84 and 4 × 59 checks, no failures.
  - Preset map: no animal sleeps, and each species fills to its count as before.
- **Fixed on the way:** waking first went by the tile's centre, so an animal 148 m from a player stayed asleep because its tile's centre was 229 m away. Waking now goes by each animal's own distance.
- **Not covered:**
  - Reloading a planet save with sleeping animals has not been run end to end. It uses the same store as falling asleep.
  - Animals don't move, breed or die while asleep.
  - A pack split by the 320 m line sleeps in parts.

### Step 8 as implemented

- **Materials.** `PlanetScene` holds the game's own terrain, ocean, fresh water and ice materials and gives them to `PlanetWorld`. Without them (`PlanetPrototype`) the old plain ground is used and nothing freezes. Saving `GamePlanet` also wrote the `orbital` defaults into the scene, so later changes to `OrbitalAltitude.Default` must be made there too.
- **Ground.** Each tile has five control maps (one point per 4 m, shared edges, also across the fold) and, where there is fresh water, its own 1 m water map, handed to the shared terrain material by a property block. Steep ground is cliff, shores are sand, river beds and damp banks are the preset map's.
- **Patterns.** `_PrimalPlane` ties ground and water patterns to the planet's plane, so they stay put when the origin moves. It is zero on other worlds, which means world positions as before.
- **Depth.** `PlanetSea` keeps a 1024 m square of ground heights on the graphics card, filled as tiles arrive. Water within 200 m of the player takes its colour and clarity from it, further water from the sea sheet's own points.
- **Waves** are raised in the water shader from the same formula as `SeaWaves.Height`. The underwater view follows them (`World.SeaAt`).
- **Ice.** `PlanetGround.Frozen` decides: the plan's sea ice, and rivers and lakes below temperature 52 of 255. Near the player it is a solid sheet that can be walked on; far sea ice is drawn on the sea sheet, and the orbital globe shows it.
- **Checked** (`PlanetLookTrial`, 16 and 64 km2): shader heights match the ground to 0.01 m, also after an origin move; the player stands dry on sea and river ice; a coast, river, underwater view and ice were looked at.
- **Cost.** Building a tile in the background takes about 33 ms, or 81 ms with fresh water (editor, not compared with the old code).
- **Not covered:** dense grass; animals and other systems that ask `GroundAt` get the bed under ice, not the ice; frozen rivers feel 13 C because the temperature system does not read the planet's climate; frame rate was not measured.

### Step 9 as implemented

- Three pages from `PlanetMap` (Mercator to 80 degrees, and one above each pole), looked up in the plan's cells. The explored map is one byte per cell, kept per player. M opens it; Left/Right or Q/E turn the page.
- **Checked** (`PlanetLookTrial`): the marker lies on the player's own land near both poles and at longitudes 0 and 180, the arrow is within 1 m of the line of sight after 70 to 220 m, all pages turn, and a 120 m walk uncovers more of the map.
- **Checked** (`PlanetSharedTrial`, five programs): each player's map marks their own place on both sides of the seam. With `-mapkeys` the host also checks M, Left, Right, Q and E as window key messages.
- **Not covered:** an explored map reloaded from a planet save.

## 11. Branches and implementation status

| Branch | Tip | Status (confirmed) |
| --- | --- | --- |
| `main` (local) | `35adb30` | Five commits ahead of `origin/main`, **not pushed**. Contains steps 1 to 4 |
| `origin/main` | `6c31fa7` | Before the planet work |
| `origin/dagsi/planet-integration` | `35adb30` | Pushed. Steps 1 to 4. Next step (5) not started here |
| `dagsi/orbital-altitude` (local, checked out here) | `5857319` | Three commits on `35adb30` (`ab328ef`, `0cb9164`, `5857319`), **not pushed**, plus uncommitted working-tree changes (section 12) |
| `origin/dagsi/planet-in-menu` | `b7b92cd` | Historical: Stage 1 procedural generator |
| `origin/dagsi/looping-planet-prototype` | `3294271` | Historical: looping planet prototype |
| `origin/dagsi/procedural-planets` | `1718bae` | Historical: procedural planets (an ancestor of `main`) |
| `origin/docs/hybrid-planet-spec` | `d5cc6a2` | Draft hybrid spec only (`docs/superpowers/specs/2026-12-17-hybrid-planet-spec.md`). Not merged to `main` |
| `local-backup-with-modeling` | `ad809fa` | Not planet work. Never push (memory rule) |
| `origin/dagsi/repair-game-checks` | `377d9f5` | Not examined |

The integration agent's branch and any step 5 work are **not in this checkout**. Verify with `git fetch` before assuming anything about them.

## 12. Git conflicts and overlapping changes

- **Orbital branch and step 5 and later both touch `PlanetScene.cs`, `PlanetWorld.cs`, `ThirdPersonCamera.cs` and `WorldSky.cs`.** The orbital commits added `OrbitalView` to `PlanetScene`, and hooks in `PlanetWorld` (`FarHidden`, `TilesHidden`, `Streaming`). Step 3 touches the camera; step 8 touches the shaders the orbital renderer also uses.
- **Shared scene and routing files:** `MenuController.cs` (`SceneOf`, `planetSceneName`), `NewGamePage.cs` (step 10 and 11), `WorldSettings.cs`, `PlanetSession.cs`, `PlanetPrototype.cs`, and the scene files `GamePlanet.unity` and `PlanetPrototype.unity`. Scene YAML merges badly. Assign one owner per scene file.
- **`main` is five commits ahead of `origin/main`.** An agent that starts from `origin/main` lacks steps 1 to 4 and will conflict in the planet files.
- **Uncommitted working-tree changes in this checkout (not planet work, unless noted):** `Prefabs/GameplayPlayer.prefab`, `Gameplay/ConsoleCommands.cs`, `Gameplay/LocalPlayerInput.cs`, `Gameplay/PlayerMotor.cs`, `Menu/Pages/MainMenuPage.cs`; the menu redesign (`Menu/Pages/SettingsPage.cs`, `Menu/Pages/CreditsPage.cs`, `Menu/MenuTextAction.cs`, `UI/RowVisual.cs`); and `Planet/OrbitalAltitude.cs` (`GlobeStart` 0.15, the experimental value). Commit or stash these before any merge.
- **The 18 Dec orbital note on `main`** still says `GlobeStart` 0.02. The working-tree copy of that note, updated to the experimental 0.15 value, is also uncommitted. Commit it with the orbital work, not with unrelated changes.

## 13. Agent continuity

- Before starting a step: read section 2 and the status line, and check `git log` and `git fetch` to see what has landed. Don't redo a completed step.
- Keep Create World's globe preview (step 10), the in-game map (step 9) and the orbital renderer (section 9) separate in any change or discussion.
- Documentation changes are separate from gameplay commits. Do not change scenes or routing without the integration agent's coordination.
