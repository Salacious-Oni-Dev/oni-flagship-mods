using OniFramework;

namespace Mod2MatterEnvironment
{
	/// <summary>
	/// SULFUR DIOXIDE -- what burning sulfur makes. The framework's fuel model names it as the sulfur product of a burn
	/// (<c>CombustionFuel.SulfurProduct</c>), and the contact process (milestone 3) oxidises it on to
	/// SO3. Registered as a gas and a liquid. The solid (200.7 K) is out of reach of a colony's
	/// industry, so the liquid freezes to itself, vanilla's "no transition".
	///
	/// NUMBERS. M 64.066 g/mol, bp 263.1 K, mp 200.7 K [CRC, chemistry-technical contract]. Compounds take
	/// their real molecular mass in both tables, as Klei writes CO2 44.01. These were recalled, not
	/// opened, and stay unverified until checked against a source:
	/// - gas cp 0.623 J/(g K) (39.9 J/(mol K) at 298 K)
	/// - liquid cp 1.36 J/(g K)
	/// - gas k 0.0096 W/(m K)
	/// - liquid k 0.21 W/(m K)
	/// - vaporization 24.94 kJ/mol at the boiling point
	/// - fusion 7.40 kJ/mol
	/// - vapour pressure about 330 kPa at 293.15 K
	///
	/// VAPOUR CURVE, computed rather than assumed. In Stationeers' form P = A·T^B (kPa), fitted
	/// through (263.1 K, 101.325 kPa) and (293.15 K, 330 kPa): B = 10.918, A = 3.8317e-25. Against
	/// the project's standard 6 MPa critical pressure, that puts the critical point at 382 K, where
	/// the real one is 430.6 K. A power law cannot hold both ends, and the colony-relevant range is
	/// near the boiling point. This is a DIVERGENCE, listed in the register.
	///
	/// TOXIC IN LIFE, NOT YET IN GAME. Real SO2 is a respiratory poison, but ONI's toxicity field is 0
	/// on every vanilla gas, Chlorine Gas included (gas.yaml), so this one is 0 too. What a duplicant
	/// suffers from it is gameplay for a later slice.
	/// </summary>
	internal static class ChemElementsSulfur
	{
		internal const string GasId = "SulfurDioxide";
		internal const string LiquidId = "LiquidSulfurDioxide";

		internal static readonly SimHashes GasHash = (SimHashes)Hash.SDBMLower(GasId);

		private const float MolarMassGPerMol = 64.066f;
		private const float BoilingPointK = 263.1f;

		internal static void Register()
		{
			ElementRegistry.AddStrings(GasId, "Sulfur Dioxide",
				"A choking, sharp-smelling gas that sulfur turns into when it burns. Poisonous to "
				+ "breathe, and the first step toward sulfuric acid.");
			ElementRegistry.AddStrings(LiquidId, "Liquid Sulfur Dioxide",
				"Sulfur dioxide condensed below its 263.1 K boiling point.");

			ElementRegistry.RegisterGas(
				elementId: GasId,
				localizationID: "STRINGS.ELEMENTS.SULFURDIOXIDE.NAME",
				specificHeatCapacity: 0.623f,
				thermalConductivity: 0.0096f,
				molarMass: MolarMassGPerMol,
				condensesTo: LiquidId,
				condensationPointK: BoilingPointK,
				toxicity: 0f);
			ElementRegistry.SetArtDonor(GasId, SimHashes.ChlorineGas);

			ElementRegistry.RegisterLiquid(
				elementId: LiquidId,
				localizationID: "STRINGS.ELEMENTS.LIQUIDSULFURDIOXIDE.NAME",
				specificHeatCapacity: 1.36f,
				thermalConductivity: 0.21f,
				molarMass: MolarMassGPerMol,
				freezesTo: LiquidId,
				freezingPointK: 0f,
				boilsTo: GasId,
				boilingPointK: BoilingPointK,
				toxicity: 0f,
				defaultTemperatureK: 250f);
			ElementRegistry.SetArtDonor(LiquidId, SimHashes.Chlorine);

			MaterialPropertyRegistry.RegisterFamily(
				new MaterialProperties(
					molecularMassGPerMol: MolarMassGPerMol,
					latentHeatOfVaporizationJPerMol: 24940f,
					evaporationCoefficientA: 3.8317033487e-25,
					evaporationCoefficientB: 10.9177708026,
					minLiquidPressurePa: 6300f,
					criticalPointPressurePa: 6000000f,
					// The bucket the framework's own CO2 family uses (MaterialProperties.cs).
					heatCapacityRatio: 1.333333f,
					liquidMolarVolumeLPerMol: 0.0441f,   // 64.066 g/mol over 1.46 g/mL at bp
					latentHeatOfFusionJPerMol: 7400f),
				GasHash, (SimHashes)Hash.SDBMLower(LiquidId));
		}
	}
}
