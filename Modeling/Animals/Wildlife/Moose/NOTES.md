# Moose (bull, *Alces alces*)

**References** (Wikimedia Commons): `Alces_alces_1.jpg` (true side profile, walking bull, full legs), `Alces_alces_2.jpg` (side profile, head and bell), `Moose_superior.jpg` (head, antler shape, pale legs), `Bull_Moose_Portrait_(41410522174).jpg` and `Elgportraet_han_(Alces_alces).jpg` (front of the face, ears), `Bull_Moose_in_Anchorage,_AK.jpg` (rear and palms). Sizes: https://en.wikipedia.org/wiki/Moose (shoulder 1.4-2.1 m, length 2.4-3.1 m), Toronto Zoo (antler span usually 1.2-1.5 m).

**Measurements used** (read off the side photographs, scaled to a 1.95 m hump; the hump top is now 1.97). Belly line 0.95-0.99 (49 % of the height), rump top 1.70, poll 1.89, eye 1.74, lip 1.36, knee 0.54, hock 0.67, fetlock 0.19, bell to 1.06, chest half width 0.31, head length about 0.70, antler spread 1.50, antler tips at 2.48.

**Anatomy.** Hump over the shoulder with a narrow wither section, short barrel that slopes to a low rump, near-straight neck topline, bulbous nose that overhangs the split lower jaw, comma nostrils on the side, flat bell, pale legs to the gaskin and above the knee, long splayed cloven hooves with dew claws. Antlers are closed thin shells: cupped main palm (smooth inner edge, 5 points on the outer edge), a forward brow palm with 3 points.

**Rig** (34 bones, 33 deform). Horse names plus Pastern / HindPastern and Bell. Antlers follow Head. Jaw moves real jaw skin with a mouth lining. Poses: Walk, Graze, MouthOpen.

**Build.** `helpers_moose.py`: all_parts, texture, skin, rig, then `wk.deliver`.

**Known limits.** No teeth or tongue in the mouth. Ears sit partly behind the antler beams from some angles, as on the real animal. Legs have no separate flexor tendon.

## Revision 1

- **Jaw:** the lower jaw is about twice as deep, the chin line runs back under the cheek, and the whole underside of the head follows the Jaw bone, graded into the throat. MouthOpen turns it 18 degrees instead of 24.
- **Graze:** the bull now kneels on its carpal joints, as moose do for low plants, with the muzzle at about 0.07 m. Standing, legs of this length and the short neck cannot reach the ground.
- **Walk and Graze feet:** solved to the ground by `plant` in the helper (hooves within 1 cm; in Walk the right hind is lifted on purpose).
- **Smaller changes:** hump 3.5 cm higher with a dip behind the ears; ears cupped and turned outwards; palms cupped deeper with uneven points, dark burr and shaded back; tail hangs against the rump; hind stocking lower with a fade; dew claws short and tucked in.

## Revision 2 (user feedback)

- **One pixel density** (45 then, 64 since revision 3) on the whole model, head and antlers included. The head was at 90 and the eyes at 153.
- **Nostrils and mouth line** are small modelled faces of one flat colour (`MARKS` in the helper).
- **Back line:** the shoulder hump rises from mid back and falls to the neck in one long curve, top 1.97 m over the shoulder. Revision 1's steep front and back edges are gone (its "3.5 cm higher" hump no longer applies).
- Face paint reduced to large zones: fine lip, cheek and lid lines removed.

## Revision 3 (user feedback)

- **Eyes are drawn in the texture** with `wk.eye` (`EYE` in the helper): 3 x 3 pixels, dark upper lid, brown iris with a one-pixel pupil, paler lower lid. The modelled eye is gone. The lid ledge stays, moved up so it clears the drawing.
- **Density** 64 texels per metre on the whole model, texture 512.
