# Raven (common raven, *Corvus corax*)

**References** (Wikimedia Commons): `Corvus_corax_in_puddle_at_Bonny_Doon_Beach.jpg` (side profile, folded wing), `Tower_Raven_(Poppy)_closeup.jpg` (bill, bristles, eye, hackles), `Corvus_corax_Algonquin_Park_in_flight.jpg` (wing plan, primaries, wedge tail). Sizes: Johnston & Williamson, Wilson Bulletin 72 (wing 380-441 mm, tail 212-242, tarsus 65-69, bill depth 26-28), Willett 1941, Auk (culmen about 77 mm).

**Measurements used.** Length 0.64, span 1.25, wing chord about 0.41, tail feathers 0.238 (centre) to 0.172 (outer), tarsus 0.063, bill 0.075 from the feathering with a depth of about 0.036 at the feathered base, crown at 0.319, body half width 0.079. Wing tips from the flight photograph: P7-P8 longest, P10 0.09 shorter, secondaries end 0.21 behind the leading edge.

**Anatomy.** The bill is split at the gape: arched upper half with a hooked tip, narrower lower half on the Jaw bone, mouth lining. Nasal bristles over the first half of the culmen: a thin mat laid on the bill in a dark painted zone. Low throat hackles, see Revision 7. Wings and tail: see Revision 3. Three toes forward and one back, with claws.

**Rig** (52 bones). Body chain, Jaw, legs with Thigh / Shin / Tarsus / Toe, wing with Wing / Forearm / Hand, feather bones Scap and Tert (tertials), Sec1-3 (secondaries), PriA, PriB, Pri5-Pri10 (primaries), tail Tail / TailA / TailB. Bind pose has the wings extended. Poses: Folded (standing), Extended (glide, legs tucked). Feather bones also carry small moves, so a runtime fold should copy both rotation and position.

**Build.** `helpers_raven.py`: all_parts, skin, rig (solves both poses), texture, then `wk.deliver`.

**Known limits.** Eight drawn tail feathers instead of twelve. In-between frames of the fold were not checked.

## Revision 1

- **Folded wing:** the stretched covert skin and the loose covert quills are gone. Two smooth rigid shells replace them: the shoulder one rides on Wing, the arm one on Forearm. Every primary has its own bone, so the hand closes into one pointed bundle that reaches past the rump to about 5 cm short of the tail tip. Secondaries are parallel, with stepped tips. The shells lie against the body in front view.
- **Bristles:** the wedge is now a thin mat snapped to the bill surface, with the rest painted on.
- **Paint:** scattered light and dark texels removed from coverts and flight feathers; bluer, lighter crown and back.
- **Smaller changes:** legs and toes about 30 % thicker; more and narrower throat hackles; slimmer rump.

## Revision 2 (user feedback)

- **One pixel density:** 128 texels per metre on the whole model. Before, the body had 96, the bill 230 and the eyes about 860.
- **Gape line** is a small modelled strip of one flat colour (`MARKS` in the helper). Bristle streaks and lid lines are gone, because a 0.8 cm texel cannot draw them.
- **Primaries** are all blue-black like the rest of the wing.
- **Tail:** in the folded pose the outer feathers are tilted up to meet the middle pair, so it closes to one blade from the side.

## Revision 3 (user feedback: new wings, drawn eyes)

- **Wings** rebuilt with the Eagle's method: three closed cambered shells per side, tertials (T) over secondaries (S) over hand (P). Feathers are drawn in the texture on both sides. Only P6-P10 are separate rounded fingers; they share their root vertices with the hand, so there is no gap. The older quills and covert shells of revisions 1 and 2 are gone.
- **Paint:** blue-black vanes with a one-pixel darker rear edge and a slightly lighter front edge, covert rows with quiet lighter tips. Below, near-black coverts and greyer flight feathers. Neck, head and body share one calm blue-black; the brown and blue patches are gone.
- **Fold:** see Revision 4. `FOLD` and `HAND` in the helper say where each feather bone lies. The upward curve of the finger tips is laid flat in this pose.
- **Tail:** one closed fan of 8 drawn feathers, wedge-shaped (0.238 in the middle, 0.172 outside). Closed, the wing tips lie on it.
- **Body:** back half slimmer and rump lower, so the folded wings lie on it.
- **Eye** drawn with `wk.eye` (`EYE` in the helper), see Revision 4. The small modelled brow is gone.
- Compared with `Corvus_corax_in_puddle_at_Bonny_Doon_Beach.jpg` (folded) and `Corvus_corax_Algonquin_Park_in_flight.jpg` (spread, from below).

