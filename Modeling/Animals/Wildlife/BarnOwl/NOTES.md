# Barn owl (*Tyto alba*), adult

## References
- Measurements (wing 268-296 mm, tail 107-126 mm, tarsus 57-68 mm): https://bto.org/understanding-birds/birdfacts/barn-owl, https://zenodo.org/records/19697805/files/table.html, https://absa.asn.au/wp-content/uploads/2017/04/Eastern-Barn-Owl.pdf
- Photographs on Wikimedia Commons: `File:Tyto_alba_-England_-perching_on_a_headstone-8.jpg` (perched side view, folded wing), `File:Barn_Owl_from_the_Crossley_ID_Guide_Britain_and_Ireland.jpg` (perched, disc, underwing), `File:Barn_Owl_West_Acre_1.jpg` (upper wing and tail bars), `File:Tyto_alba_1_Luc_Viatour.jpg` (face, folded coverts), `File:Barn_Owl_with_prey_Norfolk.jpg` (underwing, trailing legs)

## Measurements used
Height 0.35, wingspan 0.90, wrist to longest primary tip about 0.25, tail about 0.11, disc 0.10 wide and 0.105 high, tarsus about 0.055. The disc size is read off photographs; no measured figure was found.

## Anatomy decisions
- Heart-shaped disc in real relief: raised rim, sunken halves, a ridge down the middle with the narrow hooked bill lying in it. Eyes and the rusty mark are drawn (see Revision 3).
- Long feathered legs lofted out of the belly, bare toes, dark claws.
- Per wing: 4 tertials, 6 secondaries and 10 primaries drawn on three closed shells; tail one closed fan of 8 feathers.
- Front white, mantle golden buff with a grey veil.

## Rig (52 bones, 51 deform)
Root; Pelvis, Spine, Neck1, Neck2, Head, Jaw, Tail; per side TailFan, Wing, Forearm, Hand, feather bones Scap, Tert (under Wing), Sec3, Sec2, Sec1 (under Forearm), PriA, PriB, Pri5-Pri10 (under Hand), Thigh, Shin, Tarsus, Toe, Hallux. Bound with the wings level at the sides. Wing, Forearm and Hand carry no skin themselves.
Poses: `Folded` (standard resting look) and `Extended` (glide, legs trailing). Folding also moves the feather bones, so animation needs location keys on them, not only rotation.

## Rebuild
`wip/owlbase.py` (wing plan), `owl1.py` (mesh), `owl2.py` (rig, poses), `owluv.py`, `owl3.py` (paint and eyes). The scripts before the wing rebuild are in `wip/pass1/`, those before Revision 4 in `wip/pass3/`.

## Limits
- Only Folded and Extended were set up. The path between them was not checked, so a fold or flap animation needs its own breakdown poses.
- Folded, seen obliquely from behind, a sliver of rump and tail still shows between the wings just above the tail. Part of the buff flank stays visible below the wing.
- A faint line still shows where secondaries and hand meet on the open wing, and a very small nick in its leading edge at the wrist. Toes 2-4 move together. Eyelids do not close.

## Revision 1
- `Folded`: primaries now lie flatter, stacked over the tail, tips 3.9 cm above the ground (were 1.7 cm below it); secondaries converge on the same point under the coverts; the tail is lifted with them. Lowest skin is the toes at z = 0.001.
- Linings next to the body (humerus plate, tertials, coverts) are buff instead of white, so gaps no longer flash pale.
- Upperparts: smooth buff-grey blend with single pale dots instead of orange and grey blocks; softer wing bars.
- Eyes: modelled upper lid facet, rounder rim, finer texels. Lower mandible seated under the hook of the bill.
- Glide: a fourth tertial per side closes most of the gap between wing root and body.

## Revision 1, second pass (delivered by the coordinator)
The modeler was cut off by a usage limit after saving the model; the coordinator only ran the delivery (export, check, previews).
Folded wing rebuilt with fewer, broader feathers and one calm covert surface; softer barring; breast block removed. 1862 tris.
Lowest z: Folded 0.0006, Extended 0.0823. Not checked: frames between Folded and Extended.

## Revision 3 (new wings after the approved eagle, drawn eyes)
- One pixel density: 128 texels/m everywhere, 1978 tris, no open edges. Texture, FBX, .blend and previews match again.
- Wing: three closed cambered shells (tertials over secondaries over hand), broad rounded tip with shallow scallops, no fingers. Feathers drawn on both sides: golden coverts with grey clouding, pale buff flight feathers with three or four soft bars; below nearly white with a buff leading edge and faint bars on the hand.
- Fold: straight boundary lines ride on feather bones; FOLD and HAND in `owl2.py` say where they lie round the trunk, given as angle, radius and distance down the back. The wings meet along the middle of the back.
- Eyes drawn with wk.eye on a small flat plate in the disc: 2 x 2 dark texels (1.6 cm) and a rusty mark towards the bill. Lids, tear and brow geometry removed. The rim has its own texels so it does not bleed into the white disc.
- Compared with `File:Tyto_alba_-British_Wildlife_Centre,_Surrey,_England_-flying-8a_(transparent).png` (upper wing, eyes) and `File:Tyto_alba_-England_-perching_on_a_headstone-8.jpg` (folded wing).

## Revision 4 (folded wing, open-wing seams)
- Fold: the hand is shorter and flatter over the tail, so no tip hangs as a spike; the wrist is rounded and sunk into the breast; the lower edge runs in one line from wrist to tip; tertials and inner secondaries lie lower and meet over the rump.
- Open wing: the outer edge of the tertial and secondary shells is thin and lies on the next shell instead of ending in a wall, and the feather colour runs on across the joint. Underside faces are cut like the top ones and have longer buff tips, so no pale specks show from above.
- 1926 tris, 128 texels/m, no open edges. Face and eyes unchanged.

## Revision 5 (third inspection)
- Density doubled to 256 texels/m on the whole owl, 512 sheet (about 12 % used); bars, dots and shafts keep their size in metres.
- Eyes: 4 x 4 texels (1.6 cm) with skin at the corners, one pale glint, a rusty wedge fading out at the inner corner.
- Bill sheared back so it lies on the disc down to the tip; the lower mandible is narrower and mostly hidden behind it.
- Underwing and undertail cream with faint bars on secondaries and hand.
- Scripts from before this round are in `wip/pass4/`.
- Jaw test (Folded, 15 and 30 degrees): nothing tears or pokes through. The lower bill turns about 1 mm behind the upper one, so opening the Jaw is practically invisible; a calling or eating animation would need a longer lower bill.
