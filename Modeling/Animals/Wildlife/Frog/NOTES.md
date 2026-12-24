# Frog (green frog type, Pelophylax)

1384 tris, 256 texture at 512 texels/m everywhere. Snout to vent about 0.082 along the back, 0.049 high, sitting.

## References (viewed on Wikipedia, nothing downloaded)
- Side, sitting (profile source): https://commons.wikimedia.org/wiki/File:Marsh_frog_(Pelophylax_ridibundus).jpg
- Upright side, colour: https://commons.wikimedia.org/wiki/File:Persian_marsh_frog.jpg
- Dorsal plate, limb proportions, webbing: https://commons.wikimedia.org/wiki/File:Rana_dentex.jpg
- Front: https://commons.wikimedia.org/wiki/File:Rana_esculenta_on_nymphaea_front_view.JPG

## Measurements used
Side photo (800 px wide view): y = (px - 420) * .000155, z = (430 - py) * .000155, everything scaled by 1.05 at the end. Eye 28 px radius, tympanum 22 px, mouth ends under the tympanum.
From the dorsal plate: shin .047, tarsus .025, foot .037 per .085 body. The model has thigh .038, shin .042, tarsus .022, foot with longest toe .034.
Half widths and forelimb lengths are my estimates by eye.

## Anatomy decisions
- No neck; sacral hump is the break in the back line; dorsolateral folds are a raised edge plus a pale stripe.
- Legs folded in a Z: knee beside the belly, heel by the vent, foot forward. 5 webbed rear toes, 4th longest; 4 free front fingers turned inwards.
- Eyes: domed eyeballs facing forward and out under a low lid cap, gold iris and pupil drawn in the texture. Tympanum is a low disc with a painted dark rim, of its own.
- Upper and lower jaw are separate closed shapes on a shared corner edge, so the mouth opens.

## Rig (22 bones, 21 deform)
Root, Pelvis, Spine, Chest, Head, Jaw, then .L/.R: Thigh, Shin, Tarsus, Foot, Toes, UpperArm, Forearm, Hand.
Hind legs swing about their local Z. Poses: Leap (legs fully extended), MouthOpen.

## Known limits
- Fingers have no bones of their own; the hand is one piece.
- Knee and heel still narrow a little at full extension.
- Edges of bars, blotches and the pale lip still step, now at 2 mm.

## Revision 1 (independent review)
- Slivers thinner than a texel are now filled by the kit's `paint` itself (the old `mend` helper is gone). Always repaint through `paint()`.
- Eyelid turrets replaced: both pupils now read from the front.
- Checkerboard paint removed: six uneven, unmirrored back blotches in a softer dark, bars laid across thigh, shin, tarsus and forearm along the bone, fainter midline.
- Blunt toe tips, fuller and lighter webs, ear disc as geometry.
- Leap: thigh, shin, tarsus and foot in one line.

## Revision 2 (user: one pixel density, drawn eyes)
- 256 texels/m on the whole model (regions 250-272; the drawn eye front 223).
- Eyeballs stay as anatomy, rebuilt with a flatter front; the eye is drawn on it with `wk.eye` on a flat UV island (`socket`). Its round edge clips the grid, so `wk.paint` reports 8 eye pixels off the island: harmless.
- Nostrils, lip line and ear disc are flat-coloured faces.

## Revision 3 (second independent review)
- Whole model raised from 256 to 512 texels/m (regions 499-544; the drawn eye front 445), 256 texture. Figures in Revision 2 are the older ones.
- Pupil is now horizontal: four texels wide, two high, lower corners softened, dim glint inside, gold iris round it.
- Leg bars are measured along the nearest limb bone, so they run right round the leg with ragged edges; one flat skin tone between them.
- Back and flank blotches have irregular outlines; quieter tones in the skin. Ear disc has a dark rim and green centre.
- `wk.paint` reports 16 eye pixels off the island: the corners of the 6 x 6 grid outside the round eyeball, harmless.

Scripts: `build_frog.py`, `paint_frog.py`, `rig_frog.py` (all use `../Bison/helpers_bison.py`).