## Revision 4 (folded wing, eye)

- **Fold:** one teardrop. The feathers of T and S converge towards the tail and end on the rump, higher ones further back, so the ends form a slanting line. T overlaps the upper edge of S, so no body shows between them. The hand starts further back, under S, and its primaries run on as one narrow stack along the tail, about 3 cm short of the tail tip. Shapes of the open wing and its paint are unchanged.
- **Body:** back half reshaped so the shells lie on it: flank narrower at the thigh, rump lower and a little wider, long undertail coverts (their tip follows the Tail bone).
- **Eye:** 2 x 2 pixels, black with one black-brown pixel. A glint was tried and left out: one pixel is 8 mm, so it read as a grey patch.

## Revision 5 (256 texels/m, round eye)

- **Density:** 256 texels per metre on the whole model, texture 512 (replaces the 128 of Revision 2). The drawn feather lines keep their width of 1/128 m, so they are two pixels wide with cleaner edges; no detail was added.
- **Eye** (replaces Revision 4): 4 x 4 pixels with the corners left as skin, about 16 mm. Black-brown iris, black 2 x 2 pupil, one grey glint pixel inside the pupil.
- **Bill:** flat tones without a painted gradient, which had broken into loose dark pixels along the lower half.
- **Primaries:** quieter feather edges on the upper side of the hand shell (`HANDTOP`), because the ten feathers lie squeezed together on the tail when folded.
- Shapes, rig and poses unchanged.

## Revision 6 (folded wing as one tapered shape, thigh, throat)

- **Hand in the fold:** `HAND` now holds two rails, one for the inmost and one for the outmost primary; the others are spread between them. At its front the stack is as tall as the rear edge of the secondaries, and it narrows to one tip about 3 cm short of the tail tip. This replaces the narrow stack of Revision 4, most of which lay hidden inside rump and tail.
- **T and S** keep a broad slanting rear edge instead of closing to separate rounded lobes, and their ends lie lower on the rump.
- **Tail in the Folded pose** sits 2.4 cm lower and tilts down 2 degrees, so the primaries lie on top of it. The Tail bone therefore also carries a move. The bind pose and the open tail are unchanged.
- **Body:** rump slimmer and lower, inside the folded hand.
- **Finger tips:** upward curve halved (`LIFT` .044 to .022), because a strong curve made a knob at the end of the folded wing.
- **Thigh** slimmer and toned like the belly at its top, so it no longer reads as a block.
- **Throat:** 13 longer pointed hackles in two rows that stand off the neck.
- **Paint:** hand and fingers share one vane tone; fingers have flat tones, because a gradient broke into dots there.

## Revision 7 (wing tip on the tail, one rear edge, throat)

- **Tertials and secondaries** end lower, on the root of the primaries, so the upper outline runs into the wing tip without a lobe. The tertial shell is thinner at its rear end. A feather-thin step remains.
- **Primaries** (`HAND`) lie flatter and clearly above the tail. The tip ends about 3.5 cm short of the tail tip, at roughly 85 % of the tail length (measured on the side render). The short inner primaries are tucked under the tertials.
- **Tail in the Folded pose:** 3 cm lower than at rest and tilted down 1 degree, slightly wider than the two wing tips, so it frames them from behind and above.
- **Paint:** primaries a little lighter (`HANDTOP`), upper side of the tail darker (`TAILTOP`). This also shows with open wings: the fan is darker than the wings.
- **Throat** (replaces Revision 6): 18 short hackles whose roots sit in the neck surface and whose tips lift under 2 mm.
- **Known limits:** the wing tip is blunt rather than needle-sharp from the side; the dark feather edges on the folded primaries look slightly saw-toothed from behind; a small corner of an inner primary shows beside the far wing in the back view. In-between frames of the fold were not checked.
