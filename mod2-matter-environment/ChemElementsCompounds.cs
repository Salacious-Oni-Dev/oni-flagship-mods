using OniFramework;

namespace Mod2MatterEnvironment
{
	/// <summary>
	/// THE COMPOUNDS the Alpha 3 chains need, beside the caustic
	/// family (ChemElementsCaustic) and sulfur dioxide (ChemElementsSulfur):
	/// - Hydrogen Chloride, gas, liquid and solid (the HCl burner; /X2 real HCl gas).
	/// - Sulfur Trioxide, gas, liquid and solid, and Sulfuric Acid, liquid and solid.
	/// - Quicklime and its melt, Slaked Lime; Gypsum and Anhydrite (Mars sulfate ).
	/// - Salt Cake and its melt ( Mannheim); Vanadium Pentoxide and its melt, and the ore
	/// Vanadinite it comes from (catalyst).
	/// Ammonia and the nitrogen oxides and acid are Alpha 4 and are not registered here.
	///
	/// NUMBERS. Molar masses and melting/boiling points are from [CRC], carried over without source verification.
	/// Solid and liquid heat capacities are CRC molar values recalled and divided by the
	/// molar mass, unverified. Conductivities without a recalled source are approximations.
	///
	/// DECOMPOSITIONS. Slaked Lime and Gypsum lose their water on heating, and Sulfuric Acid splits
	/// into sulfur trioxide and water. A Klei transition has one product plus one "ore", and
	/// vanilla already gives a solid a GAS ore (solid.yaml SuperInsulator: MoltenTungsten plus
	/// SourGas 0.15), so each of these is that: the residue as the target, Steam as the ore at the
	/// water's exact mass fraction, so the kilograms close. Sulfuric acid's real split is a reaction
	/// that lands with the contact process; its transition here is set above it, at 700 K,
	/// as a thermal backstop.
	///
	/// ANHYDRITE is not in the compound list. Gypsum dehydrates at about 400 K, and without a CaSO4
	/// element that transition has nowhere honest to go, so it is added here: the smallest
	/// addition that keeps gypsum's water accounted for.
	/// </summary>
	internal static class ChemElementsCompounds
	{
		internal const string HClGasId = "HydrogenChloride";
		internal const string HClLiquidId = "LiquidHydrogenChloride";
		internal const string HClSolidId = "SolidHydrogenChloride";

		internal const string SO3GasId = "SulfurTrioxide";
		internal const string SO3LiquidId = "LiquidSulfurTrioxide";
		internal const string SO3SolidId = "SolidSulfurTrioxide";

		internal const string AcidId = "SulfuricAcid";
		internal const string AcidSolidId = "SolidSulfuricAcid";

		internal const string QuicklimeId = "Quicklime";
		internal const string MoltenQuicklimeId = "MoltenQuicklime";
		internal const string SlakedLimeId = "SlakedLime";
		internal const string GypsumId = "Gypsum";
		internal const string AnhydriteId = "Anhydrite";

		internal const string SaltCakeId = "SaltCake";
		internal const string MoltenSaltCakeId = "MoltenSaltCake";
		internal const string V2O5Id = "VanadiumPentoxide";
		internal const string MoltenV2O5Id = "MoltenVanadiumPentoxide";
		internal const string VanadiniteId = "Vanadinite";

		internal static readonly SimHashes HClGasHash = (SimHashes)Hash.SDBMLower(HClGasId);

		private const float HClMolarMass = 36.461f;
		private const float HClBoilingPointK = 188.1f;
		private const float HClMeltingPointK = 158.9f;

		internal static void Register()
		{
			RegisterHydrogenChloride();
			RegisterSulfurTrioxideAndAcid();
			RegisterCalcium();
			RegisterSodiumAndVanadium();
		}

