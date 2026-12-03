using OniFramework;

namespace Mod2MatterEnvironment
{
	/// <summary>
	/// THE 31 ELEMENTS of the chemistry expansion : the
	/// chemistry group (Ca V Pt Na Mg Br K Li Pd I), the electronics group (Si Ga As Se Ge In Sn Sb
	/// B), the noble gases (Ar Ne Kr Xe Rn) and the inert ores (Ti Zr Cr Mo Ag Mn Bi). All of them
	/// are DATA here: registered, findable, paintable, importable. None has a world source or a
	/// machine yet; the reactions that make or use them are later items, and the sizing 
	/// moved Mg, Li, K and Br to Alpha 4 as data only.
	///
	/// WHERE THE NUMBERS COME FROM. Molar mass, melting and boiling points, density, solid specific
	/// heat and thermal conductivity are the chemistry-technical contract tables, which cite CRC. They were
	/// carried over, not re-opened against CRC here, so they stay unverified until checked.
	/// Everything else is one of the approximations below, each taken from what Klei does for its own
	/// metals (StreamingAssets/elements/*.yaml, Lead / MoltenLead / LeadGas):
	/// - One specific heat for all three phases, as Klei writes Lead 0.128 in every phase.
	/// - Liquid conductivity a third of the solid's and gas a tenth (Lead 35 / 11 / 3.5).
	/// - A molten metal flows like Klei's molten metals (speed 100, minimum flows 25 and 1), and
	/// its cell holds its own density in kilograms per litre times 1000.
	/// - The solid's category is RareMaterials (Niobium's and Fullerene's), not RefinedMetal and
	/// with no BuildableAny tag, so no vanilla build recipe can take a data-only metal before
	/// its gameplay is designed.
	/// - Hardness follows Klei's spread (Lead 10, Aluminum 25, Steel 50, Cobalt 75, Tungsten
	/// 200): soft alkali and low-melting metals 5, hard refractory metals 75-150.
	///
	/// ONI'S MOLAR-MASS CONVENTION. Diatomic elements are written at their ATOMIC mass in the
	/// element table (Br 79.904, I 126.904), as Klei writes Oxygen 15.9994 and NitrogenElements
	/// writes 14.0067. None of these gets a property-registry family here, so the real molecular
	/// mass (Br2 159.808) has nowhere to go yet; without a family a substance is inert in the
	/// registry and changes phase at Klei's fixed points, as every vanilla metal does.
	///
	/// WHAT IS LEFT OUT, and why:
	/// - Silicon's gas. The CP 2 makes silicon a debris solid plus Molten Silicon for Mod 5's
	/// dies; the 3538 K gas is out of a colony's reach, so the melt boils to itself.
	/// - Arsenic's gas. Arsenic sublimes at 887 K and has no liquid at 1 atm, but no vanilla gas
	/// condenses straight to a solid and the sim's condensation paths assume a liquid target
	/// (custom SimDLL simulation implementation conduits.h:1255). Registering the gas would make
	/// arsenic vapour that never deposits again. So arsenic is a solid with no transition until
	/// deposition is designed (needed by Pt poisoning, , Alpha 4).
	/// - Every colour. A registered gas or liquid takes a generated colour from its index; there
	/// is no colour field to set, so iodine's violet vapour is not violet.
	/// </summary>
	internal static class ChemElementsTable
	{
		/// <summary>Mod 5's die feedstock: Silicon is a solid, and its melt Molten Silicon.</summary>
		internal const string SiliconId = "Silicon";
		internal const string MoltenSiliconId = "MoltenSilicon";

		private const string RareMaterials = "RareMaterials";

