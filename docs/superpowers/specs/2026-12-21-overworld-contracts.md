# Overworld contracts

Shared interfaces of the planetary generation overhaul. The controller owns this file; ask before relying on anything it does not say.

## Versions

- An overworld planet is `WorldSettings.Overworld`: a Procedural planet (`generator` 2) with `environmentRevision` 2 or more.
- Every older world must stay byte-identical: the preset map, bounded squares, the looping prototype, and planets of revision 0 and 1. `Tools/WorldLab` `baseline` proves it. Never edit what an older world runs (`LandStage`, `PlanetLand`, `WaterStage`, `ClimateStage`, `BiomeRules`, `Biomes.All`, `PlanetHabitats` for revision 1); branch on `Settings.Overworld` instead.
- `WorldSettings.NewestRevision` is 2: new Procedural planets are overworlds. Saved worlds keep their own revision.

## Determinism

- Integer hashes and plain double arithmetic only (`GenNoise`). No Unity noise, `System.Random`, or `Math.Sin/Cos/Exp/Pow/Log` in anything stored in the plan or in ground heights. `Math.Sqrt`, `Abs`, `Min`, `Max`, `Floor` are fine.
- Results may not depend on thread order: a parallel row writes only its own cells.
- Noise is solid and read at `dirX/dirY/dirZ * Globe` (metres on the globe), so nothing shows at folds or poles. Neighbours come from `p.Step`, never from index arithmetic.
- Seed streams, `GenNoise.Stream(p.Seed, k)`: continents and climate 1000–1099, terrain 1100–1199, hydrology 1200–1299, polar 1300–1399, ecology 1400–1499, visualization 1500–1599, biomes 1600 + 20 × biome number. Numbers below 1000 belong to older code. Append only.

## Order and fields

One cell is 16 m. `OverworldStages.Run` is the order; a stage writes only its own fields.

| Stage | Writes | Meaning |
| --- | --- | --- |
| `ContinentStage` | `lift`, `shore` | `lift` < 0 is sea. On land it grows from 0 at the coast to about 30 and more in a continent's heart. `shore` is the distance to the coast (`p.ShoreMetres`). |
| `TerrainStage` | `height`, `rock`, `landform` | Land ≥ 0, sea < 0 (at least −0.5 m), never deeper than 115 m. |
| `ClimateFieldStage.Run` | `temperature`, `rain` | 0..255. Temperature/255 is the 0..1 scale of `BiomeRules`: under about .11 permanent snow, .2 tundra, .38 boreal, .55 mild, .75 hot. |
| `PolarStage.Shape` | `height` | Ice sheets standing on land. Keeps the sea a sea. |
| `HydrologyStage` | `down`, `flow`, `water`, `river`, `wetness`, `height` | `river` is width in metres, `water` its surface. May carve, never drown land outside lakes. `wetness` 0..255: 255 waterlogged, 0 dry ridge. May change `landform` to Valley, Ravine, Floodplain, Delta or Basin. |
| `ClimateFieldStage.Dampen` | `moisture` | Rain plus wetness, 0..255. |
| `GeologyStage` | `rock` | Climate decides which beds last: sandstone (red) only where warm and dry, limestone not in the cold, else slate (grey). Heights do not change. `EcologyStage` gives badlands sandstone back at their borders. |
| `PolarStage.Cover` | `cover`, `ice` | `Surface` per cell. `ice` 0..255 is sea ice firmness, as `PlanetGround.Frozen` reads it. |
| `EcologyStage.Run` | `region`, `coast`, `start` | `region` is an index into `Biomes.All`, 255 at sea. Snow only where `cover` is a frozen surface. |
| `MarineStage` | `marine` | |
| `EcologyStage.Grow` | `canopy` | 0 open to 255 closed forest, at 16 m. |

Enums are in `WorldGen/Overworld/PlanFields.cs`. Append only.

## The ground at one metre

`PlanetGround` is one class in four files, so that each has one owner:

- `PlanetGround.cs`: heights, river channels, tiles (hydrology)
- `PlanetGroundDetail.cs`: relief finer than 16 m (terrain)
- `PlanetGroundCover.cs`: biome underfoot and texture weights (ecology)
- `PlanetGroundIce.cs`: frozen water and frozen surfaces (polar)

