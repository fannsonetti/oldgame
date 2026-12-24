# White-tailed deer (stag and doe): implementation notes

**Stage 1 (model), remodelled from red deer to white-tailed deer 2026-12-16, approved the same day with the v6 heads.** **Stage 2 (rig, clips, butchery, FBX) built, approved and put in the game 2026-12-16** (see Unity below). The red deer version is in `Modeling/Backups/deer_red_v1/`.

## Files
- Source: `Modeling/Animals/Deer_PS1.blend` (scene `Deer`). Helpers and shape data: `Modeling/Pipeline/scripts/deer_lib.py`, which reuses
  `horse_lib` / `sheep_lib`. exec it in the live Blender, then call one step at a time: `build_body(sex)`,
  `add_tail_ears(sex)`, `add_pedicles()`, `build_antler(side)`, `tag_cuts(sex)`, `paint_body(sex)`, `damage_maps(sex)`,
  `paint_antlers()`, `check(ob)`. `build_body` starts that animal's mesh again, so run the later steps after it.
- Textures: `deer_stag.png` (256), `deer_doe.png` (256), `deer_antler.png` (32, shared by both antlers).
- Damage index maps: `deer_stag_regions_index.png`, `deer_doe_regions_index.png`.
- Previews: `preview_lineup.png`, `preview_lineup_side.png` (all wildlife), `preview_faces.png`. Earlier views: `Modeling/Backups/wildlife_v5/`.

## Models (about 45 texels/m, closed, 0 non-manifold edges)
| Object | Triangles | Size |
|---|---|---|
| `Stag_Base` | 2020 | .98 m at the withers, 1.78 m long |
| `Doe_Base` | 1964 | .875 of the stag, slimmer neck, finer head; no pedicles |
| `Antler_L`, `Antler_R` | 200 each | .27 m tall; 4 points a side, about .46 m spread |

Vertex order, ring names, `seg` and `region` follow the red deer; the v6 head appends 48 vertices (rings H5b, H7) after the old ones.
Same construction as the horse: 24-vert body / neck / head rings, 8-vert limbs, support rings at elbow, stifle, knee, hock,
fetlock and coronet. Stag and doe share ring names, so one rig / hide recipe can serve both.

## Coat
Painted with the horse's v5 method (`horse_lib.patch` / `tones` / `pick` / `house_light`; see the Horse notes): dark back, warm brown body,
white underside, throat patch, inner legs, rump and tail fringe, pale eye ring, white muzzle band and chin.

**Head refinement (v6, 2026-12-16):** `refine(sex)` (called by `build_body`) sculpts the narrow tapered muzzle from `MUZZLE` with `horse_lib.refine_muzzle`.
The atlas canvas doubled to 256 with the old layout and density kept; the head has its own islands at 90 texels/m. Eyes: `EYE_ART`. Fur clumps: `FUR_MASS`.

## Antlers
- Separate objects parented to the stag; the body is complete without them (two capped pedicles remain).
- Origin at the burr (the cut face), beam up +Z, as held items need. `Antler_R` is a real mirrored mesh (no negative scale).
- `antler_matrix(side)` is the seat on the head. In Stage 2 it becomes a socket bone on Head.
- Per-face int `tine`: 0 beam (with its tip), 1 Brow, 2 G2, 3 G3 (the red deer had 6). Each tine is its own closed shell seated in
  the beam, so a tool can take a single tine or the beam alone.
- UVs are one straight strip per tube, so colour bands run clean round the antler.

## Separation
- Vertex int `seg`: the future deform bone, with the horse's bone names (Tail3 left out). Jaw, Shoulder, UpperArm and
  Thigh get their skin when rigging, as on the horse.
- Face int `cut` (index into `CUT`): HindLeg_L/R, Foreleg_L/R, Neck, Head, Loin, Ribs. Shoulder and haunch go with the limbs.
- `injury_region` colour and the index maps come from `cut`: Head 40, Torso 80, ForelegL 120, ForelegR 160, HindLegL 200,
  HindLegR 240. Neck counts as Torso, as on the horse.

