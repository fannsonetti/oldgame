# Biome profiles

How one biome of an overworld planet is made. One agent works on one file; nothing shared needs to change.

- Your file: `Assets/Primal/Scripts/WorldGen/Overworld/Biomes/<Name>Biome.cs`. It returns a `BiomeProfile`. The coastal agent has `CoastalBiome.cs`, which also holds the shores and the sea floors.
- The types: `BiomeProfile.cs` (`LandCell`, `Spot`, `Skin`, `BiomeProfile`, `ShoreProfile`, `SeabedProfile`) and `BiomePlants.cs` (`Plant`, `PlantModels`). Read their comments; this guide only gives the order of work.
- All numbers here apply to overworld planets only (`Settings.Overworld`). Older planets and the handcrafted map never read a profile.

## From the profile to the world

1. `EcologyStage.Run` asks every biome for its fit on each 16 m cell and gives the cell to the best. Patches under `smallest` cells give way. The result is `plan.region`, which holds a *paint* (an index into `Biomes.All`); a paint belongs to one biome.
2. `EcologyStage.Grow` writes `plan.canopy`: how closed the forest is. Maps, globe, plants and grass all follow it.
3. `PlanetEcology` works out a `Spot` at any metre: slope, climate, canopy, patches, border blend. It paints the ground from the biome's paint, its skins, bedrock on steep ground, the shore and the frozen ground.
4. `PlantPicker` draws what stands in each 64 m chunk from the `plants` table. `WorldScatter` turns that into models and grass.

## Where it lies

| Field | Meaning |
|---|---|
| `paints` | Paints that the biome writes, the usual one first. Two owners for one paint throw at start. |
| `tempMin/Max`, `wetMin/Max` | Climate that suits it, 0..1. Outside, the fit falls by 4 for each 1.0. |
| `lowest`, `highest`, `steepest` | Metres above the sea, degrees. Soft limits. |
| `weight`, `wander` | Base fit (.8 to 1.1), and how much coherent noise moves it. |
| `suits(LandCell)` | Added to the fit: landform, rock, wetness, distance to water. Return -9 to forbid. |
| `paint(LandCell)` | Which of `paints` a cell takes. |
| `smallest` | Smallest patch, in cells. |

These fields move every neighbour as well. Change them in small steps and compare `stats` before and after. Desert, savanna and badlands must stay present on most 16 km² seeds.

## Trees as a mass

| Field | Meaning |
|---|---|
| `closed` | Canopy where forest stands, 0..1. 0 for no trees. |
| `clearing` | Share of the biome that lies open. |
| `grove` | Metres across a grove or clearing. |
| `corridor` | How strongly trees follow fresh water through open land. |
| `tooCold`/`warmEnough`, `tooDry`/`moistEnough`, `lowEnough`/`tooHigh` | Treelines: from none to thriving. |

## Ground

`skins` lie over the biome's paint in order; each takes `share × where(spot)` of what is left. `Skin.Bedrock` means the paint of the rock underfoot. Bedrock on steep ground (`cliffFrom` to `cliffTo` degrees), shores, snow and ice come by themselves: do not paint them. On steep ground the terrain shader draws beds and joints on the rock paints.

Grass: `grassInterior/Edge/Open` in tufts per m² (**.28 is the most that is drawn**; the game draws 1.6 times these numbers), `grassHeight`, `grassTint` (an ordinary sRGB colour; leave it out to follow the ground), `grassWhere(spot)` the share a place keeps.

## Plants

`new Plant(model, interior, edge, open) { ... }`: how many per 100 m² inside forest, at its edge and in the open. The three shares come from the canopy and blend.

