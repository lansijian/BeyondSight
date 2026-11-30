// Assembles the world at runtime from exported modules. No scene content, no hidden editor state:
// everything is Resources.Load + position from AssetManifest-generated data (WorldLayoutData, Battlefield).
using System.Collections.Generic;
using BeyondSight.Core.Rules;
using UnityEngine;

namespace BeyondSight.Boot
{
    public static class WorldBuilder
    {
        static readonly Dictionary<string, GameObject> Cache = new Dictionary<string, GameObject>();

        public static GameObject Load(string path)
        {
            if (Cache.TryGetValue(path, out var g)) return g;
            g = Resources.Load<GameObject>(path);
            if (g == null) Debug.LogWarning("[WORLD] missing model: " + path);
            Cache[path] = g;
            return g;
        }

        public static GameObject Spawn(string path, Vector3 pos, Quaternion rot, Transform parent, string name = null)
        {
            var prefab = Load(path);
            if (prefab == null) return null;
            var go = Object.Instantiate(prefab, pos, rot, parent);
            if (name != null) go.name = name;
            return go;
        }

        /// <summary>Place a module that was authored in world position (origin = world origin).</summary>
        public static GameObject Module(string path, Transform parent)
        {
            var go = Spawn(path, Vector3.zero, Quaternion.identity, parent);
            if (go != null) MakeStatic(go);
            return go;
        }

        public static void MakeStatic(GameObject go)
        {
            // Runtime-created instances: flag renderers so batching/GI treat them as static.
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
            }
        }

        /// <summary>Gate facing travel direction on the lane at rules arc length s.</summary>
        public static Quaternion LaneYaw(int lane, float s)
        {
            var path = Battlefield.Lanes[lane];
            var a = WorldMap.LaneWorld(lane, Mathf.Max(0f, s - 0.4f));
            var b = WorldMap.LaneWorld(lane, Mathf.Min(path.totalLength, s + 0.4f));
            var d = b - a; d.y = 0f;
            return d.sqrMagnitude < 1e-6f ? Quaternion.identity : Quaternion.LookRotation(d.normalized, Vector3.up);
        }

        /// <summary>
        /// For AR (AR02): what fills the PC sky is hidden — the far mountains with the cloud sea — and the floating
        /// battlefield (islands, roads, temple, gates, pads) stays. The room is the background there.
        /// </summary>
        public static void SetArBackground()
        {
            var world = GameObject.Find("World");
            if (world == null) return;
            int hidden = 0;
            foreach (Transform t in world.GetComponentsInChildren<Transform>(true))
                if (t != world.transform && t.name.StartsWith("ENV_Far")) { t.gameObject.SetActive(false); hidden++; }
            Debug.Log("[WORLD] AR background: " + hidden + " far-mountain / cloud-sea object(s) hidden");
        }

        public static Transform Build()
        {
            var root = new GameObject("World").transform;

            // ---- environment modules authored in world position (each is optional until it exists)
            GameObject islands = null;
            foreach (var m in new[] { "Models/Env/ENV_Islands", "Models/Env/ENV_Roads", "Models/Env/ENV_Temple", "Models/Env/ENV_Far" })
            {
                var go = Module(m, root);
                if (m == "Models/Env/ENV_Islands") islands = go;
            }

            // ---- rift gates: one per node, facing travel direction, standing on the lane surface
            var gates = new GameObject("Gates").transform; gates.SetParent(root, false);
            foreach (var n in Battlefield.Nodes)
            {
                var p = WorldMap.LaneWorld(n.lane, n.s);
                p.y = WorldLayoutData.NodeHeights[n.index];
                var gate = Spawn("Models/Props/PRP_RiftGate", p, LaneYaw(n.lane, n.s), gates, "Gate_" + n.name);
                // The battle sets each gate's look (idle, preview, open, cooling) through this.
                if (gate != null) gate.AddComponent<RiftGateView>().nodeIndex = n.index;
            }

            // ---- core machine
            var corePos = WorldMap.ToWorld(Battlefield.CorePos, WorldMap.CoreTopY);
            Spawn("Models/Props/PRP_CoreMachine", corePos, Quaternion.identity, root, "CoreMachine");

            // ---- guard slot pads
            var pads = new GameObject("SlotPads").transform; pads.SetParent(root, false);
            foreach (var s in Battlefield.Slots)
                Spawn("Models/Props/PRP_PlinthGuard", WorldMap.ToWorld(s.pos, WorldMap.SlotHeight(s.index)), Quaternion.identity, pads, "Pad_" + s.index);

            Dress(root, islands);

            Debug.Log($"[WORLD] built: gates={gates.childCount} pads={pads.childCount} children={root.childCount}");
            return root;
        }

