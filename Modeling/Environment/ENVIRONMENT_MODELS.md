# Environment models

73 PS1-style models to replace the code-generated trees, stumps, notable oaks, cacti and rocks. **Nothing in the game uses them yet**: world generation, the map and gameplay code are unchanged. `preview.png` shows the set.

| Where | What |
| --- | --- |
| `Environment_PS1.blend` | every model, one collection per group |
| `environment_lib.py`, `environment_textures.py`, `roots.py`, `trees.py`, `stumps_notable.py`, `cacti_rocks.py` | the authoring scripts, run in the live Blender in that order |
| `environment_manifest.json` | the numbers Unity needs; written by `export()` |
| `Assets/Primal/Resources/Vegetation/Environment/` | FBX, textures, materials, `Prefabs/` |
| `PRIMAL / World / Build Environment Model Prefabs` | rebuilds the prefabs after an export; existing materials are kept |

Rebuilding a model from its script replaces it, including anything changed by hand in the .blend. To keep a hand edit, only run `export('Name')`.

## Species, biomes and scatter kinds

| Models | Kind today | Suits | Triangles |
| --- | --- | --- | --- |
| Spruce A–C | Pine | Taiga, Snow, Mountain, Woodland | 698–906 |
| ScotsPine A–C | Pine | Woodland, Grassland, Limestone, Cliff | 631–755 |
| MountainPine A–B | Pine | Alpine, Cliff, Tundra | 685–709 |
| Oak A–C | Broadleaf | Grassland, Woodland, Limestone | 744–847 |
| Birch A–C | Broadleaf | Woodland, Grassland | 524–608 |
| Willow A–B | Broadleaf | Swamp, riverbanks | 857–942 |
| Palm A–B | Broadleaf | Sand | 458–482 |
| Cypress A–B | Tall | Swamp | 769–897 |
| Emergent A–C | Tall | Rainforest | 999–1047 |
| Acacia A–C | Acacia | Savanna, Dry Soil | 521–695 |
| Baobab A–B | Acacia | Savanna (rare) | 994–1103 |
| DeadTree A–C | Dead | Desert, Badlands, Savanna, Swamp, Sand | 564–592 |
| CharredTree A–B | Dead | Volcanic, Ash | 515–612 |
| Stump E low oak, F tall pine cut from both sides, G spruce hacked round, H thin birch | Stump | wooded biomes: the everyday ones, use these most | 111–214 |
| Stump A felled with a hinge, K weathered | Stump | wooded biomes, common | 212–237 |
| Stump I and J wind-broken, B storm-snapped | Stump | wooded biomes, occasional | 179–227 |
| Stump C hollow and mossy, D veteran | Stump | wooded biomes, rare | 251–265 |
| Stump_Portable: .42 m across, .44 m high, level top and bottom, origin under its middle | Seat, not scatter | placeable seating; convex collider | 140 |
| OldOak, TwinOak_Tall, TwinOak_Scarred, MootOak, BrookOak | landmark | the five trees in `PrimalNotableTrees` | 3926–4906 |
| Saguaro A–D, BarrelCactus A–B, PricklyPear A–B, OrganPipe A | Cactus | Desert, Badlands | 72–586 |
| Boulder A–E, Boulder_Large A–C (granite) | Rock | temperate, Mountain | 75–240 |
| Sandstone A–B / Limestone A–B / Basalt A–B | Rock | Desert, Badlands / Limestone / Volcanic, Ash | 92–150 |

## Contracts the models keep

- 64 texels per metre. Vertex colour is tint (linear) with wind sway in alpha. Shader `Primal/PS1 Lit`.
- **Trees:** children `Tree Bark`, `Pine Foliage` / `Leaves` / `Foliage`, `Stump Roots`. The trunk follows its `TrunkShape` (linear taper, a ring every .1 m through the notch band) and its vertices come first in `Tree Bark`. The prefab builder refuses a mesh that breaks this. Keep weld and mesh optimisation off on the importer.
- **Notable oaks:** radii, height, crown start and lean are those in `PrimalNotableTrees`. The prefab leans toward -x, as does the favoured side of its crown; turn it about the world's up axis to aim it.
- **Notable oak bases:** up to 1.4 m above ground the trunk is exactly the six-sided `TrunkShape`, because that is what the game rebuilds as the stump; it rounds out to twelve sides above. Their `Stump Roots` is one closed collar that ends .9 m up the trunk, below a normal cut (1.1–1.3 m).
- **Roots of stumps and notable oaks** (`roots.py`) are welded to the wall they grow from and listed as data, one entry per root. `open_edges(name, part)` must return `[]` for a stump.
- **Stumps and cacti:** a capsule on the root. **Rocks:** mesh, renderer and MeshCollider on the root, one material.
- Roots have no underside and stop just below ground (about .12 m on ordinary trees and stumps, .36 m on notable oaks). On steep slopes, seat trees on the lowest ground under the trunk.

## Checked in Unity

- All 38 trunks match their `TrunkShape`. The game's `TimberYard.Branches` separates every crown correctly.
- `ResourceField.Carve` notches Oak_A, Birch_A and Spruce_A correctly.
- Each notable oak, cut at 1.1 m with the game's `TrunkShape` code, leaves a stump within .003 mm of its standing trunk, seated in its roots from four chopping directions.
- `StoneDamage` takes ten blows on all 14 rocks.
- Not tested: a full felling, stump breaking, rock shattering, or frame rate with the models scattered in play.

## For whoever wires them in

- The scatter picks a variant by kind, not biome. Putting every Pine variant in the Pine slot would mix spruce and mountain pine everywhere; the table above needs a per-biome choice.
- Adding variants to a slot changes which one each existing scattered tree draws.
- Trees cost roughly 1.4 to 2.5 times the triangles of the generated ones (pine 504, broadleaf 368, tall 424). Profile a dense forest. Distant chunks still use generated shapes.
- Felled logs and crown branches use the shared `env.BarkMaterial`, so a birch log turns brown.
- `WorldScatter.BuildPrototypes` sets `_CameraOccluder` on any tree material other than `env.BarkMaterial`, so species bark would fade near the camera.
- Breaking effort follows trunk radius. Baobabs (.95–1.2 m) and Stump_D (.60 m) will take longer and yield more than anything in those slots now.
- The game lets a notable oak be cut as low as ground level. Below about 1.05 m the top of the root collar shows above the cut.
- Ordinary trees still use the older separate root ridges (`root()` in `environment_lib.py`).
- The Boulder_Large models are already full size; scatter them near scale 1, not at the small boulders' scales.
