# Rattlesnake (western diamondback, *Crotalus atrox*)

**References** (Wikimedia Commons): `Crotalus_atrox_3.jpg` (coil from above, diamonds), `Crotalus_atrox_USFWS.jpg` (defensive coil, raised neck, tail rings, rattle), `Crotalus_atrox_diamantklapperschlange_kopf.jpg` (head side: brow scale, pit, lip scales, eye stripe). Text: https://en.wikipedia.org/wiki/Crotalus_atrox (24-25 blotches on the back, dark eye stripe, black and white tail rings).

**Measurements used.** 1.35 along the body with the rattle. Head 0.070 long and 0.049 wide at the jaw, neck 0.025, thickest body 0.058, tail (striped part) 0.08, rattle 0.05 with 8 segments. Coil about 0.26 across, head raised to 0.20. Of these, only the blotch count comes from a source; the proportions are judged from the photographs.

**Anatomy.** Flat belly on the ground, low ridge along the back. Triangular head, blunt snout, flat crown. Jutting scale over each eye, upright slit pupil, nostril, heat pit between eye and nostril. Mouth split to behind the eye, folding fangs, dark tongue. The tail ends in a rattle flattened from side to side.

**Build.** `helpers_rattlesnake.py` models, unwraps and paints the snake straight, then lays it along the coil (`lay`, undone by `straighten`; the straight shape is kept in the mesh attribute `straight`). Order: straighten, all_parts, texture, rig, `wk.deliver`. The body is one straight UV strip.

**Rig** (37 bones). 30 spine bones. The chain starts at an anchor in the lower coil: SpineF01-17 run forwards to Head, SpineR01-13 backwards to Rattle. Local Z is dorsal on all of them, so local X nods and local Z swings sideways. Head carries Jaw (with Tongue) and Fang.L / Fang.R, which swing down when the mouth opens. Rest pose is the coil. Poses: MouthOpen, Strike (front 0.40 m thrown forwards), Slither (whole body laid out in an S).

**Texel density.** 320 per metre on the whole snake. At 96 a diamond would be four pixels long.

**Known limits.** No modelled scales. Uncoiling needs all spine bones keyed. The coil is loose, with open ground visible in the middle. A much tighter one drives the tail through the body (`clearance` measures this: 1.0 means the rounded sections touch, below about 0.9 they cut; now 0.95). The texture sheet stays part empty, because body density was not raised to fill it.

## Revision 1

- Neck and raised forebody about 15-19 % thicker, tapering over a longer run.
- Lower jaw about 25-30 % deeper at the back, less at the tip.
- Crown painted in plate zones (snout, brow, frontal, nape). The two nape bars run on down the neck.
- Pit and nostril smaller, with shaded and lit skin around them. The hollow is painted, not modelled.
- Rattle leans (58 degrees instead of 76) and the coil is slightly tighter. Strike neck moved aside so it clears the rattle.

## Revision 2 (user feedback)

- **One pixel density:** head, eyes and rattle now use the body's density (192 then, 320 since revision 3). The head was at 576 and the eyes higher. The head islands are turned so the spine runs along a pixel row.
- **Heat pits, nostrils, lip line and rattle seams** are small modelled faces of one flat colour (`MARKS` in the helper).
- Painted upper-lip scales, chin bands and crown plates replaced by a few large zones.

## Revision 3 (user feedback)

- **Density** 320 texels per metre on the whole model, texture 512 (one pixel is 3.1 mm).
- **Eyes are drawn in the texture** with `wk.eye` (`EYE` in the helper): amber iris 3 x 2 pixels with a slit pupil one pixel wide, a dark lid row above, and a rim slightly darker than the skin that leaves the corners as skin. Iris and lid together are about 9.5 x 9.5 mm. The modelled eye is gone.
- The scale over the eye is lifted about 2 mm so it does not cover the drawing.
- Each side of the head is one flat UV island (`uvs()` in the helper), so no seam cuts through an eye.
- Eye stripe in one flat tone with a slanted edge, starting behind the eye. Upper lip scales two pixels wide. Diamonds the same size as before.
