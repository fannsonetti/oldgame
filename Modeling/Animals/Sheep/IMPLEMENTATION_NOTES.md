# Sheep: implementation notes

Modeling only. There is no rig, no animation and no Unity integration yet.

## Files

- Source: `Modeling/Animals/Sheep_PS1.blend`, scene `Sheep`. The `Ref` collection holds hidden copies of the wolf, the rabbit and the wolf carcass, appended for reference only.
- Helpers: `Modeling/Pipeline/scripts/sheep_lib.py`. Run it with `exec()` in the live Blender. It holds construction, wool, UV, painting, carcass pose, pelt and region helpers. The cuts reuse `Modeling/Places/Camp/carcass_lib.py` (`split`, `cap`, `clean_cuts`), the same pipeline as the wolf and the rabbit.
- Exports go to `Modeling/Animals/Sheep/*.fbx`, 16 files with their textures embedded. Each file also has its textures as separate PNGs here.
- Previews:
  - current: `preview_wool_states.png`, `preview_ewe_shorn.png`, `preview_shorn_underside.png`, `preview_ram_horns.png`
  - older, from before the shoulder, udder and shorn fixes: `preview_live_3q.png`, `preview_live_side.png`, `preview_live_back.png`, `preview_carcasses.png`, `preview_cuts_ram.png`, `preview_hides_wool.png` and `preview_dyed.png`.
- Backup of the first, lower-detail pass: `Modeling/Backups/Sheep_PS1_v1_lowdetail.blend`.

## Assets

| FBX | Content | Tris |
|---|---|---|
| `Sheep_Ewe_PS1`, `Sheep_Ewe_Half_PS1`, `Sheep_Ewe_Short_PS1`, `Sheep_Ewe_Shorn_PS1` | Ewe in the four wool states (below). Same topology. | 1628 |
| `Sheep_Ram_PS1`, `Sheep_Ram_Half_PS1`, `Sheep_Ram_Short_PS1`, `Sheep_Ram_Shorn_PS1` | Ram with spiral horns, the same four states. Same topology. | 2424 |
| `SheepEweWholeCarcass_PS1` / `SheepRam…` | Dead animal in the carcass pose, fleece on | 1628 / 2424 |
| `SheepEweSkinned_PS1` / `SheepRam…` | Skinned carcass as 8 cut parts under one root: `Head`, `Neck`, `Foreleg_L/R`, `Ribs`, `Loin`, `HindLeg_L/R` | 2170 / 2966 |
| `SheepEweHide_PS1` / `SheepRam…` | Sheepskin opened along the belly, wool up, flesh side down | 140 |
| `SheepFleece_PS1` | Shorn fleece, rolled (0.39 × 0.27 × 0.16 m) | 320 |
| `Wool_PS1` | A handful of raw wool (0.12 × 0.08 × 0.05 m) | 80 |

- Size: the ewe stands 0.67 m at the withers, 1.29 m from nose to tail. The ram is 1.10 times larger, with a heavier neck and forequarters, a Roman nose and mouflon-type horns.
- Anatomy: brow ridge, eye sockets, cheeks and jaw line, flat nose pad, cupped ears, point of elbow, carpus, stifle, point of hock, fetlock and ergot, cloven hooves with dewclaws, udder with teats on the ewe and scrotum on the ram, both grown out of the belly skin (one manifold mesh with the body).
- Axes: front is -Y in Blender, ground at z = 0, metres. The FBX settings are the animals' (`FBX_SCALE_ALL`, face smoothing, no 180° turn). Before importing into Unity, check facing against `Wolf_PS1.fbx`.

## Wool states

Fleece regrows through four states. `sheep_lib.STATES` holds the values, and every live mesh has the custom property `wool_state`.