        /// <summary>Lane and arc length of the lane vertex nearest to a world position.</summary>
        static bool NearestLane(Vector3 world, out int lane, out float s)
        {
            float best = float.MaxValue;
            lane = 0; s = 0f;
            for (int l = 0; l < Battlefield.Lanes.Length; l++)
            {
                var path = Battlefield.Lanes[l];
                for (int i = 0; i < path.points.Length; i++)
                {
                    float dx = path.points[i].x * WorldMap.S - world.x, dz = path.points[i].y * WorldMap.S - world.z;
                    float d = dx * dx + dz * dz;
                    if (d < best) { best = d; lane = l; s = path.cumulative[i]; }
                }
            }
            return best < float.MaxValue;
        }

        /// <summary>
        /// Dressing that was modelled long ago but never placed. Positions are world metres taken from the layout
        /// (the plaza is a disc of radius 15.5 about the core, its surface 3 cm under the road tops), each checked
        /// against the lanes, the gates and the guard pads on 2026-11-25.
        /// </summary>
        static void Dress(Transform root, GameObject islands)
        {
            var dress = new GameObject("Dressing").transform;
            dress.SetParent(root, false);
            Vector3 c = WorldMap.ToWorld(Battlefield.CorePos, 0f);
            const float plazaTop = 0.47f;
            int n = 0;

            // Lantern posts round the plaza rim, arms along the rim. The arc behind the stair feet (2, 3, 4) is road,
            // and the two either side of it (1, 5) are the outer guard pads.
            foreach (int k in new[] { 0, 6, 7, 8, 9, 10, 11 })
            {
                float a = k * 30f * Mathf.Deg2Rad;
                Vector3 p = c + new Vector3(Mathf.Cos(a) * 14.7f, plazaTop, Mathf.Sin(a) * 14.7f);
                Vector3 along = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
                Spawn("Models/Props/PRP_LanternPost", p, Quaternion.LookRotation(along), dress, "Lantern_" + k);
                n++;
            }

            // Banners beside the road at the top of each stair: the outer side on the wings (the inner side there is a
            // guard pad), both sides on the temple stage. The cloth faces down the lane.
            int[] lane = { 0, 2, 1, 1 };
            // A metre before the head of each stair. The stairs of L and R begin at 14.4 m along the lane since
            // 2026-11-27 (16.8 m before), so the two banners moved with them.
            float[] at = { 13.4f, 13.4f, 1.5f, 1.5f };          // metres along the lane
            int[] sideSign = { 1, -1, 1, -1 };
            for (int i = 0; i < lane.Length; i++)
            {
                float s = at[i] / WorldMap.S;
                Vector3 p = WorldMap.LaneWorld(lane[i], s), q = WorldMap.LaneWorld(lane[i], s + 0.5f);
                Vector3 d = q - p; d.y = 0f; d.Normalize();
                Vector3 side = new Vector3(d.z, 0f, -d.x);          // right of the travel direction
                Spawn("Models/Props/PRP_Banner", p + side * (3.6f * sideSign[i]), Quaternion.LookRotation(d), dress, "Banner_" + i);
                n++;
            }

            // Lanterns beside the landing of each stair (2026-11-26). The ledge, the plinth and the anchor are one
            // piece of ENV_Islands (Tools/blender/env_islands.py, build_landing); the post is stood on its anchor
            // and turned along the lane there, so the lantern's place is written down once. The first version stood
            // a short post on the 0.4 m strip outside the cheek wall: it hung 0.14 m over the drop and, on the plaza
            // side of the two side stairs, stayed hidden behind the far wall from the game camera.
            if (islands != null)
            {
                int anchors = 0;
                foreach (var t in islands.GetComponentsInChildren<Transform>(true))
                {
                    if (!t.name.StartsWith("LandingLantern", System.StringComparison.Ordinal)) continue;
                    if (NearestLane(t.position, out int laneIndex, out float s))
                        Spawn("Models/Props/PRP_LanternPost", t.position, LaneYaw(laneIndex, s), dress, t.name);
                    anchors++;
                }
                Debug.Log("[WORLD] landing lantern anchors found=" + anchors);
            }

            // Blossom trees on the plaza, either side of the approach to the core.
            foreach (int sg in new[] { -1, 1 })
            {
                Spawn("Models/Props/PRP_Tree_Blossom", c + new Vector3(12.3f * sg, plazaTop, -2.2f), Quaternion.Euler(0f, 35f * sg, 0f),
                    dress, "Tree_" + (sg < 0 ? "L" : "R"));
                n++;
            }
            Debug.Log("[WORLD] dressing placed=" + n);
        }
    }
}
