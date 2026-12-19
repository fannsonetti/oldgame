# Planetary worlds: integration plan

**This is the primary roadmap.** Read it before changing planet code. Other agents work from it; keep it current when a step lands.

Status: **approved on 2026-12-17, in progress.** Confirmed by commit history: steps 1 to 4 are done. Step 1 is `b5032d0`, step 2 `a5252fd`, step 3 `85024ed`, step 4 `35adb30`. The step 4 tip is on `origin/dagsi/planet-integration` and in local `main`. Step 5 (canonical messages) is the next pending step. No commit after `35adb30` implements it in this checkout. Steps 6 to 11 are pending.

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

Scene routing is in `MenuController.SceneOf` (line 35): a planet save goes to `GamePlanet` when solo and `planetSceneName` ("PlanetPrototype") when shared; a bounded Procedural save goes to `GameProcedural`; anything else to `Game`. Routing changes belong to step 11 and the multiplayer migration, owned by the integration agent.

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

1. **Create World globe preview** (`WorldPreview`, `Menu/WorldPreview.cs`). Menu only. Step 10 covers planet previews. Does not use `PlanetMap` yet.
2. **In-game Mercator map** (`MapPanel`, `Gameplay/MapPanel.cs`). Step 9. Does not use `PlanetMap` yet.
3. **Orbital rendering** (`OrbitalView`, `PlanetGlobe`, `OrbitalAltitude`). Runtime view of the planet from above. Experimental.

`PlanetMap` (`WorldGen/PlanetMap.cs`) is projection and colour code. Its only caller is the editor check tool `Editor/Checks/PlanetPictures.cs`. The earlier statement that `PlanetMap` "draws the globe" for orbital view was wrong and is removed.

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

Confirmed: shared planets still open in `PlanetPrototype` (`SceneOf` with `Together`). The following live there or depend on it, and must move into `GamePlanet` (step 5, plus the parts of steps 2 and 4 that are solo-only today):

- `PlanetSession` (shared world, `StateFile` in `PlanetPrototype.Folder`), `PlanetTogether`, `LocalLobby` hooks, `PlanetTrials`, `PlanetMenuTrial`.
- `PlanetPrototype.Settings()` and `Begin` (the `procedural` option and the trial and host/guest options). These depend on `PlanetPrototype.Option(...)` and `Folder`.
- The shared path has no `OrbitalView` and no `PlanetScene` setup (record restore, camp and spawn placement).

Requirements before retirement:
1. Shared planets open in `GamePlanet` and run `PlanetSession`, with five players across seams (step 5 validation).
2. `OrbitalView` and `PlanetRecords.Restore` run on the shared path too (unverified whether they are needed there; check before deciding).
3. `PlanetTrials` and `PlanetMenuTrial` are updated to the new scene and keep their checks.
4. `PlanetPrototype.unity` is deleted only after 1 to 3 and an explicit approval. Do not rename it into `GamePlanet`.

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
