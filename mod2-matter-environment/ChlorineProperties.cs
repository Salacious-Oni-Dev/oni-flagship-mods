using OniFramework;

namespace Mod2MatterEnvironment
{
	/// <summary>
	/// CHLORINE'S VAPOUR CURVE, the bridge stage of the Mars LOX cascade. Vanilla ONI already has the three elements (Chlorine Gas,
	/// Liquid Chlorine, Solid Chlorine) and Mod 1's chlor-alkali cell already makes the gas; this
	/// row only gives them the framework's pressure-dependent phase model, as the framework's own
	/// families give CO2, O2, and CH4 theirs.
	///
	/// WHY THE CASCADE NEEDS IT. On the curves this project ships, CH4 cannot be liquid above
	/// 195.02 K (its curve at the 6 MPa critical pressure, fw MaterialProperties.cs), liquid CO2
	/// cannot be colder than its 217.82 K triple point, and the Martian night is 220.15 K. Nothing
	/// else reaches below 195 K, so CH4 never condenses and neither does N2. Chlorine sits in the
	/// gap: it condenses against the Martian night and boils down to 172.17 K.
	///
	/// NUMBERS, recalled and not opened, so unverified like the rest of Mod 2's chemistry rows:
	/// - M 70.906 g/mol
	/// - normal boiling point 239.11 K (vanilla's own condensation point for Chlorine Gas)
	/// - triple point 172.17 K at 1.392 kPa (vanilla's own freezing point for Liquid Chlorine)
	/// - vaporization 20.41 kJ/mol at the boiling point (287.8 kJ/kg)
	/// - fusion 6.406 kJ/mol
	/// - liquid density 1.5625 g/mL at the boiling point, so 45.38 mL/mol
	///
	/// VAPOUR CURVE. In Stationeers' form P = A·T^B (kPa), fitted through the two real points
	/// (239.11 K, 101.325 kPa) and (172.17 K, 1.392 kPa): B = 13.0543605102, A = 9.0083284561e-30.
	/// Against the project's standard 6 MPa critical pressure that puts the critical point at
	/// 326.9 K, where the real one is 416.9 K at 7.99 MPa; a power law cannot hold both ends, and the
	/// cascade runs between the triple point and about 1 MPa (284.9 K).
	///
	/// THE FLOOR IS THE REAL TRIPLE PRESSURE, 1392 Pa, not the 6.3 kPa Armstrong limit every other
	/// row carries. With the Armstrong floor the evaporator would bottom at 193.28 K, 1.7 K under
	/// CH4's 195.02 K limit, and the CH4 stage could not run; at 1392 Pa it bottoms at 172.17 K and
	/// CH4 condenses at 2.25-3.2 MPa (172-180 K). Stationeers instead clamps each minimum liquid-pressure entry with
	/// <c>RocketMath.Max(entry, Chemistry.ArmstrongLimit)</c>. The floor is data on both sides
	/// (the simulation reads the registered value through MinLiquidPressureOf), so the difference is configured as data.
	/// </summary>
	internal static class ChlorineProperties
	{
		internal const float MolecularMassGPerMol = 70.906f;
		internal const double EvaporationCoefficientA = 9.0083284561e-30;
		internal const double EvaporationCoefficientB = 13.0543605102;
		internal const float TriplePressurePa = 1392f;

		/// <summary>Runs from the mod's OnLoad, beside the other family rows.</summary>
		internal static void Register()
		{
			MaterialPropertyRegistry.RegisterFamily(
				new MaterialProperties(
					molecularMassGPerMol: MolecularMassGPerMol,
					latentHeatOfVaporizationJPerMol: 20410f,
					evaporationCoefficientA: EvaporationCoefficientA,
					evaporationCoefficientB: EvaporationCoefficientB,
					minLiquidPressurePa: TriplePressurePa,
					criticalPointPressurePa: 6000000f,
					// Stationeers' simple-gas bucket, the one Mod 2's N2 row uses.
					heatCapacityRatio: 1.333333f,
					liquidMolarVolumeLPerMol: 0.04538f,
					latentHeatOfFusionJPerMol: 6406f),
				SimHashes.ChlorineGas, SimHashes.Chlorine, SimHashes.SolidChlorine);
		}
	}
}
