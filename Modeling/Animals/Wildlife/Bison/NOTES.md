# Bison (American bison bull)

2358 tris (horns and wool locks included), 512 texture at 64 texels/m everywhere. Hump 1.81 m; forelock to rump about 2.95 m, 3.07 with the hanging tail; horn span 0.94.

## References (viewed on Wikipedia / Wikimedia Commons, nothing downloaded)
- Side profile: https://commons.wikimedia.org/wiki/File:Waldbison_Bison_bison_athabascae_Tierpark_Hellabrunn-13.jpg
- Front, wool step: https://commons.wikimedia.org/wiki/File:American_bison_k5680-1.jpg
- Long plains bull: https://commons.wikimedia.org/wiki/File:Bison_bison_Wichita_Mountain_Oklahoma.jpg
- Skeleton: https://commons.wikimedia.org/wiki/File:Bison_skeleton_at_MAV-USP.jpg
- Bull shoulder 1.67-1.86 m, total length about 3.4 m with tail: from search summaries of Mammals of Texas online and Mammalian Species 266.

## Measurements used
Traced on the side photo (1000 px wide): y = (px - 630) * .0039, z = (583 - py) * .00342. The length scale is stretched about 14 %: the photographed zoo bull stands shorter than the 3.1 m target.
Hump top at y -.70 to -.90, ahead of the forelegs; tail head 1.39; belly .62; brisket .45; poll 1.45; muzzle .63. Half widths: chest .45, loin .35, haunch .34, mop .31, cheek .23, muzzle .13 (from the front photo).

## Anatomy decisions
- Wool is geometry: the cape ends in a raised ragged step behind the shoulder; leg chaps end in a hem over the cannon; mop, fringe, beard and dewlap are closed locks sunk in the skin.
- Cloven hooves: two closed toes per foot. Eyes are drawn in the texture.
- Limbs loft out of the torso, one shell.

## Rig (31 bones, 30 deform)
Root, Pelvis, Spine, Chest, Neck1, Neck2, Head, Jaw, Ear.L/R, Tail1-3, Shoulder, UpperArm, Forearm, Cannon, Hoof, Thigh, Shin, HindCannon, HindHoof (.L/.R). Hoof bones include the pastern.
Poses: Walk, Graze, MouthOpen.

## Known limits
- The mouth has no inside: the jaw stretches the skin at the lip line, good to about 16 degrees.
- In Graze the muzzle hovers about 6 cm and the beard tips about 1.5 cm above the ground; elbows and pasterns bend so the hooves stay planted.
- The eye hardly shows from straight ahead.
- Seen from straight ahead the beard and brisket stay very dark.

## Revision 1 (independent review)
- Slivers thinner than a texel are now filled by the kit's `paint` itself (the old `mend` helper is gone). Always repaint through `paint()`.
- Graze rebuilt: chest, neck base and counter-rotated head, front legs solved onto the ground (`plant` in the helpers). Walk now has three grounded feet.
- Hump is a dome with its crest over the forelegs (was a plateau); the wool edge lies flush and runs out in painted tufts; tan darkened.
- Poll domed above the horn bases; horns thicker, rooted at the sides of the forehead, curving out, up and in.
- Face, mop and eye surround lightened; side fringe shortened.
- Belly line rises to the flank, rump narrower, hooves wedge-shaped, tail closer to the rump, beard shorter.

## Revision 2 (user: one pixel density, no abrupt humps, drawn eyes)
- 64 texels/m on the whole model (regions 61-66).
- Hump, neck and back are one long curve from the side.
- Modelled eyes and brow wedge removed; eye drawn with `wk.eye` on a flat UV island (`socket`). Nostrils and lip line are flat-coloured faces.
- Graze: head nearer vertical, beard clear of the ground.
- Unwrapped with gutter 2.2. 20 texels are still shared by two parts of the same dark wool; not visible.

## Revision 3 (second independent review)
- Eye redrawn four texels wide: lighter lid, dark brown iris, dark pupil with a dim glint, on a slightly lighter patch of skin. The coat behind the hump is mixed in tufts, but a faint straight edge remains in the pure side view: it is the wool step in the mesh.
- Not changed: the head angle in Graze. Tilting the chin forward would put the beard back into the ground.

Scripts: `helpers_bison.py`, `steps_bison.py` (first head and wool pass; later edits are in the mesh only), `paint_bison.py`, `rig_bison.py`, `rev1_bison.py` (revision 1, ran once), `rev2_bison.py` (revision 2: crest, marks, unwrap, graze).
