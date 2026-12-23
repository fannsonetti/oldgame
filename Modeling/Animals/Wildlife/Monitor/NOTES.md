# Monitor (desert monitor, Varanus griseus)

2072 tris, 256 px texture, 192 texels/m on the whole model. 1.163 m long with tail, 0.338 m across the feet, back 0.13 m above the ground.

## References
- Full side profile with a straight tail (proportions measured here): https://commons.wikimedia.org/wiki/File:Varanus_griseus_caspius_Kattakum.jpg
- Walking stance, limbs, bands, neck: https://commons.wikimedia.org/wiki/File:Varanus_griseus_caspius_KA2.jpg
- Head side, eye, slit nostril, ear: https://commons.wikimedia.org/wiki/File:Varanus_griseus_head,_Israel.jpg
- Threat gape and forked tongue: https://commons.wikimedia.org/wiki/File:Varanus_griseus_griseus_349843912.jpg
- Colour and eye stripe: https://commons.wikimedia.org/wiki/File:Varanus_griseus.JPG
- General size: https://en.wikipedia.org/wiki/Desert_monitor

## Measurements used (m, scaled to 1.15 total)
Snout to vent 0.49, tail 0.65 (57 %), snout to foreleg 0.19, foreleg to hind leg 0.275, head 0.09 long and 0.065 wide, body 0.085 deep and 0.124 wide.

## Anatomy decisions
- Flat wedge head on a long thick neck with a loose throat; body wider than deep; tail longer than the body, round at the base and tapering to a whip, with a slight sideways curve at rest.
- Sprawling limbs: the upper arm and thigh leave the flank sideways, then elbow and knee turn down. Five separate clawed digits per foot; the fourth hind toe is the longest.
- Modelled brow shelf, slit nostril nearer the eye than the snout tip, round pupil, dark lip line, modelled ear opening.
- The lower jaw is its own closed shell, with a flat palate above it. The forked tongue lies inside the shut mouth and slides out on its own bones.

## Rig (35 bones)
Root, Pelvis, Spine1-2, Chest, Neck1-2, Head, Jaw, Tongue1-2, Tail1-8; per side UpperArm, Forearm, Hand, Fingers, Thigh, Shin, Foot, Toes.
Poses: Walk, MouthOpen (threat gape), TongueFlick (Tongue1 slides 0.052 m along its own Y).

## Self-review fixes
Mouth no longer hangs open at rest; flat palate and a pink-free lip edge; modelled lip line and nostril replaced broken painted ones; tongue no longer pokes through the chin; softer throat step; bands toned down; tail bands realigned to the texel grid after they broke into diamonds.

## Known limits
- Stance is lower than the high walk in the reference (back 0.13 m, photo about 0.17-0.19 m).
- Each foot's five digits share one bone.
- In the Walk pose the hands sit up to 7 mm off the ground plane (one below, one above); measured, not corrected.
- Neck folds are suggested by the throat shape, not modelled as separate rolls. The dark eye-to-neck stripe breaks into blocks on the left side.

Rebuild sources: `wip/src/` (exec mo3.py inside Blender, then build, wk.unwrap(SP, 192, solid=SOLID, angle=75), rigit, poses, paint).

## Revision 1 (after the independent review: PASS, minor items)
2024 tris at that point, 0.338 x 1.163 x 0.132 m. Where this section differs from the text above, this section is right.
- Flank bands: wider and fewer, two solid texels with a half-tone each side, so they read as bands instead of scattered squares. Fleck and skin-fold noise removed.
- Eye stripe: wider and continuous from the eye over the neck, on both sides.
- Tail: the underside lies on the ground from about y = 0.4 to near the tip.
- Head: separate tones for snout, brow and crown, pale lip scales with gaps, a larger ear opening. Brow edge merged into the skull.
- Limb roots: thicker upper arm and thigh.
- Walk: hind leg swing cut from 24-26 to 17-18 degrees and the hip fold painted in flank colour, so no pale crease shows. Lowest z -0.006.
- Still weak: bands are still stepped at this density; the ear reads as a plain dark block; the hip still folds in Walk; limb roots still show a facet edge from behind.
- `skew()` in wip/src/mo3.py measures how square the tail sits to the texel grid (keep it under 10 degrees).

## Revision 2 (user rule: one pixel density on the whole model)
2168 tris at that point, 96 texels/m everywhere.
- Brow, ear, lip line, nostrils, mouth, tongue and the neck stripe are modelled faces of one flat colour (`FLAT` in mo3.py). The stripe is a thin strip on the skin, weighted like the neck under it.
- Weaker than before: the lip scales and the pale rim of the ear are gone, the snout is plainer, the tongue is one pink without the dark tip.

## Revision 3 (user rule: eyes are drawn, not modelled)
2072 tris, 96 texels/m everywhere at that point, 256 px.
- Eye: 2 x 2 pixels (lid row, then pupil and iris). `EYES` and `EYEC` in mo3.py. Three pixels would be 3 cm, over twice the real eye.
- The neck stripe starts a little further back so it does not touch the eye.
- The own `unwrap()` is removed: wk.unwrap now keeps islands square to the grid (`skew()` gives 6 degrees).
- Weak: the eye is two squares up close, with the pupil at the front. It reads as an eye from normal distance only.

## Revision 4 (finer pixels, rounder eye)
2072 tris (mesh unchanged), 192 texels/m everywhere, 256 px.
- Eye drawn 4 x 3 pixels (2.1 x 1.6 cm) with skin in the corners: lid row, muted amber either side of the dark pupil, dark amber below. The skin round it is a shade darker.
- Lip scales are back: two pale pixels, one gap.
- Flank bands: straight edges with one half-tone pixel, on a quieter ground.
- Still weak: very close up the pupil is a 2 x 1 pixel block; the ear is a plain dark mark; the hip still folds in Walk.
