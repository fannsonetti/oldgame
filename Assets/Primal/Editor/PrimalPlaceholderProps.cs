using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Flat-coloured placeholder prefabs for the menu campsite. Each prefab's pivot sits on the ground at the
    /// object's footprint centre, and its dimensions match the intended final asset, so a modelled
    /// replacement can be dropped into the same prefab without moving anything in the scene.
    /// </summary>
    public static class PrimalPlaceholderProps
    {
        public const string Folder = "Assets/Primal/Prefabs/Placeholders";
        static readonly Color Wood = new Color(.27f, .19f, .13f, 0), Char = new Color(.16f, .12f, .10f, 0),
            Stone = new Color(.30f, .28f, .26f, 0), Hide = new Color(.40f, .31f, .21f, 0), Dark = new Color(.10f, .08f, .07f, 0);

        public static GameObject Get(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/{name}.prefab");

        [MenuItem("PRIMAL/Build Placeholder Props")]
        public static void Build()
        {
            System.IO.Directory.CreateDirectory(Folder);
            var mat = AssetDatabase.LoadAssetAtPath<Material>($"{Folder}/Placeholder.mat");
            if (!mat) { mat = new Material(Shader.Find("Primal/PS1 Lit")) { name = "Placeholder" }; AssetDatabase.CreateAsset(mat, $"{Folder}/Placeholder.mat"); }
            mat.SetFloat("_Cull", 0); // single-sided hides and doorway read from both sides

            // Seat log: 1.3 m long, top at CampSeating.SeatTop, axis along local X (seat faces local +Z).
            Save("SeatLog", mat, b => Log(b, new Vector3(0, CampSeating.SeatTop - .2f, 0), Vector3.right, 1.3f, .2f));
            // Seat stone: flat-topped boulder, same seat height.
            Save("SeatStone", mat, b => b.Frustum(Vector3.zero, Quaternion.identity, .36f, .28f, CampSeating.SeatTop, 6, 1, Stone, 0, 0, .3f));
            Save("FirePit", mat, b =>
            {
                for (int i = 0; i < 8; i++)
                {
                    float a = i / 8f * Mathf.PI * 2;
                    b.Frustum(new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * .6f, Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0), .12f, .08f, .13f, 5, 1, Stone);
                }
                for (int i = 0; i < 4; i++)
                {
                    var q = Quaternion.Euler(0, i * 90 + 20, 0);
                    b.Frustum(q * new Vector3(0, 0, .34f), q * Quaternion.Euler(-60, 0, 0), .05f, .04f, .55f, 5, 1, Char);
                }
                b.Frustum(Vector3.zero, Quaternion.identity, .42f, .42f, .01f, 8, 1, Dark); // ash bed
            });
            // Hide shelter: 3.2 m conical tent, 1.7 m base radius, poles crossing at the peak, dark doorway.
            Save("Shelter", mat, b =>
            {
                b.Frustum(Vector3.zero, Quaternion.identity, 1.7f, 0, 3.0f, 7, 1, Hide);
                for (int i = 0; i < 4; i++)
                {
                    var q = Quaternion.Euler(0, i * 90 + 30, 0);
                    var foot = q * new Vector3(0, 0, 1.72f); var tip = new Vector3(0, 3.45f, 0) - foot * .14f;
                    b.Frustum(foot, Quaternion.FromToRotation(Vector3.up, tip - foot), .035f, .025f, (tip - foot).magnitude, 4, 1, Wood);
                }
                var d0 = new Vector3(-.4f, 0, -1.52f); var d1 = new Vector3(.4f, 0, -1.52f); var dt = new Vector3(0, 1.3f, -1.02f);
                b.Tri(d0, dt, d1, Vector2.zero, Vector2.up, Vector2.right, Dark, Dark, Dark);
            });
            // Drying rack: 2 m wide, 2.2 m tall A-frames, one crossbar, one hanging hide.
            Save("DryingRack", mat, b =>
            {
                foreach (float x in new[] { -.95f, .95f })
                {
                    Pole(b, new Vector3(x, 0, -.3f), new Vector3(x, 2.2f, 0), .045f);
                    Pole(b, new Vector3(x, 0, .3f), new Vector3(x, 2.2f, 0), .045f);
                }
                Pole(b, new Vector3(-1.05f, 2.05f, 0), new Vector3(1.05f, 2.05f, 0), .04f);
                b.Quad(new Vector3(-.65f, .75f, -.03f), new Vector3(-.65f, 2.0f, -.03f), new Vector3(.65f, 2.0f, -.03f), new Vector3(.65f, .75f, -.03f),
                    Vector2.zero, Vector2.up, Vector2.one, Vector2.right, Hide, Hide, Hide, Hide);
            });
            Save("Boulder", mat, b => b.Frustum(Vector3.zero, Quaternion.identity, .6f, .3f, .55f, 6, 1, Stone, 0, 0, .5f));
            Save("Firewood", mat, b =>
            {
                for (int i = 0; i < 3; i++) Log(b, new Vector3(0, .08f, (i - 1) * .17f), Vector3.right, .9f, .08f);
                Log(b, new Vector3(0, .23f, -.08f), Vector3.right, .85f, .08f);
                Log(b, new Vector3(0, .23f, .09f), Vector3.right, .85f, .08f);
            });
            // Hand props: plain blocks, pivot at the grip, long axis along local +Y.
            Save("Meat", mat, b => Block(b, new Vector3(0, -.05f, 0), .08f, .11f, Meat));
            Save("MeatStick", mat, b => { Stick(b, -.12f, .8f, .012f); Block(b, new Vector3(0, .64f, 0), .045f, .11f, Meat); });
            Save("Club", mat, b => { Stick(b, -.08f, .32f, .022f); Block(b, new Vector3(0, .3f, 0), .065f, .28f, Wood); });
            Save("StoneAxe", mat, b => { Stick(b, -.08f, .42f, .018f); Block(b, new Vector3(0, .32f, 0), .07f, .1f, Stone); });
            Save("Spear", mat, b => { Stick(b, 0, 1.6f, .016f); b.Frustum(new Vector3(0, 1.6f, 0), Quaternion.Euler(0, 45, 0), .035f, 0, .18f, 4, 1, Stone); });
            AssetDatabase.SaveAssets();
            Debug.Log("[Primal] Placeholder props written to " + Folder);
        }

        static readonly Color Meat = new Color(.42f, .16f, .12f, 0);
        static void Block(MeshBuilder b, Vector3 bottom, float half, float h, Color c) =>
            b.Frustum(bottom, Quaternion.Euler(0, 45, 0), half * 1.414f, half * 1.414f, h, 4, 1, c);
        static void Stick(MeshBuilder b, float from, float to, float r) =>
            b.Frustum(new Vector3(0, from, 0), Quaternion.identity, r, r, to - from, 4, 1, Wood);

        static void Pole(MeshBuilder b, Vector3 from, Vector3 to, float r) =>
            b.Frustum(from, Quaternion.FromToRotation(Vector3.up, to - from), r, r * .8f, (to - from).magnitude, 4, 1, Wood);

        static void Log(MeshBuilder b, Vector3 centre, Vector3 axis, float length, float r)
        {
            var start = centre - axis * length * .5f;
            b.Frustum(start, Quaternion.FromToRotation(Vector3.up, axis), r, r, length, 7, 1, Wood);
            b.Frustum(start, Quaternion.FromToRotation(Vector3.up, -axis), r, 0, .001f, 7, 1, Hide);
            b.Frustum(start + axis * length, Quaternion.FromToRotation(Vector3.up, axis), r, 0, .001f, 7, 1, Hide);
        }

        static void Save(string name, Material mat, System.Action<MeshBuilder> build)
        {
            var b = new MeshBuilder(); build(b);
            string meshPath = $"{Folder}/{name}_mesh.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            var fresh = b.ToMesh(name);
            if (mesh) { EditorUtility.CopySerialized(fresh, mesh); Object.DestroyImmediate(fresh); }
            else { mesh = fresh; AssetDatabase.CreateAsset(mesh, meshPath); }
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            PrefabUtility.SaveAsPrefabAsset(go, $"{Folder}/{name}.prefab");
            Object.DestroyImmediate(go);
        }
    }
}