		internal static void Register()
		{
			// --- Chemistry group ---------------------------------------------------------
			Metal("Calcium", "Calcium", "A soft, silvery light metal that tarnishes in air and "
				+ "fizzes in water. Lime, quicklime and gypsum are its compounds.",
				40.078f, 1115f, 1757f, 1.55f, 0.647f, 201f, 25f,
				SimHashes.Aluminum, SimHashes.MoltenAluminum, SimHashes.AluminumGas);
			Metal("Vanadium", "Vanadium", "A hard, grey-blue metal. Its oxide is the catalyst "
				+ "that turns sulfur dioxide into sulfur trioxide.",
				50.942f, 2183f, 3680f, 6.0f, 0.489f, 30.7f, 75f,
				SimHashes.Steel, SimHashes.MoltenSteel, SimHashes.SteelGas);
			Metal("Platinum", "Platinum", "A dense, white precious metal that speeds reactions "
				+ "without being used up, until arsenic poisons it.",
				195.08f, 2041.4f, 4098f, 21.45f, 0.133f, 71.6f, 50f,
				SimHashes.Iridium, SimHashes.MoltenIridium, SimHashes.IridiumGas);
			Metal("Sodium", "Sodium", "A soft metal that can be cut with a knife and burns on "
				+ "contact with water.",
				22.990f, 370.94f, 1156f, 0.968f, 1.228f, 142f, 5f,
				SimHashes.Lead, SimHashes.Mercury, SimHashes.MercuryGas);
			Metal("Magnesium", "Magnesium", "A light, strong metal that burns with a blinding "
				+ "white flame.",
				24.305f, 923f, 1363f, 1.738f, 1.023f, 156f, 25f,
				SimHashes.Aluminum, SimHashes.MoltenAluminum, SimHashes.AluminumGas);
			Metal("Potassium", "Potassium", "A soft metal, even more violent in water than "
				+ "sodium.",
				39.098f, 336.7f, 1032f, 0.862f, 0.757f, 102.5f, 5f,
				SimHashes.Lead, SimHashes.Mercury, SimHashes.MercuryGas);
			Metal("Lithium", "Lithium", "The lightest metal, light enough to float on oil.",
				6.94f, 453.65f, 1603f, 0.534f, 3.582f, 84.8f, 5f,
				SimHashes.Aluminum, SimHashes.MoltenAluminum, SimHashes.AluminumGas);
			Metal("Palladium", "Palladium", "A silvery precious metal that soaks up hydrogen "
				+ "like a sponge.",
				106.42f, 1828.05f, 3236f, 12.02f, 0.244f, 71.8f, 50f,
				SimHashes.Iridium, SimHashes.MoltenIridium, SimHashes.IridiumGas);

			// Bromine: a liquid at room temperature, so the liquid takes the bare name, as Klei's
			// liquid chlorine is "Chlorine". Atomic mass (ONI's diatomic convention). The gas and
			// solid values beside the liquid's CRC cp/k are recalled, unverified: Br2 gas
			// cp 36.0 J/(mol K) over 159.808 g/mol, gas k 0.0048; the solid takes the liquid's.
			Halogen(solidId: "SolidBromine", solidName: "Solid Bromine",
				liquidId: "Bromine", liquidName: "Bromine",
				gasId: "BromineGas", gasName: "Bromine Gas",
				description: "A dense red-brown halogen, one of only two elements that are liquid at "
					+ "room temperature. Its fumes are choking.",
				molarMass: 79.904f, meltK: 265.8f, boilK: 332.0f,
				solidCp: 0.474f, solidK: 0.122f, liquidCp: 0.474f, liquidK: 0.122f,
				gasCp: 0.226f, gasK: 0.0048f, defaultPhaseTemperatureK: 293.15f,
				solidDonor: SimHashes.SolidChlorine);

			// Iodine: a solid at room temperature. Atomic mass. The liquid takes the solid's cp
			// (approximation); I2 gas cp 36.9 J/(mol K) over 253.81 g/mol and gas k 0.006 are recalled,
			// unverified. Real iodine sublimes readily below its melting point; Klei's model has
			// no sublimation between fixed points, so it melts and boils.
			Halogen(solidId: "Iodine", solidName: "Iodine",
				liquidId: "LiquidIodine", liquidName: "Liquid Iodine",
				gasId: "IodineGas", gasName: "Iodine Gas",
				description: "Lustrous grey-violet crystals that give off a violet vapour when warm. "
					+ "Once burned out of kelp ash.",
				molarMass: 126.904f, meltK: 386.85f, boilK: 457.4f,
				solidCp: 0.214f, solidK: 0.449f, liquidCp: 0.214f, liquidK: 0.449f / 3f,
				gasCp: 0.145f, gasK: 0.006f, defaultPhaseTemperatureK: 300f,
				solidDonor: SimHashes.Graphite);

			// --- Electronics group -------------------------------------------------------
			ElementRegistry.AddStrings(SiliconId, "Silicon",
				"A lustrous, blue-grey semiconductor, won from sand and carbon in an arc furnace. "
				+ "The stuff of computer chips.");
			ElementRegistry.AddStrings(MoltenSiliconId, "Molten Silicon",
				"Silicon above its 1687 K melting point.");
			MetalPhases(SiliconId, MoltenSiliconId, gasId: null,
				molarMass: 28.086f, meltK: 1687f, boilK: 3538f, densityGPerMl: 2.329f,
				cp: 0.705f, k: 149f, hardness: 75f,
				solidDonor: SimHashes.Graphite, liquidDonor: SimHashes.MoltenGlass,
				gasDonor: SimHashes.RockGas);

			Metal("Gallium", "Gallium", "A silvery metal that melts in the hand.",
				69.723f, 302.91f, 2673f, 5.91f, 0.371f, 40.6f, 5f,
				SimHashes.Lead, SimHashes.Mercury, SimHashes.MercuryGas);

			ElementRegistry.AddStrings("Arsenic", "Arsenic",
				"A brittle grey metalloid, poisonous to living things and to platinum catalysts. "
				+ "It turns straight to vapour when heated rather than melting.");
			ElementRegistry.RegisterSolid(
				elementId: "Arsenic",
				localizationID: "STRINGS.ELEMENTS.ARSENIC.NAME",
				specificHeatCapacity: 0.329f,
				thermalConductivity: 50.2f,
				molarMass: 74.922f,
				// Sublimation (887 K) is not modelled: see the class note. Its own id is vanilla's
				// "no transition".
				meltsTo: "Arsenic",
				meltingPointK: 0f,
				hardness: 25f,
				strength: 0.5f,
				materialCategory: RareMaterials);
			ElementRegistry.SetArtDonor("Arsenic", SimHashes.Graphite);

			Metal("Selenium", "Selenium", "A grey-black, glassy semiconductor that conducts better "
				+ "in the light than in the dark.",
				78.971f, 494f, 958f, 4.81f, 0.321f, 0.52f, 10f,
				SimHashes.Obsidian, SimHashes.Petroleum, SimHashes.RockGas);
			Metal("Germanium", "Germanium", "A hard grey metalloid, the first transistors' "
				+ "semiconductor.",
				72.63f, 1211.4f, 3106f, 5.323f, 0.320f, 60.2f, 75f,
				SimHashes.Niobium, SimHashes.MoltenNiobium, SimHashes.NiobiumGas);
			Metal("Indium", "Indium", "A metal soft enough to scratch with a fingernail.",
				114.82f, 429.75f, 2345f, 7.31f, 0.233f, 81.8f, 5f,
				SimHashes.Lead, SimHashes.MoltenLead, SimHashes.LeadGas);
			Metal("Tin", "Tin", "A soft, silvery metal that melts easily. Mixed with other metals "
				+ "it makes solder.",
				118.71f, 505.08f, 2875f, 7.265f, 0.228f, 66.8f, 10f,
				SimHashes.Lead, SimHashes.MoltenLead, SimHashes.LeadGas);
			Metal("Antimony", "Antimony", "A brittle, silvery metalloid.",
				121.76f, 903.78f, 1860f, 6.697f, 0.207f, 24.4f, 25f,
				SimHashes.Lead, SimHashes.MoltenLead, SimHashes.LeadGas);
			Metal("Boron", "Boron", "A hard, dark metalloid with one of the highest melting points "
				+ "of any element.",
				10.81f, 2349f, 4200f, 2.34f, 1.026f, 27.4f, 150f,
				SimHashes.RefinedCarbon, SimHashes.MoltenCarbon, SimHashes.CarbonGas);

			// --- Noble gases -------------------------------------------------------------
			// Gas cp and k are tabulated values. The liquid's are recalled, unverified, and the
			// solid takes the liquid's. Radon's liquid values are approximations scaled from
			// xenon's by molar mass: no source was recalled for them.
			Noble("Argon", "Argon", "A colourless, unreactive gas, about two percent of the "
				+ "Martian air.", 39.948f, 83.81f, 87.30f, 0.520f, 0.0177f, 1.117f, 0.128f);
			Noble("Neon", "Neon", "A colourless, unreactive gas that glows red-orange in a "
				+ "discharge tube.", 20.180f, 24.56f, 27.10f, 1.030f, 0.0491f, 1.86f, 0.155f);
			Noble("Krypton", "Krypton", "A heavy, unreactive gas.",
				83.798f, 115.78f, 119.93f, 0.248f, 0.0094f, 0.54f, 0.09f);
			Noble("Xenon", "Xenon", "A very heavy, unreactive gas. Ion thrusters run on it.",
				131.29f, 161.4f, 165.05f, 0.158f, 0.0057f, 0.34f, 0.07f);
			Noble("Radon", "Radon", "A radioactive noble gas that seeps out of radium and uranium "
				+ "ore. Its radioactivity is not modelled yet.",
				222f, 202f, 211.3f, 0.094f, 0.0036f, 0.20f, 0.06f);
			// Helium is NOT registered here.
			// Vanilla ships Helium and LiquidHelium (gas.yaml, liquid.yaml), and ElementLoader.Load keeps the first entry
			// per hash (ElementLoader), so 's Noble("Helium") was dead for both and added only SolidHelium,
			// which sorts into the solids (ElementLoader) and moved every gas and liquid index by one. The
			// rocket's interstage fill and the Helium voice use vanilla's Helium. Its cp 5.193 J/gK intent is open.

			// --- Inert ores --------------------------------------------------------------
			Metal("Titanium", "Titanium", "A strong, light metal that shrugs off corrosion.",
				47.867f, 1941f, 3560f, 4.506f, 0.523f, 21.9f, 75f,
				SimHashes.Steel, SimHashes.MoltenSteel, SimHashes.SteelGas);
			Metal("Zirconium", "Zirconium", "A grey metal that resists acids.",
				91.224f, 2128f, 4682f, 6.52f, 0.278f, 22.6f, 75f,
				SimHashes.Steel, SimHashes.MoltenSteel, SimHashes.SteelGas);
			Metal("Chromium", "Chromium", "A hard, mirror-bright metal. A little of it makes steel "
				+ "stainless.",
				51.996f, 2180f, 2944f, 7.19f, 0.449f, 93.9f, 150f,
				SimHashes.Steel, SimHashes.MoltenSteel, SimHashes.SteelGas);
			Metal("Molybdenum", "Molybdenum", "A refractory metal that stiffens steel against heat "
				+ "and acid.",
				95.95f, 2896f, 4912f, 10.28f, 0.251f, 138f, 100f,
				SimHashes.Tungsten, SimHashes.MoltenTungsten, SimHashes.TungstenGas);
			Metal("Silver", "Silver", "A bright white metal, the best conductor of heat and "
				+ "electricity there is.",
				107.868f, 1234.93f, 2435f, 10.49f, 0.235f, 429f, 25f,
				SimHashes.Aluminum, SimHashes.MoltenAluminum, SimHashes.AluminumGas);
			Metal("Manganese", "Manganese", "A hard, brittle grey metal.",
				54.938f, 1519f, 2334f, 7.21f, 0.479f, 7.81f, 75f,
				SimHashes.Iron, SimHashes.MoltenIron, SimHashes.IronGas);
			Metal("Bismuth", "Bismuth", "A heavy, brittle metal that grows iridescent stepped "
				+ "crystals.",
				208.98f, 544.7f, 1837f, 9.78f, 0.122f, 7.97f, 10f,
				SimHashes.Lead, SimHashes.MoltenLead, SimHashes.LeadGas);
		}

