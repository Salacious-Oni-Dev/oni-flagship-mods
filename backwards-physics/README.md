# Backwards Physics

Backwards Physics adds three independent switches for turning the colony's physics upside
down. Move liquid and sand toward the ceiling, make cold regions lose heat to hot ones, or
make water freeze when heated and boil when chilled.

| Shortcut | Effect |
|---|---|
| Alt+Shift+G | Invert gravity for liquids, sand, regolith and other falling elements. |
| Alt+Shift+H | Reverse cell-to-cell heat conduction. Hot regions get hotter and cold regions get colder. |
| Alt+Shift+P | Reverse melting and boiling transitions for elements that have both. |

Every switch starts off and is saved with the colony. Toggling one shows a message at the cursor.
Heat reversal conserves energy and limits the temperature separation between neighbouring
cells to about 50 K; beyond that, heat flows normally again.

## Install and requirements

Requires the Windows version of Oxygen Not Included, `oni-framework-api` 0.3 and the custom
`SimDLL.dll` from the SDK. Install the simulation library using the SDK's instructions, then
put the framework mod and this mod's release folder in `Documents/Klei/OxygenNotIncluded/mods/local/`.
Enable both mods in the game's Mods menu and restart the game.

## Known limits

- Duplicants, critters and debris still fall down. Buildings still need their normal support.
- A droplet already falling when gravity changes finishes its existing fall.
- Heat exchange involving buildings, pipes and debris keeps its normal direction.
- Elements with only one phase transition do not change phase while reversal is enabled.
- Mod 1 and Mod 2 gas mixtures keep their own condensation rules.
- Inverted gravity suspends Real Water and Mod 1 hydrostatics.
- The stock simulation library lacks these switches. The mod reports that it needs the
  custom SimDLL and leaves the corresponding physics unchanged.
