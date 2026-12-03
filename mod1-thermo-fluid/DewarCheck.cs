using System.Collections;
using OniFramework;
using UnityEngine;

namespace Mod1ThermoFluid
{
    /// <summary>
    /// THE DEWAR CHECK (--mod1-dewar, canvas blueprints/dewar-check.yaml). Judges the Dewar Wall
    /// (DewarWall.cs) against the mod section 5, MEANINGS written
    /// before launch:
    ///
    /// DW-PLACED 16 Mod1DewarWall in the subject ring, 16 InsulationTile in the control ring
    /// (the canvas did not build what it says: INVALID, stop)
    /// DW-DEF the def is Steel 100 kg + Insulite 100 kg, ThermalConductivity 0, and the tech
    /// TemperatureModulation unlocks it (wiring wrong)
    /// DW-INSUL every subject wall cell reads Grid.Insulation 0 (Insulator did not reach the sim)
    /// DW-HOLD at every sample the subject's 9 cells are all Liquid Oxygen, their mass is within
    /// 0.01% of the start, and their energy sum(m c T) is within 0.01% (the shell leaks)
    /// DW-CONTROL the control's energy rises by more than 10x the DW-HOLD band, or it loses more
    /// than 1 g of liquid (INCONCLUSIVE otherwise: the window cannot see a leak, so a
    /// held subject proves nothing)
    /// REPORT both blocks' mass, mean T and energy every sample; the control ring's
    /// insulation byte; the room's mean T
    /// </summary>
    public class Mod1DewarCheck : RigHarness
    {
        protected override string ModTag => "Mod1ThermoFluid";

        protected override string RigTag => "DEWAR";

        internal const string CanvasFile = "blueprints/dewar-check.yaml";

        protected override string BlueprintFile => CanvasFile;

        // ---- canvas geometry (blueprints/dewar-check.yaml) -----------------------------------
        private const int RingY = 4;
        private const int SubjectRingX = 4;
        private const int ControlRingX = 18;
        private const int RingSize = 5;
        private const int RingTiles = 16;
        private const int RoomX = 1;
        private const int RoomY = 1;
        private const int RoomW = 25;
        private const int RoomH = 14;

        // ---- the setup -----------------------------------------------------------------------
        private const float LoxKgPerCell = 100f;
        private const float LoxStartK = 87f;
        private const float RecipeKg = 100f;

        // ---- the checks ----------------------------------------------------------------------
        private const double HoldBand = 1e-4;
        private const double ControlFactor = 10.0;
        private const double ControlLiquidLossKg = 0.001;

        // ---- timing --------------------------------------------------------------------------
        private const float WindowSimSeconds = 1200f;
        private const float SampleSimSeconds = 10f;
        private const float PollRealSeconds = 0.1f;

        private sealed class Block
        {
            public string Name;
            public int RingX;
            public double StartJ;
            public double StartKg;
            public double J;
            public double LiquidKg;
            public double MeanK;
            public bool AllLox;
        }

