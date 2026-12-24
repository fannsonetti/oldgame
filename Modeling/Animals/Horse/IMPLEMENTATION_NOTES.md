# Wild horse (Tier III): implementation notes

Mesh, rig, coats, injury map, carcass, cuts and hide (2026-12-15), imported into Unity the same day. Clips authored 2026-12-15 (section Clips); in Unity and play-tested 2026-12-16.

## Files
- Source: `Modeling/Animals/Horse_PS1.blend` (scene `Horse`). Everything is rebuilt by `Modeling/Pipeline/scripts/horse_lib.py`
  (exec it in the live Blender, then `rebuild()`, `paint_coats(Horse)`, `butcher()`, `injury_maps(Horse)`, `export_all()`).
  `rebuild()` replaces `Horse` and `Horse_Rig`, so paint, butcher and export again after it.
- `Horse_Rigged.fbx`: skinned mesh + rig (deform bones + the `Saddle` / `Bit` sockets), no vertex colours, 14 clips.
- `horse_bay.png`, `horse_dun.png`, `horse_chestnut.png`, `horse_grey.png`: the four coats, 256 x 256, one shared UV layout.
  Swap the texture to change coat (point filtering).
- `horse_regions_index.png`: injury regions, R = (part + 1) x 40 (Head 40, Torso 80, ForelegL 120, ForelegR 160,
  HindLegL 200, HindLegR 240). The same values are the face-corner colour `injury_region` on the Blender mesh.
- `HorseWholeCarcass_PS1.fbx`, `HorseSkinned_PS1.fbx` (8 cuts under one root), `HorsePelt_PS1.fbx`.
- `preview_faces.png`, `preview_butchery.png` (butchery: v4 coat). Lineup with the other animals: `Modeling/Animals/Deer/preview_lineup.png`.

## Model
- Real size: 1.43 m at the withers, 2.64 m nose to tail end, 0.60 m wide. Front is -Y in Blender, feet on z = 0.
- 2048 triangles, 1036 vertices (988 before the v6 head; old indices unchanged, rings H5b and H7 appended), one material. 24-vert body / neck / head rings, 8-vert limbs, flat shaded,
  45 texels/m (the project density; the sheep and wolf use the same).
- Upright wild-horse mane (closed wedge on the crest), sparse forelock, tail dock + hanging hair.
- Regions (face int `region`): body, head, leg, hoof, ear, tail (dock), hair (mane, forelock, tail hair), muzzle.
- Vertex int `seg` names each vertex's deform bone. `mesh['rings']` stores every ring (as the sheep).
- Joint support rings on both sides of every joint that bends past 45 degrees: elbow (`Fa`), stifle (`Ga`), knee,
  fetlock, coronet, hock, neck base, poll.

