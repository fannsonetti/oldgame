# Camel (dromedary, adult male type)

**References** (Wikimedia Commons, viewed only): `Dromadaire4478.jpg` (true side view, 265 px/m, the source of the body, leg and neck profile), `Camelus_dromedarius_in_Nuweiba.jpg`, `07._Camel_Profile,_near_Silverton,_NSW,_07.07.2007.jpg`, `CamelSideHeadNeck.jpg`, `Camel_face.jpg`, `Camel_head_by_Keven_Law.jpg`, `Inquisitive_Camel_(8625531251).jpg` (nostrils, split lip), `Camelus_dromedarius_(Dromedary)_(48724323241).jpg` (skull), `Dromedary_Footprint_in_Sand.jpg`, `Dromedary_camel_at_Paphos_Zoo,_2008.jpg` (grazing).
Measurements: supplementary table of Frontiers article 1021685 (males: withers 176-211 cm, body length 149-164, neck 107-116, face 51-60); avmj.journals.ekb.eg/article_176889.

**Used (m)**: withers 1.87, hump 2.156, trunk 1.6, neck about 1.05 along its curve, head 0.52, elbow 1.17, knee 0.65, hock 0.64, foot 0.18 x 0.22. Length 2.92 (target 3.0, -3 %): longer would need a stretched neck.

**Anatomy**: one hump on mid-back, narrow in front view; steep croup and tucked waist; chest pad behind the forelegs; U neck; high head with modelled brow and heavy upper lid, drawn eyes, slit nostrils with a raised wing, split upper lip, a real mouth between upper muzzle and jaw. Two-toed padded feet with nails, calluses on sternum and knee. Hair tufts from crown to nape and on the throat; the hump tuft is painted.

**Rig** (36 bones, 35 deform): Root, Pelvis, Spine, Chest, Neck1-3, Head, Jaw, Ear.L/R, Tail1-3, Shoulder / UpperArm / Forearm / Cannon / Pastern / Hoof, Thigh / Shin / HindCannon / HindPastern / HindHoof. Sagittal bend = local X; + bends the neck down, the lower leg back, opens the jaw. Shoulder and haunch skin slides with the limb bones.
**Poses**: Walk, Graze, MouthOpen.

2798 tris, 512 px texture, 64 texels/m on every part; the eyes are drawn in the texture (`wk.eye`); nostrils and lip cleft are modelled faces of one flat colour.
**Source**: `build_camel.py` (parts), `helpers_camel.py`, `run.py`; the .blend is the deliverable.
**Limits**: no couched pose was tested; in a stride the buttock keeps a small corner behind the thigh; mane and throat hair are still tufts of a few wedges.

## Revision 1
- Hump: the hair shell that read as a lid is gone; the hump surface itself is slightly uneven on top and carries painted, ragged locks.
- Graze: one more ring at the neck root, Neck1 pivot lowered to (-.80, 1.36), Chest / Neck1 weights graded over six rings. The underside is a smooth curve and the muzzle reaches the ground with the forelegs split.
- Feet: `planted()` in `helpers_camel.py` solves the leg angles so feet land where the pose asks. Walk is now a pace (both left legs forward) instead of a run. lowest_z: Graze -0.008, Walk -0.004.
- Coat tones narrowed and tied to zones; rounder cupped ears (8 sides, 4 sections); deeper lower jaw; clearer chest pad and knee calluses.
- Repainted with the corrected `wk.paint` (faces thinner than a texel).

## Revision 2
- One pixel density, 45 texels/m, on the whole model (user rule); the head had 90 and the eyes 180. Eye rebuilt with `B.eye` (rim, iris, wide pupil, glint) under the existing lids and lashes.
- Dark squares on stifle and elbow and the darker shoulder panel removed; crease behind the shoulder lighter; coat noise halved.
- Weaker: the soft shading of cheek and brow is now a few large steps.

## Revision 3
- Eyes are drawn, not modelled (user rule): 4 x 3 texels, coat-brown lid, brown iris, dark pupil, no glint. Modelled eyeball, lids and lashes removed. The brow and heavy lid stay as one wedge of skin above the drawing (`brow_lid`).
- Density 64 texels/m on the whole model (measured 60-66).
- Weaker: no lash fringe; the eye looks a little sleepy under the lid. The density needs a 512 sheet, of which about 14 % is used.

## Revision 4
- Lower jaw has real depth back to the mouth corner; its weights fade over chin, throat and cheek, so the cheek stays closed. MouthOpen opens the jaw 15 degrees instead of 26, Graze 3 instead of 5.
- `cut_unwrap` in `helpers_camel.py` lays the eye islands flat, true to scale and on a free spot of the sheet.