        protected override IEnumerator Run()
        {
            Scenario("Dewar check: 900 kg Liquid Oxygen at 87 K in a 3x3 room walled with Dewar Wall, "
                + "beside the same block walled with vanilla Insulated Tile, both in 300 K oxygen, "
                + "for " + WindowSimSeconds.ToString("F0") + " s");

            Block subject = new Block { Name = "subject", RingX = SubjectRingX };
            Block control = new Block { Name = "control", RingX = ControlRingX };

            // DIAG (0.5.3): run 2 found no Liquid
            // Oxygen in either 3x3 at the baseline; these show whether the canvas painted it and
            // when it went.
            DumpBlock("run start", SubjectRingX);
            DumpBlock("run start", ControlRingX);

            // ---------------------------------------------------------------- DW-PLACED
            yield return Checkpoint(1f);
            DumpBlock("after 1 s", SubjectRingX);
            DumpBlock("after 1 s", ControlRingX);
            int subjectWalls = CountRing(SubjectRingX, DewarWallConfig.Id);
            int controlWalls = CountRing(ControlRingX, InsulationTileConfig.ID);
            if (!Require(subjectWalls == RingTiles && controlWalls == RingTiles, string.Format(
                    "DW-PLACED: {0}/{2} Mod1DewarWall in the subject ring and {1}/{2} InsulationTile "
                    + "in the control ring", subjectWalls, controlWalls, RingTiles)))
            {
                yield break;
            }

            // ---------------------------------------------------------------- DW-DEF
            BuildingDef def = Assets.GetBuildingDef(DewarWallConfig.Id);
            bool recipeOk = def != null && def.Mass != null && def.Mass.Length == 2
                && def.MaterialCategory != null && def.MaterialCategory.Length == 2
                && def.Mass[0] == RecipeKg && def.Mass[1] == RecipeKg
                && def.MaterialCategory[0] == SimHashes.Steel.ToString()
                && def.MaterialCategory[1] == SimHashes.SuperInsulator.ToString();
            Check(recipeOk, string.Format("DW-DEF: recipe is Steel {0} kg + SuperInsulator {0} kg ({1})",
                RecipeKg, def == null ? "no def" : string.Join(",", def.MaterialCategory) + " / "
                + string.Join(",", System.Array.ConvertAll(def.Mass, m => m.ToString("F0")))));
            Check(def != null && def.ThermalConductivity == 0f, string.Format(
                "DW-DEF: ThermalConductivity is 0 ({0})", def == null ? "no def" : def.ThermalConductivity.ToString("R")));
            Tech tech = Db.Get().Techs.TryGet(DewarWallConfig.TechId);
            Check(tech != null && tech.unlockedItemIDs.Contains(DewarWallConfig.Id), string.Format(
                "DW-DEF: tech {0} unlocks {1}", DewarWallConfig.TechId, DewarWallConfig.Id));

            // ---------------------------------------------------------------- DW-INSUL
            int zeroInsul = 0;
            int controlInsulMin = 255, controlInsulMax = 0;
            ForRing(SubjectRingX, cell => { if (Grid.Insulation[cell] == 0) zeroInsul++; });
            ForRing(ControlRingX, cell =>
            {
                int b = Grid.Insulation[cell];
                controlInsulMin = Mathf.Min(controlInsulMin, b);
                controlInsulMax = Mathf.Max(controlInsulMax, b);
            });
            Check(zeroInsul == RingTiles, string.Format(
                "DW-INSUL: {0}/{1} subject wall cells read Grid.Insulation 0", zeroInsul, RingTiles));
            Log(string.Format("REPORT dewar control insulation byte {0}..{1} (InsulationTile 0.01 x 255)",
                controlInsulMin, controlInsulMax));

            // ---------------------------------------------------------------- baseline
            Read(subject);
            Read(control);
            subject.StartJ = subject.J;
            subject.StartKg = subject.LiquidKg;
            control.StartJ = control.J;
            control.StartKg = control.LiquidKg;
            if (!Require(subject.AllLox && control.AllLox
                    && Mathf.Abs((float)subject.StartKg - 9f * LoxKgPerCell) < 1f
                    && Mathf.Abs((float)subject.MeanK - LoxStartK) < 1f, string.Format(
                    "the canvas holds 9 x {0} kg Liquid Oxygen at {1} K in each ring (subject {2:F3} kg "
                    + "{3:F3} K, control {4:F3} kg {5:F3} K)", LoxKgPerCell, LoxStartK,
                    subject.StartKg, subject.MeanK, control.StartKg, control.MeanK)))
            {
                yield break;
            }
            LogSample(0f, subject, control);

            // ---------------------------------------------------------------- the window
            bool holdFailed = false;
            string holdWhy = "";
            float windowStart = ElapsedSimSeconds;
            float nextSample = SampleSimSeconds;
            while (ElapsedSimSeconds - windowStart < WindowSimSeconds)
            {
                yield return Checkpoint(PollRealSeconds);
                float now = ElapsedSimSeconds - windowStart;
                if (now < nextSample)
                {
                    continue;
                }
                nextSample += SampleSimSeconds;
                Read(subject);
                Read(control);
                LogSample(now, subject, control);
                double dJ = System.Math.Abs(subject.J - subject.StartJ) / subject.StartJ;
                double dKg = System.Math.Abs(subject.LiquidKg - subject.StartKg) / subject.StartKg;
                if (!holdFailed && (!subject.AllLox || dJ > HoldBand || dKg > HoldBand))
                {
                    holdFailed = true;
                    holdWhy = string.Format(" (first miss at {0:F0} s: all LOX {1}, dE {2:E3}, dm {3:E3})",
                        now, subject.AllLox, dJ, dKg);
                    Fail("DW-HOLD: the subject held its energy and liquid mass within 0.01%" + holdWhy);
                }
            }

            // ---------------------------------------------------------------- verdict rows
            if (!holdFailed)
            {
                Pass(string.Format("DW-HOLD: the subject held its energy and liquid mass within 0.01% "
                    + "for {0:F0} s (dE {1:E3}, dm {2:E3})", WindowSimSeconds,
                    (subject.J - subject.StartJ) / subject.StartJ,
                    (subject.LiquidKg - subject.StartKg) / subject.StartKg));
            }
            double controlGainJ = control.J - control.StartJ;
            double controlLossKg = control.StartKg - control.LiquidKg;
            bool controlSees = controlGainJ > ControlFactor * HoldBand * control.StartJ
                || controlLossKg > ControlLiquidLossKg;
            string controlLine = string.Format("DW-CONTROL: the Insulated Tile control gained {0:F1} J "
                + "({1:E3}, band {2:E3}) and lost {3:F4} kg liquid", controlGainJ,
                controlGainJ / control.StartJ, ControlFactor * HoldBand, controlLossKg);
            if (controlSees)
            {
                Pass(controlLine);
            }
            else
            {
                Inconclusive(controlLine + ": the window cannot see a leak, so a held subject proves nothing");
            }
        }

