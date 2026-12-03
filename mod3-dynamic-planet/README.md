# Mod 3 — Dynamic Planet

*Oxygen Not Included: now with actual reasons for the oxygen to be not included.*

Mod 3 adds Mars: a planet with its own cluster, its own day and a real environment. The sky is
thin carbon dioxide, about 2.47 kPa, that fills every cell open to it. The sun rises and sets,
the ground takes in its light by day and sheds heat to the sky by night, and the air at the
surface swings from about 293 K at noon to about 220 K at midnight. The simulation does the
work through the SDK's replacement SimDLL; this mod supplies the planet.

In Beta 1 the part of Mars that is ready to play is the landing and the first cycles after it.
Everything past that point works, but it is still being built and balanced and may change
between releases.

## What you get in Beta 1

- **A new way to start.** Pick **ASTRONAUT** on the game mode screen and the Mars cluster on
  the destination screen. The screen lists what the crew lands with.
- **The landing.** The game opens with a welcome message. After it the lander comes down, its
  engines firing, and crashes into the ground. It makes a crater, throws out the soil, and
  comes to rest in the hole it made. The camera then moves into the cabin.
- **The lander.** The crew starts sealed inside the lander's cabin, with suits hanging in their
  docks, an airlock that cycles to the thin outside air, a scrubber, and enough oxygen and
  power for the first cycles. With Mod 6 installed, the rocket's other modules are decks you can
  walk to through hatches. With Mod 5 installed, the scrubber and the airlock run on IC10 chips
  you can read and reprogram.
- **Lander parts are not early loot.** The buildings the lander brings are made of an alloy
  that no vanilla recipe accepts, and they come out of the craft welded in place.
- **Guided first steps.** Notices and tutorial cards walk you through the first jobs: the first
  hab, built from a Titanium Alloy kit over outlines shown on the ground, then oxygen.
- **Oxygen from the sky.** The **CO2 Splitter** takes piped carbon dioxide and power and gives
  oxygen to the room and solid carbon to its storage, mole for mole.
- **A colony that has to last.** There is no Printing Pod on Mars, and no bionic duplicants. The
  landing crew is the colony; two buried cryo pods hold the only other humans on the planet.
- **Small rules that Mars needs.** A Compost works Regolith into Dirt, the Hand Sanitizer runs
  on alcohol, a Wall Toilet takes piped or hand-delivered water, Storage Tiles take food that
  does not spoil, a duplicant builds and digs one cell higher than in the base game, and a Space
  Heater puts out only the heat it draws.
- **An ending.** A Mars colony earns no base-game achievement. Its win is to repair the lander,
  fuel it and fly it home to Earth.

## Requirements

- Oxygen Not Included with the Spaced Out DLC: Mars is a Spaced Out cluster.
- The SDK: its replacement SimDLL, the OniFramework mod and the OniFramework.Library mod.
- Recommended: Mod 1 and Mod 2 (the physics the lander's air and machines are tuned for), Mod 5
  (the lander's IC10 chips) and Mod 6 (the walkable rocket).

## Installing

Install the SDK first, then this mod, each as a folder in your local mods directory. Enable
them in the game's Mods screen and restart. Start a new game: Mars cannot be added to an
existing save.

## Options

`mod3-options.json` in the mod's folder holds one setting, `VanillaPromptsOnMars` (default
`false`). Set it to `true` to keep the base game's own prompts on Mars as well as the mod's.

## Known limitations

- Mars is a new-game choice only.
- The stages after the first hab are playable but unbalanced, and are still being built.
- The base game's tutorial and achievement prompts are replaced on Mars; some of their text may
  still read as if the colony had a Printing Pod.

## Building

See the repository's README.