## Stage 2: rig, clips, butchery (2026-12-16)
Rebuild everything headless (writes the FBXs and saves `Deer_PS1.blend`):
`blender -b Modeling/Animals/Deer_PS1.blend --python Modeling/Pipeline/scripts/deer_anims.py -- --rig --export --butcher --save`
It runs private copies of `horse_lib` / `horse_anims` with the deer's names and data; the horse files are not changed.

**Files (`Modeling/Animals/Deer/`)**: `Stag_Rigged.fbx`, `Doe_Rigged.fbx` (14 clips each); `<Sex>WholeCarcass_PS1.fbx`, `<Sex>Skinned_PS1.fbx`
(8 capped cuts + `<Sex>Skinned_Hang` at the hocks), `<Sex>Pelt_PS1.fbx`; `Antler_L_PS1.fbx`, `Antler_R_PS1.fbx` (origin at the burr).
Previews: `preview_animations.png`, `preview_butchery.png`.

**Rig**: `Stag_Rig` / `Doe_Rig`, the horse's bone names without Tail3, at most 3 weights a vertex, lower jaw weighted to Jaw. `Antler.L/R` are
socket bones on the stag's Head; `Antler_L/R` hang from them as separate meshes in `Stag_Rigged.fbx`: hide them when taken.

**Clips** (30 fps, in place; last frame): Idle 150, Walk 30, Run 15, Graze 246, Alert 90 (stamps at 40 and 52), Hit 16, Death 40 (ragdoll may take over
at 11), LieDown 78, Rest 150, StandUp 88, WalkInjured 32, RunInjured 18, Collapse 76, DownedIdle 150. Loops: Idle, Walk, Run, Graze, Alert, Rest,
WalkInjured, RunInjured, DownedIdle.
Ground speed with no foot slide, stag (doe x .875): Walk .95, Run 7.0, WalkInjured .65, RunInjured 3.2 m/s.

**Butchery**: ears and tail leave with the hide, the pedicles with the antlers. The stag's whole carcass has its antlers as child objects
(`StagCarcass_Antler_L/R`). The hide keeps the live coat's UVs, so it uses `deer_stag.png` / `deer_doe.png`; flesh side uses `items_tex`.

**Checked**: all 38 clip seams and loops meet; gaits 0 slide; lowest body point -.025 m; FBXs re-imported (sizes, sockets, 14 takes, no unweighted vertices).

## Unity (2026-12-16)
- `Primal/Wildlife/Rebuild Deer Assets And Species` (`DeerAssetBuilder.cs`) builds the prefabs and controllers in `Assets/Art/Wildlife/Deer/` and,
  if missing, `Resources/Wildlife/Stag.asset` (network id 6) and `Doe.asset` (7). Copy new `<Sex>_Rigged.fbx` there as `Stag.fbx` / `Doe.fbx` first.
- Item models: `blender -b Modeling/Animals/Deer_PS1.blend --python Modeling/Pipeline/scripts/deer_items.py` -> `Resources/Items/`. The stag's whole carcass has its
  antlers joined in.
- Population: 10 does in herds of 2-4 (40% led by a stag) and 2 stags; Temperate Woodland, now and then Grassland. Tune in the species assets.
- Skinning a stag gives 2 `Antler` items (`CarcassConfig.antlers`). One antler makes an antler pick (recipe `antler_pick_stag`; the bone recipe stays).
- Shared fixes made on the way: carried carcasses are lined up by their trunk (`FoodBody.TrunkHeight`; sheep, horse and deer rode .4-.6 m too high, the
  wolf is unchanged); animals left behind move to a spot in their own biome near a person, not to a random one anywhere, every frame.
- Check in play: PRIMAL/Check Stag, Check Doe (`HorsePlayModeChecks.cs`). Run one per session for the spawn checks: a check leaves spawning off.
  Results: `playtest_stag.txt`, `playtest_doe.txt`; pictures `game_stag.png`, `game_doe.png`. Unity files from before: `Backups/deer_unity_before/`.
- No deer sounds yet. Not tested with two machines, only the network round trip.

## Known limits
- Run: the upper foreleg turns up to 67 degrees in one frame as it swings through (under the 90 limit). Collapse: a foot creeps up to .025 m, LieDown .011 m.
- StandUp: skin behind the elbow stretches slightly around frame 42. Dead stag: the lower antler tip sits .025-.03 m in the ground.
- The mouth has no interior. No genitals or udder. No fawn, no antler growth stages.
