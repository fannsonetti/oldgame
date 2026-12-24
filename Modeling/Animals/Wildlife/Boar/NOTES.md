# Boar (Eurasian wild boar, tusked male)

1908 tris, 256 px texture, 64 texels/m on the whole model. Skin at the shoulder 0.93 m, 1.00 with ears and bristles; snout to rump 1.59 m, 1.65 with tail; 0.41 m wide.

## References
- Side profile, bristle ridge, fur lie: https://commons.wikimedia.org/wiki/File:Locha(js)_(cropped).jpg (a sow: shoulders, head and tusks were enlarged for a male)
- Colour, head from the front, ears, tail: https://commons.wikimedia.org/wiki/File:Wildschwein,_N%C3%A4he_Pulverstampftor_(cropped).jpg
- Lower and upper tusk shapes: https://commons.wikimedia.org/wiki/File:Wild_boar_tusks.jpg
- Size ranges: https://ultimateungulate.com/Artiodactyla/Sus_scrofa.html and https://www.wildlifeonline.me.uk/animals/species/wild-boar

## Measurements used (m)
Crest 0.93, rump 0.77, chest bottom 0.27, flank 0.39. Head 0.45 to the ear, about 0.55 with the jowl (a third of the length). Snout disc 0.10. Lower tusk showing about 0.13. Ear 0.135. Hock 0.205, carpus 0.155.

## Anatomy decisions
- Wedge: the back falls from the shoulder to a low, narrow rump. The straight long snout, upright ears, bristles, dark legs and straight tufted tail keep it away from a farm pig.
- The lower jaw is a real closed shell behind the disc, so the mouth opens. Lower tusks ride on the Jaw, upper tusks (whetters) on the Head.
- Hair is made of closed pyramid locks: two staggered rows on the crest, plus cheek, throat, elbow, belly and thigh locks.
- Cloven hooves are two wedges per foot, with two dewclaws behind.

## Rig (29 bones)
Root, Pelvis, Spine, Chest, Neck1, Head, Jaw, Ear.L/R, Tail1-2; per side Shoulder, UpperArm, Forearm, Cannon, Hoof, Thigh, Shin, HindCannon, HindHoof.
Poses: Walk, Root (snout down, forelegs solved so the hooves stay on the ground), MouthOpen.

## Self-review fixes
Lowered and narrowed the rump; replaced stick-like tufts with locks; ragged, sunk-in mane instead of an even saw; faded the hard black leg blocks into the coat; warmer brown; darker mouth lining; corrected collapsed dewclaws and floating belly locks.

## Known limits
- One neck bone: the neck is short and very low heads crease behind the jowl.
- Seen from the side with the mouth shut, a dark notch shows under the snout disc.

Rebuild sources: `wip/src/` (exec bo3.py inside Blender, then build, wk.unwrap(SP, 64, solid=tuple(FLAT), angle=72), rig, poses, paint).

## Revision 1 (after the independent review)
Now 1892 tris, 0.441 x 1.654 x 1.012 m. Where this section differs from the text above, this section is right.
- Major, bristles: fixed. The even pyramids are gone. The crest is seven overlapping ragged clumps of different length and height, raked back and tallest over the withers. All belly teeth and the elbow and thigh tufts are deleted; one ragged clump per side stays on the cheek and one on the throat.
- Major, open mouth: fixed. The muzzle has a flat palate with an overhanging lip and the lower jaw is a trough whose rim tucks under it. Only a dark lip line shows at rest; the lining shows in MouthOpen.
- Minor: higher withers and deeper chest, lower and narrower rump, extra width over shoulder and haunch, cupped ears with a rounder tip.
- Poses: feet are now solved onto the ground (`plant` in parts.py). Root puts the snout on the ground with the jaw clear of the forelegs. Lowest z: Root -0.004, Walk -0.003.
- Still weak: limb roots still show a straight facet edge on the flank from the side; the neck creases in Root (one neck bone); the crest is still faceted points up close.

## Revision 2 (user rule: one pixel density on the whole model)
2004 tris, 45 texels/m everywhere at that point, 0.441 x 1.654 x 0.992 m.
- Brow, nostrils, lip line and mouth lining are modelled faces of one flat colour (`FLAT` in bo3.py) instead of fine painted detail.
- Coat and head repainted in larger, calmer zones.
- Back line: the withers are 1 cm lower and the loin 1 cm higher, so the back rises and falls in one even arch. The crest heights now taper evenly too.
- Weaker than before: the pale cheek streak and the dark eye patch are a few large pixels, and the painted rim of the snout disc is gone.

## Revision 3 (user rule: eyes are drawn, not modelled)
1908 tris, 64 texels/m everywhere, 256 px.
- Eye: 3 x 2 pixels on the skin (dark lid row, then iris, pupil, iris). `EYES` and `EYEC` in bo3.py. The brow is lower, flatter and coat-coloured, and sits above the drawing.
- The unwrap angle matters: at 60 degrees an island edge cuts the eye, at 72 it does not.
- Weak: the head slopes, so the pixel grid leans 16 degrees at the eye. The far corner of the eye is one plain iris pixel up close.