		/// <summary>A metal in all three phases: <c>id</c>, <c>Molten&lt;id&gt;</c>, <c>&lt;id&gt;Gas</c>.</summary>
		private static void Metal(string id, string name, string description,
			float molarMass, float meltK, float boilK, float densityGPerMl, float cp, float k,
			float hardness, SimHashes solidDonor, SimHashes liquidDonor, SimHashes gasDonor)
		{
			string moltenId = "Molten" + id;
			string gasId = id + "Gas";
			ElementRegistry.AddStrings(id, name, description);
			ElementRegistry.AddStrings(moltenId, "Molten " + name,
				name + " above its melting point.");
			ElementRegistry.AddStrings(gasId, name + " Gas", name + " boiled to a vapour.");
			MetalPhases(id, moltenId, gasId, molarMass, meltK, boilK, densityGPerMl, cp, k,
				hardness, solidDonor, liquidDonor, gasDonor);
		}

		/// <summary>
		/// The solid, its melt and (unless <paramref name="gasId"/> is null) its vapour, written to
		/// Klei's own metal conventions (the class note). With no gas the melt boils to itself.
		/// </summary>
		private static void MetalPhases(string solidId, string moltenId, string gasId,
			float molarMass, float meltK, float boilK, float densityGPerMl, float cp, float k,
			float hardness, SimHashes solidDonor, SimHashes liquidDonor, SimHashes gasDonor)
		{
			ElementRegistry.RegisterSolid(
				elementId: solidId,
				localizationID: "STRINGS.ELEMENTS." + solidId.ToUpperInvariant() + ".NAME",
				specificHeatCapacity: cp,
				thermalConductivity: k,
				molarMass: molarMass,
				meltsTo: moltenId,
				meltingPointK: meltK,
				hardness: hardness,
				strength: hardness <= 10f ? 0.3f : 0.8f,
				materialCategory: RareMaterials);
			ElementRegistry.SetArtDonor(solidId, solidDonor);

			float maxMass = densityGPerMl * 1000f;
			ElementRegistry.Register(new ElementData.ElementEntry
			{
				elementId = moltenId,
				localizationID = "STRINGS.ELEMENTS." + moltenId.ToUpperInvariant() + ".NAME",
				dlcId = "",
				state = Element.State.Liquid,
				specificHeatCapacity = cp,
				thermalConductivity = k / 3f,
				molarMass = molarMass,
				// MoltenLead's flow (liquid.yaml): metals pour slowly and pool deep.
				maxMass = maxMass,
				liquidCompression = 1.01f,
				speed = 100f,
				minHorizontalFlow = 25f,
				minVerticalFlow = 1f,
				solidSurfaceAreaMultiplier = 1f,
				liquidSurfaceAreaMultiplier = 25f,
				gasSurfaceAreaMultiplier = 1f,
				lowTemp = meltK,
				lowTempTransitionTarget = solidId,
				highTemp = gasId == null ? 0f : boilK,
				highTempTransitionTarget = gasId ?? moltenId,
				defaultTemperature = meltK + System.Math.Min(100f, (boilK - meltK) / 2f),
				defaultMass = maxMass * 0.3f,
				toxicity = 0f,
				lightAbsorptionFactor = 1f,
				radiationAbsorptionFactor = 0.85f,
				radiationPer1000Mass = 0f,
				// RegisterLiquid's category: vanilla liquids carry none in liquid.yaml.
				materialCategory = "Unbreathable",
				isDisabled = false
			});
			ElementRegistry.SetArtDonor(moltenId, liquidDonor);

			if (gasId == null)
			{
				return;
			}
			ElementRegistry.RegisterGas(
				elementId: gasId,
				localizationID: "STRINGS.ELEMENTS." + gasId.ToUpperInvariant() + ".NAME",
				specificHeatCapacity: cp,
				thermalConductivity: k / 10f,
				molarMass: molarMass,
				condensesTo: moltenId,
				condensationPointK: boilK,
				defaultTemperatureK: boilK + 300f,
				lightAbsorptionFactor: 0.5f);
			ElementRegistry.SetArtDonor(gasId, gasDonor);
		}

