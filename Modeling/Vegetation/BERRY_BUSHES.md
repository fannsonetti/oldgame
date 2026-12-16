# Berry bushes: implementation notes

Approved 2026-12-14. Models and textures only; no gameplay code, prefabs or materials exist yet.
Source: `BerryBushes_PS1.blend`, scene "Berry Bushes". Exports are in `Assets/Primal/Resources/`.

## Files
| Asset | Path | Texture |
| --- | --- | --- |
| Bush + clusters | `Vegetation/Bush{Red,Blue,Black,White}_PS1.fbx` | `Vegetation/berry_foliage_tex.png`, `Vegetation/berry_cluster_tex.png` |
| Harvested sprig | `Items/Berries{Red,Blue,Black,White}_PS1.fbx` | `Items/berry_items_tex.png` |
| Icon previews | `Modeling/Vegetation/icon_berries_*.png` | the game renders its own HUD icons from models |

## Materials
- Alpha cutout 0.5, two-sided, untinted (white), point filtered, like the current bush cards.
- The root mesh uses the foliage texture; every `Berry*_C##` child uses the cluster texture. One shared material each.
- Keep the imported normals (dome normals); do not recalculate.

## Stages
The cluster texture is 256 x 64: rows from the bottom are red, blue, black, white; 16 px tiles, three cluster shapes per stage.
Meshes are exported ripe. Add a U offset to the cluster material (or UVs):

| Stage | U offset |
| --- | --- |
| Flowering | -0.75 |
| Small green | -0.5625 |
| Unripe | -0.375 |
| Partly ripe | -0.1875 |
| Ripe | 0 |

Bare bush: hide all clusters.

## Harvesting
Clusters are children named `Berry{Colour}_C00`...; counts red 84, blue 64, black 68, white 44.
Hide in ascending number order; what remains stays spread round the bush. Each yield unit should hide several clusters.
With many bushes on screen, combine clusters into a few groups (cluster `i % groups`) to cut renderer count.

## Filler and dead bushes (approved 2026-12-14)
Source: `FillerBushes_PS1.blend`, scene "Filler Bushes". Exports: `Vegetation/Bush{Mound,Tall,Wispy,Dead}_PS1.fbx`, one shared `Vegetation/filler_bush_tex.png`.
Same materials as the bush root above (alpha cutout 0.5, two-sided, untinted, point, imported dome normals). No clusters, stages or harvested models.

| Bush | Height | Width | Triangles | Intended setting |
| --- | --- | --- | --- | --- |
| Mound | 0.8 m | 1.7 m | 20 | grassland |
| Tall | 1.7 m | 1.2 m | 14 | forest edge |
| Wispy | 1.2 m | 1.8 m | 16 | grassland, drier ground |
| Dead | 1.1 m | 1.5 m | 12 | desert, arid; reads as a stick source |
