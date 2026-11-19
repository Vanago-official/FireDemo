# FireDemo — one-page GDD

## Pitch
You are a hopeless firefighter. The hose fights back harder than the fire.

## Core loop
Fire spreads through flammable objects -> grab the hose -> aim the stream ->
fight recoil -> extinguish everything before the timer ends.

## Controls (draft)
- WASD move, mouse look, Space jump
- LMB spray water (hold), RMB brace (less recoil, slower movement)
- E grab / drop hose

## Fire rules (draft)
- Each flammable object: Fuel -> Burning -> BurntOut.
- Burning objects heat neighbours within radius; at threshold they ignite.
- Water lowers heat; heat below threshold -> extinguished (steam VFX).

## Hose rules (draft)
- Chain of rigidbody segments with joints; nozzle has recoil force while spraying.
- Recoil above player grip strength -> hose escapes and flails until regrabbed.

## Win / lose
- Win: all fires out. Lose: timer ends or house burnt over X%.

## Open questions
- Co-op needed? Deadline?