		/// <summary>
		/// HCl, the burner's product (/X2). M 36.461, bp 188.1 K, mp 158.9 K [CRC]. Recalled,
		/// unverified: gas cp 29.1 J/(mol K) (0.799 J/(g K)), gas k 0.0145, vaporization
		/// 16.15 kJ/mol, fusion 1.99 kJ/mol, liquid density 1.19 g/mL at the boiling point, vapour
		/// pressure 4.26 MPa at 293.15 K. Liquid and solid cp and k are approximations.
		///
		/// VAPOUR CURVE, computed: P = A·T^B (kPa) through (188.1 K, 101.325 kPa) and
		/// (293.15 K, 4260 kPa) gives B = 8.42597, A = 6.94694e-18. Against the project's standard
		/// 6 MPa critical pressure that puts the critical point at 305 K; the real one is 324.6 K
		/// at 8.31 MPa. As for sulfur dioxide, a power law cannot hold both ends and the colony
		/// range is near the boiling point. DIVERGENCE, listed in the register.
		///
		/// Toxicity 0, as Klei's Chlorine Gas (gas.yaml): real HCl is corrosive to breathe; what a
		/// duplicant suffers from it is a later slice.
		/// </summary>
		private static void RegisterHydrogenChloride()
		{
			ElementRegistry.AddStrings(HClGasId, "Hydrogen Chloride",
				"A sharp, colourless gas that hydrogen and chlorine make when they burn together. "
				+ "It fumes in moist air, and dissolved in water it is hydrochloric acid.");
			ElementRegistry.AddStrings(HClLiquidId, "Liquid Hydrogen Chloride",
				"Hydrogen chloride condensed below its 188.1 K boiling point.");
			ElementRegistry.AddStrings(HClSolidId, "Solid Hydrogen Chloride",
				"Hydrogen chloride frozen below 158.9 K.");

			ElementRegistry.RegisterGas(
				elementId: HClGasId,
				localizationID: "STRINGS.ELEMENTS.HYDROGENCHLORIDE.NAME",
				specificHeatCapacity: 0.799f,
				thermalConductivity: 0.0145f,
				molarMass: HClMolarMass,
				condensesTo: HClLiquidId,
				condensationPointK: HClBoilingPointK,
				toxicity: 0f);
			ElementRegistry.SetArtDonor(HClGasId, SimHashes.ChlorineGas);

			ElementRegistry.RegisterLiquid(
				elementId: HClLiquidId,
				localizationID: "STRINGS.ELEMENTS.LIQUIDHYDROGENCHLORIDE.NAME",
				specificHeatCapacity: 1.6f,      // Approximation
				thermalConductivity: 0.3f,       // Approximation
				molarMass: HClMolarMass,
				freezesTo: HClSolidId,
				freezingPointK: HClMeltingPointK,
				boilsTo: HClGasId,
				boilingPointK: HClBoilingPointK,
				defaultTemperatureK: 175f);
			ElementRegistry.SetArtDonor(HClLiquidId, SimHashes.Chlorine);

			ElementRegistry.RegisterSolid(
				elementId: HClSolidId,
				localizationID: "STRINGS.ELEMENTS.SOLIDHYDROGENCHLORIDE.NAME",
				specificHeatCapacity: 1.6f,      // Approximation: the liquid's
				thermalConductivity: 0.3f,       // Approximation
				molarMass: HClMolarMass,
				meltsTo: HClLiquidId,
				meltingPointK: HClMeltingPointK,
				hardness: 2f,
				strength: 0.3f,
				materialCategory: "Liquifiable",
				defaultTemperatureK: 150f);
			ElementRegistry.SetArtDonor(HClSolidId, SimHashes.SolidChlorine);

			MaterialPropertyRegistry.RegisterFamily(
				new MaterialProperties(
					molecularMassGPerMol: HClMolarMass,
					latentHeatOfVaporizationJPerMol: 16150f,
					evaporationCoefficientA: 6.946937960191e-18,
					evaporationCoefficientB: 8.425966232991,
					minLiquidPressurePa: 6300f,
					criticalPointPressurePa: 6000000f,
					// The bucket every seeded family uses (MaterialProperties.cs), as SO2.
					heatCapacityRatio: 1.333333f,
					liquidMolarVolumeLPerMol: 0.0306f,   // 36.461 g/mol over 1.19 g/mL at bp
					latentHeatOfFusionJPerMol: 1992f),
				HClGasHash, (SimHashes)Hash.SDBMLower(HClLiquidId),
				(SimHashes)Hash.SDBMLower(HClSolidId));
		}

