using OniFramework;

namespace Mod2MatterEnvironment
{
    /// <summary>
    /// MOD 2'S CHEMISTRY ROWS for <see cref="Chemistry"/>. The framework holds the mechanism and no data; these are what the
    /// species are chemically and the rows that react them, sent through the public facade only, so a
    /// third-party mod can do the same. Not saved: <see cref="Register"/> runs on every load and
    /// <see cref="Chemistry.PushToSimAtEveryOpening"/> re-sends it at every world open.
    ///
    /// ENTHALPIES are standard formation enthalpies, J/mol [CRC], recalled, unverified (MILESTONE-1).
    /// The heat of a reaction is never part of a row: the sim takes it from these (Hess).
    /// </summary>
    internal static class ChemReactions
    {
        /// <summary>The chlor-alkali cell's row. Mod 1's ChlorAlkaliCell calls
        /// <c>Chemistry.Apply</c> with this exact id.</summary>
        internal const string ChlorAlkaliId = "chloralkali";

        private const double NaClMolarMass = 58.443;
        private const double WaterMolarMass = 18.015;
        private const double NaOHMolarMass = 39.997;

        private const double NaClHf = -407270;  // NaCl(aq)
        private const double WaterHf = -285830; // H2O(l)
        private const double NaOHHf = -470110;  // NaOH(aq)

        /// <summary>Klei's Salt Water is 7 % salt by mass (its electrolyser-free recipes).</summary>
        private const double SaltWaterNaClFraction = 0.07;

        internal static void Register()
        {
            SimHashes caustic = (SimHashes)Hash.SDBMLower(ChemElementsCaustic.SolutionId);

            Chemistry.RegisterSpecies(SimHashes.SaltWater, ChemSpecies.Solution(
                new ChemComponent(SaltWaterNaClFraction, NaClHf, NaClMolarMass),
                new ChemComponent(1.0 - SaltWaterNaClFraction, WaterHf, WaterMolarMass)));
            double naoh = ChemElementsCaustic.NaOHMassFraction;
            // 1.2525 eq/kg = 0.050095 / 0.039997 kg/mol: strong base, one OH- per NaOH.
            Chemistry.RegisterSpecies(caustic, ChemSpecies.Solution(
                    new ChemComponent(naoh, NaOHHf, NaOHMolarMass),
                    new ChemComponent(1.0 - naoh, WaterHf, WaterMolarMass))
                .WithAcidBase(-1.2525f, true));
            // Per kg, so these three do not hang on the registry's molecular mass.
            Chemistry.RegisterSpecies(SimHashes.Water, ChemSpecies.PerKg(WaterHf * 1000.0 / WaterMolarMass));
            Chemistry.RegisterSpecies(SimHashes.ChlorineGas, ChemSpecies.PerKg(0));
            Chemistry.RegisterSpecies(SimHashes.Hydrogen, ChemSpecies.PerKg(0));

            // 2 NaCl + 2 H2O -> 2 NaOH + Cl2 + H2, per kg of 7 % brine, all its salt reacted.
            // Cl2 0.07 x 70.906 / 116.886, H2 0.07 x 2.016 / 116.886, the rest is caustic at
            // NaOHMassFraction (0.047907 NaOH in 0.956329). Balances to 3e-7, inside the native 1e-6.
            bool ok = Chemistry.RegisterReaction(new ChemReaction(ChlorAlkaliId,
                new[] { new ChemTerm(SimHashes.SaltWater, 1f) },
                new[]
                {
                    new ChemTerm(SimHashes.ChlorineGas, 0.042464f),
                    new ChemTerm(SimHashes.Hydrogen, 0.0012073f),
                    new ChemTerm(caustic, 0.956329f),
                }));
            Debug.Log("[Mod2MatterEnvironment] Chemistry: RegisterReaction(" + ChlorAlkaliId + ") = " + ok);

            RegisterNeutralise();
            RegisterSabatier();
        }

        // ---- Mars fuel, LOX leg step ----

        /// <summary>R-SAB, the Sabatier reactor's row. SabatierReactor.cs calls <c>Chemistry.Apply</c> with it.</summary>
        internal const string SabatierId = "sabatier";

