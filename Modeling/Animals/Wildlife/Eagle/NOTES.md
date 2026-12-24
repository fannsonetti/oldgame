# Eagle (golden eagle)

## References (Wikimedia Commons)
- Perched side: "Golden eagle in Wyoming (49391495448).jpg", "Golden Eagle 2 (51192287753).jpg"
- Head: "Steinadler, Aquila chrysaetos 02.JPG"; front, standing: "Steinadler Aquila chrysaetos frontal Richard Bartz.jpg"
- Flight, upper side: "Chrysaetos La Cañada 20120114 1.jpg"; under side: "015 Wild Golden Eagle in flight at Pfyn-Finges (Switzerland)..." (Giles Laurent), "Aquila chrysaetos USFWS.jpg" (young bird, planform only); feet and tail: "Golden Eagle in flight - 5.jpg"
- Sizes: Birds of the World appendix https://birdsoftheworld.org/bow/species/goleag/cur/appendices : tarsus .112-.115, hallux claw .048 (male) .054 (female). Others via search summaries: wing chord .52-.72, tail .265-.38, bill from gape .06, wingspan 1.90-2.27.

## Profile numbers (m; perched photo at about 510 px/m, feet at y 0, z 0)
Read straight from the photo, (y,z): bill tip -.288,.392; crown -.186,.467; nape -.098,.431; neck back -.069,.412; back .069,.373 and .225,.314; tail tip .549,.108; throat -.196,.363; chest -.182,.275 and -.127,.206; front of the feathered thigh -.03,.147. That bird crouches about 30 degrees to level. Plan: raise the body to about 40 degrees, crown near .58, keeping length .85.
Tail .31 long, 12 feathers. Tarsus .112, feathered to the toes. Toes about .06, hallux claw .050, front claws .035.
Head: bill .06 from the gape, deep and strongly hooked, grey with black tip; yellow cere and gape line reaching under the eye; pale lores; brow shelf; amber iris, round pupil; golden lanceolate nape hackles.
Wing extended, half span 1.05: shoulder x .085, elbow .26, wrist .48, hand end .62, longest primary tip 1.05. Secondaries .28, chord about .33 inboard, slight pinch at the body. 10 primaries, outer 6-7 narrowed and separated as fingers; 13 secondaries modelled (planned simplification, real birds have more); 3 tertials.

(The numbers above were the starting plan; the final ones are the tables in helpers_eagle.py.)

## Result
2408 tris, 256 texture, 96 texels/m on the whole model. Wingspan 2.086 bound level; 0.61 tall standing.
Built by helpers_eagle.py: body, feet, face, wings, tail, rig, then wk.unwrap(SP, DENS, SOLID, gutter=2.2), paint, wk.deliver('Eagle', True).
(Feather counts, tris and densities in Revision 1 and 2 below describe the old wings, kept in wip/round2/before_new_wings/.)

## Rig (56 bones, 55 set to deform)
Root; Pelvis, Spine, Neck1, Neck2, Head, Jaw, Tail, TailA/B (fan halves); per side Thigh, Shin, Tarsus, Foot, Toe (front three), Hallux, Wing, Forearm, Hand.
Feather bones per side: Scap, Tert (on Wing), Sec3, Sec2, Sec1 (on Forearm), PriA, PriB, Pri5..Pri10 (on Hand).
Wing, Forearm and Hand carry no skin of their own; they move the feather bones under them.
Poses: Folded, Extended (glide: body level, slight dihedral, legs back, tail spread). solve() turns world directions and positions into local angles and offsets. Folded uses location keys on the feather bones.

## Self-review fixes
Bill shortened (it read as a vulture) and gap between its halves closed; goggle-like brows slimmed; chest and nape filled out; forearm set across the feather direction so the folded secondaries step; a stray tertial and a gap above the back closed by a separate Scapulars bone; primaries lengthened toward the tail tip; slits at the wing root closed; covert roots sunk; feet enlarged; nape less orange and streaked; speckle on the lesser coverts removed; colour bleed on the thigh fixed with a wider gutter.