		/// <summary>
		/// SO3 (80.06, mp 290 K, bp 318 K) and H2SO4 (98.079, mp 283.46 K, liquid cp 1.38,
		/// density 1.83) [CRC]. SO3 gas cp 50.7 J/(mol K) (0.633 J/(g K)) recalled,
		/// unverified; SO3 liquid and solid cp, every SO3 k, and sulfuric acid's k 0.26 and solid cp
		/// are approximations. No property family: both stay on Klei's fixed transition points until the
		/// contact process needs their vapour behaviour.
		/// </summary>
		private static void RegisterSulfurTrioxideAndAcid()
		{
			ElementRegistry.AddStrings(SO3GasId, "Sulfur Trioxide",
				"What sulfur dioxide becomes over a vanadium catalyst. It reacts violently with "
				+ "water to make sulfuric acid.");
			ElementRegistry.AddStrings(SO3LiquidId, "Liquid Sulfur Trioxide",
				"Sulfur trioxide condensed below its 318 K boiling point.");
			ElementRegistry.AddStrings(SO3SolidId, "Solid Sulfur Trioxide",
				"Sulfur trioxide frozen below 290 K into white, needle-like crystals.");
			ElementRegistry.AddStrings(AcidId, "Sulfuric Acid",
				"A dense, oily, strongly acidic liquid: the most-made chemical of industry.");
			ElementRegistry.AddStrings(AcidSolidId, "Solid Sulfuric Acid",
				"Sulfuric acid frozen below 283.5 K.");

			ElementRegistry.RegisterGas(
				elementId: SO3GasId,
				localizationID: "STRINGS.ELEMENTS.SULFURTRIOXIDE.NAME",
				specificHeatCapacity: 0.633f,
				thermalConductivity: 0.01f,      // Approximation
				molarMass: 80.06f,
				condensesTo: SO3LiquidId,
				condensationPointK: 318f,
				defaultTemperatureK: 350f);
			ElementRegistry.SetArtDonor(SO3GasId, SimHashes.ChlorineGas);

			ElementRegistry.RegisterLiquid(
				elementId: SO3LiquidId,
				localizationID: "STRINGS.ELEMENTS.LIQUIDSULFURTRIOXIDE.NAME",
				specificHeatCapacity: 1.0f,      // Approximation
				thermalConductivity: 0.2f,       // Approximation
				molarMass: 80.06f,
				freezesTo: SO3SolidId,
				freezingPointK: 290f,
				boilsTo: SO3GasId,
				boilingPointK: 318f,
				defaultTemperatureK: 300f);
			ElementRegistry.SetArtDonor(SO3LiquidId, SimHashes.Chlorine);

			ElementRegistry.RegisterSolid(
				elementId: SO3SolidId,
				localizationID: "STRINGS.ELEMENTS.SOLIDSULFURTRIOXIDE.NAME",
				specificHeatCapacity: 1.0f,      // Approximation
				thermalConductivity: 0.2f,       // Approximation
				molarMass: 80.06f,
				meltsTo: SO3LiquidId,
				meltingPointK: 290f,
				hardness: 2f,
				strength: 0.3f,
				materialCategory: "Liquifiable",
				defaultTemperatureK: 280f);
			ElementRegistry.SetArtDonor(SO3SolidId, SimHashes.Salt);

			// Built by hand for the backstop's Steam ore (the class note): 18.367 % of H2SO4 is the
			// water that leaves as Steam, the rest leaves as SO3, so the kilograms close.
			ElementRegistry.Register(new ElementData.ElementEntry
			{
				elementId = AcidId,
				localizationID = "STRINGS.ELEMENTS.SULFURICACID.NAME",
				dlcId = "",
				state = Element.State.Liquid,
				specificHeatCapacity = 1.38f,
				thermalConductivity = 0.26f,     // Approximation
				molarMass = 98.079f,
				maxMass = 1000f,
				liquidCompression = 1.01f,
				speed = 125f,
				minHorizontalFlow = 0.01f,
				minVerticalFlow = 0.01f,
				solidSurfaceAreaMultiplier = 1f,
				liquidSurfaceAreaMultiplier = 25f,
				gasSurfaceAreaMultiplier = 1f,
				lowTemp = 283.46f,
				lowTempTransitionTarget = AcidSolidId,
				highTemp = 700f,
				highTempTransitionTarget = SO3GasId,
				highTempTransitionOreId = "Steam",
				highTempTransitionOreMassConversion = 0.183678f,   // 18.015 / 98.079
				defaultTemperature = 300f,
				defaultMass = 1000f,
				toxicity = 0f,
				lightAbsorptionFactor = 0.5f,
				radiationAbsorptionFactor = 0.8f,
				radiationPer1000Mass = 0f,
				materialCategory = "Unbreathable",
				isDisabled = false
			});
			ElementRegistry.SetArtDonor(AcidId, SimHashes.Petroleum);

			ElementRegistry.RegisterSolid(
				elementId: AcidSolidId,
				localizationID: "STRINGS.ELEMENTS.SOLIDSULFURICACID.NAME",
				specificHeatCapacity: 1.38f,     // Approximation: the liquid's
				thermalConductivity: 0.26f,      // Approximation
				molarMass: 98.079f,
				meltsTo: AcidId,
				meltingPointK: 283.46f,
				hardness: 2f,
				strength: 0.3f,
				materialCategory: "Liquifiable",
				defaultTemperatureK: 270f);
			ElementRegistry.SetArtDonor(AcidSolidId, SimHashes.Ice);
		}