| State | Object suffix | Fleece (ewe / ram) | Wool slot |
|---|---|---|---|
| Shorn | `_Shorn` | 1.0 / 1.1 cm: close-cropped | `Sheep_<K>_ShornWool`: natural fleece colour with blade tracks, tinted (dyeable) like the other states. Face and leg markings unchanged. |
| Short regrowth | `_Short` | 2.5 / 2.8 cm | `Sheep_<K>_ShortWool`: small, shallow locks, tinted |
| Half grown | `_Half` | 5.0 / 5.5 cm | `Sheep_<K>_HalfWool`: tinted |
| Full | (none) | 8.5 / 9.5 cm | `Sheep_<K>_Wool`: tinted |

- All states share the base topology and the body texture: slot 0 UVs are identical, and the wool slot has its own 128² texture.
- The game can swap meshes between states or blend vertex positions between neighbouring states. Shearing goes from any state to Shorn.

## Horns

- The roots are seated about 1.2 cm into the skull. Their positions are stored in `mesh['horn_roots']`.
- Every later ring clears the skin by at least 6 mm.
- On every wool state the fleece is never thicker than its distance to the horn minus 3 cm (`make_variant(clear=.03)`). The neck wool thins smoothly under the curl.
- `inside_count()` checks this by ray parity. It reports 0 horn vertices inside the skin or wool on the base and on all four ram states.

## Texel density

All sheep assets use 45 texels/m: body, wool, shorn wool, posed carcass, hides, fleece, tuft and meat. This matches the rabbit, the chicken and the cavepeople. It was measured per texture; the carcass pose stretches joints and hide rims by up to 1.5%. The meat cuts use the shared `Camp/items_tex.png` atlas at 45/m instead of the camp set's 40/m, so the cooking stages still work as a U offset of `stage × 0.25` on the `side_0..3` slots. Textures are point-filtered, dithered and 15-bit like the rest of the set.

## Dyeable wool

- Wool faces have their own material slot (slot 1). Its texture is **grey detail only**: the locks, the crevices between them, crimp and the dirtier underside.
- Colour = texture × tint. In Blender the tint is the `WoolTint` RGB node. `sheep_lib.set_tint((r, g, b), names)` sets it in linear RGB, and the value is also stored as the material property `wool_tint`.
- In the FBX the wool texture is the plain diffuse map. In Unity, set the wool material's `_Color` (or the shader's tint) to the dye. Nothing else on the animal uses that material, so faces, legs, horns and hooves keep their colour.
- The natural fleece is oatmeal, sRGB (226, 214, 186), linear (0.76, 0.67, 0.49). Any RGB works and the lock detail survives, because a multiply keeps relative contrast. `preview_dyed.png` shows red, near-black, blue and green.
- Harvested wool (`SheepFleece_PS1`, `Wool_PS1`) and the hides use the same scheme, each with its own wool material.

## Prepared for Tier II rigging, procedural animation, injuries and butchering

- **Bone labels:** every vertex has an int attribute `seg` (index into `SEG` in `sheep_lib.py`) that names its future deform bone: Pelvis, Spine, Chest, Neck, Head, Ear, Tail1/2, UpperArm, Forearm, Cannon, Hoof, Thigh, Shin, HindCannon, HindHoof, Horn (.L/.R). Faces have `region` (body, head, leg, hoof, ear, tail, horn, muzzle, udder).
- **Joint loops:** every joint has supporting rings on both sides (shoulder, elbow, carpus, fetlock, pastern, hip, stifle, hock, neck base, poll, tail root). Rings are recorded as vertex index lists in `mesh['rings']`.
- **Shearing and regrowth:** all four wool states share topology, so a change of state can be a blend. The point attribute `wool` (0..1) gives fleece depth per vertex.
- **Injuries:** follows the human convention (R byte = (part + 1) × 40: Head 40, Torso 80, ForelegL 120, ForelegR 160, HindLegL 200, HindLegR 240):
  - `sheep_<ewe|ram>_<body|wool|half_wool|short_wool|shorn_skin>_regions_index.png` match each material's UVs (`sheep_lib.regions`).
  - The same values are in the exported face-corner colour `injury_region`.
