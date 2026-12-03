# Mod 4 — Planetary Logistics System

*Oxygen Not Included: now with actual reasons for the oxygen to be not included.*

Mars has carbon dioxide to spare and almost no water. Mod 4 puts a trade partner on the Mars
cluster map, a **Supply Depot** a few rings out, and makes the colony's rocket the transport.
Fly a rocket with liquid carbon dioxide in its cargo to the depot's hex: the trade happens on
arrival, and what you bought comes home in the same craft.

The rocket is the base game's own, flown on its own Repeat. The partner, the barter and the
exchange are `OniFramework.Logistics`, which any other mod can call to add partners of its own.

## What you get in Beta 1

- **The Supply Depot**, placed on the Mars cluster map between rings 3 and 7. It pays in goods
  for liquid carbon dioxide:
  - **Water:** 2 kg of liquid CO2 for 1 kg of water. The depot starts with 5000 kg and makes
    100 kg a cycle.
  - **Sleet Wheat seeds:** 50 kg of liquid CO2 a seed, 16 in stock.
  - **Hatch eggs:** 100 kg of liquid CO2 an egg, 4 in stock.
  - **Ethanol:** 10 kg of liquid CO2 a kilogram, 200 kg in stock.
  - **Bionic duplicants:** 1000 kg of liquid CO2 each, 3 in stock, with The Bionic Booster Pack
    only. A human duplicant is never for sale.
- **A trade choice on every rocket.** Select a rocket on the starmap: its side panel lists
  "No trade" and every barter row the depot offers. The choice is locked while the craft is on
  its way, so it cannot change terms mid-flight.
- **Saved with the game.** The depot's stock, the bindings and any trip in progress are kept in
  the save.

## Requirements

- Oxygen Not Included with the Spaced Out DLC (the cluster map).
- The SDK: its replacement SimDLL, the OniFramework mod and the OniFramework.Library mod.
- Mod 3 (Dynamic Planet): the depot is a Mars partner and only makes sense on the Mars cluster.

## Installing

Install the SDK and Mod 3 first, then this mod, each as a folder in your local mods directory.
Enable them in the game's Mods screen and restart, then start a new Mars game.

## Known limitations

- One partner, the Supply Depot. More partners and goods are planned.
- Prices and stock are fixed numbers for now and have not been balanced against a full game.
- Only rockets the colony builds itself trade; the lander does not fly until it is repaired.

## Building

See the repository's README.