		/// <summary>A halogen in three phases, each with its own cp and k.</summary>
		private static void Halogen(string solidId, string solidName, string liquidId,
			string liquidName, string gasId, string gasName, string description,
			float molarMass, float meltK, float boilK, float solidCp, float solidK,
			float liquidCp, float liquidK, float gasCp, float gasK,
			float defaultPhaseTemperatureK, SimHashes solidDonor)
		{
			ElementRegistry.AddStrings(solidId, solidName, description);
			ElementRegistry.AddStrings(liquidId, liquidName, description);
			ElementRegistry.AddStrings(gasId, gasName, description);

			ElementRegistry.RegisterSolid(
				elementId: solidId,
				localizationID: "STRINGS.ELEMENTS." + solidId.ToUpperInvariant() + ".NAME",
				specificHeatCapacity: solidCp,
				thermalConductivity: solidK,
				molarMass: molarMass,
				meltsTo: liquidId,
				meltingPointK: meltK,
				hardness: 5f,
				strength: 0.3f,
				materialCategory: RareMaterials,
				defaultTemperatureK: System.Math.Min(defaultPhaseTemperatureK, meltK - 10f));
			ElementRegistry.SetArtDonor(solidId, solidDonor);

			ElementRegistry.RegisterLiquid(
				elementId: liquidId,
				localizationID: "STRINGS.ELEMENTS." + liquidId.ToUpperInvariant() + ".NAME",
				specificHeatCapacity: liquidCp,
				thermalConductivity: liquidK,
				molarMass: molarMass,
				freezesTo: solidId,
				freezingPointK: meltK,
				boilsTo: gasId,
				boilingPointK: boilK,
				defaultTemperatureK: (meltK + boilK) / 2f);
			ElementRegistry.SetArtDonor(liquidId, SimHashes.Chlorine);

			ElementRegistry.RegisterGas(
				elementId: gasId,
				localizationID: "STRINGS.ELEMENTS." + gasId.ToUpperInvariant() + ".NAME",
				specificHeatCapacity: gasCp,
				thermalConductivity: gasK,
				molarMass: molarMass,
				condensesTo: liquidId,
				condensationPointK: boilK,
				defaultTemperatureK: boilK + 50f);
			ElementRegistry.SetArtDonor(gasId, SimHashes.ChlorineGas);
		}

