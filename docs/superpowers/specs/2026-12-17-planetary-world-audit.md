# Procedural planetary world: Stage 1 architecture audit

> **Historical (17 Dec 2026).** Written for `dagsi/planet-in-menu` (`b7b92cd`). Its findings are superseded: the current direction and status are in `docs/superpowers/plans/2026-12-17-planetary-integration.md`. Do not use this as current guidance.

Date: 17 December 2026. Branch `dagsi/planet-in-menu` at `b7b92cd`. Made by reading code and design documents. Nothing was run in Unity.

**(proposed)** marks a choice the specification leaves open. It can be changed at the Stage 2 visual approval.

**Not inspected:** the contents of `PlanetPrototype.unity` and `GameProcedural.unity`. `PlanetPrototype.cs`, `PlanetRegion.cs`, `PlanetTogether.cs`, `PlanetTrials.cs`, `StartStage.cs`, `FeaturePlacer.cs` and most of `GroundMaker.cs` and `PlanetSession.cs` were only skimmed or not opened.

## 1. Main finding

The two procedural modes already share one generator. `WorldGenerator`, `WorldPlan` and the stages serve both, with branches on `WorldPlan.Flat`. The split is in what happens afterwards:

| | Looping Planet (`WorldMode.Planet = 1`) | Procedural (`WorldMode.Procedural = 2`) |
| --- | --- | --- |
| Geography | Solid noise on a sphere | The same noise on a flat sheet, pulled to the middle, sea forced round the edge |
| Ground | `PlanetGround`: streamed 128 m tiles, canonical coordinates | `GroundMaker`: one Unity terrain for the whole world |
| Scene | `PlanetPrototype.unity` | `GameProcedural.unity` |
| Gameplay | Stand-in trees, blocks and walkers | The real game, through `World.Current` |
| Multiplayer | Own message types, canonical places | The game's own session, raw positions |

So the work is to give the planet's ground and coordinates to the game that Procedural mode already runs, not to merge two generators.

## 2. Reuse, change, replace

| Component | Verdict | Why |
| --- | --- | --- |
| `PlanetSurface` | Reuse | Conformal sphere-to-plane chart. Both poles are ordinary ground, and it is not a torus |
| `PlanetFrame` | Reuse | Local frames, origin shifts by whole tiles, canonical places and headings |
| `PlanetGround`, tiles and regions | Reuse, extend | Deterministic tiles that share edges. Its height range starts at -64 m, which is too shallow for trenches |
| `GenNoise`, `GridTools`, `WaterStage` | Reuse | Deterministic, and already work across folds |
| `LandStage` | Change | Continents are tied to one slider, the sea is a percentile, and the sea floor depends only on distance from shore |
| `ClimateStage`, `BiomeRules` | Change | No polar sea ice and no marine biomes |
| `PlanetSession` messages, interest limits | Reuse the ideas | The stand-in entities go; canonical places and "only what is near" stay |
| `World` / `PresetWorld` | Extend | Already the shared interface, but it assumes one terrain and one region grid |
| `GroundMaker`, `ProceduralScene`, `ProceduralWorld` | Legacy | Needed as long as bounded saves must open |
| `LandStage.Square`, `StartStage` | Legacy | The square-island pattern. `StartStage`'s start checks are worth carrying over |
| `NewGamePage`, `WorldPreview`, `PlanPainter` | Change | Three tabs to two, new sliders, globe and Mercator views |

## 3. Conflicts with the specification

1. **Sea level.** `sea` is the share of the surface under water, so every seed gets the same land area. The specification wants a threshold in the elevation distribution. (proposed) Use a fixed threshold on the continent field, so the land share varies by seed and is reported, not chosen.
2. **Continent scale and size are one setting.** `continents` sets the noise frequency as `2.9 - 2.1 x continents / 100`. Two independent settings are needed. (proposed) Scale is the base noise frequency on the unit sphere, so 3.3 is used as it stands. Size raises or lowers the continent field.
3. **Settings are whole numbers**, so that saving cannot change the land. (proposed) Store 3.3 as 33 tenths.
4. **Temperature and humidity** are 0 to 100 with 50 as neutral. The specification has signed offsets around 0. (proposed) New offset fields; the old fields stay for old saves.
5. **Rivers and islands** have sliders today but are not in the specification's list. (proposed) Keep them at their defaults and leave them out of the interface.
6. **Maximum size** is 64 km² for Procedural and 128 km² for the planet.
7. **Ocean round the four fold points is forced.** The generator lowers land near 45° N and S, 90° E and W. Those points are the only places where the flat chart is irregular, and the surrounding 4.3 % of the globe covers 19 % of the ground. It is not a border, but it does limit where continents may lie. (proposed) Keep it, and check in the Stage 2 previews that it does not read as a pattern.

