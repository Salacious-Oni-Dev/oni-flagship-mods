using OniFramework;

namespace Mod2MatterEnvironment
{
	/// <summary>
	/// ISOPROPANOL (2-propanol), gas, liquid and solid: the second real alcohol a hand sanitizer can run on. Klei already has Ethanol, EthanolGas and SolidEthanol; this is the same three-phase shape.
	/// No world source and no machine make it yet, so it exists only where something puts it.
	///
	/// NUMBERS, NIST Chemistry WebBook, 2-propanol (CAS 67-63-0), read:
	/// - normal boiling point 355.5 K (average of 102 values), enthalpy of vaporization 39.85 kJ/mol at 355.4 K
	/// (Majer and Svoboda, 1985);
	/// - fusion 185.75 K (Ogimachi, Corcoran et al., 1961), enthalpy of fusion 5.410 kJ/mol (Andon, Counsell
	/// et al., 1963);
	/// - liquid heat capacity 154.43 J/(mol K) at 298.15 K (Andon, Counsell et al., 1963), 2.570 J/(g K) at
	/// M 60.096.
	/// Recalled, unverified: gas heat capacity 89.3 J/(mol K) (1.486 J/(g K)) and liquid conductivity 0.135.
	/// Approximations: gas conductivity 0.015 (beside Klei's EthanolGas class of gases), and the solid's heat capacity
	/// and conductivity, the liquid's.
	///
	/// NO PROPERTY FAMILY, as SulfurTrioxide (ChemElementsCompounds.cs): it stays on Klei's fixed transition
	/// points until something needs its vapour curve. Art is borrowed from Klei's ethanol phases.
	/// </summary>
	internal static class IsopropanolElements
	{
		internal const string GasId = "IsopropanolGas";
		internal const string LiquidId = "Isopropanol";
		internal const string SolidId = "SolidIsopropanol";

		private const float MolarMass = 60.096f;
		private const float BoilingPointK = 355.5f;
		private const float MeltingPointK = 185.75f;

		internal static void Register()
		{
			ElementRegistry.AddStrings(GasId, "Isopropanol Gas",
				"Isopropyl alcohol boiled above 355.5 K. Its vapour is flammable.");
			ElementRegistry.AddStrings(LiquidId, "Isopropanol",
				"Isopropyl alcohol, rubbing alcohol: a clear liquid that kills germs on contact and dries "
				+ "off the skin. A hand sanitizer can run on it.");
			ElementRegistry.AddStrings(SolidId, "Solid Isopropanol",
				"Isopropyl alcohol frozen below 185.75 K.");

			ElementRegistry.RegisterGas(
				elementId: GasId,
				localizationID: "STRINGS.ELEMENTS.ISOPROPANOLGAS.NAME",
				specificHeatCapacity: 1.486f,
				thermalConductivity: 0.015f,      // Approximation
				molarMass: MolarMass,
				condensesTo: LiquidId,
				condensationPointK: BoilingPointK,
				defaultTemperatureK: 380f);
			ElementRegistry.SetArtDonor(GasId, SimHashes.EthanolGas);

			ElementRegistry.RegisterLiquid(
				elementId: LiquidId,
				localizationID: "STRINGS.ELEMENTS.ISOPROPANOL.NAME",
				specificHeatCapacity: 2.570f,
				thermalConductivity: 0.135f,
				molarMass: MolarMass,
				freezesTo: SolidId,
				freezingPointK: MeltingPointK,
				boilsTo: GasId,
				boilingPointK: BoilingPointK,
				defaultTemperatureK: 295f);
			ElementRegistry.SetArtDonor(LiquidId, SimHashes.Ethanol);

			ElementRegistry.RegisterSolid(
				elementId: SolidId,
				localizationID: "STRINGS.ELEMENTS.SOLIDISOPROPANOL.NAME",
				specificHeatCapacity: 2.570f,     // Approximation: the liquid's
				thermalConductivity: 0.135f,      // Approximation: the liquid's
				molarMass: MolarMass,
				meltsTo: LiquidId,
				meltingPointK: MeltingPointK,
				hardness: 2f,
				strength: 0.3f,
				materialCategory: "Liquifiable",
				defaultTemperatureK: 170f);
			ElementRegistry.SetArtDonor(SolidId, SimHashes.SolidEthanol);
		}
	}
}
