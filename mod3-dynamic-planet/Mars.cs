using System.Collections.Generic;
using HarmonyLib;
using OniFramework;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// MARS, as a set of numbers and a world that carries them.
	///
	/// .md's Mod 3 asks for one excellent planet before many, and names Mars. This class
	/// is the whole of what makes a world Martian on our side: a <see cref="PlanetProfile"/>,
	/// and a rule that binds it to the world the worldgen YAML in <c>worldgen/</c> generates.
	/// Everything the planet then DOES -- the sink a radiator sheds into, the sunlight the
	/// ground absorbs and re-emits, the 2.47 kPa of CO2 that fills every cell open to the sky --
	/// is the custom SimDLL reading that profile through
	/// <see cref="OniFramework.PlanetaryEnvironment"/>. No gameplay code here touches the sim.
	///
	/// WHERE THE NUMBERS COME FROM. Stationeers' own Mars2, read out of its shipped
	/// <c>StreamingAssets/Worlds/Mars2/Mars2.xml</c> and its
	/// <c>PlanetaryAtmosphereSimulation</c>; the full derivation, every other world's table and
	/// the two corrections that came with it are in
	/// the planetary atmosphere model in Stationeers. They are used rather than invented
	/// because they are a shipped, played, balanced planet, which follows the project's
	/// do-not-reinvent-the-wheel rule applied to a number rather than to a system.
	/// </summary>
	public static class Mars
	{
		/// <summary>
		/// The worldgen path of the Mars world, which is <c>WorldContainer.worldName</c> for
		/// every world generated from it. Unscoped, because the YAML ships at the mod's own
		/// top-level <c>worldgen/</c> and therefore loads in the base content scope.
		/// </summary>
		public const string WorldName = "worlds/Mars";

		/// <summary>
		/// The element id of Mars' sulfate deposit: Mod 2's Gypsum. See <see cref="Surface"/>.
		/// </summary>
		public const string SulfateElementId = "Gypsum";

		private static SimHashes SulfateElement
		{
			get { return (SimHashes)Hash.SDBMLower(SulfateElementId); }
		}

		/// <summary>The cluster Mars is the starting world of. One world, and Mars is it.</summary>
		public const string ClusterName = "clusters/MarsCluster";

		/// <summary>
		/// Mars, evaluated.
		///
		/// <code>
		/// range 220.15 K.. 293.15 K Stationeers' own Mars 
		/// density offset +16 K by day, -26 K by night at 1.14 mmol/L (DensityOffset curves)
		/// base curve 277.15 K at full sun, 246.15 K with the sun down (range minus offset)
		/// -------------------------------------------------------------------------------
		/// ambient 293.15 K at noon, 220.15 K at midnight -- a 73 K swing
		/// </code>
		///
		/// The range is the fixed point and the base curve is derived from it, not the other way
		/// round: <see cref="PlanetProfile.Ambient"/> is exactly <c>NoonKelvin + DayOffsetKelvin</c>
		/// at a sun fraction of 1 and <c>MidnightKelvin + NightOffsetKelvin</c> at 0, so the two
		/// base values are the range endpoints with the offsets taken back off. The offsets keep
		/// Stationeers' structure -- the swing is still mostly the DENSITY term, because a thin
		/// atmosphere holds nothing overnight.
		///
		/// THE NIGHT IS NOT WHERE THE ATMOSPHERE CHANGES PHASE. An earlier version of this
		/// comment said a night crossing 214 K made Mars' own atmosphere condense on a schedule.
		/// It was an inference drawn across a phase model nobody had opened, and it shipped as a
		/// defect: liquid CO2 on the ground and the whole sky condensing on cold nights
		/// (<c>custom SimDLL</c>). At 2.47 kPa CO2 cannot be liquid at
		/// any temperature this planet reaches -- the curve needs 517 kPa before a liquid exists
		/// at all -- and the SimDLL's condensation rule (0.8) now refuses the transition on
		/// exactly that test.
		///
		/// WHAT THE DAY/NIGHT CYCLE IS INSTEAD: THE COMPRESSION WINDOW. Against the CO2 curve this
		/// project ships, which is Stationeers' (<c>Psat = A * T^B</c>, A 1.579573e-26,
		/// B 12.195837931):
		///
		/// <code>
		/// triple point 217.82 K at 517 kPa the curve at MinLiquidPressure
		/// Martian midnight 220.15 K -> 589 kPa liquid, a compressor's job and a small one
		/// critical point 266.31 K at 6000 kPa the curve at 6 MPa
		/// Martian noon 293.15 K past critical: no liquid at any pressure
		/// </code>
		///
		/// So Martian air can be liquefied only while the ambient is under 266.31 K, which is
		/// night and the shoulders of the day. The planet's schedule decides WHEN capture works,
		/// and the compressor Mod 1 already has decides WHETHER -- which follows the project's loop,
		/// "EXTRACTION -> COMPRESSION -> COOLING -> CONDENSATION", rather than an atmosphere that
		/// falls over by itself. Two details fall straight out of the curve. At 220.15 K the night
		/// sits 2.33 K above the triple point, so compression yields LIQUID; a colder night under
		/// 217.82 K would yield dry ice instead. And 266.31 K is Stationeers' critical temperature
		/// (<c>Chemistry.CRITICAL_TEMPERATURE_CARBON_DIOXIDE_K</c>), not real CO2's 304.1 K: we
		/// match Stationeers' curve, so a real engineer's intuition runs 38 K warm here.
		///
		/// <see cref="PlanetProfile.PeakIrradianceWPerM2"/> IS DELIBERATELY LEFT AT ZERO so that
		/// <see cref="PlanetaryEnvironment.ForWorld"/> derives it from the world's own
		/// <c>sunlight</c> fixed trait. That is what makes the solar term and the solar panels
		/// one statement about this world rather than two numbers to keep in step:
		///
		/// <code>
		/// sunlightMedLow = 35000 lux = 43.75 % of the 80000 ONI treats as a full sun
		/// real Mars = 43 % of Earth's irradiance
		/// 35000 / 110 lm/W = 318 W/m^2 at the ground
		/// </code>
		///
		/// NO SURFACE-TEMPERATURE PREDICTION IS MADE HERE, and one used to be. This comment once
		/// claimed a 0.75 surface settles at 296 K, within three kelvin of real Mars at noon. That
		/// figure balanced the noon sun against a 214 K sky, but a cell radiates into
		/// <see cref="WorldEnvironment.SinkKelvin"/>, which is the ambient AT THAT MOMENT -- the
		/// noon ambient at noon. The same radiative-only balance against the real noon sink is
		/// <c>(318 / sigma + 293.15^4)^0.25 = 337.6 K</c>, and even that is only an upper bound:
		/// it ignores conduction into the ground and the boundary holding the air at ambient. What
		/// a lit tile actually reaches is a number to measure in a rig, not to read off this page.
		/// </summary>
		public static PlanetProfile Profile
		{
			get
			{
				PlanetProfile p = default(PlanetProfile);
				// 293.15 - 16 and 220.15 - -26: the range endpoints with the density offsets taken
				// back off. Stationeers' Mars2.xml base curve reads 261/240; these are raised by
				// 16.15/6.15 so the AMBIENT lands on Stationeers' range, which is the number the
				// user fixed. See the remarks above.
				p.NoonKelvin = 277.15f;
				p.MidnightKelvin = 246.15f;
				p.DayOffsetKelvin = 16f;
				p.NightOffsetKelvin = -26f;
				// Zero on purpose: derived from the sunlight trait. See the remarks above.
				p.PeakIrradianceWPerM2 = 0f;
				// Mars' bond albedo is about 0.25, so its regolith absorbs about three quarters
				// of what reaches it. By Kirchhoff this is also the emissivity the ground sheds
				// with, which is why it is one field and not two.
				p.SolarAbsorptivity = 0.75f;
				// Stationeers' Mars2: CO2 8.66 + N2 0.27 + O2 0.131 + Pollutant 0.058 mol per
				// 8000 L cell, which is 2.47 kPa at its 261 K day curve. Real Mars is 0.6 kPa;
				// the 4x is Stationeers' playability choice and is copied deliberately, because
				// an atmosphere nothing can pump is scenery rather than a resource.
				//
				// In ONI's units that is 0.047 kg of CO2 in a one-cubic-metre cell, four orders
				// of magnitude above the 1 mg the sim calls a wisp and two below ordinary base
				// air. Thin enough to be lethal, thick enough to draw on.
				p.SurfacePressureKPa = 2.47f;
				// 95 % of the real mix, and the only species milestone 1 supplies. The 3 % N2
				// and 1.4 % O2 are left out rather than approximated: the boundary carries one
				// element, and inventing a second at trace concentration would be a claim the
				// sim is not making.
				p.SurfaceElement = SimHashes.CarbonDioxide;
				// A fifth of the gap per substep for a fully sky-exposed cell.
				//
				// NOT the 0.5 ceiling, and the reason is gameplay rather than stability. The
				// boundary is an infinite source, so this number is
				// the rate at which Mars replaces what a machine takes -- about 94 g/s per open
				// tile against a gas pump's 500 g/s appetite. An intake wide enough to feed a
				// pump is therefore something the player has to build, which is the difference
				// between an atmosphere as a resource and an atmosphere as a free tap. A rate
				// of 1 would make a surface cell a constant rather than a boundary and nothing
				// done to it would survive the same substep.
				p.BoundaryRate = 0.2f;
				return p;
			}
		}

		/// <summary>
		/// Where Mars' sun is from where the lander stands: the orbit <see cref="SunPath"/> walks the
		/// sky through. Every number but the last three is Stationeers' own Mars or real Mars.
		///
		/// <code>
		/// latitude 13.5 N Mars2.xml's PlayableBody
		/// obliquity 25.85 Mars2.xml's axis vector (0.436, 0.9, 0); real Mars is 25.19
		/// eccentricity 0.0935 Stationeers' celestialbodies.xml
		/// perihelion Ls 250.87 real Mars -- Stationeers' own season frame is NOT derived (SunPath's register)
		/// year 100 cycles; Stationeers uses the real 668.6 sols
		/// noon 0.4375; the middle of ONI's daytime
		/// start season Ls 0 the northern spring equinox -- a default, NOT yet 
		/// </code>
		///
		/// WHAT IT DOES TO THE DAY. At 13.5 N the sun is up for 46 % of the cycle in northern winter
		/// and 54 % in northern summer, against vanilla's fixed 87.5 %, and it rises out of the east
		/// -- the grid's x-max side. Its noon stands 50.65 degrees up at
		/// the winter solstice and 77.65 at the summer one, north of the zenith; and because the
		/// 25.85-degree tilt is larger than the 13.5-degree latitude, the declination passes 13.5
		/// twice a year (Ls 32.4 and 147.6) and on those two days the noon sun is straight overhead.
		/// Through <see cref="PlanetProfile.AmbientAtElevation"/> a Martian noon therefore runs from
		/// 286.1 K at the winter solstice to the full 293.15 K <see cref="Profile"/> names on those
		/// two days; the equinox noon is 292.3 K. Midnight is unchanged at 220.15 K. Sunlight at the
		/// ground also carries the orbit's distance, 0.84 to 1.22 of the trait over the year.
		///
		/// </summary>
		public static PlanetOrbit Orbit
		{
			get
			{
				PlanetOrbit o = default(PlanetOrbit);
				o.LatitudeDegrees = 13.5f;
				o.ObliquityDegrees = 25.85f;
				o.YearCycles = 100f;
				o.Eccentricity = 0.0935f;
				o.PerihelionSolarLongitudeDegrees = 250.87f;
				o.SolarLongitudeAtCycleZeroDegrees = 0f;
				o.SolarNoonFraction = SunPath.DefaultSolarNoonFraction;
				return o;
			}
		}

		private static bool installed;
		private static readonly List<int> registered = new List<int>();

		/// <summary>
		/// Binds the profile to every world generated from <see cref="WorldName"/>, as each one
		/// spawns, and starts the framework sweep that walks it through its own day.
		///
		/// A postfix on <c>WorldContainer.OnSpawn</c> rather than a one-shot scan at load: a
		/// cluster's worlds spawn over several frames and an undiscovered one spawns later
		/// still, so a single pass would register whichever of them happened to exist yet.
		/// Registration is by world id and re-registering is idempotent, so a world that spawns
		/// twice costs a dictionary write.
		/// </summary>
		public static void Install(Harmony harmony)
		{
			if (installed)
			{
				return;
			}
			installed = true;
			PlanetaryEnvironment.Install(harmony);
			// THE SUN PATH. Mars' light, shade and temperature follow
			// its own sun rather than vanilla's overhead sine: `Install` puts the world's lux on
			// sin(elevation), and the light patch shades vanilla's solar panels and plants with the
			// direct beam the sim now walks along the sun's direction. Critter and schedule "night"
			// stays on ONI's clock -- that is Stage B, a separate item.
			SunPath.Install(harmony);
			SunPath.InstallLightPatch(harmony);
			// The beam is not drawn by the game (its sunlight texture means "open to the sky" to
			// vanilla and stays vertical), so the shade is invisible without this: open Klei's
			// Light overlay on Mars and the direct beam is painted over it.
			SunPathOverlay.Install();
			// THE PLANETARY THERMOSTAT. Condensation in Mars' own
			// sky-exposed cells warms Mars, and evaporation cools it, through
			// `PlanetaryEnvironment.LatentRiseKelvin` -- Stationeers'
			// `PlanetaryAtmosphereSimulation.GetLatentTemperatureOffset`, which is the negative
			// feedback that stops an atmosphere condensing away: the heat it gives up as it
			// condenses is the heat that stops it condensing.
			//
			// 1.2699e6 kJ/K IS STATIONEERS' OWN MARS, derived in
			// `custom SimDLL` from `Mars2.xml`'s four gases (CO2 8.660,
			// N2 0.270, O2 0.131, Pollutant 0.058 mol per 8000 L cell) over
			// `GlobalAtmosphereData`'s default 4e10 L volume, against `the SpecificHeat operation`.
			//
			// AT THIS DIVISOR THE TERM IS HONEST AND VERY NEARLY INERT, and that is the decision
			// rather than an oversight. Moving a real Mars one kelvin takes
			// about 9.3e4 kg of CO2 condensing; a 256x384 grid's entire sky-exposed atmosphere
			// is order 5e2 kg, so a colony cannot shift this planet and should not be able to.
			// What it buys today is a term that is correct, measurable and already wired; what
			// makes it bite is Mod 4's reservoirs, which land as further terms in the same sum
			// exactly as `PlanetaryAtmosphereSimulation.GetHeatCapacity` already sums four.
			PlanetaryEnvironment.PlanetaryHeatCapacityKJPerK = 1.2699e6;
			PlanetSurfaces.Register(Surface);
			PlanetSurfaces.Install(harmony);

			// Nothing lives here and nobody built here. The rust and granite subworlds this world
			// reuses are Klei's, and they carry hatches, prickle flowers and geysers inside them;
			// declining at the point of spawning is the only way to reuse the terrain without
			// inheriting the biosphere.
			BarrenWorldRules barren = new BarrenWorldRules();
			barren.WorldPath = WorldName;
			BarrenWorlds.Register(barren);
			BarrenWorlds.Install(harmony);
			// The one exception: the two buried cryo pods of worlds/Mars.yaml.
			MarsCryoPods.Install(barren);

			// THE CRATES ARE NO LONGER OUT ON THE PLANET, so StartingStores is deliberately NOT
			// registered here any more. It exists because worldgen hands the template loader a
			// root cell of ZERO and abandons every stored item at the map corner; the lander's
			// supplies now ride in the rocket's interior instead, which is stamped by
			// `TemplateLoader.Stamp` with the real root cell and fills itself correctly.
			// Registering the world here would strip that interior's storage on its way past
			// `PlaceBuildingPrefix` and empty the very crates it was written to fill.
			StartingStores.Install(harmony);
			// Mod3: no Entombed world icon on a buried lander part before its dig-out (MarsPrompts).
			MarsPrompts.InstallIcon(harmony);

			// THE COLONY ARRIVES IN A SHIP. The pad is in the starting base template, which is
			// what puts it on the ground PlanetSurfaces shaped; everything above it is assembled
			// after the world is live, because a rocket module placed by a template belongs to no
			// craft and a habitat module in that state takes a null. See MarsRocket.
			LandedRockets.Register(MarsRocket.Lander);
			LandedRockets.Install(harmony);
			// step: declared in the patch table under Klei's id for this mod; was harmony.Patch.
			OniFramework.PatchTable.Declare(harmony.Id, typeof(WorldContainer), "OnSpawn", null, OniFramework.PatchKind.Postfix,
				typeof(Mars), nameof(WorldSpawnPostfix));
		}

		private static void WorldSpawnPostfix(WorldContainer __instance)
		{
			if (__instance == null || __instance.worldName != WorldName)
			{
				return;
			}
			if (!registered.Contains(__instance.id))
			{
				registered.Add(__instance.id);
			}
			// The orbit first: registering the profile pushes a record at once, and that record
			// reads where this world's sun is.
			SunPath.Register(__instance, Orbit);
			PlanetaryEnvironment.Register(__instance, Profile);
		}

		/// <summary>
		/// Mars' surface, as worldgen is made to build it.
		///
		/// <b>A PLANET IS NOT AN ASTEROID AND SHOULD NOT LOOK LIKE ONE.</b> Left to itself ONI
		/// gives a world the ragged top edge of a Voronoi diagram, which reads as the inside of a
		/// rock. A planet reads as a plain: mostly level, with relief that stands out BECAUSE the
		/// ground around it is flat. The numbers below say so -- a baseline near the natural
		/// surface height, hills forty to ninety-five cells apart, and never one across the
		/// landing site.
		///
		/// <b>THE MATERIALS, AND WHY THERE ARE THREE OF THEM.</b> Rust is iron oxide and iron
		/// oxide is the reason Mars is red, so it takes most of the surface. But a single
		/// material at a constant depth over flat ground is a painted band, and it reads as one
		/// immediately -- so regolith and bare igneous rock take the rest, the depth runs from
		/// nothing to six cells, and it thins on every slope. Under all of it, igneous rock:
		/// Mars' crust is basaltic, and this is the closest thing ONI ships that a colony can
		/// also dig and build with.
		///
		/// <b>THE FOURTH MATERIAL IS SULFATE</b>. Martian soil
		/// carries sulfur as sulfates, and Curiosity found calcium sulfate veins at Gale crater, so
		/// Mod 2's Gypsum (CaSO4) takes one patch in ten. That makes the contact process a Mars
		/// industry rather than an asteroid one. The weight is a gameplay share of the surface
		/// patches, NOT the soil's sulfate fraction (about 6 wt% SO3, recalled and unverified).
		/// Mod 2 registers Gypsum, so the material is named by its id hash. Without Mod 2 it does
		/// not exist, and <c>PlanetSurfaces</c> skips it with a warning, leaving the surface it
		/// had before.
		///
		/// <b>THE TEMPERATURE IS WHERE THE CELLS START, NOT THE SKY.</b> It is what
		/// <c>PlanetSurfaces</c> writes into the sky, surface and fill cells at generation. The
		/// sink a cell then radiates into is <see cref="WorldEnvironment.SinkKelvin"/>, the ambient
		/// at that moment, and the planet takes the cells from here. Mars' midnight, 220.15 K, so
		/// a new colony lands on ground that is cold rather than merely cool. 
		/// </summary>
		public static SurfaceProfile Surface
		{
			get
			{
				SurfaceProfile profile = new SurfaceProfile();
				profile.WorldPath = WorldName;
				profile.GroundLine = 0.86f;
				profile.SurfaceDepthMin = 0;
				profile.SurfaceDepthMax = 6;
				profile.PatchWidth = 14;
				profile.Surface.Add(new SurfaceMaterial(SimHashes.Rust, 5f));
				profile.Surface.Add(new SurfaceMaterial(SimHashes.Regolith, 2f));
				profile.Surface.Add(new SurfaceMaterial(SimHashes.IgneousRock, 2f));
				// Gypsum is currently registered as a debris-only solid. Do not add it to PlanetSurface until
				// it has verified terrain tile art. The commented declaration below records the intended
				// surface material.
				// profile.Surface.Add(new SurfaceMaterial(SulfateElement, 1f));
				profile.FillElement = SimHashes.IgneousRock;
				profile.Temperature = 220.15f;
				profile.HillSpacingMin = 40;
				profile.HillSpacingMax = 95;
				profile.HillWidthMin = 18;
				profile.HillWidthMax = 46;
				profile.HillHeightMin = 6;
				profile.HillHeightMax = 26;
				profile.LandingPlainWidth = 48;
				profile.LandOnTheSurface = true;
				return profile;
			}
		}

		/// <summary>The sim world indices this mod has made Martian. Diagnostics and rigs.</summary>
		public static IList<int> RegisteredWorldIds
		{
			get { return registered; }
		}
	}
}
