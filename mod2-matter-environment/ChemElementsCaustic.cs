using OniFramework;

namespace Mod2MatterEnvironment
{
	/// <summary>
	/// CAUSTIC -- the sodium hydroxide half of the salt loop. Three elements: Caustic Solution, the chlor-alkali cell's liquid product;
	/// Sodium Hydroxide, the solid; and Molten Sodium Hydroxide, its melt. Registered first in the
	/// chemistry data batch because milestone 1 (CHLORALKALI) produces the solution.
	///
	/// CAUSTIC SOLUTION is one element per concentration, Klei's own pattern for dissolved salt
	/// (Salt Water ~7 %, Brine 30 %): 5.0095 % NaOH by mass, which is exactly what one kilogram of
	/// Salt Water leaves behind when chlor-alkali converts all of its NaCl
	/// (2 NaCl + 2 H2O -> Cl2 + + 2 NaOH: 70 g NaCl and 21.578 g water in, 47.907 g NaOH in
	/// 956.329 g of solution out). It is permanent (a): milestone 2's solute lane later dilutes
	/// it, but the element never goes away, so a save that holds it never loses it.
	///
	/// WHERE ITS NUMBERS COME FROM, and which are choices:
	/// - Molar mass 18.525 g/mol is the mole-weighted mean of 94.99 % water and 5.01 % NaOH
	/// (1 / (0.949905/18.01528 + 0.050095/39.997)). Klei's own Salt Water (21) and Polluted
	/// Water (20) are not derived this way; this one is, and the property registry is given the
	/// same number so the two tables agree.
	/// - Freezing point 268.3 K: the ideal depression of 1.3185 mol NaOH per kg of water, fully
	/// dissociated (2 x 1.853 x 1.3185 = 4.89 K). It freezes the way Salt Water does in vanilla:
	/// the water leaves as Ice and the NaOH as Sodium Hydroxide ore at its own mass fraction.
	/// - Boiling point 373.85 K: the ebullioscopic elevation of 1.3185 mol NaOH per kg of water,
	/// fully dissociated, i x Kb x m = 2 x 0.512 x 1.3185 = 1.350 K above Water's 372.5 K
	/// boiling in ONI. Tolerance +-0.1 K: a real 1.3 m NaOH solution is slightly non-ideal (osmotic
	/// coefficient about 0.93-0.95, recalled, unverified), which would give 1.26-1.28 K. On
	/// boiling the water leaves as Steam and the NaOH as Sodium Hydroxide ore, as vanilla Salt
	/// Water leaves Salt.
	/// - Specific heat 3.92 J/(g K) is an approximation inside a computed bracket, unverified against a
	/// measured 5 % table: water's 4.181 at the top, 3.845 at the bottom from the infinite-
	/// dilution ion heat capacities (Na+ 46.4, OH- -148.5 J/(mol K), CRC), and a 1.3 mol/kg
	/// solution sits between them nearer water. Replace it when a measured value is opened.
	/// - Thermal conductivity 0.60 W/(m K): water's, a dilute solution's.
	/// - Latent heats: water's, per kilogram, at the solution's molar mass -- the Polluted Water
	/// precedent in the framework's seeded families. The VAPOUR CURVE is water's B with A
	/// lowered so the curve's one-atmosphere boiling point sits the same 1.350 K above water's:
	/// A' = 101.325 / (Tw + 1.350)^B, with Tw = (101.325 / A_water)^(1/B) the water curve's own
	/// boiling point. So the solution boils later than water in Mod 1's phase physics too, by
	/// the same elevation as the Klei transition above.
	///
	/// SODIUM HYDROXIDE (NaOH, 39.997 g/mol). NIST WebBook: melting at 596 K, solid
	/// Cp 59.6 J/(mol K) at 298 K (1.49 J/(g K)), liquid Cp 86.1 J/(mol K) (2.15 J/(g K)). Boiling
	/// 1661 K [CRC]. The gas is out of scope, so the melt's high transition is to itself (vanilla's
	/// "no transition"). Thermal conductivity 0.444 is Salt's (approximation: no measured value opened).
	///
	/// IT CAN BE A TILE. Molten Sodium Hydroxide freezes back into Sodium Hydroxide, so unlike Soot
	/// this solid can form in the world. The registry's "debris only" note says a tile needs a
	/// terrain-atlas entry; the game's renderer supports it:
	/// `GroundRenderer.OnShadersReloaded` builds each solid's tile materials from that element's
	/// own `substance.material`, the biome masks are shared, and `substance.idx` only orders the
	/// blend. `GeneratedOre.LoadGeneratedOre` (where the art is borrowed) runs at mod load, before
	/// any `GroundRenderer` exists. So a tile of it draws with Salt's material. unverified live.
	/// </summary>
	internal static class ChemElementsCaustic
	{
		internal const string SolutionId = "CausticSolution";
		internal const string SolidId = "SodiumHydroxide";
		internal const string MoltenId = "MoltenSodiumHydroxide";

