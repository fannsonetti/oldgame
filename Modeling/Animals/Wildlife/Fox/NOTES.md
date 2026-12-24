# Fox (red fox)

2600 tris, 256 texture at 96 texels/m everywhere. See check.json for exact figures.

## References (viewed on https://en.wikipedia.org/wiki/Red_fox , nothing downloaded)
- Side profile, walking fox in grass: from the page's behaviour / colour galleries (I judged it by eye; the exact Commons file name was not recorded).
- Standing fox in snow (stockings, bib, brush, ears): same page, subspecies gallery, file name not recorded.
- Face: https://commons.wikimedia.org/wiki/File:Portrait_of_a_red_fox_in_Rautas_fj%C3%A4llurskog_(4%C3%973).jpg
- Two foxes touching muzzles (head profile, black ear backs): same page.

## Measurements used
Side photo traced at 1000 px width, facing right: y = -(px - 480) * .0009, z = (565 - py) * .001. That fox is in mid stride, so only its body line and head were used; legs were stood under it with the standing photo's leg share (about half of shoulder height).
Shoulder about .40, nose to rump .69, brush .40 along its curve and .13 thick; 0.99 m overall as it hangs, 1.09 stretched. Ear tips at .53. Eye spacing, head width and ear height were read from the standing photo against its shoulder height.

## Anatomy decisions
- Upper and lower jaw are separate closed snouts on a shared corner edge (`split_mouth`), so the mouth really opens; lining is painted. The dark lip line is a thin face strip of its own.
- Cheek ruff is a fold of skin with two rows of tufts over it. Ears are cupped, black behind, dark warm inside with a cream rim.
- Eyes are drawn in the texture: dark lid, amber iris, one-texel pupil, tear mark.
- Four toes with dark claw tips per paw. The dewclaw is left out.

## Rig (32 bones, 31 deform)
Root, Pelvis, Spine, Chest, Neck1-2, Head, Jaw, Ear.L/R, Tail1-4, Shoulder, UpperArm, Forearm, Hand, Paw, Thigh, Shin, HindFoot, HindPaw (.L/.R).
Poses: Walk, Sniff, MouthOpen.

## Revision 1 (independent review)
- Slivers thinner than a texel are now filled by the kit's `paint` itself (the old `mend` helper is gone). Always repaint through `paint()`.
- Head and neck lifted 6.6 cm on a sloped neck, deeper chest front, dip behind the withers, rise at the croup.
- Ears shorter and thicker, dark warm inside, narrow cream rim, black outer edge.
- Brush longer and rufous, dark hairs mostly underneath, larger off-white tip.
- Sniff rebuilt (chest, neck, counter-rotated head, legs solved onto the ground): nose about 2 cm up. Walk has three grounded paws.
- Uneven cheek tufts, warmer whites, thicker lower jaw with its hinge further back.

## Known limits
- No teeth or tongue geometry.
- At 96 texels/m a texel is about 1 cm, so drawn hair clumps are three or four texels wide and look like short dashes close up.
- The eye is three texels wide, slightly larger than life; the cheek edge is stepped.

## Revision 2 (user: one pixel density, no abrupt humps, drawn eyes)
- 96 texels/m on the whole model (regions 91-101).
- Modelled eyes and brow wedge removed; eye drawn with `wk.eye` on a flat UV island (`socket`). Nostrils and lip line are flat-coloured faces.
- Croup 5 mm lower and the brush root sunk into the rump, for a smooth back line.
- Head noise coarser, ear inside simpler.

## Revision 3 (user: visible fur)
References (viewed, nothing downloaded), winter red foxes in snow: https://commons.wikimedia.org/wiki/File:Vulpes_vulpes_ssp_fulvus.jpg , https://commons.wikimedia.org/wiki/File:Vulpes_vulpes_ssp_fulvus_6568084.jpg , https://commons.wikimedia.org/wiki/File:Vulpes_vulpes_ssp_fulvus_6568085.jpg
- 80 tufts (`fur()`): cheek ruff in two rows, layered chest bib, neck, nape, shoulder, belly edge, elbow, back of the thigh, inside of the ears, and five rows round the brush. Each is a closed flat wedge of 10 tris with its root sunk in the skin and the weights of the skin under it.
- Brush rebuilt fuller, ending in a longer pointed white tip; rust, then dark brown, then white.
- Neck and back pushed out by 2-9 mm (`puff()`).
- Drawn fur: long staggered clumps along the lie of the coat, darker root and lighter tip; short on the face and upper legs, none on the dark stockings.
- Overall 0.198 x 1.018 x 0.528 m (was 0.168 x 0.994 x 0.528).

Scripts: `build_fox.py`, `fur_fox.py` (fur, repeatable; `puff` ran once), `paint_fox.py`, `rig_fox.py` (all use `../Bison/helpers_bison.py`).
