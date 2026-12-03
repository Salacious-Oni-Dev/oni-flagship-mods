# Mod 6 — Rocket Interiors

Mod 6 makes the Mars lander a connected, walkable craft. Climb between decks through Rocket
Hatches, reach the nose and tank compartments from the cabin, and inspect fuel and oxidiser
in the tanks that supply the rocket. The tank displays follow the module's actual contents.

The mod supplies Rocket Hatches, deck tiles and tank views through the public framework's
rocket-interior API. Decks share one interior world and connect through the cabin's floor
and roof.

## Install and requirements

Requires Oxygen Not Included on Windows with the Spaced Out DLC, `oni-framework-api` 0.3,
the SDK's custom `SimDLL.dll`, and Mod 3 — Dynamic Planet for the Mars lander.
Install the simulation library using the SDK's instructions, then put the framework, Mod 3
and this mod's release folders in `Documents/Klei/OxygenNotIncluded/mods/local/`.
Enable the mods in the game's Mods menu and restart the game.

## Known limits

- Beta 1 supplies decks for the Mars lander cabin registered by Mod 3. Other craft keep
  their stock interiors.
- The lander layout is fixed; it does not automatically create decks for arbitrary
  third-party modules.
- A hatch needs a clear route and suitable pressure conditions for crew to pass safely.