        private static int CountRing(int ringX, string id)
        {
            int n = 0;
            ForRing(ringX, cell =>
            {
                // A foundation tile sits on its def's TileLayer (BuildingTemplates) and on the
                // Building layer; either one holding the prefab counts once.
                foreach (ObjectLayer layer in new[] { ObjectLayer.FoundationTile, ObjectLayer.Building })
                {
                    GameObject go = Grid.Objects[cell, (int)layer];
                    KPrefabID pid = go != null ? go.GetComponent<KPrefabID>() : null;
                    if (pid != null && pid.PrefabTag.Name == id)
                    {
                        n++;
                        break;
                    }
                }
            });
            return n;
        }

        private static void ForRing(int ringX, System.Action<int> visit)
        {
            for (int x = ringX; x < ringX + RingSize; x++)
            {
                for (int y = RingY; y < RingY + RingSize; y++)
                {
                    bool edge = x == ringX || x == ringX + RingSize - 1 || y == RingY || y == RingY + RingSize - 1;
                    if (edge)
                    {
                        visit(Grid.XYToCell(x, y));
                    }
                }
            }
        }

        private void DumpBlock(string when, int ringX)
        {
            var sb = new System.Text.StringBuilder();
            for (int y = RingY; y < RingY + RingSize; y++)
            {
                for (int x = ringX; x < ringX + RingSize; x++)
                {
                    int cell = Grid.XYToCell(x, y);
                    sb.AppendFormat(" ({0},{1}) {2} {3:F3} kg {4:F2} K;", x, y, Grid.Element[cell].id,
                        Grid.Mass[cell], Grid.Temperature[cell]);
                }
            }
            Log("REPORT dewar DIAG " + when + " ring x=" + ringX + ":" + sb);
        }

        private static void Read(Block b)
        {
            double j = 0.0, kg = 0.0, kT = 0.0, allKg = 0.0;
            bool allLox = true;
            for (int x = b.RingX + 1; x < b.RingX + RingSize - 1; x++)
            {
                for (int y = RingY + 1; y < RingY + RingSize - 1; y++)
                {
                    int cell = Grid.XYToCell(x, y);
                    Element e = Grid.Element[cell];
                    double m = Grid.Mass[cell];
                    double t = Grid.Temperature[cell];
                    j += m * e.specificHeatCapacity * 1000.0 * t;
                    allKg += m;
                    kT += m * t;
                    if (e.id == SimHashes.LiquidOxygen)
                    {
                        kg += m;
                    }
                    else if (e.id != SimHashes.Vacuum)
                    {
                        // Vacuum is the headspace the settled liquid leaves (run 4:
                        // 900 kg in the bottom row at
                        // 300 kg/cell, six cells Vacuum). Any other element is boil-off or an intruder.
                        allLox = false;
                    }
                }
            }
            b.J = j;
            b.LiquidKg = kg;
            b.MeanK = allKg > 0.0 ? kT / allKg : 0.0;
            b.AllLox = allLox;
        }

        private void LogSample(float now, Block s, Block c)
        {
            double roomKT = 0.0, roomKg = 0.0;
            for (int x = RoomX; x < RoomX + RoomW; x++)
            {
                for (int y = RoomY; y < RoomY + RoomH; y++)
                {
                    int cell = Grid.XYToCell(x, y);
                    if (Grid.Element[cell].IsGas)
                    {
                        roomKg += Grid.Mass[cell];
                        roomKT += Grid.Mass[cell] * Grid.Temperature[cell];
                    }
                }
            }
            Log(string.Format("REPORT dewar t={0:F0}s subject {1:F4} kg {2:F4} K {3:F1} J lox={4} | control "
                + "{5:F4} kg {6:F4} K {7:F1} J lox={8} | room {9:F3} K", now, s.LiquidKg, s.MeanK, s.J,
                s.AllLox, c.LiquidKg, c.MeanK, c.J, c.AllLox, roomKg > 0.0 ? roomKT / roomKg : 0.0));
        }
    }
}