		/// <summary>
		/// The lime chain and the sulfates. Klei's Lime is CaCO3 and stays the
		/// carbonate; no Calcium Carbonate element is added. Recalled molar cp, unverified:
		/// CaO 42.0, Ca(OH)2 87.5, CaSO4.2H2O 186, CaSO4 99.7 J/(mol K). Conductivities are approximations.
		/// Dig values are Lime's (solid.yaml: hardness 50, strength 0.2) for the oxides and softer
		/// for the sulfates, gypsum being Mohs 2.
		///
		/// GYPSUM IS A TILE (Mars sulfate deposit): a world solid needs only a donor
		/// material (unverified live).
		/// </summary>
		private static void RegisterCalcium()
		{
			ElementRegistry.AddStrings(QuicklimeId, "Quicklime",
				"Calcium oxide: what lime becomes when it is burned. It hisses and heats when "
				+ "water touches it.");
			ElementRegistry.AddStrings(MoltenQuicklimeId, "Molten Quicklime",
				"Quicklime above its 2886 K melting point.");
			ElementRegistry.AddStrings(SlakedLimeId, "Slaked Lime",
				"Calcium hydroxide: quicklime that has taken up water. A cheap, strong base.");
			ElementRegistry.AddStrings(GypsumId, "Gypsum",
				"A soft, white sulfate mineral with water locked in its crystals. Heat drives "
				+ "the water out.");
			ElementRegistry.AddStrings(AnhydriteId, "Anhydrite",
				"Calcium sulfate with no water left in it: gypsum after the heat.");

			ElementRegistry.RegisterSolid(
				elementId: QuicklimeId,
				localizationID: "STRINGS.ELEMENTS.QUICKLIME.NAME",
				specificHeatCapacity: 0.749f,
				thermalConductivity: 7f,          // Approximation
				molarMass: 56.077f,
				meltsTo: MoltenQuicklimeId,
				meltingPointK: 2886f,
				hardness: 50f,
				strength: 0.2f,
				materialCategory: "ConsumableOre");
			ElementRegistry.SetArtDonor(QuicklimeId, SimHashes.Lime);

			ElementRegistry.RegisterLiquid(
				elementId: MoltenQuicklimeId,
				localizationID: "STRINGS.ELEMENTS.MOLTENQUICKLIME.NAME",
				specificHeatCapacity: 0.749f,
				thermalConductivity: 7f / 3f,     // Approximation, Klei's third
				molarMass: 56.077f,
				freezesTo: QuicklimeId,
				freezingPointK: 2886f,
				// CaO boils at 3120 K: out of a colony's reach, so no gas.
				boilsTo: MoltenQuicklimeId,
				boilingPointK: 0f,
				defaultTemperatureK: 2950f);
			ElementRegistry.SetArtDonor(MoltenQuicklimeId, SimHashes.Magma);

			ElementRegistry.Register(SolidWithSteamOre(SlakedLimeId, 1.181f, 1f, 74.093f,
				decomposeK: 853f, residueId: QuicklimeId,
				waterFraction: 0.243140f,          // 18.015 / 74.093
				hardness: 25f, strength: 0.2f));
			ElementRegistry.SetArtDonor(SlakedLimeId, SimHashes.Lime);

			ElementRegistry.Register(SolidWithSteamOre(GypsumId, 1.080f, 1.3f, 172.17f,
				decomposeK: 400f, residueId: AnhydriteId,
				waterFraction: 0.209270f,          // 2 x 18.015 / 172.17
				hardness: 10f, strength: 0.2f));
			ElementRegistry.SetArtDonor(GypsumId, SimHashes.Lime);

			ElementRegistry.RegisterSolid(
				elementId: AnhydriteId,
				localizationID: "STRINGS.ELEMENTS.ANHYDRITE.NAME",
				specificHeatCapacity: 0.732f,
				thermalConductivity: 1.5f,        // Approximation
				molarMass: 136.14f,
				// CaSO4 melts near 1733 K and decomposes; neither is in a colony's reach yet.
				meltsTo: AnhydriteId,
				meltingPointK: 0f,
				hardness: 25f,
				strength: 0.2f,
				materialCategory: "ConsumableOre");
			ElementRegistry.SetArtDonor(AnhydriteId, SimHashes.Lime);
		}

