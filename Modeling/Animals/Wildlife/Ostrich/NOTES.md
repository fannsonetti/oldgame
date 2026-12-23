# Ostrich (male, South African type)

2912 tris, 512 px texture, 96 texels/m on the whole model. Height 2.47 m, 2.05 m bill to tail tip, 0.77 m wide.

## References
- Side profile, plumage layers: https://commons.wikimedia.org/wiki/File:Male_ostrich_posing_in_profile_on_the_grass.jpg
- Upright neck, overall ratios: https://commons.wikimedia.org/wiki/File:Common_Ostrich_(Struthio_camelus)_male_..._(52823651127).jpg
- Bare thigh, white wing patch, buff tail: https://commons.wikimedia.org/wiki/File:Common_Ostrich_(Struthio_camelus)_male_(32404508890).jpg
- Leg angles: https://commons.wikimedia.org/wiki/File:Struthio_camelus_-_Etosha_2014_(1).jpg
- Head: https://commons.wikimedia.org/wiki/File:Cape_Point_Ostrich_Farm_01.jpg
- Feet: https://commons.wikimedia.org/wiki/File:Frontansicht_Füße_Struthio_camelus.JPG and https://commons.wikimedia.org/wiki/File:Beine_eines_Struthio_camelus_2011.JPG
- Leg bones, 12 adult males (femur 30, tibiotarsus 52, tarsometatarsus 46 cm): https://pmc.ncbi.nlm.nih.gov/articles/PMC10401756/

## Measurements used (m)
Plume crown 1.61, belly 0.87, ankle 0.57, white collar about 1.40-1.48, bare neck about 0.9 long and 0.09 thick, head with bill 0.26, eye 0.048, inner toe about 0.25 with its nail.
STANDARDS gives "back 1.35". In the upright photo the plumed back is at about 0.68 of the height, so 1.35 is read here as the back under the plumes; with the plumes the crown is 1.61 (0.65 of the height).

## Anatomy decisions
- One skin shell: body, neck, head, legs. Bill halves, eyes, lids, toes, nails, wings and plumes are closed shells sunk into it.
- The backward-pointing joint at mid-leg is the ankle; the knee is hidden under the plumes at the top of the bare drumstick.
- Two toes: large inner one with the nail, small outer one without.
- Wing = arm slab + black coverts + five white primaries, hanging over the flank. The tail is a drooping whitish-buff fan.

## Rig (25 bones)
Root, Pelvis, Tail, Spine, Neck1-5, Head, Jaw (lower bill and throat skin); per side Thigh, Shin, Tarsus, Toe, Wing, Forearm, Hand.
Positive local X pitches forward / down on spine, neck and head, and swings a leg back.
Poses: Walk, Graze, MouthOpen, WingsOut (display).

## Self-review fixes
Thicker drumsticks; muted bill pink; darker iris and a level, tapered lash lid (it first looked angry); larger white primaries; arched tail fan (it was a flat plank from the side); rump plumes that no longer stick up edge-on; slanted collar; chest plumes; Graze retuned.

## Known limits
- Both toes share one Toe bone. Feathers are rigid, so the plumage does not sway unless Wing / Tail are animated.
- A strongly bent neck shows facets (five neck bones).
- From three-quarter front only a corner of the tail shows.

Rebuild sources: `wip/src/` (exec os5.py inside Blender, then build, weights, wk.unwrap("Ostrich", 96, solid=SOLID, angle=78, gutter=1), rig, poses, paint).

## Revision 1 (after the independent review: PASS, minor items)
Now 2952 tris, 0.773 x 2.097 x 2.47 m.
- Neck: slight S-curve and a thicker base instead of a straight pipe.
- Legs: broader bare drumstick, wider hock.
- White feathers: tail and wing plumes narrowed to points with uneven lengths, tail repainted from buff to off-white.
- Outline: longer, softer rump and belly plumes.
- Nostril: a modelled slit replaces the painted pixel cross.
- Poses: Walk is planted (front foot flat, rear foot pushing off its toes, hips 5.5 cm lower), Graze touches the ground without sinking. Lowest z: Walk -0.002, others 0.
- Still weak: feathers are rigid and the wing coverts are still rounded pads; both toes share one bone; a small light sliver shows on the chest under the wing. No spare triangles are left (limit 3000).

## Revision 2 (user rule: one pixel density on the whole model)
3008 tris, 45 texels/m everywhere at that point.
- Ear openings, brow, gape and nostrils are modelled faces of one flat colour (`FLAT` in os4.py). The top of the lid is skin-coloured now, with only the lash edge dark, so it looks less heavy.
- The painted shin and toe scutes are removed: they were about one pixel each and read as noise.
- Weaker than before: shins and toes are plainer, the edge of the white neck ring is more jagged, the ear is faint.

## Revision 3 (user rule: eyes are drawn, not modelled)
2912 tris, 64 texels/m everywhere at that point. The texture is now 512 px: the feathers do not fit on 256 at this density.
- Eye: 4 x 3 pixels (short lid, then two rows of iris, pupil, pupil, iris), no glint because it blended into the skin. `EYES` and `EYEC` in os4.py. The brow is skin-coloured, pulled in to the head and clear of the drawing.
- The unwrap angle matters: at 78 degrees no eye pixel crosses an island edge.
- Weak: up close the eye is a plain rectangle. Plumage unchanged.

## Revision 4 (finer pixels, rounder eye)
2912 tris (mesh unchanged), 96 texels/m everywhere, 512 px, gutter 1.
- Eye drawn 5 x 4 pixels (5.2 x 4.2 cm) with skin in the corners: lid row, dark pupil 3 x 2, thin brown iris round it. No glint: one texel in a pupil this small read as a notch.
- Cheek, crown and neck: closer colours and a narrower tone range, so no hard grey and pink steps.
- Still weak: very close up the eye outline is still stepped; the plumage is unchanged.