## Head and coat refinement (v6, approved 2026-12-16)
- `refine_muzzle(me, MUZZLE)`: rounded muzzle, nostril pits with flared wings, lip groove, set-back lower lip, light brow. In place; new vertices are 100 % Head.
- `head_uv`: head and muzzle have their own mirrored islands at 90 texels/m (the wolf's head density) in free atlas space. All other UVs are unchanged.
- Eyes are a hand-drawn sprite (`EYE_ART`, `EYE_COL`) stamped on the texel grid by `raster_clean(eyes=...)`.
- `fur_step` / `furred`: clumps along the hair, one small tone step, strongest on `FUR_MASS` (back, shoulders, neck, hindquarters).
- Carcass: only the head was replaced; its thighs still differ from the live mesh, as before. Cuts: only `HorseSkinned_Head` was rebuilt.
- The Jaw bone has no weighted vertices (also before v6), so clips that turn it do not open the mouth.
- **To ship, the FBXs and the PNGs must go together** (the head UVs moved), and `horse_items.py` must be re-run for the carcass atlas.
- **In Unity since 2026-12-16** (see Unity below).
- Before this pass: `Modeling/Backups/wildlife_v5/`. The v4 Unity files (and the .blend before `horse_items.py`): `Modeling/Backups/horse_unity_v4/`.

## Coats (texture pass v5, 2026-12-16: zones and tufts, after the wolf and the rabbit)
These coats, with the v6 head, are the ones in `Assets/Art/Wildlife/Horse/`.
- **Zones first:** back, body, underside, points, muzzle and markings are big shapes placed on the anatomy (`zone` in `coat_painter`).
- **Four close tones per zone** (`tones` / `pick`), chosen by `form_value` (light on the muscles, shade in the grooves).
- **`patch`** is the only irregularity: smooth over about 4 x 10 texels along the fur. It frays zone edges into tufts and lets tones drift.
  Nothing is random per texel, and lone pixels are merged into their cluster (`raster_clean`, despeckle 2).
- The painted top light uses the face normal. Brightness snaps to 32 levels with the hue kept.
- 45 texels/m on the body. The dun lost its leg bars; the grey's dapples are placed by hand (`DAPPLES`).

Backups: v1 to v3 as before in `Modeling/Backups/`; v4 (texel mottle) `horse_tex_v4/` + `horse_lib_tex_v4.py`.

| Coat | Look |
|---|---|
| Bay | red-brown with a deeper back; black mane, tail, ear rims and legs to above the knee / hock (irregular sock line); dark muzzle; small star |
| Dun | Przewalski-type yellow dun: warm cream belly, mealy muzzle and eye ring, dorsal stripe, shoulder cross, dark brown lower legs, dark mane, pale tail dock |
| Chestnut | copper body, flaxen-chestnut mane and tail with darker roots, no black points; blaze, white left hind sock (horn hoof), white right fore coronet |
| Grey | light dapple grey (pale dapples in a darker net on barrel and haunch, lighter head), iron-grey lower legs, mid-grey mane and tail, dark muzzle skin |

## Rig (`Horse_Rig`, 34 deform bones, at most 3 influences per vertex)
- Root, Pelvis, Spine, Chest, Neck1 (pivot low in the chest at C7), Neck2, Head, Jaw, Ear.L/R, Tail1-3.
- Foreleg: Shoulder (scapula) > UpperArm > Forearm > Cannon > Pastern > Hoof.
- Hind leg: Thigh > Shin > HindCannon > HindPastern > HindHoof.
- Every bone's local X is world X, so sagittal bending is local X rotation (as the sheep / rabbit / chicken).
  +X swings a limb back and lowers the neck.
- The horse's shoulder and thigh lie on the body surface: flank and shoulder skin ride Thigh / UpperArm / Shoulder by
  distance (`SLIDE`), so the hindquarter and shoulder move with the legs instead of tearing at the leg root.
- Sockets (non-deform in Blender, exported): `Saddle` on Chest, at the seat behind the withers (0, -0.24, 1.385);
  `Bit` on Head at the mouth corner, for reins or a lead rope.
- Authoring helpers (not exported): `ForeCtl.*` / `HindCtl.*` with muted IK (UpperArm+Forearm, Thigh+Shin) and
  copy-rotation on the cannons. Unmute them to pose with planted hooves.
- Procedural layer: each hoof bone's tail sits on the toe at ground level, and the pastern / hoof bones are free FK below
  the IK chains, so a LateUpdate foot-placement layer can pitch them to the terrain.

## Checked poses (test poses, not clips)
Grazing (Chest 6, Neck1 80, Head -15: muzzle on the ground), rearing (Pelvis -48, forelegs folded), double hind kick,
gallop reach / tuck. All deform without tearing. The 80-degree neck-base flex thins the throat slightly. Real horses
graze with one foreleg forward, which gives the clip room to use less.

## Suggested Tier III species data (for `Resources/Wildlife/Horse.asset`)
| Region | Kind | Hitboxes (bone -> to, radius m) |
|---|---|---|
| Head | Head | Head -> Head tip 0.11 |
| Neck | Neck | Neck1 -> Neck2 0.15, Neck2 -> Head 0.12 |
| Torso | Torso | Pelvis 0.30, Spine 0.31, Chest 0.31 |
| ForelegL/R | Limb | UpperArm 0.09, Forearm 0.06, Cannon 0.04 |
| HindLegL/R | Limb | Thigh 0.13, Shin 0.07, HindCannon 0.04 |

## Butchery (Camp/carcass_lib.py conventions, items atlas at 45 texels/m)
- Carcass pose: spine straight, forelegs forward, hind legs back, neck and head in line, lowered onto the ground.
- `HorseWholeCarcass_PS1`: that pose with the coat (same UVs: any coat texture fits).
- `HorseSkinned_PS1`: 8 parts: Head, Neck, Ribs, Loin (loin | ribs cut at y = -0.13), Foreleg_L/R, HindLeg_L/R. Cuts are
  capped (meat ring, bone centre) and carry the 4 cooking-side slots. Lower legs, ears and tail stub show membrane.
  Mane and tail hair come off with the hide.
- `HorsePelt_PS1`: the horse's own skin unrolled from the neck to the rump, opened along the belly, fur up along +X,
  with four leg flaps. The fur side keeps the live UVs (slot 0: swap the coat texture), and the flesh side and rim use
  items_mat HIDE (slot 1). It is about 1.9 x 2.4 m.

## Known limits
- One sex (no mare / stallion differences, no genitals). No foal.
- The mouth has no interior. Keep Jaw under about 15 degrees (chewing and grazing).
- The mane is rigid on the neck bones; it has no bones of its own.
- Kick, rear, trot, swim and riding clips are not made; author them under `.claude/rules/animating_rules.md`.
- The skinned cuts have no ears (they come away with the hide).

## Unity (2026-12-15, v6 look 2026-12-16)
- v6 is live: `Horse.fbx`, the four coat PNGs and the carcass / cuts / pelt in `Resources/Items` (metas and GUIDs kept).
  The builder was not re-run (prefab, controller, materials and `Horse.asset` untouched; the `HeadTip` marker still fits).
- Check Horse on v6: 38 pass, 3 fail, all open items below (grassland, hung -.71 m, table .30 m). Pictures: `playtest_v6/`.
  The table check is stricter than in the first run, whose picture shows the same slide.
- `Primal/Wildlife/Rebuild Horse Assets And Species` (`HorseAssetBuilder.cs`) builds `Assets/Art/Wildlife/Horse/Horse.prefab`
  and, if missing, `Resources/Wildlife/Horse.asset` (network id 5). Copy a new Horse_Rigged.fbx there as `Horse.fbx` first.
- `HorseCoat` picks the coat from the animal's id, so every machine agrees.
- Carcass models: run `scripts/horse_items.py` headless (pelt atlas, `HorseSkinned_Hang` marker) after `butcher()`.
- Clips imported 2026-12-16, population 6. Play a game, then run PRIMAL/Check Horse (`HorsePlayModeChecks.cs`); pictures of the
  first full run are in `playtest/`. Mobility averages the four legs, so injuredBelow .97 / canRunAbove .85 make one bad leg a limp.
- Open: hung, it sinks .67 m into the ground; it slides off the butchering table.
- Fixed 2026-12-16 with the deer: the hauled carcass no longer floats over the carrier; left-behind animals keep to their biome.
- Carcass and pelt always show the bay coat. The carcass is 3.3 m long, and the skinning frame's hook is at about 2 m.

## Clips (`scripts/horse_anims.py`)

```
blender -b Modeling/Animals/Horse_PS1.blend --python Modeling/Pipeline/scripts/horse_anims.py -- --save --export
```
- Writes the actions `Horse_Rig|<Clip>` and NLA tracks into the .blend, then `Horse_Rigged.fbx`. Add `--sheet DIR v=side,q` for contact sheets.
  Re-run it after `horse_lib.rebuild()`, which replaces the rig and drops the clips.
- 30 fps, in place, baked FK. Hooves are placed by an analytic solver at bake time; nothing runs at run time.
- Loops: Idle 150 frames, Walk 32 (1.5 m/s), Run 14 (10 m/s), WalkInjured 32 (.9 m/s), RunInjured 18 (4 m/s), Graze 246, Alert 90, Rest 150,
  DownedIdle 150. One-shots: Hit 18, Death 40 (ragdoll at frame 12 = .4 s), LieDown 78, StandUp 102, Collapse 76.
- No Crawl clip: a horse does not crawl. Set `crawlClipSpeed` 0 so WalkInjured plays.
- Checks: planted hooves slide 0 in all four gaits; every loop and clip hand-over matches to 0.0000.
- `soften_flank()` caps the thigh's weight on the flank ring in front of the stifle (85% -> 40%), which folded into a pocket with
  each hind stride. Weights only: mesh, UVs and coats are unchanged.
- Known limits: up to 5 cm of skin dips below ground while it falls (Collapse) or lies (3.7 cm); hinds creep 1-3 cm a frame while folding in
  LieDown and Collapse; a Run foreleg turns 50 degrees in one frame at touchdown.
- The .blend before the clips: `Backups/Horse_PS1_before_clips.blend`.
