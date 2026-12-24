# Mallard drake (`Mallard`)

**References** (looked at, nothing downloaded), Wikimedia Commons `Category:Anas platyrhynchos (male)`: "Driveway Duck (3865710933)" (standing side view, main profile), "Duck on the Lawn", "Anas platyrhynchos D81 7886" (folded wing, stern), "Anas platyrhynchos m Humber Bay Park Toronto" (head, curls); `Category:... (wings spread, male)`: "Landing", "Flickr law keven Happy Feathery Friday", "Carcassonne Colvert 20", "Walking on water", "Mallard drake BDT6977" (spread wing, speculum). Numbers: BTO BirdFacts (male wing 281 mm, range 265-295), Wikipedia via search (bill 44-61 mm, tarsus 41-48 mm, wingspan about 0.9 m).

**Measurements used**: length 0.58, wingspan 0.90, standing height 0.32, body 0.16 deep, bill 0.053, tarsus 0.045, wrist to wing tip 0.26.

**Anatomy decisions**: boat-shaped body, legs set just behind the middle, S neck, round cheeks; bill broad at the tip with nail, nostrils and gape, lower mandible modelled and moved by Jaw. Wing: 10 primaries, 8 secondaries (speculum: white, black, blue, black, white), 4 long tertials (see Revision 3 for how they are built). Scapulars and the flank side pocket are body feathers; the folded wing slots between them, as on the live bird. Seven-feather tail fan (Revision 3) and two curled black coverts. Three front toes with webs, small hind toe.

**Rig**: Root, Pelvis, Spine, Tail, Neck1-3, Head, Jaw; Thigh, Shin, Tarsus, Toe; Wing, Forearm, Hand, Prim1-5 (two primaries each), Sec1-3, Tert1-2 (.L/.R). Bound with level spread wings. Poses `Folded`, `HalfFold`, `Extended`.

**Limits**: see Revision 3 for the fold. The three front toes move together. Rebuild: `helpers_mallard.py`, `paint_mallard.py`.

## Revision 1 (after REVIEW.md)

- Folded wing rebuilt as layers on the skin: `surf()` gives points on the body section; scapulars and flank pocket are shells wrapped on it (`wrap`) with sunk edges; the arm bones and covert plates lie inside them; speculum, tertials and primary tips are laid on the skin behind (`solve_at`). Nothing stands off the body.
- Extended wing: scapular shell now covers the shoulder, so the wing leaves the body without a gap; covert plates are cambered and longer in the chord; tertials lie in the plane of the secondaries, broad and overlapping.
- `Tert` split into `Tert1`, `Tert2` so the tertials can follow the back (43 bones); Forearm and Hand are no longer connected bones, so their small Folded offsets work. In `Folded` the arm bones move up to about 30 mm and the feather bones up to 80 mm from their unfolded place (heads slide under the shells).
- Curls low and tight on the tail base, webs and toes thicker, chestnut fades into the grey flank over one tone.
- Still weak: a straight blend between the two poses passes plates through the shells; the wing is sculpted for these two poses only.

## Revision 2 (user feedback)

- (Now 256, see Revision 4.) One pixel density, 128 texels/m, on the whole model, head, bill and feathers included.
- Flat-coloured modelled faces (`SOLID`): eyes (`B.eye`), nail, nostrils, gape line, white collar, the white covert bar and the black and white end bands of the speculum. The speculum is therefore clean in both poses.
- Six broader secondaries per wing in place of eight (two per `Sec` bone). Body rings N0 and N1 moved so that the band between them is the collar.
- The bill is its own closed shell set against the closed head: bill and head share no texels, so the feather edge is clean.
- The three innermost primaries have one segment instead of two; the curls lost a station.
- Weaker than before: fewer tones on head and bill, webs and toes one tone, no black line ahead of the speculum.

## Revision 3 (new wings by the Eagle's method, drawn eyes; replaces the wing, tail, speculum and eye notes above)

- Each wing is three closed cambered shells: tertials (T) over secondaries (S) over hand (P), with shallow scallops behind. No separate feathers and no fingers: the ten primaries close into one pointed tip.
- Feathers are drawn in the texture (`plume`): three rows of grey-brown coverts, feather edges one texel dark. The speculum is five straight bars (white, black, blue, black, white) measured in texels from the trailing edge; `square()` lays the secondaries on the pixel grid so they stay straight. Underside pale, as its own regions (wund*, tund).
- Fold: every line between feathers rides on a feather bone; `FOLD` says where each lies on the body skin (y, angle, height). The flank shell covers the lower wing edge, the scapular shells meet on the midline, the tertials meet behind them, the primary tips end over the rump.
- `HalfFold` is a breakdown pose between the two. Animate Folded > HalfFold > Extended: a straight blend from Folded to Extended pulls the hand off the secondaries. The halfway points of both steps were rendered once (wip/blend.png); other in-betweens were not checked.
- Tail: one closed fan with seven drawn feathers, plus the two black curls.
- Eye drawn with wk.eye (drawing in Revision 4) on its own upright UV island (`cheeks()`), the same on both sides. Collar, body and neck are three closed shells with coincident rims, so the white ring has a clean edge. Remaining flat-coloured faces: nail, nostrils, gape line.
- Compared with the spread-wing drakes in `Category:Anas platyrhynchos (wings spread, male)`.
- Still weak: the rear edge of the folded speculum is slightly ragged where it meets the flank; in HalfFold the tertials bunch into a narrow strip.
- Rebuild: `build`, `do_rig`, `wk.unwrap("Mallard", 256, solid=SOLID)`, then `square()`, `cheeks(EYE_ROWS)`, `do_paint()`. Without the two UV steps the speculum steps and the eyes differ left and right.

## Revision 4 (256 texels/m, round eye)

- Whole model at 256 texels/m, texture 512. Shape, fold, rig and colours as in Revision 3; the bar widths in metres are the same.
- Eye: 4 x 4 texels with the skin left at the corners, dark brown iris, 2 x 2 black pupil, one dim glint texel inside it. That is 15.6 mm wide, not the 11-12 mm asked for: 3 texels (11.7 mm) were tried in two versions and read as a cross, because pupil and glint do not both fit.
- The finer pixels only sharpen edges: speculum bars, coverts, every primary now has its own one-texel edge instead of alternating tones, brown leading edge below the hand.
