# Age I farming assets (2026-12-15)

Models, textures and icons only. Nothing is wired into gameplay: no ItemIds, recipes, scatter, materials or terrain layers.
Source: `Farming_PS1.blend` (collections Crops, Items, Tools, Field preview). Helpers: `farming_lib.py`.

## Files (under `Assets/`)
| What | Path |
| --- | --- |
| Crops | `Primal/Resources/Vegetation/Crops/<Crop>_<Stage>_PS1.fbx` |
| Stages | `Seedling, Young, Mid, Grown, Withered, Wild` for Wheat, Carrot, Potato, Onion; plus `Flowering` for Carrot and Onion |
| Items | `Primal/Resources/Items/{Wheat,WheatSeeds,Carrot,CarrotSeeds,Potato,PoisonousPotato,Onion,OnionSeeds,WateringVessel}_PS1.fbx` |
| Hand tools | `Resources/Weapons/{StoneHoe,StoneSickle}_PS1.fbx` |
| Crop and item texture | `Primal/Resources/Vegetation/Crops/crops_tex.png` (256 px, shared by all crops, produce and seeds) |
| Tool texture | `Resources/Weapons/weapons_tex.png` (existing, shared; also used by WateringVessel) |
| Soil | `Primal/Resources/Vegetation/Crops/soil_cultivated_{dry,moist}.png` (64 px) |
| Icons | `Primal/Resources/ItemIcons/<Name>.png`, masters in `Modeling/Icons` (128 px, transparent) |

## Use
- Crop material: PS1 Lit, `crops_tex`, cutoff .5, Cull Off, untinted. Keep the imported normals (foliage normals lean up). Vertex alpha is wind weight: 0 at the soil, 1 at the top.
- Crop pivots are at soil level. Roots, bulbs and tubers are modelled below it; carrot and onion shoulders show above it.
- Flowering models carry open flowers and ripe seed heads together, so one model covers flowering and seed.
- Soil tiles every 1.5 m (2.3 cm texels, like the ground detail). Furrows run along V, 37.5 cm apart, with a ridge at U = 0. Dry and moist share every clod, so they can be swapped or blended in place.
- The terrain shader uses flat colours per layer, so soil needs its own plot mesh or a shader change.
- Spacing tested: wheat 37.5 x 30 cm, carrot 37.5 x 33, onion 37.5 x 26, potato 65 x 55, with random turn and +-10 % scale.
- Hoe and sickle: grip at the origin, length +Y, working side +X. The vessel stands on its base, spout to -X, handle grip about 39 cm up.

## Triangles
Wheat 6-30, Carrot 7-366, Potato 74-454, Onion 97-387; items 84-270; hoe 504, sickle 352, vessel 494.