		/// <summary>
		/// Salt Cake (Na2SO4, 142.04, mp 1157 K) and Vanadium Pentoxide (V2O5, 181.88, mp 963 K)
		/// [CRC]; recalled molar cp 128.2 and 127.7 J/(mol K), unverified; conductivities
		/// approximations. Both melts boil to themselves.
		///
		/// VANADINITE, Pb5(VO4)3Cl, 1416.27 g/mol, is an ORE written as Klei writes Galena (PbS):
		/// it melts to Molten Lead and gives its vanadium as Vanadium Pentoxide ore at the V2O5
		/// mass fraction, 1.5 x 181.88 / 1416.27 = 0.19263; the remaining 7.6 % (the oxygen
		/// beyond V2O5 and the chloride) rides in the lead, as Galena's sulfur fraction is rounded
		/// into it. With Galena's tags a Metal Refinery gives Lead plus Vanadium Pentoxide.
		/// Melting point 1300 K, cp 0.25 and k 2 are approximations beside Galena's 1387 K, 0.21, 2.3.
		/// </summary>
		private static void RegisterSodiumAndVanadium()
		{
			ElementRegistry.AddStrings(SaltCakeId, "Salt Cake",
				"Sodium sulfate: the salt left when sulfuric acid and table salt are roasted "
				+ "together to drive off hydrogen chloride.");
			ElementRegistry.AddStrings(MoltenSaltCakeId, "Molten Salt Cake",
				"Salt cake above its 1157 K melting point.");
			ElementRegistry.AddStrings(V2O5Id, "Vanadium Pentoxide",
				"An orange-brown oxide powder: the catalyst of the contact process.");
			ElementRegistry.AddStrings(MoltenV2O5Id, "Molten Vanadium Pentoxide",
				"Vanadium pentoxide above its 963 K melting point.");
			ElementRegistry.AddStrings(VanadiniteId, "Vanadinite",
				"Bright red-brown hexagonal crystals of lead vanadate. Smelted, it gives lead and "
				+ "vanadium pentoxide.");

			ElementRegistry.RegisterSolid(
				elementId: SaltCakeId,
				localizationID: "STRINGS.ELEMENTS.SALTCAKE.NAME",
				specificHeatCapacity: 0.903f,
				thermalConductivity: 0.444f,      // Approximation: Salt's
				molarMass: 142.04f,
				meltsTo: MoltenSaltCakeId,
				meltingPointK: 1157f,
				hardness: 5f,
				strength: 0.1f,
				materialCategory: "ConsumableOre");
			ElementRegistry.SetArtDonor(SaltCakeId, SimHashes.Salt);

			ElementRegistry.RegisterLiquid(
				elementId: MoltenSaltCakeId,
				localizationID: "STRINGS.ELEMENTS.MOLTENSALTCAKE.NAME",
				specificHeatCapacity: 0.903f,
				thermalConductivity: 0.444f,      // Approximation
				molarMass: 142.04f,
				freezesTo: SaltCakeId,
				freezingPointK: 1157f,
				boilsTo: MoltenSaltCakeId,
				boilingPointK: 0f,
				defaultTemperatureK: 1250f);
			ElementRegistry.SetArtDonor(MoltenSaltCakeId, SimHashes.MoltenSalt);

			ElementRegistry.RegisterSolid(
				elementId: V2O5Id,
				localizationID: "STRINGS.ELEMENTS.VANADIUMPENTOXIDE.NAME",
				specificHeatCapacity: 0.702f,
				thermalConductivity: 1f,          // Approximation
				molarMass: 181.88f,
				meltsTo: MoltenV2O5Id,
				meltingPointK: 963f,
				hardness: 10f,
				strength: 0.2f,
				materialCategory: "ConsumableOre");
			ElementRegistry.SetArtDonor(V2O5Id, SimHashes.Rust);

			ElementRegistry.RegisterLiquid(
				elementId: MoltenV2O5Id,
				localizationID: "STRINGS.ELEMENTS.MOLTENVANADIUMPENTOXIDE.NAME",
				specificHeatCapacity: 0.702f,
				thermalConductivity: 1f / 3f,     // Approximation
				molarMass: 181.88f,
				freezesTo: V2O5Id,
				freezingPointK: 963f,
				// V2O5 decomposes near 2023 K rather than boiling: no gas.
				boilsTo: MoltenV2O5Id,
				boilingPointK: 0f,
				defaultTemperatureK: 1050f);
			ElementRegistry.SetArtDonor(MoltenV2O5Id, SimHashes.Magma);

			ElementRegistry.Register(new ElementData.ElementEntry
			{
				elementId = VanadiniteId,
				localizationID = "STRINGS.ELEMENTS.VANADINITE.NAME",
				dlcId = "",
				state = Element.State.Solid,
				specificHeatCapacity = 0.25f,
				thermalConductivity = 2f,
				molarMass = 1416.27f,
				solidSurfaceAreaMultiplier = 1f,
				liquidSurfaceAreaMultiplier = 1f,
				gasSurfaceAreaMultiplier = 1f,
				strength = 0.7f,
				hardness = 25,
				highTemp = 1300f,
				highTempTransitionTarget = "MoltenLead",
				highTempTransitionOreId = V2O5Id,
				highTempTransitionOreMassConversion = 0.19263f,
				defaultTemperature = 300f,
				defaultMass = 1000f,
				maxMass = 1840f,
				lightAbsorptionFactor = 1f,
				radiationAbsorptionFactor = 0.61f,
				radiationPer1000Mass = 0f,
				refinedMetalTarget = "Lead",
				materialCategory = "Metal",
				// Galena's tags: an ore, buildable, and the refinery reads the ore transition for
				// its byproduct.
				tags = new[] { "Ore", "BuildableAny", "UseSmeltingByproducts" },
				isDisabled = false
			});
			ElementRegistry.SetArtDonor(VanadiniteId, SimHashes.Cuprite);
		}

