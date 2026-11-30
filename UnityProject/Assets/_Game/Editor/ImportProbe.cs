// Prints how a Blender-exported FBX arrives in Unity: bounds (metres), root rotation/scale, and the world
// direction of the front marker (Blender -Y) and right marker (Blender +X).
using UnityEditor;
using UnityEngine;

namespace BeyondSight.EditorTools
{
    public static class ImportProbe
    {
        public static void AxisMarker()
        {
            const string path = "Assets/_Game/Resources/Models/_test/AxisMarker.fbx";
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) { Debug.LogError("[IMPORT] not found " + path); return; }
            var go = Object.Instantiate(prefab);
            var b = new Bounds(); bool first = true;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
            }
            Debug.Log($"[IMPORT] bounds size={b.size} center={b.center} root.rot={go.transform.eulerAngles} root.scale={go.transform.localScale}");
            var body = go.transform.Find("Body"); var nose = go.transform.Find("NoseFront"); var right = go.transform.Find("MarkerRight");
            if (body && nose) Debug.Log($"[IMPORT] front dir (body->nose) = {(nose.position - body.position).normalized}");
            if (body && right) Debug.Log($"[IMPORT] right dir (body->marker) = {(right.position - body.position).normalized}");
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            Debug.Log($"[IMPORT] importer globalScale={mi.globalScale} useFileScale={mi.useFileScale} bakeAxis={mi.bakeAxisConversion}");
            Object.DestroyImmediate(go);
        }
    }
}
