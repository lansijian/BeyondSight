// BLOCKOUT ONLY. Clay proxies that fix scale, layout and camera against the rules geometry
// before any art is made. Nothing here is final art, and nothing here ships.
using BeyondSight.Core.Rules;
using UnityEngine;

namespace BeyondSight.Boot
{
    public static class Blockout
    {
        static Material _clay;

        static Material Clay(Color c)
        {
            if (_clay == null) _clay = Resources.Load<Material>("Materials/TestLit");
            var m = new Material(_clay);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", 0.1f);
            return m;
        }

        static GameObject Prim(PrimitiveType t, Transform parent, string name, Vector3 pos, Vector3 scale, Color c, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(t);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            if (rot.HasValue) go.transform.rotation = rot.Value;
            go.GetComponent<Renderer>().sharedMaterial = Clay(c);
            return go;
        }

        public static Transform Build()
        {
            var root = new GameObject("Blockout").transform;
            var road = new Color(0.62f, 0.6f, 0.56f);
            var plat = new Color(0.70f, 0.67f, 0.60f);
            var rock = new Color(0.40f, 0.37f, 0.34f);

            // --- floating islands: slab + inverted ellipsoid underside ---
            float S = WorldMap.S;
            Island(root, "Island_Core", new Vector3(0, WorldMap.CoreTopY, -10f * S), 14f, 14f, 2.2f, 9f, plat, rock);
            Island(root, "Island_WingL", new Vector3(-9.5f * S, 6f, 5f * S), 8.5f, 11.5f, 2.0f, 8f, plat, rock);
            Island(root, "Island_WingR", new Vector3(9.5f * S, 6f, 5f * S), 8.5f, 11.5f, 2.0f, 8f, plat, rock);
            Island(root, "Island_Temple", new Vector3(0, 8f, 10f * S + 4f), 11f, 8f, 2.0f, 10f, plat, rock);

            // --- lanes: slab segments following the real polylines and heights ---
            for (int l = 0; l < 3; l++)
            {
                var path = Battlefield.Lanes[l];
                for (int i = 1; i < path.points.Length; i++)
                {
                    var a = WorldMap.ToWorld(path.points[i - 1], WorldLayoutData.LaneHeights[l][i - 1]);
                    var b = WorldMap.ToWorld(path.points[i], WorldLayoutData.LaneHeights[l][i]);
                    var d = b - a;
                    float len = d.magnitude + 0.6f;
                    var mid = (a + b) * 0.5f - Vector3.up * 0.3f;
                    Prim(PrimitiveType.Cube, root, $"Lane{l}_seg{i}", mid, new Vector3(3.2f, 0.6f, len), road,
                        Quaternion.LookRotation(d.normalized, Vector3.up));
                }
            }

            // --- rift nodes: gate frames across the lane ---
            foreach (var n in Battlefield.Nodes)
            {
                float h = WorldMap.LaneHeightAt(n.lane, n.s);
                var p = WorldMap.ToWorld(n.pos, h);
                var path = Battlefield.Lanes[n.lane];
                var fwd = (path.PointAt(n.s + 0.1f) - path.PointAt(n.s - 0.1f));
                var f3 = new Vector3(fwd.x, 0, fwd.y).normalized;
                var rot = Quaternion.LookRotation(f3, Vector3.up);
                var col = new Color(0.3f, 0.75f, 0.8f);
                Prim(PrimitiveType.Cube, root, "Gate_" + n.name + "_L", p + rot * new Vector3(-1.5f, 1.6f, 0), new Vector3(0.45f, 3.2f, 0.6f), col, rot);
                Prim(PrimitiveType.Cube, root, "Gate_" + n.name + "_R", p + rot * new Vector3(1.5f, 1.6f, 0), new Vector3(0.45f, 3.2f, 0.6f), col, rot);
                Prim(PrimitiveType.Cube, root, "Gate_" + n.name + "_T", p + rot * new Vector3(0, 3.3f, 0), new Vector3(3.6f, 0.5f, 0.6f), col, rot);
            }

            // --- guard slots ---
            foreach (var s in Battlefield.Slots)
            {
                float h = WorldMap.SlotHeight(s.index);
                var p = WorldMap.ToWorld(s.pos, h);
                Prim(PrimitiveType.Cylinder, root, "Slot_" + s.index, p + Vector3.up * 0.2f, new Vector3(2.8f, 0.2f, 2.8f), new Color(0.85f, 0.8f, 0.55f));
            }

            // --- core machine proxy (5 m tall: scale reference) ---
            var cp = WorldMap.ToWorld(Battlefield.CorePos, WorldMap.CoreTopY);
            Prim(PrimitiveType.Cylinder, root, "Core_base", cp + Vector3.up * 0.4f, new Vector3(6f, 0.4f, 6f), plat);
            Prim(PrimitiveType.Cylinder, root, "Core_body", cp + Vector3.up * 2.9f, new Vector3(3.4f, 2.0f, 3.4f), new Color(0.35f, 0.8f, 0.75f));

            // --- scale reference: 1.8 m human proxy on each lane start ---
            for (int l = 0; l < 3; l++)
            {
                var p = WorldMap.LaneWorld(l, 1.0f);
                Prim(PrimitiveType.Capsule, root, "Ref_Human" + l, p + Vector3.up * 0.9f, new Vector3(0.6f, 0.9f, 0.6f), new Color(0.9f, 0.3f, 0.25f));
            }
            // (4 m tower proxies removed: the real TWR_Bolt model now stands on every slot.)

            // --- far backdrop masses (depth layering test) ---
            var far = new Color(0.55f, 0.62f, 0.72f);
            Prim(PrimitiveType.Cube, root, "Far_Cliff_A", new Vector3(-18, 14, 70), new Vector3(16, 44, 10), far);
            Prim(PrimitiveType.Cube, root, "Far_Cliff_B", new Vector3(14, 20, 85), new Vector3(20, 60, 12), far * 0.95f);
            Prim(PrimitiveType.Cube, root, "Far_Cliff_C", new Vector3(-4, 10, 100), new Vector3(30, 40, 10), far * 0.9f);
            Prim(PrimitiveType.Cube, root, "Cloud_Sea", new Vector3(0, -9, 30), new Vector3(400, 0.5f, 300), new Color(0.88f, 0.9f, 0.95f));
            return root;
        }

        static void Island(Transform root, string name, Vector3 top, float rx, float rz, float slab, float depth, Color plat, Color rock)
        {
            Prim(PrimitiveType.Cylinder, root, name + "_slab", top - Vector3.up * (slab * 0.5f), new Vector3(rx * 2f, slab * 0.5f, rz * 2f), plat);
            // Underside: ellipsoid whose top sits just inside the slab, so nothing pokes through the walking surface.
            float r = depth;                                   // vertical radius
            var center = top - Vector3.up * (slab + r - 0.2f);
            Prim(PrimitiveType.Sphere, root, name + "_rock", center, new Vector3(rx * 1.7f, r * 2f, rz * 1.7f), rock);
        }
    }
}