- **Butchering:** the carcass pose is rigid FK on the `seg` labels (`carcass_pose_spec()`), so it can become a rig pose later. Cuts are planar knife cuts through the joints with capped cross-sections (meat ring and bone centre). The parts carry the 4 cooking-side slots like the wolf's. Dewclaws, udder and scrotum come off with the skin; the opening under the udder / scrotum is capped. The ram's horns stay on the skinned head and use the ram body texture (5th slot).

## Rebuilding

The base meshes `Sheep_Base` and `Sheep_RamBase` are hidden in the file. The bases already carry `fix_forelegs` (each foreleg top ring seated on the chest, elbow ring pulled in; flag `fixed_forelegs`) and `integrate_bag` (udder / scrotum from `BAGS`); do not re-run them on a fixed base. Everything else is derived from them through `sheep_lib.py`: `build_horns` (ram base), `make_variant` per entry of `STATES`, `unwrap` (copy slot 0 UVs from the full state), `paint_object` with `paint_body`, `paint_wool(cells, depth)` (cells 0 = shorn stubble), `regions` + `injury_colors`, `pose_coords`, then `carcass_lib.split`, `skin_rows` + `items_lib.pelt`, and `wool_lump` (SheepFleece: size (.21, .15, .12), subdiv 3, seed 4, roll; Wool: (.065, .05, .035), 2, 9), then paint with `paint_wool_item`. After changing a base, re-derive the variants, then the textures, carcasses, hides and exports.

## Known limits

- At 45 texels/m the eye is 1–2 texels and the wool locks are about 2 texels across. This is the project density, not a texture budget issue.
- The skinned carcass keeps the lower legs and hooves (membrane tile) like the wolf's. Remove them in game if dressing should take them off.
- The hide is a flat outline from the animal's own girths (70 faces), with a soft wool hump and no head skin.
- Not built: internal organs, fat and bone items specific to sheep. The existing generic `InternalOrgans_PS1`, `AnimalFat` and `Bones` items apply.

## In game (2026-12-05)

**Rig and clips** (`scripts/sheep_rig.py`, `scripts/sheep_anims.py`, both sexes, identical bone names):
- Bones: Root, Pelvis, Spine, Chest, Neck, Head, Ear.L/R, Tail1/2, then UpperArm, Forearm, Cannon and Hoof (foreleg) and Thigh, Shin, HindCannon and HindHoof (hind leg) per side. ForeCtl/HindCtl are IK controls, dropped on export.
- Weights: 50/50 on each joint ring and 82/18 on its neighbours. The horns and jaw ride the head.
  - The upper leg (UpperArm, Thigh) sits inside the barrel, as the wolf's does: its skin follows Chest / Pelvis at the top and the leg only toward the elbow / stifle (`BODY_TO_LIMB`).
  - Fleece on the forearm / gaskin hangs from the body: by its `wool` depth, up to 70% of its lower-leg share goes half to the upper leg, half to the body (`FLEECE_FREE`).
  - The brisket notch and the fold at the stifle are modelled into the fleece (visible at rest); they are not skinning.
- Gaits (Walk, Run, WalkInjured, RunInjured) work like the wolf's legs: each frame the body is posed first, then the fetlock is placed on the ground and the whole leg pivots about where the shoulder / hip now is (`Rig.swing_leg`); a swing fold turns the cannon about the carpus / hock and the hoof stays level. The rest leg is nearly straight (5 mm of slack), so moving the carpus control alone, as before, made the IK overreach and flip.
- Clips are key-pose data at 24 fps, baked: Idle, Walk (0.6 m/s, 20 frames), Run (4.5 m/s gallop, 10 frames: the flee speed, so the game plays it at 1x), Eat, Alert, Hit, Death (the ragdoll takes over at frame 10), LieDown, Rest, StandUp, WalkInjured (0.45 m/s), RunInjured (2.0 m/s), Crawl (0.2 m/s), Collapse and DownedIdle. `ARGS=['--export']` re-checks and exports `Sheep_<Ewe|Ram>_Rigged.fbx`.
- The rig FBX is exported **without vertex colours** (`colors_type='NONE'`). PS1 Lit multiplies by vertex colour and sways on its alpha. The injury regions live on in the `*_regions_index.png` maps.
- The coat meshes' faces are **sorted by material** (body first). Unity orders submeshes by first face, and `AnimalCoat.woolSlot = 1` relies on that order. Sort again after any edit that adds faces.