		/// <summary>
		/// A solid that loses its water on heating: the residue as the transition target and Steam
		/// as the ore at the water's mass fraction (vanilla's SuperInsulator gives SourGas the
		/// same way). Every other field is RegisterSolid's vanilla default.
		/// </summary>
		private static ElementData.ElementEntry SolidWithSteamOre(string id, float cp, float k,
			float molarMass, float decomposeK, string residueId, float waterFraction,
			float hardness, float strength)
		{
			return new ElementData.ElementEntry
			{
				elementId = id,
				localizationID = "STRINGS.ELEMENTS." + id.ToUpperInvariant() + ".NAME",
				dlcId = "",
				state = Element.State.Solid,
				specificHeatCapacity = cp,
				thermalConductivity = k,
				molarMass = molarMass,
				solidSurfaceAreaMultiplier = 1f,
				liquidSurfaceAreaMultiplier = 1f,
				gasSurfaceAreaMultiplier = 1f,
				strength = strength,
				hardness = (byte)hardness,
				highTemp = decomposeK,
				highTempTransitionTarget = residueId,
				highTempTransitionOreId = "Steam",
				highTempTransitionOreMassConversion = waterFraction,
				defaultTemperature = 300f,
				defaultMass = 600f,
				maxMass = 4000f,
				lightAbsorptionFactor = 1f,
				radiationAbsorptionFactor = 0.5f,
				radiationPer1000Mass = 0f,
				materialCategory = "ConsumableOre",
				isDisabled = false
			};
		}
	}
}
