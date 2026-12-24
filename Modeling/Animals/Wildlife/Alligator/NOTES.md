# Alligator (American, *Alligator mississippiensis*), large adult male

## References
- Record-male morphometrics (TL 450, SVL 239, head 61, tail girth 122 cm): https://eaglehill.us/SENAonline/articles/SENA-14-3/50-Brunell.shtml
- Photographs on Wikimedia Commons: `File:Brookfield_zoo_fg06.jpg` (three-quarter, colour, tail bands, cheek), `File:American_Alligator.jpg` (from above: scute rows, limbs, snout width), `File:White_Alligator.jpg` (head profile, jaw line), `File:Alligator.jpg` (open mouth), `File:Alligator_Tail.jpg` (crest)

## Measurements used (scaled to 3.6 m)
Head 0.49, snout to hind limb about 1.9, tail 1.65 (46 %). Snout width 0.21 behind the nostrils, 0.33 across the jaw angles. Belly width 0.60, body height 0.39. Tail base 0.31 high and 0.32 wide, then a blade 0.29 high by 0.13 wide halfway, resting on the ground from y = 1.25. Belly clears the ground by 5 cm at the lowest: a low standing walk, limbs sprawled and semi-erect.

## Anatomy decisions
- One shell for trunk, neck, tail, four limbs, skull and jaw, with a real mouth: skull and jaw are two closed tubes that share a throat row. Broad U snout, raised nostril bulb, raised brow over the eye, dished forehead between the eyes, wavy jaw margin.
- 28 upper teeth outside the lower jaw, visible when shut (no exposed fourth lower tooth, which would be a crocodile); lower teeth close inside.
- 5 front toes free, 4 hind toes webbed, claws on the inner three of each foot only.
- 10 staggered rows of keeled scutes, 6 across, the two central rows larger with a real ridge line, plus nuchal and post-occipital clusters. Double tail crest converges to a single crest halfway down the tail.
- Colour: grey olive-black back, olive flanks, cream throat and belly, faint broken pale bands on the tail, painted scale rows.

## Rig
Root; Pelvis, Spine, Chest, Neck1, Neck2, Head, Jaw; Tail1-8; per side UpperArm, Forearm, Hand, Fingers, Thigh, Shin, HindFoot, HindToes. 32 bones. +X on Jaw opens; local Z swings limbs, spine and tail sideways. Poses: `MouthOpen`, `Walk`, `Swim`.

## Rebuild
`wip/gator1.py` (body, head, jaw), `gator2.py` (limbs), `gator3.py` (scutes, teeth, tongue), `gator7.py` (nostrils, ear slits, lip line), `gatoruv.py`, `gator4.py` (rig), `gator5.py` (poses, feet planted by `plant.py`), `gator6.py` (paint). `helpers_alligator.py` holds the shared functions.

## Limits
2926 tris: near the 3000 ceiling, of which 552 are scutes. Toes move as one group per foot. Flank scales are painted, not modelled. Eyelids do not close.

## Revision 1
- Tail: the underside now drops from the hips and rests on the ground over its rear half; deeper blade section, thicker root; tail bones follow it.
- Values: back, flank, limbs and scutes one to two tones lighter, pale underside carried higher and up to the jaw, stronger tail bands, neck blended into the head.
- Scutes: fewer, longer and lower, with a ridge instead of a point; tail crest lower and longer.
- Teeth vary in length, lean and size, duller ivory. Snout tip about 13 % wider. One more ring at shoulder and hip.
- `Walk`: planted feet lie on the ground (within 5 mm), the swinging pair is lifted about 4 cm.

## Revision 2
- One pixel density: 64 texels/m on every part. The long body needs a 512 texture for it (12 % used).
- Eyes are drawn in the texture with `wk.eye` (rows and colours in `gatoruv.py`): 3 texels (4.7 cm) wide, yellow iris, vertical slit pupil two texels high, lid in a dark skin tone. `../Lynx/wip/drawn_eyes.py` gives the skin round the eye its own level UV island first.
- Nostrils, ear slits and the lip line are small modelled faces of one flat colour (`gator7.py`). The pale upper lip is a soft zone instead of a stripe.
- To stay under 3000 tris the outer scute row has half as many, longer scutes, and the tail crest and tongue lost one row each.
- Weaker than the denser head of revision 1: no glint and no pale lower eyelid.
