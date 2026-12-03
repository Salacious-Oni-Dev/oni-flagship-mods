using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using OniFramework;
using TemplateClasses;
using UnityEngine;

namespace Mod3DynamicPlanet
{
    // Option A,. Shared by fresh He-filter stamps and loaded craft.
    // No conduit is removed: SetConnections retains every existing packet in place.
    internal static class LanderDockFeed
    {
        internal static readonly string Valve = LanderGating.VariantId("GasLogicValve");
        private const string Vent = "Mod3LanderActiveVent";
        private const string Pipe = "Mod3LanderGasConduit";
        private static readonly int[][] Before = {
            new[] {-7, 2, 12}, new[] {-6, 1, 12}, new[] {-6, 2, 8}, new[] {-4, 1, 10}
        };
        private static readonly int[][] After = {
            new[] {-7, 2, 12}, new[] {-6, 1, 8}, new[] {-6, 2, 2}, new[] {-4, 1, 11},
            new[] {-5, 2, 9}, new[] {-5, 1, 6}
        };
        // Session state belongs to the Game ticker, so loading another game cannot inherit it.
        internal static void Register()
        {
            DataDevices.Register(Valve, (go, map) => {
                if (!IsOurValve(go)) return;
                map.Read("Setting", () => IsOurValve(go) && Demand(go) ? 1 : 0,
                    () => IsOurValve(go));
                map.Read("RatioOxygen", () => InletOxygen(go), () => IsOurValve(go));
            });
        }

        private static int Cell(int root, int x, int y) => Grid.OffsetCell(root, x, y);
        private static GameObject At(int root, int x, int y, ObjectLayer layer = ObjectLayer.Building)
        {
            int cell = Cell(root, x, y);
            return Grid.IsValidCell(cell) ? Grid.Objects[cell, (int)layer] : null;
        }
        private static bool Is(GameObject go, string name) => go != null
            && go.GetComponent<KPrefabID>() != null && go.GetComponent<KPrefabID>().PrefabID().Name == name;

        internal static int RootFor(WorldContainer world)
        {
            Clustercraft craft = world == null ? null : world.GetComponent<Clustercraft>();
            if (craft == null) return Grid.InvalidCell;
            foreach (DeckInfo deck in RocketInteriors.GetDecks(craft))
                if (deck.Kind == DeckKind.Nose) return Grid.XYToCell(deck.HatchX, deck.RoomBottom);
            return Grid.InvalidCell;
        }
        internal static int ValveId(WorldContainer world)
        {
            int root = RootFor(world);
            GameObject go = root == Grid.InvalidCell ? null : At(root, -7, 2);
            return Is(go, Valve) ? go.GetComponent<KPrefabID>().InstanceID : 0;
        }
        private static bool IsOurValve(GameObject go)
        {
            if (go == null || ClusterManager.Instance == null) return false;
            WorldContainer world = ClusterManager.Instance.GetWorldFromPosition(go.transform.GetPosition());
            int root = RootFor(world);
            return root != Grid.InvalidCell && At(root, -7, 2) == go && Is(go, Valve);
        }
        private static bool Demand(GameObject valve)
        {
            WorldContainer world = ClusterManager.Instance.GetWorldFromPosition(valve.transform.GetPosition());
            Clustercraft craft = world == null ? null : world.GetComponent<Clustercraft>();
            if (craft == null) return false;
            // All decks share this craft's world. Deduplicate the three footprint cells per dock.
            var seen = new HashSet<GameObject>();
            foreach (BuildingComplete building in Components.BuildingCompletes.GetWorldItems(world.id))
            {
                if (building == null || building.GetMyWorldId() != world.id) continue;
                SuitLocker dock = building.GetComponent<SuitLocker>();
                if (dock == null || !seen.Add(building.gameObject)) continue;
                ConduitConsumer consumer = dock.GetComponent<ConduitConsumer>();
                Storage storage = dock.GetComponent<Storage>();
                if (consumer != null && storage != null && DockFeedDemand.Read(
                    storage.GetAmountAvailable(SimHashes.Oxygen.CreateTag()), consumer.capacityKG, SuitLevels(storage)))
                    return true;
            }
            return false;
        }
        private static IEnumerable<double> SuitLevels(Storage storage)
        {
            foreach (GameObject item in storage.items)
            {
                SuitTank tank = item == null ? null : item.GetComponent<SuitTank>();
                if (tank != null) yield return tank.PercentFull();
            }
        }
        private static double InletOxygen(GameObject valve)
        {
            if (!IsOurValve(valve)) return 0;
            int inlet = valve.GetComponent<Building>().GetUtilityInputCell();
            if (!Game.Instance.gasConduitFlow.HasConduit(inlet)) return 0;
            var contents = Game.Instance.gasConduitFlow.GetContents(inlet);
            return contents.mass > 0 && contents.element == SimHashes.Oxygen ? 1 : 0;
        }

