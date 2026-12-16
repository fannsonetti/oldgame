"""Eating: the right hand carries held food to the mouth, bites, pulls it away, chews and takes a second bite. 30 fps,
48 frames (1.6 s), male Avg scale. Starts and ends on Unarmed_Idle_Relaxed frame 0; gameplay mirrors it for the left hand.
Reference: eating a drumstick or a strip of meat from the fist while standing. The forearm rolls one way only, from
thumb-forward to thumb up and out, so the food never spins; the elbow swings forward and stays below the shoulder; the palm
faces the mouth, the head dips to meet the food and lifts as the bite comes away.
Contact (food at the lips, where gameplay consumes it): frame 18.

The Prop grip is the middle of the food. It stays in front of the lips by the food's own thickness (FOOD), never in the
face, and its top leans away so that a long cut clears the brow. clips() takes how far the lips are from the body's
midline because the female face is flatter than the scaled male one."""
from clips_unarmed import relaxed

HOLD = (60, 35, 12)     # fingers, thumb fold, adduction: closed loosely round a handful
FOOD = .070             # half the thickness of a usual mouthful, and room for the knuckles on the broad face
LIPS = {'.M': .203, '.F': .139}  # metres in front of the midline at male scale, head dipped


def hand(grip, shaft, palm, pole, shrug=(2, 4)):
    return dict(curl=HOLD, grip=grip, shaft=shaft, palm=palm, pole=pole, roll_free=15, shrug=shrug)


def key(chest, look, right):
    k = relaxed(0)
    k.update(spine=(-1, 1 + chest * .5, 0), chest=(-1, 1 + chest * .5, 0), look=(0, look), R=right)
    return k


def clips(body='.M'):
    front = -(LIPS[body] + FOOD)
    bite = lambda away=0., down=0.: hand((-.015, front - away, 1.465 - down), (-.6, -.35, .8), (-.25, .95, .18), (-.21, -.43, -.88))
    chest = lambda: hand((-.09, front - .10, 1.33), (-.3, -.4, 1), (.45, .85, .2), (-.3, -.1, -.95))
    return {'Eat_Food': dict(loop=False, keys=[
        (0, relaxed(0)),
        # 6 the elbow bends, the fist rises thumb-up in front of the right hip, upper arm still hanging
        (6, key(1, -5, dict(curl=HOLD, fk=((-.16, -.22, -.97), (.12, -.93, -.2), 0, 0, 0), shrug=(1, 2)))),
        # 12 the elbow swings forward, the fist comes up in front of the chest, the head begins to dip
        (12, key(2, -8, chest())),
        # 18 BITE: food at the lips, head down to meet it
        (18, key(7, -14, bite())),
        # 23 the head lifts as the hand pulls the bite away
        (23, key(2, -3, bite(.05, .04))),
        # 28 chew, fist resting below and in front of the chin
        (28, key(2, -3, bite(.07, .08))),
        # 33 second bite
        (33, key(6.5, -13, bite())),
        # 38, 43 the arm lowers the way it came, so a long cut passes in front of the face and chest
        (38, key(2, -6, chest())),
        (43, key(1, -4, dict(curl=HOLD, fk=((-.16, -.22, -.97), (.12, -.93, -.2), 0, 0, 0), shrug=(1, 2)))),
        (48, relaxed(0)),
    ])}


CLIPS = clips()
