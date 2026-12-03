using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// MARS DESCENT.: dialog first, then the crash landing, then the camera
	/// wipe into the cabin; vanilla's real landing, modified; no landing pad, the craft "sits in the hole it made".
	/// Design: the mod.
	/// <list type="bullet">
	/// <item>ARM (<see cref="Arm"/>, from <see cref="MarsRocket"/>'s InteriorReady, new game only). The craft is already
	/// grounded on the Mod3Lander pad (fw LandedRocket), so the descent needs only
	/// <c>Clustercraft.SetCraftStatus(Landing)</c> (Clustercraft) and a GoTo into
	/// <c>not_grounded.landing_setup</c> (LaunchableRocketCluster), whose SetupLanding lifts every module's
	/// anim to world top + rocket height + 100. The modules' cells never move. The state machine sits on
	/// the Habitat module (HabitatModuleMediumConfig), so that module carries <see cref="CrashTag"/>.
	/// While the welcome dialog is open the game is paused (WattsonMessage), so the craft waits in the sky behind it.</item>
	/// <item>The tag is SAVED, not runtime only: the dialog's close starts the first save 0.5 s later
	/// (WattsonMessage), in the middle of the fall. An unsaved tag would reload as vanilla's landing, whose
	/// DoWorldDamage clears the crater. For the same reason the touchdown work runs from the prefix the moment
	/// the craft lands, not from a RocketTouchDown subscription a reload would lose.</item>
	/// <item>CRASH PROFILE (<see cref="LandingLoopPrefix"/> on StatesInstance.LandingLoop:189). Untagged crafts run
	/// vanilla. The tagged one falls the whole distance in <see cref="FallSeconds"/> with its speed falling
	/// linearly in time from entry to <see cref="ImpactFraction"/> of it, no warmup, and moves
	/// its parts with <c>doDamage: false</c>: worldgen's crater and the regolith in the module cells stay (dig-out).
	/// No sound speaker, as a dead-stick fall makes no engine noise.</item>
	/// <item>TOUCHDOWN (<see cref="Touchdown"/>). Setting warmup to 0 at D = 0 makes the ParamTransition (:359-360, IsFullyLanded
	/// :403) enter <c>land</c>, which fires RocketTouchDown and goes to grounded (FinalizeLanding:219). Then
	/// the engine's broken state is logged and <see cref="WipeDelaySeconds"/> later <see cref="MarsIntro.WipeToCabin"/> runs.
	/// The broken engine is Mod 6's EngineRepair (an Operational flag and a RocketPrep launch condition, armed when
	/// the engine deck is stamped), never hit points: every rocket module is Invincible (BuildingTemplates,
	/// BuildingLoader), so BuildingHP.DoDamage (BuildingHP) is a no-op on it. Mod 3 does not reference Mod 6,
	/// so the state is read by name.</item>
	/// <item>IMPACT BOWL. The site is flat fill, so the ground shows nothing unless it is changed. On the
	/// frame the craft's base reaches the surface line the top two fill rows around the hull are emptied (the top row
	/// for x -4..4, the one under it for x -3..3), <see cref="EjectaKg"/> of that regolith is thrown out as loose chunks and the rest is added to the regolith
	/// cells directly under the bowl at each cell's own temperature (compaction). Mass before = mass after, both sums are
	/// logged. Once only: <see cref="ImpactDoneTag"/> is saved on the craft.</item>
	/// </list>
	/// </summary>
	internal static class MarsDescent
	{
		/// <summary>On the craft's LaunchableRocketCluster module from arm to touchdown.</summary>
		internal static readonly Tag CrashTag = new Tag("Mod3CrashDescent");

		/// <summary>On the same module once the impact bowl is made; saved, so no load makes it twice.</summary>
		internal static readonly Tag ImpactDoneTag = new Tag("Mod3CrashImpactDone");

		/// <summary>Height of the craft's base above its resting row when it meets the surface line: the base rests on
		/// second row above the pad's lower row (LaunchPad.baseModulePosition (0, 2)) and the plain's first open row is the
		/// sixteenth (marsLander.yaml DOOR LEVEL WITH THE CRATER FLOOR, Mod3 0.5.12; 5 while the lander sat 9 rows higher).</summary>
		private const float SurfaceRows = 14f;

		/// <summary>Bowl rows as (rows above the pad's upper row, half width in cells), top row first: the two fill rows the
		/// habitat's lower half stands in (habitat rows 13..14 above the pad's lower row), so its door row is the bowl's floor.</summary>
		private static readonly int[,] BowlRows = { { 14, 4 }, { 13, 3 } };

		/// <summary>Loose regolith thrown out of the bowl, in all and in how many chunks.</summary>
		/// <summary> "make the regolith explode and fly outward and land on the ground near the ship crash":
		/// was 200 kg in 8 chunks; now 2500 kg (capped by what the bowl held) in 40 chunks, flung both ways.</summary>
		private const float EjectaKg = 2500f;

		private const int EjectaChunks = 40;

		/// <summary>Ejecta speed, cells/s: outward and up (Comet meteors use 8..14 total).</summary>
		private static readonly Vector2 EjectaOut = new Vector2(3f, 12f);

		private static readonly Vector2 EjectaUp = new Vector2(5f, 13f);

		/// <summary> "add landing dust": dust is kicked up under the falling craft from this height (cells
		/// above the surface line) down, one pair of puffs every <see cref="FallDustEvery"/> s.</summary>
		private const float FallDustFrom = 14f;

		private const float FallDustEvery = 0.12f;

		private static float fallDustClock;

		/// <summary>Seconds from the sky to the crater for the whole fall. Playtest tunes it.</summary>
		internal const float FallSeconds = 9f;

		/// <summary>Impact speed as a fraction of the entry speed: it eases down but still hits.</summary>
		internal const float ImpactFraction = 0.25f;

		private const float ShakeSeconds = 0.8f;

		/// <summary>Peak camera shake in world units (one cell = 1).</summary>
		private const float ShakeAmplitude = 0.7f;

		private const int DustPuffs = 13;

		/// <summary>The fall's start height in cells, from the first loop of development (a reload mid-fall restarts the
		/// curve from where the craft is).</summary>
		private static float fallFrom;

		/// <summary>The crater's camera centre from <see cref="CameraToCrater"/>; the camera follows the craft down to it.</summary>
		private static Vector3 craterCentre;

		private static bool haveCentre;

		/// <summary>The pad's cell and the craft's height in cells, for the fog (set at <see cref="Arm"/> or, after a reload
		/// mid-fall, at the first loop).</summary>
		private static int padX = -1, padY, craftCells = 8;

		/// <summary>Fog cleared around the craft each frame of the fall, in cells beyond half the craft's height: the
		/// circle is centred on the craft's middle (<see cref="RevealFall"/>), so a fixed radius of 10 around a 24-cell
		/// craft left the engines and their flames under the fog. The radius is half
		/// the craft plus the plume below the engine; the fully clear core is half the craft plus the engine's nozzle.</summary>
		private const int FallRevealMargin = 6;

		private const float FallRevealCoreMargin = 3f;

		private const string EngineId = "HydrogenEngineCluster";

		/// <summary>Mod 6's engine repair component (mod6-rocket-interiors/EngineRepair.cs) and its saved field.</summary>
		private const string EngineRepairType = "Mod6RocketInteriors.EngineRepair";

		private const string NeedsRepairField = "NeedsRepair";

		private const float WipeDelaySeconds = 2f;

		private const float CameraOrthographicSize = 30f;

		private const float LogEveryCells = 50f;

		/// <summary>rocketSpeed has a private setter (LaunchableRocketCluster).</summary>
		private static readonly MethodInfo RocketSpeedSetter =
			AccessTools.PropertySetter(typeof(LaunchableRocketCluster), nameof(LaunchableRocketCluster.rocketSpeed));

		/// <summary>The craft armed development; <see cref="MarsIntro"/>'s dialog close defers to it while it carries the tag.</summary>
		private static LaunchableRocketCluster armed;

		internal static void Install(Harmony harmony)
		{
			OniFramework.PatchTable.Declare(harmony.Id, typeof(LaunchableRocketCluster.StatesInstance), "LandingLoop", null,
				OniFramework.PatchKind.Prefix, typeof(MarsDescent), nameof(LandingLoopPrefix));
			OniFramework.PatchTable.Declare(harmony.Id, typeof(RocketEngineCluster.StatesInstance), "DoBurn", null,
				OniFramework.PatchKind.Prefix, typeof(MarsDescent), nameof(DoBurnPrefix));
		}

		private static bool burnHeldLogged;

		/// <summary>
		/// Game 8. An engine starts in <c>burning</c> whenever its craft is
		/// airborne (RocketEngineCluster), and DoBurn then heats the 3 x 9 cells under it toward 3200 K and
		/// emits 2000 K Steam every frame of the fall (:47-96, HydrogenEngineClusterConfig). The crash descent keeps
		/// the flames as anims only (<see cref="Thrusters"/>), so the real burn is held while the craft falls.
		/// </summary>
		internal static bool DoBurnPrefix(RocketEngineCluster.StatesInstance __instance)
		{
			if (!Falling)
			{
				return true;
			}
			if (!burnHeldLogged)
			{
				burnHeldLogged = true;
				Debug.Log("[Mod3DynamicPlanet] MarsDescent: engine burn held during the fall (" + __instance.master.PrefabID().Name
					+ ", state " + __instance.GetCurrentState().name + ")");
			}
			return false;
		}

		/// <summary>True while the armed craft is still falling.</summary>
		internal static bool Falling => armed != null && armed.HasTag(CrashTag);

		internal static void Arm(WorldContainer interior)
		{
			Clustercraft craft = interior != null ? interior.GetComponent<Clustercraft>() : null;
			LaunchableRocketCluster rocket = null;
			if (craft != null && craft.ModuleInterface != null)
			{
				foreach (Ref<RocketModuleCluster> module in craft.ModuleInterface.ClusterModules)
				{
					RocketModuleCluster m = module.Get();
					if (m != null && m.GetComponent<LaunchableRocketCluster>() != null)
					{
						rocket = m.GetComponent<LaunchableRocketCluster>();
						break;
					}
				}
			}
			if (rocket == null || craft.Status != Clustercraft.CraftStatus.Grounded)
			{
				Debug.LogWarning("[Mod3DynamicPlanet] MarsDescent: not armed (" + (rocket == null ? "no LaunchableRocketCluster module"
					: "craft status " + craft.Status) + "), the craft stays where it is");
				return;
			}
			rocket.GetComponent<KPrefabID>().AddTag(CrashTag, serialize: true);
			armed = rocket;
			craft.SetCraftStatus(Clustercraft.CraftStatus.Landing);
			LaunchableRocketCluster.StatesInstance smi = rocket.smi;
			smi.GoTo(smi.sm.not_grounded.landing_setup);
			Debug.Log("[Mod3DynamicPlanet] MarsDescent: armed on " + rocket.PrefabID().Name + " (world " + rocket.GetMyWorldId()
				+ "), state " + smi.GetCurrentState().name + ", D=" + smi.DistanceAboveGround.ToString("F1") + " cells, fall "
				+ FallSeconds.ToString("F1") + " s, impact at " + ImpactFraction.ToString("F2") + " of entry speed");
			BreakPad(craft.ModuleInterface.CurrentPad);
			Refog(craft.ModuleInterface);
			rocket.StartCoroutine(CameraToCrater(rocket, craft.ModuleInterface));
		}

		/// <summary>
		/// Keep the craft's landing pad as CurrentPad, but hide it, disable selection and damage it to
		/// zero HP. LaunchPadConfig uses the damageable building path rather than the invincible rocket
		/// path, so BuildingHP reaches the broken state. Repairable then requires Lander Alloy equal to
		/// 10 percent of the pad's mass to rebuild the platform beneath the craft.
		/// </summary>
		private static void BreakPad(LaunchPad pad)
		{
			if (pad == null)
			{
				Debug.LogWarning("[Mod3DynamicPlanet] MarsDescent: no CurrentPad, no crater bed");
				return;
			}
			// The arm point only breaks the pad. CraterBed hides and unselects it on
			// BuildingBroken, and again from the saved HP on every load.
			BuildingHP hp = pad.GetComponent<BuildingHP>();
			if (hp != null && hp.HitPoints > 0)
			{
				hp.DoDamage(hp.HitPoints);
			}
			KBatchedAnimController anim = pad.GetComponent<KBatchedAnimController>();
			KSelectable selectable = pad.GetComponent<KSelectable>();
			Debug.Log("[Mod3DynamicPlanet] MarsDescent: crater bed " + pad.PrefabID().Name + " at cell " + Grid.PosToCell(pad)
				+ ": anim enabled " + (anim != null && anim.enabled) + ", selectable " + (selectable != null && selectable.IsSelectable)
				+ ", " + PadState(pad));
		}

		/// <summary>
		/// .
		/// fw LandedRocket.Reveal (LandedRocket) clears a circle of radius h = max(8, top - pad + 6) around
		/// (padX, padY + h/2) when the craft is set down, before the arm. This puts that circle back under the fog
		/// (Grid.Visible only; Spawnable stays, so nothing respawns, Grid), on the pad's world only; the fall
		/// then reveals around the craft (<see cref="RevealFall"/>) and the touchdown reveals the same circle again.
		/// </summary>
		private static void Refog(CraftModuleInterface stack)
		{
			if (!Measure(stack))
			{
				return;
			}
			int world = Grid.WorldIdx[Grid.XYToCell(padX, padY)];
			int cy = padY + craftCells / 2, n = 0;
			for (int dy = -craftCells; dy <= craftCells; dy++)
			{
				for (int dx = -craftCells; dx <= craftCells; dx++)
				{
					int x = padX + dx, y = cy + dy;
					if (dx * dx + dy * dy > craftCells * craftCells || !Grid.IsValidCell(Grid.XYToCell(x, y)))
					{
						continue;
					}
					int c = Grid.XYToCell(x, y);
					if (Grid.WorldIdx[c] == world && Grid.Visible[c] > 0)
					{
						Grid.Visible[c] = 0;
						n++;
					}
				}
			}
			Debug.Log("[Mod3DynamicPlanet] MarsDescent: crater fogged again, " + n + " cells (pad " + padX + "," + padY + ", craft "
				+ craftCells + " cells)");
		}

		/// <summary>The pad cell and craft height, as fw LandedRocket.Reveal measures them.</summary>
		private static bool Measure(CraftModuleInterface stack)
		{
			LaunchPad pad = stack != null ? stack.CurrentPad : null;
			if (pad == null)
			{
				return false;
			}
			Grid.CellToXY(Grid.PosToCell(pad), out padX, out padY);
			int top = padY;
			foreach (Ref<RocketModuleCluster> module in stack.ClusterModules)
			{
				RocketModuleCluster m = module.Get();
				if (m != null)
				{
					Grid.CellToXY(Grid.PosToCell(m), out int _, out int y);
					top = Mathf.Max(top, y);
				}
			}
			craftCells = Mathf.Max(8, top - padY + 6);
			return true;
		}

		/// <summary>Reveal around the craft where it is drawn: the pad raised by the fall height, held inside the world
		/// (GridVisibility.Reveal reads the world index at its centre, GridVisibility).</summary>
		private static void RevealFall(LaunchableRocketCluster rocket, float d)
		{
			if (padX < 0 && !Measure(rocket.GetComponent<RocketModuleCluster>().CraftInterface))
			{
				return;
			}
			int y = padY + Mathf.RoundToInt(d) + craftCells / 2;
			WorldContainer world = rocket.GetMyWorld();
			if (world != null)
			{
				y = Mathf.Min(y, world.WorldOffset.y + world.WorldSize.y - 2);
			}
			if (Grid.IsValidCell(Grid.XYToCell(padX, y)))
			{
				GridVisibility.Reveal(padX, y, craftCells / 2 + FallRevealMargin, craftCells / 2 + FallRevealCoreMargin);
			}
		}

		/// <summary>
		/// Play engine animations without activating the burning state. The real engine remains at the
		/// crater floor throughout descent, where burning would emit 1500 K exhaust and heat. Use
		/// launch_loop during the fall, followed by launch_pst and the grounded animation queued by the
		/// idle state.
		/// </summary>
		private static void Thrusters(CraftModuleInterface stack, bool on)
		{
			if (stack == null)
			{
				return;
			}
			foreach (Ref<RocketModuleCluster> module in stack.ClusterModules)
			{
				RocketModuleCluster m = module.Get();
				KBatchedAnimController anim = m != null && m.GetComponent<RocketEngineCluster>() != null ? m.GetComponent<KBatchedAnimController>() : null;
				if (anim == null)
				{
					continue;
				}
				if (on)
				{
					anim.Play("launch_loop", KAnim.PlayMode.Loop);
				}
				else
				{
					anim.Play("launch_pst");
					anim.Queue("grounded", KAnim.PlayMode.Loop);
				}
				Debug.Log("[Mod3DynamicPlanet] MarsDescent: thrusters " + (on ? "on" : "off") + " (" + m.PrefabID().Name + ")");
			}
		}

		private static string PadState(LaunchPad pad)
		{
			BuildingHP hp = pad.GetComponent<BuildingHP>();
			string s = hp == null ? "no BuildingHP" : "HP " + hp.HitPoints + "/" + hp.MaxHitPoints + (hp.IsBroken ? " broken" : "");
			KSelectable selectable = pad.GetComponent<KSelectable>();
			StatusItemGroup group = selectable != null ? selectable.GetStatusItemGroup() : null;
			if (group != null)
			{
				foreach (StatusItemGroup.Entry e in group)
				{
					if (e.item == null)
					{
						continue;
					}
					s += ", status " + e.item.Id;
					if (e.data is System.Collections.Generic.KeyValuePair<Tag, float> need)
					{
						s += " (" + need.Key.Name + " " + need.Value.ToString("F1") + " kg)";
					}
				}
			}
			return s;
		}

		/// <summary>
		/// One frame later: fw LandedRocket.DisembarkAt switches the active world to the cabin right after InteriorReady,
		/// in the same call (LandedRocket), so a camera move made inside Arm would be undone.
		/// </summary>
		private static IEnumerator CameraToCrater(LaunchableRocketCluster rocket, CraftModuleInterface stack)
		{
			yield return null;
			if (rocket == null || CameraController.Instance == null || ClusterManager.Instance == null)
			{
				yield break;
			}
			LaunchPad pad = stack != null ? stack.CurrentPad : null;
			Vector3 bottom = pad != null ? pad.transform.GetPosition() : rocket.transform.GetPosition();
			Vector3 top = bottom;
			if (stack != null)
			{
				foreach (Ref<RocketModuleCluster> module in stack.ClusterModules)
				{
					RocketModuleCluster m = module.Get();
					if (m != null && m.transform.GetPosition().y > top.y)
					{
						top = m.transform.GetPosition();
					}
				}
			}
			Vector3 centre = (bottom + top) * 0.5f;
			craterCentre = centre;
			haveCentre = true;
			int world = rocket.GetMyWorldId();
			ClusterManager.Instance.SetActiveWorld(world);
			CameraController.Instance.SetTargetPos(centre, CameraOrthographicSize, playSound: false);
			Debug.Log("[Mod3DynamicPlanet] MarsDescent: camera to the crater (world " + world + ", cell " + Grid.PosToCell(centre)
				+ ", active world " + ClusterManager.Instance.activeWorldId + ")");
		}

		/// <summary>Landing dust: under the last <see cref="FallDustFrom"/> cells of the fall, puffs of the meteors' light dust
		/// (Game.SpawnFX) are kicked up on the surface line on both sides of the hull, thicker as the craft nears.</summary>
		private static void FallDust(float d, float dt)
		{
			if (padX < 0 || Game.Instance == null || d > SurfaceRows + FallDustFrom)
			{
				return;
			}
			fallDustClock += dt;
			if (fallDustClock < FallDustEvery)
			{
				return;
			}
			fallDustClock = 0f;
			float near = 1f - Mathf.Clamp01((d - SurfaceRows) / FallDustFrom);
			Vector3 ground = Grid.CellToPosCBC(Grid.XYToCell(padX, padY + 16), Grid.SceneLayer.FXFront2);
			int puffs = 1 + Mathf.RoundToInt(near * 3f);
			for (int i = 0; i < puffs; i++)
			{
				float side = i % 2 == 0 ? -1f : 1f;
				Game.Instance.SpawnFX(SpawnFXHashes.MeteorImpactLightDust,
					ground + new Vector3(side * Random.Range(3f, 4f + near * 6f), 0.5f + Random.Range(0f, near * 2f), -0.1f), 0f);
			}
		}

		/// <summary>Vanilla runs for every craft without <see cref="CrashTag"/>.</summary>
		internal static bool LandingLoopPrefix(LaunchableRocketCluster.StatesInstance __instance, float dt)
		{
			LaunchableRocketCluster rocket = __instance.master;
			if (rocket == null || !rocket.HasTag(CrashTag))
			{
				return true;
			}
			float before = __instance.DistanceAboveGround;
			if (fallFrom <= 0f)
			{
				Thrusters(rocket.GetComponent<RocketModuleCluster>().CraftInterface, on: true);
			}
			if (fallFrom < before)
			{
				fallFrom = before;
			}
			float speed = Speed(before);
			float d = Mathf.Max(0f, before - speed * dt);
			RocketSpeedSetter.Invoke(rocket, new object[] { -speed });
			__instance.DistanceAboveGround = d;
			__instance.UpdatePartsAnimPositionsAndDamage(doDamage: false);
			Follow(rocket, d);
			RevealFall(rocket, d);
			FallDust(d, dt);
			if (d <= SurfaceRows && !rocket.HasTag(ImpactDoneTag))
			{
				SurfaceImpact(rocket);
			}
			if (Mathf.Floor(before / LogEveryCells) != Mathf.Floor(d / LogEveryCells))
			{
				Debug.Log("[Mod3DynamicPlanet] MarsDescent: D=" + d.ToString("F1") + " cells");
			}
			if (d <= 0f)
			{
				// D is 0 already, so this Set makes IsFullyLanded true: land (RocketTouchDown), then grounded.
				__instance.sm.warmupTimeRemaining.Set(0f, __instance);
				Touchdown(__instance);
			}
			return false;
		}

		/// <summary>
		/// Speed in cells/s at height d. Linear in time from v0 to v1 = ImpactFraction * v0 over FallSeconds covers
		/// FallSeconds * (v0 + v1) / 2 = fallFrom, and linear-in-time speed is linear in v^2 over distance, so the speed
		/// is read from the height alone: v^2 = v1^2 + (v0^2 - v1^2) * d / fallFrom. Nothing to save across a reload.
		/// </summary>
		private static float Speed(float d)
		{
			float from = Mathf.Max(fallFrom, 1f);
			float v0 = 2f * from / (FallSeconds * (1f + ImpactFraction));
			float v1 = ImpactFraction * v0;
			return Mathf.Sqrt(v1 * v1 + (v0 * v0 - v1 * v1) * Mathf.Clamp01(d / from));
		}

		/// <summary>The camera rides down with the craft: the crater centre raised by the craft's height above the ground,
		/// held below the world's top row (SetTargetPos ignores a cell outside the grid, CameraController).</summary>
		private static void Follow(LaunchableRocketCluster rocket, float d)
		{
			if (!haveCentre || CameraController.Instance == null)
			{
				return;
			}
			Vector3 pos = craterCentre + Vector3.up * (d * Grid.CellSizeInMeters);
			WorldContainer world = rocket.GetMyWorld();
			if (world != null)
			{
				float topY = (world.WorldOffset.y + world.WorldSize.y - CameraOrthographicSize * 0.5f) * Grid.CellSizeInMeters;
				if (pos.y > topY)
				{
					pos.y = Mathf.Max(topY, craterCentre.y);
				}
			}
			CameraController.Instance.SetTargetPos(pos, CameraOrthographicSize, playSound: false);
		}

		/// <summary>Impact, from <see cref="SurfaceImpact"/>: meteor dust puffs along the surface line (Game.SpawnFX, the meteors' own effect) and a short
		/// camera shake that dies out over ShakeSeconds.</summary>
		private static IEnumerator Impact(Vector3 ground)
		{
			if (Game.Instance != null)
			{
				for (int i = 0; i < DustPuffs; i++)
				{
					float x = (i - (DustPuffs - 1) * 0.5f) * 1.5f;
					Game.Instance.SpawnFX(SpawnFXHashes.MeteorImpactDust, ground + new Vector3(x, 0.5f, -0.1f), 0f);
					Game.Instance.SpawnFX(SpawnFXHashes.MeteorImpactDust, ground + new Vector3(x * 0.6f, 2f + Random.Range(0f, 1.5f), -0.1f), 0f);
				}
			}
			bool secondWave = false;
			float t = 0f;
			while (t < ShakeSeconds && CameraController.Instance != null)
			{
				if (!secondWave && t >= 0.25f && Game.Instance != null)
				{
					// The settling cloud rolls further out than the blast.
					secondWave = true;
					for (int i = 0; i < DustPuffs; i++)
					{
						float x = (i - (DustPuffs - 1) * 0.5f) * 2.2f;
						Game.Instance.SpawnFX(SpawnFXHashes.MeteorImpactLightDust, ground + new Vector3(x, 0.5f + Random.Range(0f, 1f), -0.1f), 0f);
					}
				}
				float a = ShakeAmplitude * (1f - t / ShakeSeconds);
				Vector3 p = CameraController.Instance.transform.GetPosition();
				CameraController.Instance.SetPosition(p + new Vector3(Random.Range(-a, a), Random.Range(-a, a), 0f));
				yield return null;
				t += Time.unscaledDeltaTime;
			}
		}

		/// <summary>
		/// The craft's base meets the surface line: dust, shake and the impact bowl (class summary, IMPACT BOWL).
		/// Cell writes: SimMessages.ReplaceElement (SimMessages) to Vacuum for a bowl cell, SimMessages.ModifyMass
		/// (:1427, add in place to the same solid, addSubType OnlyIfSameElement:1274) for the cells under it. Both are
		/// queued and applied on the next sim tick, so the sums are read again one second later. Only solid Regolith cells
		/// are emptied: an open cell (the ladder shaft, column -4) holds no solid to move and its gas is left alone.
		/// </summary>
		private static void SurfaceImpact(LaunchableRocketCluster rocket)
		{
			rocket.GetComponent<KPrefabID>().AddTag(ImpactDoneTag, serialize: true);
			if (padX < 0 && !Measure(rocket.GetComponent<RocketModuleCluster>().CraftInterface))
			{
				Debug.LogWarning("[Mod3DynamicPlanet] MarsDescent: impact: no pad, no bowl");
				return;
			}
			int world = Grid.WorldIdx[Grid.XYToCell(padX, padY)];
			Vector3 surface = Grid.CellToPosCBC(Grid.XYToCell(padX, padY + 16), Grid.SceneLayer.Ore);
			rocket.StartCoroutine(Impact(surface));

			var bowl = new System.Collections.Generic.List<int>();
			var under = new System.Collections.Generic.List<int>();
			var freed = new System.Collections.Generic.List<string>();
			float removed = 0f, heat = 0f;
			for (int r = 0; r < BowlRows.GetLength(0); r++)
			{
				for (int dx = -BowlRows[r, 1]; dx <= BowlRows[r, 1]; dx++)
				{
					int c = Grid.XYToCell(padX + dx, padY + 1 + BowlRows[r, 0]);
					if (!Grid.IsValidCell(c) || Grid.WorldIdx[c] != world || !Grid.Solid[c] || Grid.Element[c].id != SimHashes.Regolith)
					{
						continue;
					}
					bowl.Add(c);
					removed += Grid.Mass[c];
					heat += Grid.Mass[c] * Grid.Temperature[c];
					GameObject building = Grid.Objects[c, (int)ObjectLayer.Building];
					string name = building != null ? building.PrefabID().Name : null;
					if (name != null && !freed.Contains(name))
					{
						freed.Add(name);
					}
				}
			}
			foreach (int c in bowl)
			{
				int below = Grid.CellBelow(c);
				if (Grid.IsValidCell(below) && !bowl.Contains(below) && !under.Contains(below) && Grid.Solid[below]
					&& Grid.Element[below].id == SimHashes.Regolith)
				{
					under.Add(below);
				}
			}
			if (bowl.Count == 0 || under.Count == 0)
			{
				Debug.LogWarning("[Mod3DynamicPlanet] MarsDescent: impact: no bowl made (" + bowl.Count + " regolith cells to empty, "
					+ under.Count + " under them)");
				return;
			}
			float before = removed;
			foreach (int c in under)
			{
				before += Grid.Mass[c];
			}
			float ejecta = Mathf.Min(EjectaKg, removed);
			float each = (removed - ejecta) / under.Count;
			float ejectaK = heat / removed;
			foreach (int c in bowl)
			{
				SimMessages.ReplaceElement(c, SimHashes.Vacuum, null, 0f, 0f);
			}
			foreach (int c in under)
			{
				SimMessages.ModifyMass(c, each, byte.MaxValue, 0, null, Grid.Temperature[c], SimHashes.Regolith);
			}
			// Thrown as the meteors throw their ore (Comet): spawned at the bowl's edge, then given a velocity.
			Substance regolith = ElementLoader.FindElementByHash(SimHashes.Regolith).substance;
			for (int k = 0; k < EjectaChunks; k++)
			{
				float side = k % 2 == 0 ? -1f : 1f;
				GameObject chunk = regolith.SpawnResource(surface + new Vector3(side * Random.Range(2.5f, 4.5f), Random.Range(0.55f, 1.5f), 0f),
					ejecta / EjectaChunks, ejectaK, byte.MaxValue, 0);
				if (GameComps.Fallers.Has(chunk))
				{
					GameComps.Fallers.Remove(chunk);
				}
				GameComps.Fallers.Add(chunk, new Vector2(side * Random.Range(EjectaOut.x, EjectaOut.y), Random.Range(EjectaUp.x, EjectaUp.y)));
			}
			Debug.Log("[Mod3DynamicPlanet] MarsDescent: impact bowl: " + bowl.Count + " regolith cells emptied (" + removed.ToString("F1")
				+ " kg), " + (removed - ejecta).ToString("F1") + " kg added to " + under.Count + " cells under them (" + each.ToString("F1")
				+ " kg each, own temperature), " + ejecta.ToString("F1") + " kg thrown as " + EjectaChunks + " chunks at "
				+ ejectaK.ToString("F1") + " K; mass before " + before.ToString("F1") + " kg; buildings in emptied cells: "
				+ (freed.Count == 0 ? "none" : string.Join(", ", freed.ToArray())));
			GameScheduler.Instance.Schedule("Mod3ImpactSums", 1f, _ =>
			{
				float inBowl = 0f, inUnder = 0f;
				int solid = 0;
				foreach (int c in bowl)
				{
					if (Grid.Solid[c])
					{
						solid++;
						inBowl += Grid.Mass[c];
					}
				}
				foreach (int c in under)
				{
					inUnder += Grid.Mass[c];
				}
				Debug.Log("[Mod3DynamicPlanet] MarsDescent: impact bowl after 1 s: mass after " + (inBowl + inUnder + ejecta).ToString("F1")
					+ " kg (bowl " + inBowl.ToString("F1") + " kg in " + solid + " solid cells, under " + inUnder.ToString("F1")
					+ " kg, thrown " + ejecta.ToString("F1") + " kg) against " + before.ToString("F1") + " kg before"
					+ (solid > 0 ? "; " + solid + " bowl cells are solid again (something fell in or a write did not apply)" : ""));
			});
		}

		/// <summary>How far under the surface the fog starts, cells.</summary>
		private const int SurfaceRevealDepth = 20;

		/// <summary>
		/// At touchdown, reveal the landing-pad world from the top of each column down to
		/// SurfaceRevealDepth cells below that column's highest solid cell. Keep deeper ground
		/// unexplored. Grid.Visible is saved, so this reveal runs once.
		/// </summary>
		private static void RevealSurface(int worldId)
		{
			WorldContainer world = ClusterManager.Instance.GetWorld(worldId);
			if (world == null)
			{
				return;
			}
			int x0 = world.WorldOffset.x, y0 = world.WorldOffset.y;
			int x1 = x0 + world.WorldSize.x, top = y0 + world.WorldSize.y - 1;
			int n = 0;
			for (int x = x0; x < x1; x++)
			{
				int surface = y0;
				for (int y = top; y >= y0; y--)
				{
					int c = Grid.XYToCell(x, y);
					if (Grid.IsValidCell(c) && Grid.Solid[c])
					{
						surface = y;
						break;
					}
				}
				for (int y = top; y >= Mathf.Max(y0, surface - SurfaceRevealDepth); y--)
				{
					int c = Grid.XYToCell(x, y);
					if (Grid.IsValidCell(c) && Grid.WorldIdx[c] == worldId)
					{
						Grid.Reveal(c);
						n++;
					}
				}
			}
			Debug.Log("[Mod3DynamicPlanet] MarsDescent: surface revealed, " + n + " cells, world " + worldId + ", fog from "
				+ SurfaceRevealDepth + " under the surface");
		}

		private static void Touchdown(LaunchableRocketCluster.StatesInstance smi)
		{
			LaunchableRocketCluster rocket = smi.master;
			rocket.GetComponent<KPrefabID>().RemoveTag(CrashTag);
			fallFrom = 0f;
			haveCentre = false;
			CraftModuleInterface stack = rocket.GetComponent<RocketModuleCluster>().CraftInterface;
			Clustercraft craft = stack != null ? stack.GetComponent<Clustercraft>() : null;
			Debug.Log("[Mod3DynamicPlanet] MarsDescent: touchdown, RocketTouchDown fired, state " + smi.GetCurrentState().name
				+ ", craft " + (craft != null ? craft.Status.ToString() : "<none>"));
			int engines = 0;
			System.Type repairType = AccessTools.TypeByName(EngineRepairType);
			FieldInfo needsRepair = repairType != null ? AccessTools.Field(repairType, NeedsRepairField) : null;
			if (stack != null)
			{
				foreach (Ref<RocketModuleCluster> module in stack.ClusterModules)
				{
					RocketModuleCluster m = module.Get();
					if (m == null || m.PrefabID().Name != EngineId)
					{
						continue;
					}
					engines++;
					Component repair = repairType != null ? m.GetComponent(repairType) : null;
					string state = repair == null || needsRepair == null ? "no EngineRepair (Mod 6 absent?)"
						: (bool)needsRepair.GetValue(repair) ? "needs repair" : "repaired";
					Debug.Log("[Mod3DynamicPlanet] MarsDescent: engine " + EngineId + " after the crash: " + state);
				}
			}
			if (engines == 0)
			{
				Debug.LogWarning("[Mod3DynamicPlanet] MarsDescent: no " + EngineId + " in the stack");
			}
			LaunchPad pad = stack != null ? stack.CurrentPad : null;
			Thrusters(stack, on: false);
			if (Measure(stack))
			{
				// The circle fw LandedRocket.Reveal cleared before the arm, revealed again now the craft is down.
				GridVisibility.Reveal(padX, padY + craftCells / 2, craftCells, craftCells - 1f);
			}
			RevealSurface(pad != null ? pad.gameObject.GetMyWorldId() : rocket.gameObject.GetMyWorldId());
			padX = -1;
			// Read the crater from the pad's own saved HP, not a static set at the arm.
			// The arm does not rerun after a load, so a static was null there and the same pad logged as "OTHER pad".
			BuildingHP padHp = pad != null ? pad.GetComponent<BuildingHP>() : null;
			Debug.Log("[Mod3DynamicPlanet] MarsDescent: crater bed after touchdown: "
				+ (pad == null ? "craft has NO pad" : (padHp != null && padHp.IsBroken ? "same pad " : "pad NOT broken ") + pad.PrefabID().Name + ", " + PadState(pad)));
			GameScheduler.Instance.Schedule("Mod3CrashWipe", WipeDelaySeconds, _ => MarsIntro.WipeToCabin("crash touchdown"));
		}
	}
}
