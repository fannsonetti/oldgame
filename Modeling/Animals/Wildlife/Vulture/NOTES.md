# Vulture (griffon, Gyps fulvus)

2678 tris, 1409 verts, 512 px at 192 texels/m everywhere, 56 bones.

## References
Photos viewed on Wikimedia Commons:
- File:Beautiful_Feathers,_29_Sep,_2024Canon_EOS_R71-160_@_f-6.384_mm.jpg (folded wing: pale scaled coverts, whitish lower edge, dark flight feathers)
- File:Buitre_leonado_(3822658691).jpg (underside: brown coverts with pale lines, dark flight feathers, fingers, short tail)
- File:Back_view_of_Griffon_Vulture_-_Flickr_-_gailhampshire.jpg (upper side)
- File:20191213_Gyps_fulvus,_Jor_Beed_Bird_Sanctuary,_Bikaner_0934_8307.jpg and File:Vautour_fauve_DSCF0264.jpg (stance, head, ruff)

Measurements read: length 93-122 cm, span 2.3-2.8 m (Wikipedia); standing height 65-84 cm (dimensions.com).
Not sourced, working estimates: wing bone, feather, tail and tarsus lengths.

## Size
Bind pose: span 2.537, height .828, .795 front to back as it stands.

## Anatomy decisions
- Body pitched 38 deg and laid out in a body frame (hip y .06, z .36), so the wing plane follows the back. The torso is closed; the arm is not modelled, the wing shells start inside the body.
- Ruff: swollen collar ring with 14 lanceolate feathers. Separate lower bill on Jaw. Nostril, lip line and cere are flat faces.

## Rig
Root, Pelvis, Spine, Chest, Neck1-3, Head, Jaw, Tail with TailA/TailB per side; per side Thigh, Shin, Tarsus, Toe, Wing, Forearm, Hand, Scap, Tert (tertials), Sec1-3 (secondaries), PriA, PriB, Pri4-Pri10. Wing, Forearm, Hand and Tail carry no skin of their own; they only carry the feather bones.
Poses: `Folded` (resting, neck hunched), `Extended` (glide), `MouthOpen` (Jaw 22 deg).

## Revision 2 (new wings after Eagle/helpers_eagle.py, drawn eyes)
- Each wing is three closed shells: tertials over secondaries over hand. P1-P3 are part of the hand; P4-P10 are seven rounded fingers that share their root vertices with it. Tail is one closed fan of 8 drawn feathers.
- Shape and fold are data: `WING` in `helpers_vulture.py` (shared with the Heron), `FO`, `HA`, `STEP` in `wip/pose.py`, feather rows `WC` in `wip/paint.py`.
- Folded: secondaries wrap the flank, tertials of both wings meet on the midline, the hand slides under. The rump below the V is painted dark.
- Eye drawn with wk.eye.
- Two in-between blends of the poses (33 % and 66 %) were rendered: no tearing.

## Revision 3 (bill, eye, density)
- Bill tip: one more ring; it tapers and curves down to a closed point in front of the lower bill.
- Whole model at 192 texels/m (one texel is 5.2 mm), texture 512. Feather edges and tips keep their width in metres, so the patterns are the same size with finer edges.
- Eye 4 x 4 texels (21 mm): amber-brown iris around a centred 2 x 2 pupil, softened lower corners, darker lid arched above.
- Wings, tail, folds and rig unchanged.

## Known limits
- `Folded` moves feather bones as well as turning them (location keys).
- From behind, the tertial ends leave a small V over the dark rump.
- Seen from the front, the leading edge of the tertials stands about 2 cm off the back behind the ruff.
- Toes share one bone. Not tested in Unity; the FBX was not re-imported.
- Rebuild: `go('Vulture', ['body','head','wing','marks','rig','pose','uv','paint'])` from `wip/run.py`, then set `MouthOpen`. head must follow a fresh body.