        internal static void Ensure(DeckInfo deck, int root)
        {
            LanderDockFeedTicker ticker = Game.Instance.GetComponent<LanderDockFeedTicker>();
            if (ticker == null || ticker.Attempted.Contains(root)) return;
            // A fresh stamp's He filter is still settling (Settling): its conduits have no connections yet.
            if (ticker.ReadyFrame.TryGetValue(root, out int ready) && Time.frameCount < ready) return;
            // A fresh stamp is still settling until its He filter exists. Never run Repipe on load.
            if (!Is(At(root, LanderHeFilter.FilterAt.x, LanderHeFilter.FilterAt.y), "Mod3LanderGasFilter")) return;
            ticker.Attempted.Add(root);
            string bad;
            if (Is(At(root, -7, 2), Valve) && Is(At(root, -6, 1), Vent))
            {
                GameObject valve = At(root, -7, 2);
                bad = valve.GetComponent<Building>().Orientation != Orientation.R90 || At(root, -6, 2) != valve
                    ? "completed valve footprint differs" : CheckGas(root, After);
                if (bad != null) { Refuse(deck, bad); return; }
                WireChip(deck);
                return;
            }
            bad = Validate(root);
            if (bad != null) { Refuse(deck, bad); return; }
            GameObject old = At(root, -6, 2);
            // Mod3 0.5.142: the old vent's endpoint is released synchronously before the stamp (below), so it must exist.
            BuildingConduitEndpoints oldEndpoints = old.GetComponent<BuildingConduitEndpoints>();
            if (oldEndpoints == null) { Refuse(deck, "old vent has no conduit endpoints"); return; }
            // Save every serialized component, including the player's vent mode/setpoints, switch,
            // building temperature/health and instance id. Load at the new position before Spawn.
            byte[] saved;
            byte[] directory;
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
                    old.GetComponent<SaveLoadRoot>().SaveWithoutTransform(writer);
                saved = stream.ToArray();
            }
            // Runtime writes use today's schema. A fresh game has no read directory; an old
            // save may have older field layouts. Use a private current-schema directory for
            // this synchronous round trip, restoring the save's read caches in finally.
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
                    KSerialization.Manager.SerializeDirectory(writer);
                directory = stream.ToArray();
            }
            var readCaches = new List<System.Reflection.FieldInfo>();
            foreach (string name in new[] {"deserializationTemplatesByTypeName", "deserializationTemplatesByType", "deserializationMappings"})
            {
                var field = AccessTools.Field(typeof(KSerialization.Manager), name);
                if (field == null) { Refuse(deck, "serialization cache unavailable: " + name); return; }
                readCaches.Add(field);
            }
            Quaternion rotation = old.transform.rotation;
            Vector3 scale = old.transform.localScale;
            Vector3 position = old.transform.GetPosition();
            position.y -= 1;
            GameObject prefab = Assets.GetPrefab(Vent);
            GameScheduler.Instance.ScheduleNextFrame("Mod3 dock feed relocate", _ => {
                var previous = new List<object>();
                GameObject relocated = null;
                KPrefabID oldId = old.GetComponent<KPrefabID>();
                int instanceId = oldId.InstanceID;
                var tracker = KPrefabIDTracker.Get();
                try
                {
                    foreach (var field in readCaches)
                    {
                        previous.Add(field.GetValue(null));
                        field.SetValue(null, Activator.CreateInstance(field.FieldType));
                    }
                    KSerialization.Manager.DeserializeDirectory(new FastReader(directory));
                    // Own the object before deserialization: Load hides ArgumentException and
                    // cannot return its half-created object when another exception escapes.
                    relocated = Util.KInstantiate(prefab, position, rotation, null, null, initialize_id: false);
                    relocated.transform.localScale = scale;
                    relocated.SetActive(true);
                    // KPrefabID.OnDeserialized registers the saved id. Keep the original alive,
                    // but transfer its registration until the transaction succeeds or rolls back.
                    tracker.Unregister(oldId);
                    oldId.InstanceID = KPrefabID.InvalidInstanceID;
                    AccessTools.Method(typeof(SaveLoadRoot), "LoadInternal").Invoke(null,
                        new object[] { relocated, new FastReader(saved) });
                    foreach (KMonoBehaviour component in relocated.GetComponents<KMonoBehaviour>()) component.Spawn();
                }
                catch (Exception error)
                {
                    if (relocated != null)
                    {
                        var newId = relocated.GetComponent<KPrefabID>();
                        tracker.Unregister(newId);
                        newId.InstanceID = KPrefabID.InvalidInstanceID;
                        Util.KDestroyGameObject(relocated);
                    }
                    oldId.InstanceID = instanceId;
                    tracker.Register(oldId);
                    Refuse(deck, (error.InnerException ?? error).Message);
                    return;
                }
                finally
                {
                    for (int i = 0; i < previous.Count; i++) readCaches[i].SetValue(null, previous[i]);
                }
                // Apply connection masks after stamping the branch pipes because SetConnections intersects
                // each mask with existing neighbours. Destroying the old vent is deferred until the end of
                // the frame, so release its utility endpoints before stamping the valve. RemoveEndPoint
                // clears the old endpoint references, making deferred cleanup harmless. Building-layer
                // cleanup removes only cells still occupied by the old vent, preserving the replacement
                // valve.
                oldEndpoints.RemoveEndPoint();
                Util.KDestroyGameObject(old);
                Stamp(deck, root);
            });
        }
        private static string CheckGas(int root, int[][] expected)
        {
            foreach (int[] p in expected)
            {
                GameObject pipe = At(root, p[0], p[1], ObjectLayer.GasConduit);
                int mask = (int)Game.Instance.gasConduitSystem.GetConnections(Cell(root, p[0], p[1]), true);
                if (!Is(pipe, Pipe) || mask != p[2])
                    return "gas (" + p[0] + "," + p[1] + ") differs: "
                        + (pipe == null ? "no conduit" : pipe.GetComponent<KPrefabID>().PrefabID().Name)
                        + " mask " + mask + ", expected " + Pipe + " mask " + p[2];
            }
            return null;
        }
        /// <summary>
        /// A fresh nose stamp suspends Ensure for its root. TemplateLoader joins stamped utility conduits in
        /// a first-frame callback, so connection masks may still be unset in the stamp-completion callback.
        /// Suspend from NoseDeckStamped until two frames after Configure, then let the 1000 ms ticker run
        /// Ensure.
        /// </summary>
        internal static void Settling(int root, bool laid)
        {
            LanderDockFeedTicker ticker = Game.Instance == null ? null : Game.Instance.GetComponent<LanderDockFeedTicker>();
            if (ticker != null) ticker.ReadyFrame[root] = laid ? Time.frameCount + 2 : int.MaxValue;
        }
        private static string Validate(int root)
        {
            if (!Is(At(root, -6, 2), Vent)) return "old vent missing";
            if (At(root, -6, 2).GetComponent<SaveLoadRoot>() == null) return "vent cannot be saved";
            foreach (string id in new[] {Vent, Valve, Pipe})
                if (Assets.GetPrefab(id) == null) return "prefab missing: " + id;
            // In particular, pre-Mod6 0.4.87's 2x2 nose battery fails here, before any mutation.
            foreach (var point in new[] {new Vector2I(-6, 1), new Vector2I(-7, 2)})
                foreach (ObjectLayer layer in new[] {ObjectLayer.Building, ObjectLayer.FoundationTile})
                    if (At(root, point.x, point.y, layer) != null) return layer + " target occupied";
            if (At(root, -6, 2, ObjectLayer.FoundationTile) != null) return "shutoff output foundation occupied";
            foreach (int y in new[] {1, 2})
                if (At(root, -5, y, ObjectLayer.GasConduitConnection) != null) return "branch gas port occupied";
            string gas = CheckGas(root, Before);
            if (gas != null) return gas;
            foreach (int y in new[] {1, 2})
                if (At(root, -5, y, ObjectLayer.GasConduit) != null) return "branch occupied";
            foreach (int[] p in new[] {new[] {-6, 1, 7}, new[] {-6, 2, 8}})
                if (At(root, p[0], p[1], ObjectLayer.Wire) == null
                    || (int)Game.Instance.electricalConduitSystem.GetConnections(Cell(root, p[0], p[1]), true) != p[2])
                    return "power differs";
            foreach (var point in new[] {new Vector2I(-6, 1), new Vector2I(-7, 2), new Vector2I(-6, 2)})
            {
                GameObject port = At(root, point.x, point.y, ObjectLayer.GasConduitConnection);
                if (port != null && port != At(root, -6, 2)) return "gas port occupied";
                foreach (ObjectLayer layer in new[] {ObjectLayer.LogicGate, ObjectLayer.LogicWire, ObjectLayer.LogicWireTile})
                    if (At(root, point.x, point.y, layer) != null) return "logic occupied";
            }
            return null;
        }
        private static void Refuse(DeckInfo deck, string reason) => Debug.Log(
            "[Mod3DynamicPlanet] DOCK-FEED world=" + deck.WorldId + " unchanged: " + reason);
        private static void Stamp(DeckInfo deck, int root)
        {
            var pieces = new List<Prefab> {
                new Prefab(Valve, Prefab.Type.Building, -7, 2, LanderGating.Alloy, 295f, _rotation: Orientation.R90),
                new Prefab(Pipe, Prefab.Type.Building, -5, 2, LanderGating.Alloy, 295f, _connections: 9),
                new Prefab(Pipe, Prefab.Type.Building, -5, 1, LanderGating.Alloy, 295f, _connections: 6)
            };
            var template = new TemplateContainer();
            template.Init(new List<Cell>(), pieces, new List<Prefab>(), new List<Prefab>(), new List<Prefab>());
            template.name = "mod3::dock-feed";
            template.info = new Info {size = new Vector2f(1, 1), min = new Vector2f(0, 0), area = 1, tags = new Tag[0]};
            Vector2I at = Grid.CellToXY(root);
            TemplateLoader.Stamp(template, new Vector2(at.x, at.y), () => {
                // Every branch pipe is a node now (KAnimGraphTileVisualizer.OnSpawn). The stamped pipes'
                // own first-frame callbacks (TemplateLoader) set only 9 and 6, which match After.
                // Topology only; existing pipe objects, temperatures, masses and germs are retained.
                ApplyGas(root, After);
                string bad = CheckGas(root, After);
                if (bad != null) { Refuse(deck, "after lay: " + bad); return; }
                WireChip(deck);
                Debug.Log("[Mod3DynamicPlanet] DOCK-FEED world=" + deck.WorldId + " option A laid");
            });
        }
        /// <summary>Sets each mask in the gas network and in the pipe's visualizer, whose _connections is
        /// what the save keeps and what OnSpawn re-applies on load (KAnimGraphTileVisualizer).</summary>
        private static void ApplyGas(int root, int[][] masks)
        {
            foreach (int[] p in masks)
            {
                GameObject pipe = At(root, p[0], p[1], ObjectLayer.GasConduit);
                if (pipe == null) continue;
                Game.Instance.gasConduitSystem.SetConnections((UtilityConnections)p[2], Cell(root, p[0], p[1]), true);
                KAnimGraphTileVisualizer visualizer = pipe.GetComponent<KAnimGraphTileVisualizer>();
                if (visualizer != null) visualizer.Refresh();
            }
        }
        private static void WireChip(DeckInfo deck) => LanderScrubber.HeFilterLaid(ClusterManager.Instance.GetWorld(deck.WorldId));
    }

    public sealed class LanderDockFeedTicker : KMonoBehaviour, ISim1000ms
    {
        internal readonly HashSet<int> Attempted = new HashSet<int>();
        internal readonly Dictionary<int, int> ReadyFrame = new Dictionary<int, int>();
        public void Sim1000ms(float dt)
        {
            if (ClusterManager.Instance == null) return;
            foreach (WorldContainer world in ClusterManager.Instance.WorldContainers)
            {
                if (LanderAirlock.Origin(world) < 0) continue;
                Clustercraft craft = world.GetComponent<Clustercraft>();
                if (craft == null) continue;
                foreach (DeckInfo deck in RocketInteriors.GetDecks(craft))
                    if (deck.Kind == DeckKind.Nose) LanderDockFeed.Ensure(deck, Grid.XYToCell(deck.HatchX, deck.RoomBottom));
            }
        }
    }
    [HarmonyPatch(typeof(Game), "OnSpawn")]
    internal static class Game_OnSpawn_LanderDockFeed
    {
        private static void Postfix(Game __instance) => __instance.gameObject.AddOrGet<LanderDockFeedTicker>();
    }
}
