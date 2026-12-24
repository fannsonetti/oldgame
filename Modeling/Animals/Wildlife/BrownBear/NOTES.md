# Brown bear (`BrownBear`)

**References** (looked at, nothing downloaded): NPS Katmai photos on Wikimedia Commons, `Category:Ursus arctos horribilis`: "32 Chunk 06292024 (NPS-T Carmack)" (side profile, main source), "428 (Skinny)", "306 July", "308 July"; `Category:Quality images of Ursus arctos`: "Kamchatka Brown Bear near Dvuhyurtochnoe", "European Brown Bear" (head), "Eurasian brown bear", "Bern Bärenpark Bär 190637". Numbers: ielc.libguides.com/sdzg/factsheets/brownbear (shoulder to 1.5 m, tail 6-20 cm, claws 5-10 cm).

**Measurements used** (profile read off the side photo, 173 px = 1 m): hump 1.20, back dip 1.12, croup 1.15, belly 0.41, length nose to rump 2.1 m (round one; see Revision 1), head 0.37 high at the crown and 0.43 across the ruff, muzzle 0.17 high, hind sole 0.33, forepaw 0.17 wide, claws about 6.5 cm (fore) and 3.5 cm (hind).

**Anatomy decisions**: hump over the shoulder blades; dished face (steep brow, concave stop, muzzle slightly upturned); eyes small, close-set, facing forward; round ears low and wide on the skull; plantigrade hind foot with the heel down; forepaws toed in 15 degrees with five separate toes and long pale claws. The lower jaw is modelled skin, split from the muzzle at the mouth corners, with a mouth lining and four canines. Belly, foreleg and thigh fringes are closed wedges with uneven locks.

**Rig**: 29 bones. Root, Pelvis, Spine, Chest, Neck1-2, Head, Jaw, Ear.L/R, Tail1; Shoulder, UpperArm, Forearm, Hand, Paw; Thigh, Shin, HindFoot, HindPaw (.L/.R). Poses: Walk, Graze, Roar.

**Limits**: toes move together; no tongue. Rebuild: `helpers_brownbear.py` (shape, rig, poses), `paint_brownbear.py` (coat).

## Revision 1 (after REVIEW.md)

- Belly saw-blade hem and the stepped leg fringes removed. Left: one long lock behind each elbow and thigh and one in the brisket.
- Hindquarter pulled 0.10 m forward (`warp`), belly line rises 0.10 m into the groin, flank hollowed ahead of the thigh, hump raised (undone in Revision 2), haunch wider, shallow spine furrow over the croup. Length is now 2.03 m.
- Tail shorter, rounder, set into the rump. Brow ridge lifted over a dark socket.
- `Graze` lowers the chest, bends the elbows and brings the nose to the ground. `Walk` and `Graze` are solved with the feet on targets (`planted`), so the sagittal limb angles come from foot positions.
- Still weak: toes move together; no tongue.

## Revision 2 (user feedback)

- Back line: one broad, gentle shoulder rise (peak 1.18) that runs into the back; the separate hump is gone.
- One pixel density on the whole model, head included. Nostrils (`decal`), lip line (`lipline`), teeth and mouth lining are modelled faces of one flat colour (`SOLID`).
- The lip belongs to the upper jaw and stays with it when the mouth opens.
- Weaker than before: the head coat has fewer, larger patches; the mouth lining is one flat tone.

## Revision 3 (user feedback)

- Whole model at 64 texels/m.
- Eyes are drawn in the texture (`draw_eyes`, `wk.eye`), no eye geometry: a 3 x 3 drawing with pupil, one iris texel, a brown lid that falls towards the tear corner, and a soft socket. No glint, no black.

## Revision 4 (independent review: lower jaw in Roar)

- The lower jaw is 7 cm deep instead of 4: mouth line about 2 cm higher, chin 1 to 1.5 cm lower, with a closed chin. This also moves the mouth line of the closed mouth. Nothing else on the head changed; the back line is untouched.
- Chin, cheek and throat are weighted to `Jaw` in steps (rings H5 .82, H4 .72 / .45 at the corner, H3 .42 / .12, H2 .16), so the skin runs from the mouth corner to the throat without a gap.
- Added a tongue, a dark lower lip that meets the upper one at the mouth corner, and larger canines. `tongue` is a flat-coloured region like the mouth lining. This replaces "no tongue" above.
- `Roar` opens the jaw 25 degrees (was 32). Compared with the two bears in the third result of the Commons search "brown bear open mouth" (looked at, not downloaded).
