# Cooking spits and dynamic wood splitting: handoff for implementation

These are art and data notes only. Nothing in this pass changes gameplay code.

## 1. Cooking spit dimensions (2026-12-01)

The spits are built from catalog parts in `Assets/Primal/Editor/PrimalBuildingCatalog.cs`. Their definitions are `Assets/Primal/Resources/Building/cooking_spit_<tier>.asset`. Only `cooking_spit_2` was rebuilt, with `PrimalBuildingCatalog.Rebuild("cooking_spit_2")`.

All values are in the piece's local space, in metres. The shaft runs along local X.

| | Tier 1 (unchanged) | Tier 2 (new) | Tier 2 (old) |
|---|---|---|---|
| Support centres, x | ±0.58 | **±1.27** | ±1.35 |
| Support size (w × h × d) | 0.09 × 0.71 × 0.09 | 0.14 × 0.97 × 0.14 | same |
| Shaft centre | (0, 0.71, 0) | (0, 0.97, 0) | same |
| Shaft length × section | 1.46 × 0.059 | **2.84** × 0.091 | 3.00 × 0.091 |
| Rotation pivot (`SpitPivot`) | (0, 0.71, 0), about local +X | (0, 0.97, 0), about local +X | same |
| **Usable span (`SpitLimits`)** | −0.535 … +0.535 = 1.07 | **−1.20 … +1.20 = 2.40** | −1.28 … +1.28 = 2.56 |

- The supports, the rotating shaft (the last component, `SpitComponent`) and the pivot are still separate parts. The pivot is still on the shaft axis, and only the support offset changed.
- **Tier 1 model:** `Assets/Primal/Resources/Camp/cooking_spit_1_PS1.fbx`, picked up automatically by the catalog's `Def()`. It is the hand-built `campfire_c1` split in two, and `campfire_c1` itself is untouched. `cooking_spit_1_c0` holds both forked posts with their lashing and stays still. `cooking_spit_1_c1` holds the pole, its point, the crank and the collar, and spins on `SpitRotor`. The whole model was raised 1.95 cm so the pole axis sits exactly on the pivot (y 0.71). The source objects are in `Camp_PS1.blend`, collection `Camp`, at layout spot (−5.5, 7). Re-export with the `building_lib.export` convention (moved to the origin, half a turn about Z).
- **Tier 2** has no model yet and still draws the catalog placeholder parts.
- Wolf fit: the whole unskinned wolf's `FoodLook.SpitBounds` is 2.246 L × 0.749 H × 0.533 W. Skinned, it is 2.191 L. With `SpitClearance` (0.01) it needs 2.256 of the 2.40 span, which leaves **0.144 m** spare. A whole wolf still does not fit on Tier 1, and a rabbit (0.673) still does.
- Height and pivot are unchanged, so the wolf's swing clearance over the fire is the same as before.
- **Save migration:** a spit saved before this change can hold food whose `spitStart + spitWidth` reaches past +1.20, up to the old 1.28. Such food would now overlap the support. Clamp or re-pack it on load if that matters.

## 2. Wood textures for dynamic cuts and splits

Nothing was added as a mesh. There are no half-log or quarter-log models: split the original log geometry at runtime. One texture change was made:

- **End grain tile (`END`) repainted at its centre.** Only the pixels within a 12-texel radius of the tile centre changed. The palette, the outer rim and the check crack are kept from the original. Before, a cap at log size (radius 4–5 texels) read as a pale smear with a dark blob. Now it shows the pith, a slightly darker heartwood out to about 2.7 texels, then pale sapwood with a ring every 2.6 texels. Thin stakes still show mostly heartwood, as the set intends.
  - The tile changed in `Modeling/Camp/camp_tex.png` and `items_tex.png`, and in their Unity copies under `Assets/Primal/Resources/Camp/` and `Items/`. 436 pixels changed in each atlas, all inside the END tile.
  - Backups are in `Modeling/Backups/pre_endgrain_2026-12-01/`. `building_tex.png` does not contain this tile and was not touched.

### Tiles to use on cut and split pieces

These are the same three tiles `Wood_PS1` already uses: bark outside, split grain inside, end grain on the cross-sections. The density is **40 texels/m** on every face. Do not scale a tile to fill a face, and keep every face inside one tile: no wrapping, and the texture is point-filtered.

| Surface | Tile | Items atlas (128 × 256), UV rect | Camp atlas (128 × 128), UV rect | Grain |
|---|---|---|---|---|
| Bark (existing faces) | BARK | u 0–0.25, v 0.5–1.0 | u 0–0.25, v 0–1.0 | — |
| Split face (along the grain) | POLE | **u 0.25–0.5, v 0.5–1.0** (0.8 m across × 3.2 m along) | u 0.25–0.5, v 0–1.0 | runs along **v** |
| Cross-cut (across the grain) | END | **u 0.5–0.75, v 0.75–0.875**, centre (0.625, 0.8125) | u 0.5–0.75, v 0.5–0.75, centre (0.625, 0.625) | rings centred on the pith |

UV per metre: in the items atlas, du = 0.3125 and dv = 0.15625. In the camp atlas, both are 0.3125. `Log_PS1` and `Wood_PS1` use the items atlas. The campfire logs use the camp atlas.

### Rules that keep pieces of one log consistent

1. **Clip existing faces and keep their UVs.** When a split plane cuts a bark face or an original end cap, interpolate the UVs linearly along the cut edge and never regenerate them. The bark and the original caps then stay continuous across every piece.
2. **Centre new cross-cut caps on the original log's axis, not the piece's centroid.** The axis is the line through the centroids of the two original cap rings. In `Log_PS1` mesh space that is along X through (y ≈ 0, z ≈ 0.107). The most exact method is to take the 2D affine map from an existing cap face (it has three or more vertices with known UVs) and apply it to the new cap's vertices projected along the axis. The pith and rings then line up on every round, half, quarter and eighth, and on the original caps. A quarter's cap correctly shows the pith at its inner corner. Centring on the piece would put a pith in the middle of every wedge, and that looks wrong.
3. **Split faces get POLE at true size.** v runs along the log axis (metres × 40 texels) and u runs across the face. Choose the start offset so the whole face fits inside the tile; any offset inside the tile is fine. Use the same along-axis v origin on both faces of one split if you want the grain to match across the crack. This is optional.
4. A lengthwise split makes a new face along the grain, so use POLE. A cut across the axis makes a new face across the grain, so use END. If a cut is oblique, pick by the angle between the face normal and the log axis: END above 45°, POLE below.
5. Flat shading, and the same material (`items_mat` / `camp_mat`) as the source log, so there is no extra draw call or texture.
