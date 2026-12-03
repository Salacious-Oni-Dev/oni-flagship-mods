using System.Collections.Generic;
using Database;
using HarmonyLib;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// What a template cannot carry about the cabin's furnishings, set once its stamp has finished
	/// (from <see cref="MarsRocket"/>'s InteriorReady, after <see cref="LanderAirlock.Wire"/>).
	/// TemplateLoader.PlaceBuilding applies only amounts and three numeric other_values keys
	/// (TemplateLoader), so a painting's stage, a pot's plant and a Storage Tile's chosen
	/// item all need this.:
	/// <list type="bullet">
	/// <item>The canvas holds a QUITE GOOD painting: a Canvas stage at LookingOkay that the game has
	/// unlocked, as Artable.OnCompleteWork picks one (Artable), but the first by id instead
	/// of a shuffle, so every landing hangs the same picture. Not a masterpiece: a LookingGreat stage
	/// set the MASTERPIECE_PAINTING achievement off at landing.</item>
	/// <item>The four flower pots hold one each of Mirth Leaf, Bluff Briar, Jumping Joya and Buddy Bud,
	/// planted as PedestalArtifactSpawner fills its pedestal: a fresh seed deposited by
	/// SingleEntityReceptacle.ForceDeposit, which PlantablePlot.SpawnOccupyingObject turns into the
	/// plant.</item>
	/// <item>Each stocked Storage Tile targets the item it holds (StorageTile.Instance.SetTargetItem). A
	/// tile keeps one item type (StorageTile); with no target it would read as a pending
	/// change and queue a switch errand.</item>
	/// <item>Each Atmo Suit Dock holds an Atmo Suit, as a dock holds one a duplicant has hung up
	/// (SuitLocker.UnequipFrom stores it in the dock's Storage; GetStoredOutfit finds it there). The
	/// crew lands inside, unsuited, with every tank full. The docks' pipe has no feed since -EDIT-2 took
	/// out the oxygen emptier at its end.</item>
	/// <item>No canisters: -EDIT-2 took both Canister Emptiers out of the cabin, and the
	/// nose's reservoir (Mod 6's furnish) holds the air, so the Mod 2 nitrogen canister this step stored and laid
	/// spare is gone with them.</item>
	/// </list>
	/// </summary>
	internal static class LanderFurnish
	{
		// Coordinates in templates/interiors/marsLanderInterior.yaml.
		internal static readonly Vector2I Canvas = new Vector2I(4, 4);

		internal static readonly KeyValuePair<Vector2I, string>[] Pots =
		{
			// -EDIT-5 moved the Leafy and Bulb pots to (6,-4) and (7,3) and added the pot at (8,0); answer
			// in the Rocket helper's window: it holds a decor plant as the others do, a Mirth Leaf.
			new KeyValuePair<Vector2I, string>(new Vector2I(6, -4), LeafyPlantConfig.SEED_ID),
			new KeyValuePair<Vector2I, string>(new Vector2I(-1, 0), PrickleGrassConfig.SEED_ID),
			new KeyValuePair<Vector2I, string>(new Vector2I(3, 0), CactusPlantConfig.SEED_ID),
			new KeyValuePair<Vector2I, string>(new Vector2I(7, 3), BulbPlantConfig.SEED_ID),
			new KeyValuePair<Vector2I, string>(new Vector2I(8, 0), LeafyPlantConfig.SEED_ID),
		};

		/// <summary>The stocked Storage Tiles (make-lander-interior.py STORES).</summary>
		internal static readonly Vector2I[] Tiles =
		{
			new Vector2I(-4, 2), new Vector2I(-3, 2), new Vector2I(-2, 2), new Vector2I(7, -2), new Vector2I(8, -2),
		};

		/// <summary>The mess row's door between the dining room (the chip's sensor, (-6,1)) and the east room (the Air
		/// Intake, (5,1)). "Door passes gas": it lands Opened, so the scrubber loop reaches the
		/// whole mess. A closed door is a solid cell (Door.cs SetSimState: ReplaceAndDisplaceElement); an Opened one is
		/// dug out and gas flows (Door). A template cannot stamp the state (TemplateLoader reads
		/// only joulesAvailable, sealedDoorDirection and switchSetting), and QueueStateChange alone queues a Toggle
		/// errand (Door), so this applies it as the errand's completion does (Door).
		/// controlState is serialized (Door), so a save keeps it.</summary>
		internal static readonly Vector2I MessDoor = new Vector2I(0, 0);

		/// <summary>The last furnishing's results, for the LANDER rig; -1 before any.</summary>
		internal static int Painted = -1;
		internal static int Planted = -1;
		internal static int Targeted = -1;
		internal static int Suits = -1;
		/// <summary>kg of oxygen the last Furnish put in the docks' buffers.</summary>
		internal static float DockOxygen;

		/// <summary>Everything the cabin needs once stamped: the airlock's console, the scrubber's chip,
		/// then the furnishings.</summary>
		internal static void InteriorReady(WorldContainer interior)
		{
			LanderAirlock.Wire(interior);
			LanderScrubber.Wire(interior);
			Furnish(interior);
		}

		internal static void Furnish(WorldContainer interior)
		{
			Painted = Planted = Targeted = Suits = 0;
			DockOxygen = 0f;
			int origin = LanderAirlock.Origin(interior);
			if (origin < 0)
			{
				Debug.Log("[Mod3DynamicPlanet] LANDER-FURNISH no hull door in world " + (interior == null ? -1 : interior.id));
				return;
			}
			var missing = new List<string>();

			Artable art = Get<Artable>(origin, Canvas);
			ArtableStage stage = QuiteGood(art);
			if (art != null && stage != null)
			{
				art.SetStage(stage.id, true);
				Painted = 1;
			}
			else
			{
				missing.Add("canvas");
			}

			foreach (KeyValuePair<Vector2I, string> pot in Pots)
			{
				PlantablePlot plot = Get<PlantablePlot>(origin, pot.Key);
				GameObject prefab = Assets.TryGetPrefab(pot.Value);
				if (plot == null || prefab == null || plot.Occupant != null)
				{
					missing.Add(pot.Value);
					continue;
				}
				GameObject seed = Util.KInstantiate(prefab, plot.transform.GetPosition());
				seed.SetActive(true);
				plot.ForceDeposit(seed);
				Planted++;
			}

			foreach (Vector2I at in Tiles)
			{
				GameObject tile = LanderAirlock.At(origin, at);
				StorageTile.Instance smi = tile != null ? tile.GetSMI<StorageTile.Instance>() : null;
				Storage storage = tile != null ? tile.GetComponent<Storage>() : null;
				if (smi == null || storage == null || storage.items.Count == 0 || storage.items[0] == null)
				{
					missing.Add("tile" + at);
					continue;
				}
				smi.SetTargetItem(storage.items[0].PrefabID());
				Targeted++;
			}

			Door messDoor = Get<Door>(origin, MessDoor);
			if (messDoor != null)
			{
				Traverse.Create(messDoor).Field("requestedState").SetValue(Door.ControlState.Opened);
				Traverse.Create(messDoor).Method("ApplyRequestedControlState").GetValue();
			}
			if (messDoor == null || messDoor.CurrentState != Door.ControlState.Opened)
			{
				missing.Add("mess door open");
			}

			GameObject suitPrefab = Assets.TryGetPrefab(AtmoSuitConfig.ID);
			foreach (BuildingComplete building in Components.BuildingCompletes.Items)
			{
				SuitLocker dock = building != null && building.GetMyWorldId() == interior.id
					? building.GetComponent<SuitLocker>() : null;
				if (dock == null || suitPrefab == null || dock.GetStoredOutfit() != null)
				{
					continue;
				}
				GameObject suit = Util.KInstantiate(suitPrefab, dock.transform.GetPosition());
				suit.SetActive(true);
				// Configure the dock BEFORE storing, as a player's "Request Suit" then a delivery does. The request
				// moves the empty dock to waitingforsuit (SuitLocker); the Store's OnStorageChange takes it on
				// to charging, and waitingforsuit's exit clears isWaitingForSuit. Configured after the
				// Store, the flag stays set through charging, the dock re-enters waitingforsuit once the suit is
				// worn, and CanDropOffSuit refuses the returning wearer.
				dock.ConfigRequestSuit();
				dock.GetComponent<Storage>().Store(suit, true);
				// Full at landing: a dock counts its suit usable only at 0.95 of the tank
				// (TUNING/EQUIPMENT, SuitLocker), and the emptier's one 200 kg canister split three
				// ways cannot reach that (3 x 75 x 0.95 > 200). Vanilla's SuitTank.FillTank adds its oxygen at 15 K
				// (SuitTank); this tops up at the suit's own temperature, as SuitTank.OnSpawn does.
				SuitTank tank = suit.GetComponent<SuitTank>();
				float topUp = tank.capacity - tank.GetTankAmount();
				if (topUp > 0f)
				{
					tank.storage.AddGasChunk(SimHashes.Oxygen, topUp, suit.GetComponent<PrimaryElement>().Temperature,
						byte.MaxValue, 0, keep_zero_mass: false);
				}
				// Fill each suit dock's oxygen buffer. The nose drainer starts off, and an empty dock cannot
				// recharge a worn suit. Without that charge, the checkpoint eventually prevents suitless crew
				// from leaving. SuitLockerConfig defines the 200 kg buffer.
				ConduitConsumer feed = dock.GetComponent<ConduitConsumer>();
				float stock = (feed != null ? feed.capacityKG : 200f) - dock.GetComponent<Storage>().GetMassAvailable(SimHashes.Oxygen);
				if (stock > 0f)
				{
					dock.GetComponent<Storage>().AddGasChunk(SimHashes.Oxygen, stock, suit.GetComponent<PrimaryElement>().Temperature,
						byte.MaxValue, 0, keep_zero_mass: false);
					DockOxygen += stock;
				}
				Suits++;
			}
			if (Suits == 0)
			{
				missing.Add("suits");
			}
			HabAlloy.LayKit(origin, missing);

			Debug.Log("[Mod3DynamicPlanet] LANDER-FURNISH painted=" + Painted + "/1 planted=" + Planted + "/" + Pots.Length
				+ " targeted=" + Targeted + "/" + Tiles.Length + " suits=" + Suits + " dockO2=" + DockOxygen.ToString("F0") + "kg" + " alloy=" + HabAlloy.Laid.ToString("F0") + "kg"
				+ " messdoor=" + (messDoor != null ? messDoor.CurrentState.ToString() : "none") + " world=" + interior.id
				+ (stage != null ? " stage=" + stage.id + " readback=" + art.CurrentStage : "")
				+ (missing.Count > 0 ? " missing=" + string.Join(",", missing.ToArray()) : ""));
		}

		private static ArtableStage QuiteGood(Artable art)
		{
			if (art == null)
			{
				return null;
			}
			List<ArtableStage> stages = Db.GetArtableStages().GetPrefabStages(art.PrefabID());
			stages.RemoveAll(s => s.statusItem != Db.Get().ArtableStatuses.LookingOkay || !s.IsUnlocked());
			stages.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
			return stages.Count > 0 ? stages[0] : null;
		}

		private static T Get<T>(int origin, Vector2I at) where T : Component
		{
			GameObject go = LanderAirlock.At(origin, at);
			return go != null ? go.GetComponent<T>() : null;
		}
	}
}
