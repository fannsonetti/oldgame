# Ibex (Alpine ibex, adult male)

## References
- Side profile: Wikimedia Commons, "005 Combo Full Moon Sunset Sea of Clouds Wild Alpine Ibex Snow Photo by Giles Laurent (cropped).jpg"
- Front / horns: "003 Wild Alpine Ibex Sunset Creux du Van Mont Racine Photo by Giles Laurent.jpg", "Alpensteinbock (Capra ibex) Zoo Salzburg 2014 h.jpg", "Capra ibex Parc Omega.jpg"
- Head: "Alpensteinbock, Capra ibex 00.JPG", "Alpensteinbock Capra ibex-0801.jpg"
- Sizes: https://en.wikipedia.org/wiki/Alpine_ibex (withers 90-101 cm, length 149-171 cm), https://animaldiversity.org/accounts/Capra_ibex/ , https://ultimateungulate.com/Artiodactyla/Capra_ibex.html , PLAZI treatment (horns 75-102 cm, base girth 20-25 cm). Values as returned by search summaries; the pages were not all read in full.

## Measurements used (m, scaled to shoulder 0.92; side photo = 440 px/m)
Nose to rump 1.46; withers .92; belly .35; elbow .42; knee .25; hock .26; fetlock .086. Half widths: barrel .20, chest .18, neck .13 to .09, head .084 at the eye, muzzle .045.
Horn: base (-.722,.985), top of arc (-.415,1.366), tip (-.250,1.306) in (y,z); spreads from x .038 to .230; 11 knots; .77 along the centre line (target .80). Base .108 deep x .072 wide, heavier than the published girth, as the photograph shows and for reading at distance.
Eye at (-.752,.918). Full tables: helpers_ibex.py (BODY, FORE, HIND, HORN).

## Result
2554 tris, 256 texture (64 texels/m on the whole model), one shell for body, neck, head, mouth and legs. Nose to rump 1.46, overall 1.55 with the tail, withers .92, 1.40 to the top of the horns.
Built by helpers_ibex.py: torso, horns, face_parts, feet_tail, rig, then wk.unwrap(SP, DENS, SOLID), paint, wk.deliver.

## Rig (30 bones, 29 deform)
Root; Pelvis, Spine, Chest, Neck1, Neck2, Head, Jaw, Ear.L/R, Tail1, Tail2; Shoulder, UpperArm, Forearm, Cannon, Hoof and Thigh, Shin, HindCannon, HindHoof per side. The jaw opens a real mouth cavity. Horns ride the Head.
Test poses: Walk, HeadDown, MouthOpen.

## Self-review fixes
Blunter muzzle with nostril pits; gap between the lips closed and the zigzag lip line thinned; eye less orange, pupil horizontal at 450 texels/m; horn noise replaced by light knots and dark valleys; streaky flanks replaced by shoulder, rib and haunch masses; strap-like groove behind the shoulder softened; rump patch frayed; beard and tail shorter and blunter; cannons and hooves thickened.

## Known limits
- HeadDown leaves the muzzle 6.5 cm above the ground (grass height), forelegs staggered. The near foreleg covers the mouth in a pure side view.
- The beard is a rigid part of the Jaw. The two claws of a hoof move as one bone.
- Horn section is heavier than the published girth (see above).

## Revision 1
Changed (2540 tris, 256 texture, dimensions unchanged):
- Rump patch: the hard rectangle is now a ragged pale oval below the tail.
- HeadDown: trunk pitched down, forelegs staggered and flexed, muzzle 6.5 cm from the ground. New plant() solves each leg so the fetlock lands on its target and planted hooves lie flat.
- Walk and HeadDown lowest points: -0.002 and 0.000 (were -0.012 and -0.025).
- Shoulder and haunch masses raised, hollows behind the shoulder and at the flank deepened, withers up 1 to 1.4 cm, chest 1 to 2 cm deeper.
- Horn bases taper and sink into the skull instead of ending in a square block.
- Eye and its lid ring about 14 % larger.

Left:
- Sheet not filled: texel density is kept consistent across the library on purpose.
- Eye not enlarged further: it is already above life size and starts to look like a cartoon.
- Pale ears and the wedge beard: both follow the references, and changing them gave no clear gain at game distance.

Still weak: in pure side view the trunk is still a fairly even mass; the added shape shows mainly in three-quarter view.

## Revision 2 (one pixel density, user rule)
- 45 texels/m everywhere (measured 40 to 47 by region); all boosts removed. This replaces the densities named in the earlier sections. Tris: see Result.
- Eyes are drawn in the texture (user rule), 4 x 2 texels: a dark lid line above, then glint, two-texel bar pupil, iris. No eye geometry; the brow ridge is gone so the socket is smooth skin. EYE_PX holds the drawing. eye_uvs() must run after every wk.unwrap and before paint(): it gives the skin round each eye its own UV patch, snapped to whole texels.
- Modelled as flat-coloured faces: nostrils, lip line, mouth interior.
- Face repainted in plain zones: dark nose, brown bridge, pale chin, lit cheek. Tear line and painted eye shading removed.
- Weaker: at 22 mm per texel the drawn eye is about 9 cm wide, larger than life, and has no brow over it; horn ridges are carried by the geometry with only coarse shading; ears and hooves have two or three tones; the edge of the dark nose steps in 22 mm texels.

## Revision 3 (64 texels/m, wk.eye)
- 64 texels/m everywhere (measured 57 to 66 by region). Replaces 45 above.
- Eye drawn with wk.eye, 4 x 3 texels: soft lid above and below, bar pupil between amber. EYE_PX and eye_uvs() are gone. A low modelled brow is back over it.
- Still larger than life: the drawing is about 6 cm wide. Trunk still fairly even in pure side view.