| Field | Meaning |
|---|---|
| `model` | `"Oak_01"` for one model, `"Oak"` for the family, `"Oak+Beech"` for several of one kind, `"Bedrock"` for boulders of the rock underfoot. An unknown name throws. |
| `bank` | Density beside fresh water, in place of the three. |
| `shallows` | Density in shallow fresh water and salt marsh. Without it a plant never stands in water. |
| `min`, `max`, `skew` | Size, and how rare the large ones are. |
| `apart` | For broad crowns (oak, beech, pine): never on neighbouring points of a chunk, at most about .45 per 100 m². |
| `span`, `clump` | Patches of `span` metres; 0 is even, 1 is only in patches. The total stays about the same. |
| `steepest` | Degrees. Usual limits: stones 30, trees 38, others 42, sea floor 50. |
| `where(Spot)` | A last factor. Use the patches in `Spot` (`scrub`, `stone`, `soil`, `bloom`, `patch`, `broad`), `bank`, `wetness`, `rock`, `landform`. |

**The density limit.** A chunk has 169 places for large things (trees, stones, stumps, logs, cacti, kelp, coral, sponges) and 338 for small ones: at most **4.1 large and 8.2 small per 100 m²**. A table that asks for more keeps its mixture at that density, so more trees then mean fewer stones. Large things cost the most to draw; judge a closed forest by its crowns, .5 to 1.2 times its ground (`PlantModels.Crown` has the widths), not by its trunks. Oak, beech, birch, spruce and pine are modelled at life size, crowns 8 to 25 m wide: keep them near scale 1 or below.

Densities are for the usual vegetation setting (65 %). The setting does not change stones, sticks, flint and bones. Snow, ice and bare frost rock remove plants, and permafrost removes trees, without help from the table. Round the arrival a starter table adds sticks, flint, stones, bushes, berries and trees.

## Shores and sea floors (coastal agent)

`Shores()` has one row for each `Coast`: ground, how many metres above the sea it reaches, factors on the neighbour biome's trees and low plants, and its own plants. `Seabeds()` has one row for each row of `MarineRules.All`. In both only the `open` column counts. Marine families: Kelp, Seagrass, Seaweed, Coral, Sponge, Anemone (names in `EnvironmentModels.cs`). Kelp takes the variant that fits the depth. Marine things need 1.2 m of water.

## Example: baobabs on dry rises, berries along the water

In `SavannaBiome.cs`:

```csharp
new Plant("Baobab", .01f, .015f, .012f) { min = .85f, max = 1.15f, where = s => 1 - Spot.Ramp(.3f, .5f, s.wetness) },
new Plant("Berry_Red", .03f, .06f, .02f) { bank = .2f, clump = .5f },
new Skin(Biomes.DrySoil, .6f, s => s.soil),   // in skins: worn ground
```

.012 per 100 m² is about one baobab per hectare, thinning to none where the ground is wet.

## Rules

- Edit your own file only. If something shared is missing, write the exact change into your report.
- `suits` and `paint` decide what is stored in the plan: use only + - × ÷, comparisons, `Math.Min/Max/Abs/Sqrt` and `GridTools.Smooth`. No `Math.Sin/Exp/Pow`, no `System.Random`, no Unity noise.
- `where` must be a pure function of the `Spot`. It runs on several threads: no fields, no counters.
- Own noise: `GenNoise.Stream(seed, BiomeProfiles.Stream(biome) + 0..19)`.
- Do not add terrain, water, vegetation or rock placement of your own. Free rocks end at 30 degrees; steeper ground belongs to `OutcropField`.
- Append to `PlantKind`, `BiomeProfiles.All` and the model lists; never reorder them. Reordering a `plants` table changes that biome's plants on every overworld planet, which is fine only until revision 2 is released.
- No new standalone models.
- Animals follow the name of the paint (`plan.region`) in their species assets, not the profile.

## Check

From `Tools/WorldLab`, after `dotnet build -c Release`, run `dotnet bin/Release/net10.0/WorldLab.dll` with:

```
stats seeds=1,2,7,42                      share of land for each paint
find seeds=2 region=2 count=5             cells of a paint
plants seeds=2 cell=31238 span=256 px=3   ground and plants from above, plants per hectare, times
view seeds=2 cell=31238                   what a person sees, without plants
check seeds=1,2,7,42,-912                 must pass
baseline                                  must pass: old worlds unchanged
```

Look at an interior, an edge and a border with a neighbour. The lab shows neither models, grass nor the shader's rock beds: those need Unity.