Everything there depends on the canonical place alone. Neighbouring tiles must agree bit for bit on shared edges. The map, the globe, the far ground and the walked ground all read these functions; none may have its own idea of what a place looks like.

## Budgets

Measured in the lab on the controller's machine: a 16 km² plan under 2 s, a 128 km² plan under 9 s, a ground tile under 60 ms on one thread, no more than 1.5 times the time of the stage it replaces unless agreed.

## Phase 1 ownership

A file has one owner. Anything not listed belongs to the controller. New files go beside the stage they serve.

| Workstream | Files |
| --- | --- |
| Continents and climate | `WorldGen/Overworld/Continent*.cs`, `Climate*.cs` |
| Polar | `WorldGen/Overworld/Polar*.cs`, `Planet/PlanetGroundIce.cs`, `Planet/PlanetRegion.cs` |
| Terrain and geology | `WorldGen/Overworld/Terrain*.cs`, `Planet/PlanetGroundDetail.cs`, `Planet/Outcrop*.cs` (new) |
| Hydrology | `WorldGen/Overworld/Hydro*.cs`, `Planet/PlanetGround.cs`, `Planet/PlanetSea.cs`, `Environment/WaterMap.cs` |
| Ecology | `WorldGen/Overworld/Ecology*.cs`, `Biome*.cs` (new, same folder), `Planet/PlanetGroundCover.cs`, `Planet/PlanetHabitats.cs`, `Planet/PlanetEcology*.cs` (new), `Gameplay/WorldScatter*.cs`, `Environment/EnvironmentModels.cs`, `Assets/Primal/Shaders/PS1Terrain.shader`, `TerrainSurface.cginc`, `PixelGrass.shader` |
| Visualization | `WorldGen/PlanetMap.cs`, `PlanPainter.cs`, `WorldGen/Overworld/Palette*.cs` (new), `Planet/PlanetGlobe.cs`, `Planet/OrbitalView.cs`, `Gameplay/MapPanelPlanet.cs`, `Menu/WorldPreview.cs`, `Menu/SolarOrbits.cs`, `Menu/SolarMenuPage.cs`, `Menu/Pages/NewGamePage.cs`, `Menu/SoulStage*.cs`, `Assets/Resources/*.shader`, `Shaders/Orbital*.shader` |

Lab checks: each workstream adds `Tools/WorldLab/Checks<Name>.cs`.

## Shared rules of the refinement pass (2026-12-22)

- **Rock follows climate** (`GeologyStage`). Never paint `Biomes.Badlands` or place `Sandstone` models by hand outside badlands, desert and savanna; use `Skin.Bedrock` and `Plant("Bedrock")`.
- **Soil covers rock.** `Spot.stone` is cut by up to four fifths on damp, mild ground under 15 to 29 degrees, before any profile sees it.
- **Short turf** (`PlanetTurf`, `PlanetRegionTurf`) is drawn wherever a paint carries it, by `TurfCover`: it goes by the paint and never by the biome. A profile gets bare ground by laying a bare paint, and grass by laying a grassy one. The profile's `grass*` numbers are only the tall tufts standing in the turf.
- **Dunes** (`PlanetGroundDetail`) run across the wind, the globe's axis, in two ridge sets 58 m and 36 m apart that fork and join, up to 8.5 m high, on gentle dry `Biomes.Desert` cells. Sand partly levels the ground under a field.
- **Fine relief lives in one table**, `PlanetGroundDetail.Grain`: beds, gullies, badlands benches, lava ridges, dunes, snow drifts, crevasses and the sea floor. Add a field there; do not add noise elsewhere.
- **Open country is smooth** (`TerrainErosion`, soil creep), so slope alone no longer keeps plants apart. Use `Spot.broad` or `patch` as well.
- **Things on slopes are bedded in `WorldScatterOverworld`** (rocks, cypresses, root stumps), never by a biome profile.
- **Under ice the swimmer takes no stair step** (`PlayerSwimming`): a 0.3 m step on a steep bed lifted it through the sheet.
