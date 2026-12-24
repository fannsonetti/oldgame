# Giant desert hairy scorpion (`Scorpion`, *Hadrurus arizonensis*)

**References** (looked at, nothing downloaded), Wikimedia Commons: `Category:Hadrurus_arizonensis` ("Skorpion fg01" top view, "Skorpion fg02" front three-quarter, "Giant hairy scorpion, Twentynine Palms 2821" UV side view with the tail curve and leg joints, "Giant hairy scorpion 05" dark back, pale plate edges) and `Category:Androctonus_australis` ("03.JPG", "Pregnant female", "Yellow fat-tailed scorpion 3" posture, "pièces buccales" carapace, eye tubercle, chelicerae). Segment ratios: Androctonus table in PMC9587716 (carapace 8.7-9.8 mm, metasoma I 6.7-7.8, V 10.7-11.7; segments lengthen towards the sting). *Hadrurus* total length 100-127 mm; the standards ask for 0.14 m.

**Measurements used**: chelicera to sting stretched about 0.14 m, posed 0.117 long with pincers, 0.069 wide across the legs, 0.052 high; metasoma 10.0, 10.6, 11.4, 13.4, 18.6 mm; legs 25 to 40 mm reach, longest at the back.

**Anatomy decisions**: carapace with raised tubercle and two median eyes, one mark per side for the lateral group; seven overlapping tergites; pectines; five tail segments with keels, telson bulb and curved sting; chelicerae with two fingers; pedipalp = trochanter + femur, patella, chela with fixed and movable finger. Legs: femur, patella, tibia, tarsus, standing on the tarsus tips. Dark back, pale rear plate edges, pale crescent before the eyes, tan limbs, brown fingers. Each segment is a closed shell with its end tucked into its neighbour.

**Texture**: 256 px, 512 texels/m everywhere (see Revision 2). `repack()` replaces the kit's packing, which leaves islands too close, so colours bleed between them.

**Rig**: Root, Head (the prosoma); Meso1-7, Meta1-5, Telson in a chain; per side Chelicera, PalpFemur, PalpPatella, Chela, ChelaFinger, Leg1-4 Femur/Patella/Tibia/Tarsus. All plates rigid (one bone per vertex). Poses `Strike`, `Walk`. `check_overlap.py` tests limbs, pincers and tail against each other.

**Limits**: the bristles of the living animal are left out; each leg has four segments (coxa and trochanter are hidden, the tarsus is one piece); trochanter and femur of the pincer arm move as one bone. Rebuild: `helpers_scorpion.py`, `paint_scorpion.py` (build, do_rig, wk.unwrap(SP, 512, solid=SOLID, angle=25), repack(512, 256, 4), do_paint).

## Revision 1 (after REVIEW.md)

- Chela: swollen hand about 1.85 times as deep and wide as the patella, two shorter curved fingers that meet at the tips. The ratio follows the review (1.8-2); it was not measured from a photograph.
- Median eyes cut to about 2/3 (0.68 mm radius) and half sunk into a rounded tubercle; lateral eyes flush with the front corners.
- `Strike`: body lifted 3 mm and pitched up, abdomen arched, sting in front of the head, both chelae raised, rolled and open 34 degrees. `Walk`: alternating tetrapod. In both, `stance()` solves every leg so the planted tarsi stay on their footholds.
- Legs taper from a swollen femur, knees at four different heights. Plate edges use a darker tone that fades to the sides, broken at the midline.
- Texture sheet left half empty on purpose: density is fixed by STANDARDS.md. A 128 px sheet does not fit with safe gutters.

## Revision 2 (user feedback)

- One pixel density, 512 texels/m, on the whole model, carapace and chelicerae included.
- The dark tips of fingers, chelicerae and sting are flat-coloured faces (`SOLID`). (The modelled eyes of this round were replaced in Revision 3.)
- `repack()` leaves the solid regions out and gives them the kit's swatches.
- Weaker than before: the carapace pattern has bigger steps.

## Revision 3 (user feedback)

- Eyes are drawn in the texture (`draw_eyes`, `wk.eye`), no eye geometry. At 512 texels/m each eye is one texel (2 mm): black on each side of the tubercle, dark brown on each front corner. The two lateral ocelli per side share one texel.
- The tubercle has a flat top and one steep side per eye. `repack()` slides the eye islands by part of a pixel so the texel sits on the eye. Unwrap with angle=25.