        /// <summary>
        /// CO2 + 4 H2 -> CH4 + 2 H2O(g), per kg of feed: 44.009 + 4 x 2.016 = 52.073 = 16.043 + 2 x 18.015.
        /// CO2 0.845141 + H2 0.154859 -> Methane 0.308086 + Steam 0.691914, each side exactly 1.
        /// Hf J/mol [CRC], recalled, unverified like the rest: CO2(g) -393510, CH4(g) -74870,
        /// H2O(g) -241826 (H2 is 0, registered above), so dH = -165.0 kJ/mol, 3.17 MJ per kg of feed.
        /// </summary>
        private static void RegisterSabatier()
        {
            Chemistry.RegisterSpecies(SimHashes.CarbonDioxide, ChemSpecies.Pure(-393510, 44.009));
            Chemistry.RegisterSpecies(SimHashes.Methane, ChemSpecies.Pure(-74870, 16.043));
            Chemistry.RegisterSpecies(SimHashes.Steam, ChemSpecies.Pure(-241826, 18.015));
            bool ok = Chemistry.RegisterReaction(new ChemReaction(SabatierId,
                new[]
                {
                    new ChemTerm(SimHashes.CarbonDioxide, 0.845141f),
                    new ChemTerm(SimHashes.Hydrogen, 0.154859f),
                },
                new[]
                {
                    new ChemTerm(SimHashes.Methane, 0.308086f),
                    new ChemTerm(SimHashes.Steam, 0.691914f),
                }));
            Debug.Log("[Mod2MatterEnvironment] Chemistry: RegisterReaction(" + SabatierId + ") = " + ok);
        }

        // ---- NEUTRALISE ----

        /// <summary>Neutralisation and the two dilutions. The sim's kPhaseChemistry and any Mod 1 building use these ids.</summary>
        internal const string NeutraliseSulfuricId = "neutralise_h2so4_naoh";
        internal const string NeutraliseHClId = "neutralise_hcl_naoh";
        internal const string GypsumId = "neutralise_h2so4_caoh2";
        internal const string DiluteSulfuricId = "dilute_h2so4";
        internal const string DiluteHClId = "dilute_hcl";

        /// <summary>The solute lanes, index = lane (chem.solute_mass arity 8).</summary>
        internal const int LaneSulfuric = 0, LaneHCl = 1, LaneNaOH = 2, LaneNaCl = 3, LaneSlakedLime = 4,
            LaneCalciumChloride = 5, LaneCopperSulfate = 6, LaneSodiumSulfate = 7;

        /// <summary>
        /// SPECIES-ONLY SOLUTES. A lane binds a hash. Where a registered solid exists, the hash is that
        /// solid and the lane precipitates into it. Where none exists, the hash names no element and the
        /// lane never precipitates. The two ACIDS are species-only even though a pure-acid element exists:
        /// the dissolved acid and the pure one carry different formation enthalpies (the difference is the
        /// dilution heat), and one hash holds one enthalpy.
        /// </summary>
        internal static readonly SimHashes SoluteSulfuric = (SimHashes)Hash.SDBMLower("ChemSoluteH2SO4");
        internal static readonly SimHashes SoluteHCl = (SimHashes)Hash.SDBMLower("ChemSoluteHCl");
        internal static readonly SimHashes SoluteCalciumChloride = (SimHashes)Hash.SDBMLower("ChemSoluteCaCl2");
        internal static readonly SimHashes SoluteCopperSulfate = (SimHashes)Hash.SDBMLower("ChemSoluteCuSO4");
        internal static readonly SimHashes SoluteSodiumSulfate = (SimHashes)Hash.SDBMLower("ChemSoluteNa2SO4");

        // Aqueous formation enthalpies, J/mol (NaOH and NaCl reuse NaOHHf and NaClHf above).
        private const double SulfuricAqHf = -909270;
        private const double HClAqHf = -167160;
        private const double SlakedLimeAqHf = -1002820;
        private const double CalciumChlorideAqHf = -877100;
        private const double CopperSulfateAqHf = -844500;
        private const double SodiumSulfateAqHf = -1387100;

        /// <summary>J/mol at <paramref name="molarMassGPerMol"/> to the J/kg a lane takes.</summary>
        private static float PerKg(double hfJPerMol, double molarMassGPerMol)
        {
            return (float)(hfJPerMol * 1000.0 / molarMassGPerMol);
        }

