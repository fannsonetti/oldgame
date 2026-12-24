# Atlantic Puffin (*Fratercula arctica*, breeding adult)

**References** (Wikimedia Commons, viewed only): `Puffin_(Fratercula_arctica).jpg` (side profile, measured), `Atlantic_Puffin_Fratercula_arctica.jpg` and `Puffin_(Fratercula_arctica)_head.jpg` (bill, eye), `Flickr_-_Rainbirder_-_Puffin_landing / _flightshot.jpg`, `Puffin_(Fratercula_arctica)_in_flight_3.jpg` (wings), `Papageitaucher_Fratercula_arctica.jpg`, `Fratercula_arctica_-_Tierpark_Hagenbeck_01.jpg` (folded wing).
Measurements: Polar Research 2020 no. 5242 (Greenland adults: bill about 50 mm, tarsus 37, wing chord 183); BirdForum averages (wing 163.6, tail 46.4, bill 51 mm); Faroese study (bill depth about 28 mm).

**Used (m)**: height 0.269, wingspan 0.55, body half width 0.055.

**Anatomy**: upright, plump breast; tall blade-thin bill in two closed mandibles (cream base, slate, pale edge, orange-red, one pale groove); drawn eye (red ring, joined slate surround pointed above and below, crease behind), yellow gape rosette; black collar; three webbed toes with claws. Wing per side: three closed cambered shells, tertials over secondaries over hand, short and narrow with a rounded point and no open fingers. The tail is one short closed fan. Feathers are drawn in the texture on both sides.

**Rig** (39 bones, 38 deform): Root, Pelvis, Spine, Neck1, Head, Jaw, Tail; Thigh / Shin / Tarsus / Toe; Wing / Forearm / Hand (carry the feather bones, no skin of their own), Primaries1-4, Secondaries1-3, Scapulars, Tertials (.L/.R). Sagittal bend = local X; the bind pose has the wings spread.
**Poses**: Folded (standing), Extended (gliding, body pitched level, feet trailing), BillOpen. `gpose` in the script turns armature-space rotations into local ones; `FOLD` holds, per feather bone, the place round the body and the height over the skin; `solve()` turns it into the folded pose (method copied from the Eagle).

1464 tris, 256 px texture, 256 texels/m on every part (241 to 266); the eyes are drawn in the texture (`wk.eye`); the gape rosette is painted on the skin; bill bands and claws are modelled faces of one flat colour.
**Source**: `build_puffin.py` with `../Camel/helpers_camel.py` and `../Camel/run.py`.
**Limits**: folded, the tertial corner still makes a small notch in the outline of the back; spread, the shells meet with a slight step at the trailing edge. One texel is 4 mm, so the eye is 4 texels wide and the crease two short steps. Toes move as one with the web; no swimming pose.

## Revision 1
- Legs: `stance()` maps the measured alert stance to a settled one: ankle at 0.0285 m instead of 0.0495 (exposed leg 58 % of before), legs about 1.5 times thicker, body and head 10 % larger, height kept. The side-view photo itself shows about 0.05 m of leg, so 40 % would be a crouching bird. In flight the legs fold, the feet end level with the tail.
- Bill: Jaw pivot on the gape corner, the lower mandible starts with a throat ring that stays on the head, inside of the bill painted, BillOpen is 15 degrees with the head raised.
- Gape rosette follows the skin at the bill corner (1 mm proud at most); eye plates and crease lowered.
- Folded wing: thinner root (one quad), two scapulars per side cover the shoulder, pose refitted with `fit_fold()`. Tertial coverts dropped to pay for it.
- Cap and collar end on mesh edges with their own UV islands (a few blocky steps remain on the forehead and lower flank). Coverts thicker and lighter than the flight feathers.
- Repainted with the corrected `wk.paint` (faces thinner than a texel).

## Revision 2
- One pixel density, 128 texels/m, on the whole model (user rule); the body had 96, the face 288, the bill 480, the eyes 864.
- Eye rebuilt with `B.eye`; all bill bands, eye plates, gape spot, crease, claws and the inside of the bill are flat-coloured faces.
- Every border between black, white and orange is a mesh edge: new face region `mantle` for the black back, and `do_unwrap` cuts a temporary copy along the regions so each colour has its own UV islands. The delivered mesh stays one skin.
- Weaker: no ragged feather edge under the cheek any more, the collar is a little narrower at the throat. The extra islands need a 256 sheet that is mostly empty.

## Revision 3
- Wings and tail rebuilt with the method of the approved Eagle: closed shells with drawn feathers instead of single modelled feathers. Black above with quiet tone steps, dusky grey below. The folded wing is one smooth shape on the back.
- Gone with the old feathers: light flecks and ragged edges at the wing root, the dark patch under it in flight, the angular folded shoulder.
- Eyes are drawn, not modelled (user rule): 3 x 3 texels. The bill is unchanged.
- The sheet went from 256 to 128 px, the mesh from 2232 to 1476 tris. Revision 1 and 2 lines about scapulars, coverts, `fit_fold()`, eye plates, crease and `B.eye` no longer apply.

## Revision 4
- Whole model from 128 to 256 texels/m (one density), sheet 256 px. Shapes, colours and mesh are unchanged.
- Eye redrawn: dark pupil of 2 x 2 texels, a thin red ring all round it, slate triangle above, narrow slate plate below, crease behind the eye. This replaces the 3 x 3 eye of Revision 3.

## Revision 5
- Gape rosette is painted on the skin and touches the bill corner (`GAPE`); the modelled gem and `face()` are gone.
- The slate marks round the eye are one joined shape, the crease starts at the ring.
- Belly lowered and rounded, thighs shortened inside it: one underside, only the orange legs come out. Length of the orange leg unchanged.
- Tail is a wedge: thicker at the root, a little shorter, fan slightly wider. Wing shapes and rig unchanged.
- Weaker: from straight side on, little of the gape rosette shows; in flight a small pale fold remains where the leg leaves the belly.