## 4. Saves

- `SaveData.Unplayable` compares every generated world with the single constant `WorldGenerator.Version`. **Raising that number would lock every existing Procedural and Looping Planet save.**
- (proposed) Make the version select the generator: Procedural saves with version 1 stay the bounded island, and version 2 is the planet. The old path stays, unselectable, until you approve a migration or removal.
- `WorldMode` is saved as a number. Existing values must not be reused.
- `ProceduralWorldChecks` holds the checksums of seeds 1 to 3 at default settings. They are a cheap guard that the legacy land has not changed.
- Positions in buildings, loose items, animals and the rest are raw Unity coordinates. On a planet they need canonical places (Stage 3 foundation, Stage 4 migration).

## 5. Single-terrain dependencies

29 files mention `Terrain.activeTerrain`, `WaterMap`, `WorldRegions` or `GrasslandPlan`, including the definitions themselves and five files of checks. The heaviest users of direct terrain calls are `WorldScatter`, `MapPanel`, `AnimalField`, `GameplaySession`, `EarlyAccessFrontier` and `DenseGrass`.

The frontier needs no work: `World.Frontier` is already off outside the preset map.

## 6. Projection

The earlier design compared five surfaces, which covers the two the specification asks for. Its figures are quoted here and were not measured again.

| Surface | Verdict |
| --- | --- |
| Latitude/longitude grid | Each pole becomes a line as long as the equator |
| Equal-area cylinder | The same, with up to 50x stretch over 99 % of the globe |
| Mercator as ground | Poles infinitely far away |
| **Square conformal (Guyou)** | **Provisional choice.** Angles exact, poles at 0.96x scale, fits square terrain tiles |
| Conformal tetrahedron (Lee) | Similar quality, but its repeat does not fit square tiles |

## 7. Stage 2 plan

1. Version-selected generation and the new settings, with legacy checksums unchanged.
2. Continent field with independent scale, size and fragmentation; threshold sea level.
3. Mountain systems, shelf, slope, ridges and trenches in one elevation field.
4. Climate bands, polar land and sea ice, marine biomes.
5. Globe and Mercator sheets drawn from the same `WorldPlan` that the ground uses, four seeds, beside the reference sheet.
6. Essential checks only: compilation, and the three legacy checksums. Then stop for visual approval.

## 8. Stage 2 result, awaiting visual approval

Built as planned in section 7. `WorldSettings.ProceduralPlanet()` holds the specification's defaults. Nothing in the menu or the game opens these worlds yet, and a save made with them is refused until Stage 3.

| Part | Where |
| --- | --- |
| Elevation field, ranges, shelves, ridges, trenches | `WorldGen/PlanetLand.cs` |
| Sea ice and 13 marine biomes, one data row each | `WorldGen/MarineStage.cs` |
| Land biome rows that differ from the older worlds | `BiomeRules.Planet` |
| Mercator map to 80° and globe, read from the plan's own cells | `WorldGen/PlanetMap.cs` |
| Sheets of sample planets | `PRIMAL / World / Draw Procedural Planets` |

**What the settings mean**
- Continent scale: noise cells across the planet's diameter.
- Continent size: how far land gathers into wide masses.
- Sea level: read directly on an elevation field whose middle is calibrated at 42, so the default of 48 gives more sea than land. Most, not all, of a seed's own lean towards land or sea is taken out.
- Temperature offset: °C on a 60 °C scale from coldest to hottest. Moisture offset: percentage points.

**Seen at the defaults, seeds 1 to 4:** land is 32 to 36 % of the ground and 37 to 45 % of the globe. The two differ because the sea round the fold points is stretched underfoot. Heights run from -115 m to about 340 m. A planet takes about 2.2 s at 128 km².

**For Stage 3:** `PlanetGround.Lowest` is -64 m and must go below -115 m, or trenches will be cut off. Vegetation density is stored but nothing on the planet reads it yet. Frozen rivers are drawn as open water.

The geography was approved on 2026-12-17.

## 9. Stage 3 result

Procedural planets can be walked. Enter one with `PRIMAL / World / Play Procedural Planet`. The main menu still creates bounded Procedural worlds; changing that is integration work (see `plans/2026-12-17-planetary-integration.md`).

