# Changelog

Notable changes to this repository, newest first. All SDK repositories share one version
number per release; see [Compatibility](https://github.com/Salacious-Oni-Dev/oni-sdk-docs/blob/main/guides/compatibility.md).

## 0.1.0-beta.1

*Oxygen Not Included: now with actual reasons for the oxygen to be not included.*

Targets U60, build 764025, Spaced Out. Mods 1, 2, 3, 4, 5 and 6, Real Water and
Backwards Physics all declare framework API level 0.3.

- Mod 1, Physical Thermodynamics + Fluid Dynamics:
  - New gas and liquid pipe pressure sensors switch automation at a chosen network pressure;
    the liquid sensor reads headspace pressure.
  - Active Vents can draw in and release gas in open planetary air, using stock pump and vent
    behavior until the room is sealed from the sky. Their power draw scales with throughput.
  - World hover text shows Mod 1's readout by default; hold Shift to also see the base game's
    text. An option restores the base game's text without holding Shift.
- Mod 2, Matter / Environmental Physics:
  - Duplicants need drinking water. Water Coolers, Wash Basins and Sinks provide drinks;
    polluted water carries germs, and prolonged dehydration can kill.
  - The Sabatier Reactor turns carbon dioxide and hydrogen into methane and steam. It needs
    power to start cold and releases the reaction's heat in its products.
  - More chemistry elements and reactions, including sulfur burning into sulfur dioxide and
    hydrogen burning in chlorine into hydrogen chloride.
  - Unsuited duplicants standing in helium speak at a higher pitch.
- Mod 3, Dynamic Planet (new):
  - ASTRONAUT mode starts a new colony on Mars, with thin carbon dioxide air, a moving sun,
    daytime heating and nighttime cooling.
  - A lander crashes into the surface and leaves the crew in a sealed cabin with suits, an
    airlock, a scrubber, oxygen and power for the first cycles. With Mod 5, its airlock and
    scrubber run on programs the player can inspect and change.
  - Guided first steps lead to a first hab and oxygen production. The CO2 Splitter turns
    piped carbon dioxide into oxygen and solid carbon.
  - No Printing Pod or bionic starting crew; two buried cryo pods hold additional humans.
    Repairing, fueling and flying the lander home to Earth is the colony's goal.
  - Known limits: Mars requires a new game. Beta 1 covers the landing only: the hab stage
    after it is unfinished and may break. Some tutorial and achievement text still assumes a
    Printing Pod.
- Mod 4, Planetary Logistics (new):
  - The Supply Depot appears on the Mars cluster map. Colony-built rockets barter liquid
    carbon dioxide for water, Sleet Wheat seeds, Hatch eggs and ethanol; bionic duplicants
    are available with The Bionic Booster Pack.
  - Choose a trade in the rocket's starmap side panel. It happens on arrival, and the same
    craft carries the goods home. The choice locks during flight; stock and trips are saved.
  - Known limits: requires Mod 3. There is one partner, with fixed prices and stock that
    remain unbalanced. Only colony-built rockets trade; the lander needs repair before flight.
- Mod 5, Automation / IC10:
  - A Console accepts Airlock and Advanced Airlock circuitboards, installed by a duplicant,
    to control linked doors, vents, sensors and lights.
  - IC Housings use a manufactured chip as a construction material. Deconstruction returns
    the chip; the program belongs to the housing.
  - A door's OpenNow reading stays true while it is closing and until its cells seal against
    gas, so airlock control can wait for the seal.
- Mod 6, Rocket Interiors (new):
  - Walk between the Mars lander's decks through Rocket Hatches. Reach the nose and tank
    compartments from the cabin and inspect the fuel and oxidiser actually stored there.
  - Known limits: requires Mod 3. The lander has a fixed layout; other craft retain stock
    interiors, and arbitrary third-party modules do not gain decks. Hatches need clear routes
    and suitable pressure conditions. The rocket interior will be different in the Beta 2
    release.
- Real Water (new):
  - Pools, U-tubes and siphons share water levels, with nearly incompressible water and
    pressure from depth. Gas pressure above connected pools can shift their relative heights.
  - Both effects start enabled. Alt+Shift+W toggles hydrostatics; Alt+Shift+A toggles gas
    pressure on water. Choices are saved with the colony.
  - Known limits: requires the SDK's custom simulation library. Walls can break under pressure.
    Siphons need a continuous liquid column, with roughly 10.3 m of lift near atmospheric
    pressure. Mod 1 controls the same hydrostatics setting; the last setting applies.
    Inverted gravity in Backwards Physics suspends hydrostatics.
- Backwards Physics (new):
  - Three independent switches invert gravity for falling elements (Alt+Shift+G), reverse
    cell-to-cell heat conduction (Alt+Shift+H), and reverse melting and boiling transitions
    (Alt+Shift+P). They start off and are saved with the colony.
  - Heat reversal conserves energy; normal conduction resumes beyond about 50 K of separation.
  - Known limits: requires the SDK's custom simulation library. Duplicants, critters and debris
    still fall down, and buildings need normal support. Falling droplets finish their current
    fall. Building, pipe and debris heat exchange stays normal. Elements with only one phase
    transition do not change phase under reversal; gas mixtures keep their condensation rules.
    Inverted gravity suspends Real Water and Mod 1 hydrostatics.

## 0.1.0-alpha.2 (2026-10-12)

*Oxygen Not Included: now with actual reasons for the oxygen to be not included.*

Mods 1 and 2 now declare API level 0.2, and a new mod joins them: Mod 5, Automation / IC10,
also at API level 0.2.

- Mod 1, Physical Thermodynamics + Fluid Dynamics:
  - Active Vent: Stationeers' Active Vent as one building with an Outward and an Inward mode.
    Its port turns round with the mode, and its mode and setpoints are open to automation mods
    through the framework's `DataDevices`.
  - The Steam Room: the Sauna vents its steam into its own sealed room instead of turning it
    into water, and a warm, humid Rec Room with a Sauna becomes a Steam Room with a stronger
    morale effect.
  - Germs ride with the mass through pipe networks and the Gas and Liquid Reservoirs, by the
    base game's own merge, growth and death rules, instead of being deleted.
  - Arrows on the pipes in the Gas Ventilation and Plumbing overlays show which way each tile
    flowed, and whether a vent is blowing out or drawing in.
  - A tank and the pipe run it is plumbed to now share one temperature, and a gas run carrying
    several gases is levelled as one mixture.
  - Pumps, tanks and valves work on simulation time, so their throughput no longer depends on
    the frame rate.
  - Vents fill the eight cells of the room nearest them rather than their own tile, and start
    the gas mixture in a room that has none yet.
  - `--mod1-hydrostatics` turns on the framework's liquid hydrostatics. Off by default.
- Mod 2, Matter / Environmental Physics:
  - Fire: fuel burns with oxygen into its real products and heat, gas catches fire when
    sparked or hot enough, fires are drawn with flames, embers, light and a smoke haze, and a
    fire starved of air goes out. A new Soot element. (The smoke system came from an idea by
    Kaz.)
  - New buildings: Campfire (solid fuel, lit by a duplicant), Sparker, Fire Sprinkler and Mash
    Tun.
  - The Hydrogen Generator burns hydrogen with oxygen from one mixed pipe into hot water; the
    Electrolyzer draws 960 W; the Solar Panel makes up to 760 W.
  - Falling liquid trades heat with the gas it falls through.
  - Sugar and ethanol dissolved in water, from the Mash Tun and from Sugar Water.
  - Hygiene: duplicants get grimy, with morale bands and a smell, and showers wash it off.
  - Claims the Hydrogen Generator and the Electrolyzer through the framework's
    `BuildingClaims`, so another mod's patches to them are removed and logged instead of
    fighting Mod 2's.
- Mod 5, Automation / IC10 (new):
  - Stationeers' integrated-circuit automation in ONI. The IC Housing holds a program written in
    IC10, the language Stationeers uses, and runs it twice a second against the buildings on its
    data cable. All 154 instructions are there, and most programs written for Stationeers
    compile here unchanged.
  - It reads and drives the game's own buildings through one adapter: temperature, pressure, gas
    composition, power and battery charge, a valve's flow, a sensor's threshold, a door, a
    plant's growth and harvest, a fabricator's recipe and counted orders, a bin's or fridge's
    item checklist, a rocket's fuel and flight state, and the automation input of most buildings
    a wire could switch. With Mod 1, it also drives Mod 1's buildings.
  - Data Cable: a third kind of wire, with a bridge and its own overlay. A building is on a data
    network when cable runs under it.
  - A program editor inside the game, with Stationeers' limits, a compile check, the chip's
    registers and sockets, and a reference line for the instruction being typed; a link tool for
    choosing which building each socket points at.
  - Stationeers' logic units, for automation without a program: reader, writer, writer switch,
    math, unary math, compare, select, min/max, slot and batch readers, batch writer, hash
    generator, logic mirror and a PID controller. Memory, dial, switch, button and display
    bricks. The IC Sorter, a conveyor filter a program sets.
  - ONI's power transformers gain an output limit, set on a slider or by a chip. A transformer
    left alone behaves as before.
  - Other mods can make their buildings readable and writable from a chip through the
    framework's `DataDevices`, without referencing Mod 5.
  - The building art is AI placeholder art, to be replaced. The IC10 interpreter follows
    Stationeers' own closely and is not under the MIT licence; see `NOTICE`.

## 0.1.0-alpha.1 (2026-10-01)

First public release. Both mods declare API level 0.1 and use only the public `OniFramework`
API.

- Mod 1, Physical Thermodynamics + Fluid Dynamics:
  - Heat that is moved instead of deleted: a building's power draw becomes heat in its own
    structure, and exhaust, Steam Turbine, generator and Wheezewort heat is delivered instead of
    destroyed.
  - Gas mixtures: a room's air holds several gases at once, and duplicants breathe the
    mixture.
  - Pipes with real pressure, shown in a Stationeers-style tooltip. Overpressure, liquid in a
    gas pipe and frozen contents stress and damage a pipe, and gas that condenses in a pipe
    stays there as liquid.
  - Dissolved gas carried by liquids through pipes, storage and bottles, with overlays for
    dissolved gas and gas composition.
  - New buildings: Gas Mixer, Volume Pump, Condensation Valve and Purge Valve, Evaporation and
    Condensation Chambers, Gas and Liquid Conduit Radiators and Radiator Panels, Air Intake, Air
    Diffuser and Carbon Scrubber, Inline Carbon Skimmer, and Dissolved Gas Sensor.
  - Vanilla buildings augmented rather than replaced: Gas Pump and Gas Reservoir as a
    compressor and tank, Liquid Pump and Liquid Reservoir, Gas Vent under liquid, and a Soda
    Fountain that keeps the carbon dioxide it serves.
  - A paint colour for every eligible building, vanilla and other mods' included, chosen in the
    building's details panel.
  - Switches on the simulation's `CellEnergyCarry` each time a game opens, as one of its heat
    rules, so small heat payments into cells land in full instead of being rounded the same way
    every time.
  - `--oni-debug-inspector` starts the framework's HTTP debug server on port 9788, for
    development. It has no authentication and listens on every network interface.
- Mod 2, Matter / Environmental Physics: nitrogen, liquid nitrogen and a toxic pollutant gas,
  with the physical properties the simulation needs to treat them physically, registered where
  any mod can read them.
- `build.ps1` builds the mods on Windows in PowerShell, without WSL or bash.
