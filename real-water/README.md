# Real Water

Real Water gives pools, U-tubes and siphons a shared water level. Water stays nearly
incompressible, and depth becomes pressure. A pipe over a ridge can draw water out of a
reservoir until air reaches its intake or the lift exceeds the available pressure head.

Gas above the water also pushes on it. Two connected pools under sealed rooms at different
pressures settle at different heights. A liquid airlock between those rooms can shift as
the pressure changes.

## Controls

Both effects start on when the mod is added. Alt+Shift+W toggles Real Water; Alt+Shift+A
toggles gas pressure on water. Each choice is saved with the colony. Gas pressure acts on
water only while Real Water is enabled.

## Install and requirements

Requires the Windows version of Oxygen Not Included, `oni-framework-api` 0.3 and the custom
`SimDLL.dll` from the SDK. Install the simulation library using the SDK's instructions, then
put the framework mod and this mod's release folder in `Documents/Klei/OxygenNotIncluded/mods/local/`.
Enable both mods in the game's Mods menu and restart the game.

## Known limits

- The stock simulation library lacks the required tunables; the mod reports that it needs
  the custom SimDLL and leaves the game's water behavior unchanged.
- Walls can still break under water pressure.
- Backwards Physics suspends hydrostatics while its inverted gravity is active.
- Mod 1's hydrostatics option controls the same setting. If both write it, the last setting applies.
- Siphons need a continuous liquid column. For water near atmospheric pressure, a lift of
  roughly 10.3 m is the practical limit.