**Unity:**
- `Primal/Wildlife/Rebuild Sheep Assets And Species` copies nothing. It rebuilds `Assets/Art/Wildlife/Sheep/Sheep_<Sex>.prefab` and its controller from the FBX copied there.
- Each prefab gets one PS1 material per slot and texture, an `AnimalCoat` holding the 4 coats (full ≥ 0.8, half ≥ 0.45, short ≥ 0.2, shorn), and a `HeadTip` marker for the head hitbox.
- The species assets `Resources/Wildlife/Sheep.asset` (ewe, network id 3) and `Ram.asset` (id 4) are created once and then tuned there.
- The sheep herds:
  - 3–7 animals, in grassland only.
  - 70% of herds are led by a ram (`population.herdLeader`) in the same pack. Rams never appear on their own (count 0).
- Fleece (`AnimalSpecies.wool`):
  - Growth is 0..1 and regrows over 3 game days. Animals appear at 55–100%.
  - Colour comes from `colours`: mostly white, some cream, fawn and dark. It is shown as `_Color` on the fleece slot through a property block.
- Voice (`AnimalSpecies.voice`): random bleats, and an alarm on fright or hurt. It plays from `AnimalAnimationDriver` on every machine, at the Effects volume.
- Predators: `behaviour.hunted` animals are chased and bitten by any species with an aggro radius when they are nearer than a person. Bites are ordinary blows to the trunk. The hunter lunges along with running game. Sheep flee wolves (`fleesPredators`).
- Shearing:
  - With shears (`ItemId.Shears`, workbench: 2 stick, 2 flint flake, 2 cord; 30 uses) in hand, hold LMB on a sheep within 2.2 m.
  - `FoodOpKind.Shear` goes to the host (`AnimalField.Shear`), which holds the sheep still.
  - The work takes 6 s (ewe) or 7 s (ram) and gives `round(fullYield × growth)` wool in the sheep's colour.
  - It is refused below 35% growth.
- Wool: `ItemId.Wool` with `ItemStack.tint` (0xRRGGBB; 0 = the texture's own). Stacks merge only with the same colour. Icons are tinted, and colour survives saves and the network. Spin wool into cord: 1 wool gives 2 cord.
- Carcass:
  - The body keeps the growth and colour it had (`FoodData.wool/tint`). Below 45% it shows `SheepXShorn_PS1`.
  - Skinning gives the pelt plus `round(carcass.wool × growth)` wool, so a shorn sheep gives none: no wool twice.
  - Cuts are "Mutton …" (`carcass.meatName`).
  - Ewe parts: 17.7 kg of meat; the ram ×1.3. Bones, fat and organs come from the loin and ribs. Everything is hauled on the shoulder.
- Save: living animals go to `SaveData.animals` (`AnimalRecord`: species, id, pack, position, home, heading, fleece, colour, health pools) and are restored before the population fills up.
- Network: each animal's state carries 4 extra bytes (fleece growth and colour).
- Check: play the Game scene, then `PRIMAL/Check Sheep (Play Mode)`. Results and pictures go to `Temp/PrimalValidation/Sheep`. 40 checks: herd and ram, coats and colours, fear, the wolf hunt, shearing, regrowth, pack, icons, recipes, network, save, kill, carry, frame, skin, every cut, and the spit.

**Known limits:**
- Shearing has its own clips (`Shears_*`, see `Animations/COMBAT_ANIMATION_LIBRARY.md`); shears never punch.
- The bleats and alarm are procedural syntheses: listen and replace if they jar.
- A dead body's fleece (the hide texture on carcasses and pelts) is not tinted with the sheep's colour. The wool it gives is.
- There is no dye system in the game yet. Wool carries `tint`, so a dye recipe only has to set it.
- Downed and Collapse let the body sink 13–16 cm into the ground (from the clips). StandUp and Crawl go down to 6–10 cm.
