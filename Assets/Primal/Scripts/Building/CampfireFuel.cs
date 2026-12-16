using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// A built campfire's fuel and fire. Wood and thatch are separate fuels: up to six logs and six thatch bundles, each
    /// shown as its own piece, so either alone or any mix makes a full fire. While lit, both burn at once (thatch fast,
    /// wood slow); the piece burning shrinks toward its foot, then goes, and ash builds up in the pit. The menu's particle
    /// fire is sized by the fuel left (full, medium, low) and eased between sizes, so it flares up, settles and dies out
    /// rather than switching. The authority burns the fuel and saves it every few seconds; everyone shows it.
    /// </summary>
    public sealed class CampfireFuel : MonoBehaviour
    {
        public const int Slots = 6;
        public const float WoodSeconds = 90, ThatchSeconds = 20, AshPerWood = .15f, AshPerThatch = .05f, SaveEvery = 2;

        /// <summary>Fire-sized fuel: a bundle of thatch carries half what a log does.</summary>
        public static float Fuel(BuildingRecord r) => r.wood + r.thatch * .5f;
        /// <summary>The fire's size for what is left: 1 full (3+ logs' worth), about .6 medium, .3 low, 0 out.</summary>
        public static float Strength(BuildingRecord r) => r.lit && Fuel(r) > 0 ? Mathf.Clamp01(.2f + .8f * Fuel(r) / 3.5f) : 0;
        public static string Describe(BuildingRecord r)
        {
            float f = Fuel(r);
            if (!r.lit) return f > 0 ? "Laid, not lit" : r.ash > .01f ? "Cold ashes" : "Empty";
            return f >= 2.5f ? "Burning high" : f >= 1.2f ? "Burning steadily" : "Burning low";
        }
        /// <summary>The heat meat on the spit feels: 0 out, about .3 low, .6 medium, 1 full. Thatch flares hotter than wood.</summary>
        public static float Heat(BuildingRecord r)
        {
            float s = Strength(r); if (s <= 0) return 0;
            return (.1f + .9f * Mathf.Pow(s, 1.4f)) * (1 + .25f * r.thatch * .5f / Mathf.Max(.5f, Fuel(r)));
        }
        /// <summary>How many more of a fuel fit.</summary>
        public static int Room(BuildingRecord r, ItemId item) =>
            item == ItemId.Wood ? Slots - Mathf.CeilToInt(r.wood - 1e-3f) : item == ItemId.Thatch ? Slots - Mathf.CeilToInt(r.thatch - 1e-3f) : 0;

        BuildingPiece piece; Transform[] logs, bundles; Transform ash; Campfire fire; float saveAt;
        /// <summary>The built piece whose record holds the fuel (null until shown).</summary>
        public BuildingPiece Piece => piece;
        void OnEnable() => PlayerTemperature.Fires.Add(this);
        void OnDisable() => PlayerTemperature.Fires.Remove(this);

        /// <summary>Called by the piece whenever its state changes.</summary>
        public void Show(BuildingPiece p)
        {
            piece = p;
            if (logs == null) Build();
            Place();
        }

        void Build()
        {
            var mat = BuildingLook.Solid(ItemId.Wood, piece.def.ModelTexture);
            logs = new Transform[Slots]; bundles = new Transform[Slots];
            for (int i = 0; i < Slots; i++) { logs[i] = Part("campfire_log_" + i, mat); bundles[i] = Part("campfire_thatch_" + i, mat); }
            ash = Part("campfire_ash", mat);

            var env = FindObjectOfType<CampsiteEnvironment>();
            var go = new GameObject("Fire"); go.SetActive(false); go.transform.SetParent(transform, false); go.transform.localPosition = Vector3.up * .05f;
            var light = new GameObject("Fire Light", typeof(Light)).GetComponent<Light>();
            light.transform.SetParent(go.transform, false); light.transform.localPosition = new Vector3(0, .55f, 0);
            light.type = LightType.Point; light.range = 9.5f; light.color = new Color(1f, .55f, .24f); light.shadows = LightShadows.None;
            fire = go.AddComponent<Campfire>();
            fire.fireLight = light; fire.particleShader = env ? env.unlitShader : null; fire.smokeTex = Resources.Load<Texture2D>("Camp/smoke");
            fire.strength = Strength(piece.state);
            go.SetActive(true);
        }

        Transform Part(string child, Material mat)
        {
            var mesh = piece.def.ModelPart(child, out var origin);
            var go = new GameObject(child, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false); go.transform.localPosition = origin;
            go.GetComponent<MeshFilter>().sharedMesh = mesh; go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            go.SetActive(false);
            return go.transform;
        }

        /// <summary>Shows as many logs and bundles as are in it, the burning one cut down to what is left of it, and the ash.</summary>
        void Place()
        {
            var r = piece.state;
            Fill(logs, r.wood); Fill(bundles, r.thatch);
            float a = Mathf.Clamp01(r.ash);
            ash.gameObject.SetActive(a > .01f);
            ash.localScale = new Vector3(Mathf.Lerp(.55f, 1, a), Mathf.Lerp(.2f, 1, a), Mathf.Lerp(.55f, 1, a));
        }

        static void Fill(Transform[] slots, float amount)
        {
            int whole = Mathf.CeilToInt(amount - 1e-3f);
            for (int i = 0; i < slots.Length; i++)
            {
                if (!slots[i]) continue;
                slots[i].gameObject.SetActive(i < whole);
                // the newest piece is the one burning: it shrinks toward its foot as it goes
                float left = i == whole - 1 ? amount - (whole - 1) : 1;
                slots[i].localScale = Vector3.one * Mathf.Lerp(.3f, 1, Mathf.Clamp01(left));
            }
        }

        void Update()
        {
            if (!piece || logs == null) return;
            var r = piece.state; var world = BuildingWorld.Instance;
            if (r.lit && world && world.Request == null) Burn(r, world);
            // flare up quickly, die down slowly
            float target = Strength(r);
            fire.strength = Mathf.MoveTowards(fire.strength, target, Time.deltaTime * (target > fire.strength ? .6f : .12f));
        }

        void Burn(BuildingRecord r, BuildingWorld world)
        {
            float dt = world.WorldDelta;
            if (r.thatch > 0) { float t = Mathf.Min(r.thatch, dt / ThatchSeconds); r.thatch -= t; r.ash += t * AshPerThatch; }
            if (r.wood > 0) { float w = Mathf.Min(r.wood, dt / WoodSeconds); r.wood -= w; r.ash += w * AshPerWood; }
            r.ash = Mathf.Min(1, r.ash);
            bool spent = Fuel(r) <= 1e-4f;
            if (spent) { r.wood = r.thatch = 0; r.lit = false; }
            Place();
            if (spent || Time.time >= saveAt) { saveAt = Time.time + SaveEvery; world.Commit(piece); }
        }
    }
}