## Known limits
- Folded, the drawn feathers are squeezed sideways (roughly 1.5 to 2 times), so texels look narrower there than on the open wing.
- A thin seam line shows on the open wing where the tertial shell lies over the secondary shell.
- Drawn feather edges on the hand step like stairs, because those feathers run diagonally to the pixels.
- A thin dark line stays between the folded wings, opening into the rump below the tertials.
- The front three toes share one bone. Nape hackles are painted.
- The FBX has not been opened in Unity.

## Revision 1
Changed (2580 tris, 256 texture, dimensions unchanged; no triangles added):
- Folded wing: every primary is aimed at one shared line and the outer ones slide back up to 4 cm, so they end in one point. Gap to the tail tip along the feathers: 8 cm before (round one's "6 cm" was an estimate), 5 cm now.
- Slits seen from behind: inner secondaries turned in, Sec3 and Sec4 laid in the same plane as Sec1, tertials closer. Mostly closed.
- Bill hook shorter with a thicker root. Brow faired into the crown and painted like it.
- Tarsus: flared toward the foot, streaked, feathers painted onto the toe roots.
- Covert edges and median coverts toned down, so the pale bars on the folded wing stand out less; underside of the secondaries browner.
- Nostril repainted as a short slit.

Tried and reverted: a wider shoulder pod to fill the notch at the wing root (it pushed a spur out of the breast when folded), scalloped coverts on the arm (they broke up into dots at 64 texels/m), a stronger roll on the secondaries (opened the slits).

Still weak: the extended wing's leading edge is still a plain strip with a small notch at the body; a few dark secondary tips still separate slightly from behind; facets at the folded wrist remain; the nostril differs slightly left to right because the texels fall differently.

## Revision 2 (one pixel density, user rule)
- 64 texels/m everywhere (measured 58 to 66 by region); all boosts removed. This replaces the densities named in the earlier sections. 2676 tris (+96, limit 2700).
- Modelled as flat-coloured faces: eyes (B.eye), slit nostrils (now the same on both sides), cere, yellow gape line, mouth interior.
- Bill in two plain zones, brow one tone, claws and toes without painted bands.
- Weaker: nape hackles are coarser blocks; the bill's dark tip and the pale lore patch follow 16 mm texels, so their edges differ slightly left to right; toe scales are gone.

## Revision 3 (new wings, drawn eyes, 96 texels/m)
- Each wing is three closed shells: tertials (T) over secondaries (S) over hand (P). Flat camber, thick at the front, thin at the back, shallow scallops behind. Only P5-P10 are separate fingers with rounded ends; they share their root vertices with the hand, so there is no gap.
- Feathers are drawn in the texture: covert rows, secondaries and primaries with one-texel dark edges; a tawny band that narrows toward the hand; grey barred flight feathers and a dark rear band below. Upper and lower sides are separate regions (wing*/wund*, F*/U*, tail/tund).
- Fold: every boundary line between feathers stays straight and rides on a feather bone. FOLD and HAND say where each line lies when folded. S wraps the flank, T lies over its upper edge as a cloak, the hand slides under S and its tips end on the tail.
- A half-way blend of the two poses was rendered once and slid without tearing; other in-between frames were not checked.
- Tail is one closed fan of 8 drawn feathers instead of 12 blades. Rump wider so the folded wings lie on it.
- Eye drawn with wk.eye (3 x 2 texels). Lower brow, shorter gape line, bill tip as flat faces (the same on both sides).
- Compared with "Chrysaetos La Cañada 20120114 1.jpg" (upper side) and the perched birds in the Commons search "Aquila chrysaetos captive".

## Revision 4 (wing design approved by the user; two small fixes)
Only the Folded pose changed. Mesh, texture, rig, Extended pose and function names are the same. Approved version: wip/round3_approved/.
- Strip of back between the folded wings: Scap and Sec3 lie closer to the midline (FOLD), so only a thin line is left.
- Tail tip below the primaries: Tail bone lifted 5 degrees and the closed hand slid about 3 cm back (HAND), so the primary tips reach the tail tip. PriA and PriB are held forward (third value of tuck in poses()), or they prick through the rump.
