# Approved PS1 mushrooms — 2026-12-14

Open `Vegetation/Mushrooms/Mushrooms_PS1.blend`, scene `Mushrooms`. Its sibling `tex/` contains the approved PNG masters. Keep these together. The original `Vegetation/mushroom_lib.py` provides the FBX export helper, but its paint functions produce the superseded art. Do not run paint_all() over the approved files.

## Asset manifest

Unity folder: `Assets/Primal/Resources/Vegetation/Mushrooms/`. Each of the first 29 rows also has a transparent 128×128 Workbench icon in `Modeling/Icons/<stem>.png`, where stem excludes `_PS1.fbx`. Icons are source assets only. Historical identifiers such as Puffball, Claw and CrystalCrown remain stable for references. Their meshes use the approved cap-and-stem designs.

| FBX | Separate meshes | Triangles | Default albedo stem |
|---|---:|---:|---|
| Edible_Button_PS1.fbx | 1 | 177 | mush_brown_plain |
| Edible_Bun_PS1.fbx | 1 | 226 | mush_brown_cracked |
| Edible_FieldCap_PS1.fbx | 1 | 193 | mush_white_plain |
| Edible_Puffball_PS1.fbx | 1 | 244 | mush_white_speckled |
| Edible_Twin_PS1.fbx | 2 | 354 | mush_orange_plain |
| Medicinal_Bracket_PS1.fbx | 1 | 512 | mush_brown_ringed |
| Medicinal_Fan_PS1.fbx | 1 | 356 | mush_orange_ringed |
| Medicinal_Rosette_PS1.fbx | 1 | 384 | mush_green_striped |
| Medicinal_Coral_PS1.fbx | 1 | 328 | mush_white_plain |
| Medicinal_Goblet_PS1.fbx | 1 | 328 | mush_red_ringed |
| Mild_Bell_PS1.fbx | 1 | 157 | mush_purple_plain |
| Mild_WitchHat_PS1.fbx | 1 | 170 | mush_black_striped |
| Mild_Nodding_PS1.fbx | 1 | 167 | mush_blue_speckled |
| Mild_Needle_PS1.fbx | 1 | 144 | mush_green_ringed |
| Mild_Triplet_PS1.fbx | 3 | 432 | mush_white_plain |
| Deadly_SpikedCrown_PS1.fbx | 1 | 592 | mush_red_speckled |
| Deadly_Shattered_PS1.fbx | 1 | 412 | mush_black_cracked |
| Deadly_Claw_PS1.fbx | 1 | 412 | mush_purple_striped |
| Deadly_Thornstalk_PS1.fbx | 1 | 532 | mush_green_cracked |
| Psycho_Corkscrew_PS1.fbx | 1 | 408 | mush_blue_spiral |
| Psycho_Floppy_PS1.fbx | 1 | 353 | mush_purple_ringed |
| Psycho_Melting_PS1.fbx | 1 | 370 | mush_orange_striped |
| Psycho_OnionDome_PS1.fbx | 1 | 388 | mush_green_spiral |
| Psycho_Loopy_PS1.fbx | 3 | 498 | mush_red_spiral |
| Anomalous_Chandelier_PS1.fbx | 1 | 596 | mush_blue_glowing |
| Anomalous_CrystalCrown_PS1.fbx | 1 | 670 | mush_purple_cracked |
| Anomalous_Lantern_PS1.fbx | 1 | 458 | mush_orange_plain |
| Anomalous_HaloPagoda_PS1.fbx | 1 | 674 | mush_white_ringed |
| Anomalous_Anemone_PS1.fbx | 1 | 764 | mush_green_speckled |
| Cluster_Edible_PS1.fbx | 6 | 1062 | mush_brown_plain |
| Cluster_Medicinal_PS1.fbx | 4 | 1424 | mush_orange_ringed |
| Cluster_MildlyDangerous_PS1.fbx | 6 | 942 | mush_purple_plain |
| Cluster_HighlyDangerous_PS1.fbx | 4 | 2368 | mush_red_speckled |
| Cluster_Psychoactive_PS1.fbx | 5 | 2040 | mush_blue_spiral |
| Cluster_Anomalous_PS1.fbx | 4 | 2384 | mush_blue_glowing |

## Geometry and placement