		/// <summary>NaOH mass fraction of the solution: 47.907 g in 956.329 g.</summary>
		internal const float NaOHMassFraction = 0.050095f;

		private const float SolutionMolarMassGPerMol = 18.525f;
		private const float SolutionFreezingPointK = 268.3f;
		private const float SolutionBoilingPointK = 373.85f;

		private const float NaOHMolarMassGPerMol = 39.997f;
		private const float NaOHMeltingPointK = 596f;

		internal static void Register()
		{
			ElementRegistry.AddStrings(SolutionId, "Caustic Solution",
				"Water carrying about five percent dissolved sodium hydroxide, the lye a chlor-alkali "
				+ "cell leaves behind once the salt is gone. Strongly basic: it neutralises acid, "
				+ "and it gives up its sodium hydroxide as a solid when it boils or freezes.");
			ElementRegistry.AddStrings(SolidId, "Sodium Hydroxide",
				"Lye. A white, waxy, strongly basic solid that pulls water out of the air and "
				+ "dissolves in it with a lot of heat.");
			ElementRegistry.AddStrings(MoltenId, "Molten Sodium Hydroxide",
				"Sodium hydroxide above its 596 K melting point: a clear, very corrosive liquid.");

			// Built by hand rather than through RegisterLiquid, because it carries ore on both
			// transitions as Klei's Salt Water does (liquid.yaml SaltWater: Ice ore on freezing,
			// Salt ore on boiling). Every other field is RegisterLiquid's vanilla default.
			ElementRegistry.Register(new ElementData.ElementEntry
			{
				elementId = SolutionId,
				localizationID = "STRINGS.ELEMENTS.CAUSTICSOLUTION.NAME",
				dlcId = "",
				state = Element.State.Liquid,
				specificHeatCapacity = 3.92f,
				thermalConductivity = 0.60f,
				molarMass = SolutionMolarMassGPerMol,
				maxMass = 1000f,
				liquidCompression = 1.01f,
				speed = 125f,
				minHorizontalFlow = 0.01f,
				minVerticalFlow = 0.01f,
				solidSurfaceAreaMultiplier = 1f,
				liquidSurfaceAreaMultiplier = 25f,
				gasSurfaceAreaMultiplier = 1f,
				lowTemp = SolutionFreezingPointK,
				lowTempTransitionTarget = "Ice",
				lowTempTransitionOreId = SolidId,
				lowTempTransitionOreMassConversion = NaOHMassFraction,
				highTemp = SolutionBoilingPointK,
				highTempTransitionTarget = "Steam",
				highTempTransitionOreId = SolidId,
				highTempTransitionOreMassConversion = NaOHMassFraction,
				defaultTemperature = 300f,
				defaultMass = 1000f,
				toxicity = 0f,
				lightAbsorptionFactor = 0.25f,
				radiationAbsorptionFactor = 0.8f,
				radiationPer1000Mass = 0f,
				materialCategory = "Unbreathable",
				isDisabled = false
			});
			ElementRegistry.SetArtDonor(SolutionId, SimHashes.SaltWater);

			ElementRegistry.RegisterSolid(
				elementId: SolidId,
				localizationID: "STRINGS.ELEMENTS.SODIUMHYDROXIDE.NAME",
				specificHeatCapacity: 1.49f,
				thermalConductivity: 0.444f,
				molarMass: NaOHMolarMassGPerMol,
				meltsTo: MoltenId,
				meltingPointK: NaOHMeltingPointK,
				// Salt's dig values (solid.yaml Salt: hardness 5, strength 0.1), its neighbour.
				hardness: 5f,
				strength: 0.1f,
				materialCategory: "ConsumableOre");
			ElementRegistry.SetArtDonor(SolidId, SimHashes.Salt);

			ElementRegistry.RegisterLiquid(
				elementId: MoltenId,
				localizationID: "STRINGS.ELEMENTS.MOLTENSODIUMHYDROXIDE.NAME",
				specificHeatCapacity: 2.15f,
				thermalConductivity: 0.444f,
				molarMass: NaOHMolarMassGPerMol,
				freezesTo: SolidId,
				freezingPointK: NaOHMeltingPointK,
				// NaOH gas (1661 K) is out of scope: its own id is vanilla's "no transition".
				boilsTo: MoltenId,
				boilingPointK: 0f,
				defaultTemperatureK: 700f);
			ElementRegistry.SetArtDonor(MoltenId, SimHashes.MoltenSalt);

			// The solution's thermodynamic half: water's curve per kilogram, at the solution's
			// molar mass (the DirtyWater family's construction, MaterialProperties.cs).
			MaterialPropertyRegistry.RegisterFamily(
				new MaterialProperties(
					molecularMassGPerMol: SolutionMolarMassGPerMol,
					latentHeatOfVaporizationJPerMol: 41802f,   // water's 2256.5 kJ/kg at M = 18.525
					// Water's 3.8782059839e-19 lowered for the 1.350 K elevation (class note).
					evaporationCoefficientA: 3.7721466451e-19,
					evaporationCoefficientB: 7.90030107708,
					minLiquidPressurePa: 6300f,
					criticalPointPressurePa: 6000000f,
					heatCapacityRatio: 1.333333f,
					liquidMolarVolumeLPerMol: 0.018f,
					freezingTemperatureOverrideK: SolutionFreezingPointK,
					workingGasThermalEfficiency: 0.05f,
					latentHeatOfFusionJPerMol: 6179f),   // water's 333.55 kJ/kg at M = 18.525
				(SimHashes)Hash.SDBMLower(SolutionId));

			// NaOH's fusion heat on the solid/melt pair, 6.36 kJ/mol [CRC], unverified against an
			// opened source. The gas is not registered, so the vapour half is a placeholder
			// that can never act: a curve whose pressure stays near zero, condensation off, and a
			// vaporization heat (175 kJ/mol, about NaOH's real figure, unverified) that no
			// transition reads because the melt boils to itself.
			MaterialPropertyRegistry.RegisterFamily(
				new MaterialProperties(
					molecularMassGPerMol: NaOHMolarMassGPerMol,
					latentHeatOfVaporizationJPerMol: 175000f,
					evaporationCoefficientA: 1e-30,
					evaporationCoefficientB: 1.0,
					minLiquidPressurePa: 6300f,
					criticalPointPressurePa: 6000000f,
					heatCapacityRatio: 1.333333f,
					liquidMolarVolumeLPerMol: 0.0222f,   // 39.997 g/mol over 1.80 g/mL (melt)
					canCondense: false,
					latentHeatOfFusionJPerMol: 6360f),
				(SimHashes)Hash.SDBMLower(SolidId), (SimHashes)Hash.SDBMLower(MoltenId));
		}
	}
}