| Need | What serves it | State |
| --- | --- | --- |
| Terrain streaming | `PlanetTiles`, `PlanetRegion`: 128 m tiles built on background threads from the plan | Reused. Tiles now hold -128 to 512 m, for the new trenches and peaks |
| Coordinates | `PlanetFrame`: canonical doubles, local floats, origin moved by whole tiles | Reused unchanged |
| Crossing seams and poles | `PlanetSurface.Fold` and `Nearest` | Reused unchanged |
| Sea | `SeaWaves`, `PlanetSea` | New. One sheet to the horizon |
| Shared world queries | `PlanetaryWorld : World`, `World.TryWater` | New. Before this, a planet answered with the handcrafted map's rivers |
| Multiplayer | `PlanetSession` | Reused. Also sends the sea's clock |
| Saving | `PlanetState`, `SaveData.Unplayable`, `SaveData.land` | Extended. Generators 1 and 2 both open, each as its own kind of world; a planet is refused if its land comes out differently |
| Vegetation setting | `PlanetRegion.Grow` | Now read |

**Waves.** Each wave runs through solid space round the globe, not across the flat ground. That makes it continuous over every fold without special cases. `PlanetWorld.SeaAt(point)` is the single answer for drawing, floating and, later, swimming and vessels.

**Projection: keep Guyou, as the working decision.** Two charts were compared on the approved geography (seeds 1 and 2, 128 km²).

| | Guyou (in use) | Equal-area cylinder |
| --- | --- | --- |
| Shapes | True everywhere | Stretched more than 2:1 on 26 to 34 % of land |
| Size | 95 to 96 % of land lies between 0.68 and 1.25 times true | True everywhere |
| Poles | Ordinary ground | A line that must be cut and patched |
| Flat Unity terrain | Yes, no resampling | Yes, except near the poles |
| Weak points | Four fold points, kept in open sea; at most 0.1 % of land is stretched more than twice | Both poles, which are land or ice |

Scale error shows only as a slightly longer or shorter walk. Stretching would show in every hill and coastline, which is why Guyou wins for a game on foot. Not settled: measured comparison of finished terrain and play feel near the fold points, which belongs to validation.

**Checks run**
- 4 km² planet, seed 3, in the editor: 38 of 38. Full laps east and over both poles, each pole at walking speed, a ball over the seam and the fold, a placed block found again once. No jump and no drift measured.
- Two of those checks first failed because of assumptions in the trial: it ran along a fold line instead of across it, and it rolled a ball where this planet has sea. The trial was corrected.
- Tile edges match exactly across seams and folds at 4 and 128 km².
- A 16 km² world saved, left and reopened with its felled tree, block and player place. A copy with a false land checksum was refused and the file left alone.
- Floating balls rest at the drawn surface; drawn and sampled waves agree.

**Not checked:** anything with more than one player since these changes, frame times over long walks, sizes other than those named, builds outside the editor.

**Known limits of the prototype**
- Water is one plain colour: no darkening with depth, no underwater view. The shelf edge shows as a hard line.
- Distant ground is drawn at 16 m and 3 m low, so low islands shrink when far away.
- Frozen rivers and sea ice are on the maps but not on the ground.
- Trees, the player's body and things are stand-ins. No survival, combat or animals.

## 10. Light validation pass, 2026-12-17

Not the full pass in section 5 of the integration plan.

| Area | Result |
| --- | --- |
| Determinism | 12 planets (4, 16, 64, 128 km², three seeds each) came out the same twice, on two threads of one computer |
| Map against ground | At most 3 of 4,000 sampled places differ on land or sea. Map positions convert back exactly |
| Older worlds | Seeds 1 to 3 of both bounded Procedural and Looping Planet give the land they always did |
| Existing check menus | Generator 58, planet surface 34, planet ground 17, bounded worlds 13: no failures |
| Five programs, 4 km², 100 ms delay, 5 % of messages lost | No failures |
| Five programs, 16 km² | All pass except five checks in the last stage, see below |
| Frame time, 128 km², 1280 x 720, integrated graphics | 99 % of frames within 2.1 ms standing, 2.8 ms sprinting, 4.2 ms at 51 m/s |

**The last stage at 16 km².** Two players run 900 m over the seam at 51 m/s and come back. They ended about 70 m to the side of the others, where the trial allows 45 m. All five programs agreed on where everyone was, nobody jumped or was seen twice, and the blocks and felled trees matched. The likely cause is loose steering in the trial at that speed; this was not proven.

**The trial was corrected first.** In the first run the runners stopped partway on both planets. The trial chose its route by dryness more than slope, and so sent them at undersea walls of 46 to 48°, above what a player can climb. It now rules out steep routes first.

**Found**
- A 128 km² planet takes about 5.3 s to make in the editor, not the 2.2 s given in section 8.
- About 0.4 to 5 % of land is steeper than 45°, depending on the seed, and cannot be walked up.
- One frame of 2.7 s was seen while standing still at the start of the frame-time run. Not explained.

**Not covered:** two different computers, real network or Steam play, full laps above 4 km², memory over long play, and old save files opened in the game.