Blender uses meters and Z up. Keep the authored scale, local foot pivots and parent-relative offsets. Export each named root at zero with its children using the existing mushroom FBX helper. Keep Unity hierarchy and transforms intact. Twin, Triplet and Loopy have separate children under their original root IDs. Branched caps on a single stalk belong to one mushroom.

Each cluster has one empty parent. Edible uses Button, Medicinal uses Fan, MildlyDangerous uses Bell, HighlyDangerous uses SpikedCrown, Psychoactive uses Corkscrew and Anomalous uses Chandelier. Preserve each child's scale and rotation. Apply one shared color and pattern per cluster. Keep children separate for future individual pickup.

## Modular texture contract

The Unity `Textures/` subfolder contains 56 `mush_<color>_<pattern>.png` albedos and seven `mush_emit_<pattern>.png` masks. The local mushroom_texture_sheet.png uses columns red, blue, purple, green, orange, black, white, brown and rows plain, speckled, ringed, striped, spiral, cracked, glowing.

All textures are 64×64 with four 32×32 tiles. UV0 uses a bottom-left origin.

| Tile | U | V | Mapping |
|---|---|---|---|
| Cap | 0–0.5 | 0.5–1 | Radial from crown to rim |
| Gills | 0.5–1 | 0.5–1 | Radial from stem to rim |
| Stem | 0–0.5 | 0–0.5 | Circumference and base-to-tip height |
| Accent | 0.5–1 | 0–0.5 | Selective luminous growths and undersides |

Use Point filtering, no mipmaps and uncompressed import. Albedo uses sRGB and masks use linear data. Assign one material per mesh. Bind both textures on the same UVs without offsets. Use the project PS1 lit shader with emission enabled. Match Blender by multiplying linear albedo by the mask red channel and strength 1.2. Preserve intermediate mask levels. The glowing pattern adds luminous cap and stem marks. Swap the mask whenever the pattern changes.

## Integration and checks

Load models with Resources paths such as `Vegetation/Mushrooms/Edible_Bun_PS1` and textures under `Vegetation/Mushrooms/Textures/`, omitting extensions. Material binding, icon registration, spawning and harvesting remain gameplay integration tasks. No gameplay code was changed.

Unity Editor loaded all 35 FBXs and 63 PNGs. All 63 mesh instances matched the expected per-file counts and triangle totals, with UV0, normals, renderers and nondegenerate triangles. The 29 icons passed transparent-border and nonempty-alpha checks.

## Medicinal herbs
These are built like the pass-2 wildflowers: crossed alpha-cut pixel cards, V-folded 3D leaf planes and top-down head quads, at about 1 cm texels, on their own 128 px `herbs_tex.png`. The material is alpha-cut with Cull Off, like the vegetation atlas.
- `Herb_Yarrow` (0.42 m): feathery stems, flat white umbels.
- `Herb_Plantain` (0.25 m): flat ribbed rosette with seed spikes.
- `Herb_Comfrey` (0.5 m): big hairy leaves with nodding lilac bells.
- `Harvest_*`: hand bundles lying along +Y on z = 0, like other items (tied yarrow stems, a stack of plantain leaves, comfrey leaves with a flower sprig).

## Medical items (Resources/Items, items_tex atlas, Items FBX convention: `<name>_origin` empty, no baked axis)
- **Waterskin** (new, 18 × 25 × 9 cm): a flattened leather bag with a stitched cord seam, neck, cord tie, wooden stopper and carry loop.
- **WoolBandage**: the roll is now hand-sized (about 8 cm across, 11 cm long). The floating tail was removed and the free end now lies flat on the ground.
- **Splint, HerbPoultice, FungusSalve**: geometry unchanged.
- All five now rest on z = 0, like Bandage/Cord/Stick. The old FBXs are backed up in `Modeling/Backups/Medical_2026-12-14`.

## Not done (out of scope: needs code)
- `ItemModels.Modelled()` does not list WoolBandage, Splint, HerbPoultice, FungusSalve or Waterskin. The game still uses the procedural blob or nothing for them, and its runtime icons come from that. Adding them there (and loading `Items/<Id>_PS1`) switches the game to these models.
- The new mushrooms and herbs are not in WorldScatter, and `ItemId.Mushroom` still uses `GrasslandFeatures.Mushrooms`.
- In Unity, a mushroom material needs albedo + emission mask from `Textures/` (Primal PS1 Lit with emission, or a variant shader).