        /// <summary>
        /// Registers the eight lanes, the solid neutralisation makes, the acids it dilutes, the three neutralisation rows and the
        /// two dilution rows. Enthalpies are J/mol [CRC, aq = infinite dilution], recalled, unverified.
        /// Solubility is kg of solute per kg of water at 293 K, with a linear slope per K [CRC], recalled,
        /// unverified.
        ///
        /// EACH LANE CARRIES ITS AQUEOUS ENTHALPY (RegisterSoluteLane's last argument, J/kg). A term
        /// whose species is lane-bound reacts at that figure, and precipitation books Hf_solid - Hf_aq,
        /// so a solid's hash keeps its real SOLID enthalpy (Salt, Sodium Hydroxide, Slaked Lime) and the
        /// heat of solution is booked. The sim clamps a solubility read below 0 to 0.
        /// </summary>
        private static void RegisterNeutralise()
        {
            SimHashes sulfuricAcid = (SimHashes)Hash.SDBMLower(ChemElementsCompounds.AcidId);
            SimHashes naoh = (SimHashes)Hash.SDBMLower(ChemElementsCaustic.SolidId);
            SimHashes slakedLime = (SimHashes)Hash.SDBMLower(ChemElementsCompounds.SlakedLimeId);
            SimHashes gypsum = (SimHashes)Hash.SDBMLower(ChemElementsCompounds.GypsumId);

            // The pure acids produced by the synthesis reactions, as they sit in a cell before they touch water.
            Chemistry.RegisterSpecies(sulfuricAcid, ChemSpecies.Pure(-813990, 98.079));                    // H2SO4(l)
            Chemistry.RegisterSpecies(ChemElementsCompounds.HClGasHash, ChemSpecies.Pure(-92310, 36.461)); // HCl(g)
            // Species registration is not needed for a reaction (a lane species takes the lane's Hf), but
            // Chemistry.PhClass counts a lane only if its species carries WithAcidBase. So the two acids and two bases are registered for that;
            // the Hf passed for the acids is not read. The neutral salts (CaCl2, CuSO4, Na2SO4) stay
            // unregistered. Equivalents per kg of the pure species: H2SO4 2 / 0.098079, HCl 1 / 0.036461,
            // NaOH 1 / 0.039997, Ca(OH)2 2 / 0.074093, all strong.
            Chemistry.RegisterSpecies(SoluteSulfuric, ChemSpecies.Pure(SulfuricAqHf, 98.079)
                .WithAcidBase(20.3917f, true));
            Chemistry.RegisterSpecies(SoluteHCl, ChemSpecies.Pure(HClAqHf, 36.461)
                .WithAcidBase(27.4266f, true));
            // The solids, at their SOLID enthalpy: three lanes precipitate into them, and neutralisation makes Gypsum.
            Chemistry.RegisterSpecies(naoh, ChemSpecies.Pure(-425800, NaOHMolarMass)            // NaOH(s)
                .WithAcidBase(-25.0019f, true));
            Chemistry.RegisterSpecies(SimHashes.Salt, ChemSpecies.Pure(-411150, NaClMolarMass)); // NaCl(s)
            Chemistry.RegisterSpecies(slakedLime, ChemSpecies.Pure(-985200, 74.093)              // Ca(OH)2(s)
                .WithAcidBase(-26.9931f, true));
            Chemistry.RegisterSpecies(gypsum, ChemSpecies.Pure(-2022600, 172.17));           // CaSO4·2H2O(s)

            // Miscible, or no solid to fall into: never precipitates.
            float never = float.PositiveInfinity;
            Chemistry.RegisterSoluteLane(LaneSulfuric, SoluteSulfuric, never, 0f, PerKg(SulfuricAqHf, 98.079));
            Chemistry.RegisterSoluteLane(LaneHCl, SoluteHCl, never, 0f, PerKg(HClAqHf, 36.461));
            // NaOH: 109 g/100 g at 20 C, ~147 at 40 C.
            Chemistry.RegisterSoluteLane(LaneNaOH, naoh, 1.09f, 0.019f, PerKg(NaOHHf, NaOHMolarMass));
            // NaCl: 35.9 g/100 g at 20 C, 39.2 at 100 C.
            Chemistry.RegisterSoluteLane(LaneNaCl, SimHashes.Salt, 0.359f, 0.0004f, PerKg(NaClHf, NaClMolarMass));
            // Ca(OH)2: 0.173 g/100 g at 20 C, 0.066 at 100 C. It is retrograde and reaches 0 at ~422 K,
            // where the sim clamps it.
            Chemistry.RegisterSoluteLane(LaneSlakedLime, slakedLime, 0.00173f, -0.0000134f,
                PerKg(SlakedLimeAqHf, 74.093));
            // CaCl2 (74.5 g/100 g), CuSO4 (32) and Na2SO4 (19.5) would precipitate, but have no solid element.
            Chemistry.RegisterSoluteLane(LaneCalciumChloride, SoluteCalciumChloride, never, 0f,
                PerKg(CalciumChlorideAqHf, 110.98));
            Chemistry.RegisterSoluteLane(LaneCopperSulfate, SoluteCopperSulfate, never, 0f,
                PerKg(CopperSulfateAqHf, 159.61));
            Chemistry.RegisterSoluteLane(LaneSodiumSulfate, SoluteSodiumSulfate, never, 0f,
                PerKg(SodiumSulfateAqHf, 142.04));

            Chemistry.SetSolvent(SimHashes.Water);
            Chemistry.SetSolvent(SimHashes.SaltWater);
            Chemistry.SetSolvent(SimHashes.Brine);
            Chemistry.SetSolvent(SimHashes.DirtyWater);

            // Neutralisation, per kg of reactants. The tabulated masses miss balance by up to 1.7e-5, so the products
            // are scaled to the reactants' total and the last one takes the rounding: each row sums to
            // exactly 1. The water the products make joins the solvent.
            // H2SO4 + 2 NaOH -> Na2SO4 + 2 H2O
            Neutralise(NeutraliseSulfuricId, ChemReactionKind.InSolution,
                new[] { new ChemTerm(SoluteSulfuric, 0.55078f), new ChemTerm(naoh, 0.44922f) },
                new[] { new ChemTerm(SoluteSodiumSulfate, 0.797664f), new ChemTerm(SimHashes.Water, 0.202336f) });
            // HCl + NaOH -> NaCl + H2O
            Neutralise(NeutraliseHClId, ChemReactionKind.InSolution,
                new[] { new ChemTerm(SoluteHCl, 0.476876f), new ChemTerm(naoh, 0.523124f) },
                new[] { new ChemTerm(SimHashes.Salt, 0.76438f), new ChemTerm(SimHashes.Water, 0.23562f) });
            // H2SO4 + Ca(OH)2 -> CaSO4·2H2O. The hydrate holds both waters, so there is no water term.
            Neutralise(GypsumId, ChemReactionKind.InSolution,
                new[] { new ChemTerm(SoluteSulfuric, 0.569657f), new ChemTerm(slakedLime, 0.430343f) },
                new[] { new ChemTerm(gypsum, 1f) });

            // Dilution: a pure-acid cell against a solvent cell. The acid goes into its lane, and the
            // difference of the two enthalpies is the heat (H2SO4 -95.3 kJ/mol, HCl -74.9 kJ/mol).
            Neutralise(DiluteSulfuricId, ChemReactionKind.Interface,
                new[] { new ChemTerm(sulfuricAcid, 1f) }, new[] { new ChemTerm(SoluteSulfuric, 1f) },
                DilutionRateKgPerSecond);
            Neutralise(DiluteHClId, ChemReactionKind.Interface,
                new[] { new ChemTerm(ChemElementsCompounds.HClGasHash, 1f) }, new[] { new ChemTerm(SoluteHCl, 1f) },
                DilutionRateKgPerSecond);
        }

        /// <summary>
        /// Kilograms of acid each shared face dissolves per second. A GAMEPLAY value, not a measured
        /// one: both acids mix with water about as fast as the two cells touch. At 0.05 kg/s, one face
        /// of concentrated sulfuric acid puts about 49 kW into its water cell, so a pond visibly warms.
        /// </summary>
        private const float DilutionRateKgPerSecond = 0.05f;

        private static void Neutralise(string id, ChemReactionKind kind, ChemTerm[] reactants, ChemTerm[] products,
            float rateKgPerSecond = 0f)
        {
            bool ok = Chemistry.RegisterReaction(new ChemReaction(id, kind, reactants, products, rateKgPerSecond));
            Debug.Log("[Mod2MatterEnvironment] Chemistry: RegisterReaction(" + id + ") = " + ok);
        }
    }
}