		/// <summary>
		/// A noble gas, its liquid and its solid: <c>id</c>, <c>Liquid&lt;id&gt;</c>,
		/// <c>Solid&lt;id&gt;</c>, Klei's oxygen naming and oxygen art.
		/// </summary>
		private static void Noble(string id, string name, string description, float molarMass,
			float meltK, float boilK, float gasCp, float gasK, float liquidCp, float liquidK)
		{
			string liquidId = "Liquid" + id;
			string solidId = "Solid" + id;
			ElementRegistry.AddStrings(id, name, description);
			ElementRegistry.AddStrings(liquidId, "Liquid " + name,
				name + " condensed below its " + boilK.ToString("0.##") + " K boiling point.");
			ElementRegistry.AddStrings(solidId, "Solid " + name,
				name + " frozen below " + meltK.ToString("0.##") + " K.");

			ElementRegistry.RegisterGas(
				elementId: id,
				localizationID: "STRINGS.ELEMENTS." + id.ToUpperInvariant() + ".NAME",
				specificHeatCapacity: gasCp,
				thermalConductivity: gasK,
				molarMass: molarMass,
				condensesTo: liquidId,
				condensationPointK: boilK);
			ElementRegistry.SetArtDonor(id, SimHashes.Oxygen);

			ElementRegistry.RegisterLiquid(
				elementId: liquidId,
				localizationID: "STRINGS.ELEMENTS." + liquidId.ToUpperInvariant() + ".NAME",
				specificHeatCapacity: liquidCp,
				thermalConductivity: liquidK,
				molarMass: molarMass,
				freezesTo: solidId,
				freezingPointK: meltK,
				boilsTo: id,
				boilingPointK: boilK,
				defaultTemperatureK: (meltK + boilK) / 2f);
			ElementRegistry.SetArtDonor(liquidId, SimHashes.LiquidOxygen);

			ElementRegistry.RegisterSolid(
				elementId: solidId,
				localizationID: "STRINGS.ELEMENTS." + solidId.ToUpperInvariant() + ".NAME",
				specificHeatCapacity: liquidCp,
				thermalConductivity: liquidK,
				molarMass: molarMass,
				meltsTo: liquidId,
				meltingPointK: meltK,
				hardness: 2f,
				strength: 0.3f,
				materialCategory: RareMaterials,
				defaultTemperatureK: meltK - 5f);
			ElementRegistry.SetArtDonor(solidId, SimHashes.SolidOxygen);
		}
	}
}
