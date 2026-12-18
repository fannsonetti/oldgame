using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Primal.UI;
using Primal.WorldGen;
using UnityEngine;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>An orthographic menu view. All distances are canvas units, independent of gameplay physics.</summary>
    sealed class SolarOrbits : IDisposable
    {
        sealed class Body
        {
            public SaveData save;
            public RawImage disk, ring;
            public RawImage[] moons;
            public float phase, speed, spin, diameter;
            public Texture2D map;
            public bool pending;
        }

        readonly RectTransform frame;
        readonly List<Body> planets = new List<Body>();
        readonly Shader shader = Resources.Load<Shader>("PlanetaryResonance");
        readonly RawImage star;
        readonly List<Material> materials = new List<Material>();
        const int Width = 512;
        static readonly int Height = PlanetMap.HeightFor(Width);
        static readonly System.Threading.SemaphoreSlim worker = new System.Threading.SemaphoreSlim(1);
        volatile bool closed;
        Body generating;
        Task<Color32[]> build;

        public SolarOrbits(RectTransform parent)
        {
            frame = UIFactory.Stretch(parent, "Orrery");
            star = Disk(1);
        }

        RawImage Disk(int kind)
        {
            var r = UIFactory.Rect(frame, new[] { "Planet", "Star", "Moon", "Orbit" }[kind],
                Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, Vector2.one);
            var image = r.gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            var mat = new Material(shader);
            materials.Add(mat);
            mat.SetFloat("_Kind", kind);
            image.material = mat;
            if (kind == 3) r.SetAsFirstSibling();
            return image;
        }

        public void Add(SaveData save, Action choose)
        {
            var random = new System.Random(SaveSystem.SeedToInt(save.id));
            var b = new Body
            {
                save = save, disk = Disk(0), ring = Disk(3),
                phase = (float)random.NextDouble() * 6.283185f,
                speed = .08f / (1 + planets.Count * .24f),
                spin = .018f + (float)random.NextDouble() * .012f,
                diameter = 46 + Mathf.Sqrt(save.world?.sizeKm2 ?? 0) * 2,
                moons = new RawImage[random.Next(1, 3)]
            };
            planets.Add(b);
            b.disk.raycastTarget = true;
            var button = b.disk.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => choose());
            for (int j = 0; j < b.moons.Length; j++) b.moons[j] = Disk(2);
            b.pending = save.IsPlanet && save.Unplayable == null;
        }

        async Task<Color32[]> Map(int seed, WorldSettings settings)
        {
            await worker.WaitAsync().ConfigureAwait(false);
            try
            {
                if (closed) return null;
                return await Task.Run(() => PlanetMap.Mercator(WorldGenerator.Build(seed, settings),
                    PreviewMode.Biomes, Width, Height)).ConfigureAwait(false);
            }
            finally { worker.Release(); }
        }

        // Only queue one build. A new planet takes priority over the remaining previews.
        void Prepare(int focus, bool approaching)
        {
            if (build != null)
            {
                if (!build.IsCompleted) return;
                generating.pending = false;
                Upload(generating, build);
                build = null;
            }

            generating = focus >= 0 && planets[focus].pending ? planets[focus] : null;
            if (generating == null && !approaching) generating = planets.Find(b => b.pending);
            if (generating == null) return;
            var save = generating.save;
            build = Map(SaveSystem.SeedToInt(save.seed), save.world.Copy());
        }

        static void Upload(Body b, Task<Color32[]> task)
        {
            if (task.IsFaulted) { Debug.LogWarning(task.Exception.GetBaseException()); return; }
            b.map = new Texture2D(Width, Height, TextureFormat.RGBA32, true) { wrapModeV = TextureWrapMode.Clamp };
            b.map.SetPixels32(task.Result);
            b.map.Apply(true, true);
            b.disk.texture = b.map;
            b.disk.material.SetFloat("_Mapped", 1);
        }

        public bool Waiting(int slot) => planets[slot].pending;
        static Vector2 Orbit(float a) => new Vector2(Mathf.Cos(a), .77f * Mathf.Sin(a));
        static Vector2 Position(Body b, int i, float time) => Orbit(b.phase + time * b.speed) * (112 + i * 61);

        static void Place(RawImage image, Vector2 at, float size, float alpha)
        {
            image.rectTransform.anchoredPosition = at;
            image.rectTransform.sizeDelta = Vector2.one * size;
            image.color = new Color(1, 1, 1, alpha);
        }

        public void Draw(int focus, float zoom, float formation)
        {
            Prepare(focus, zoom > 0 || formation < 1);
            float t = Time.unscaledTime;
            var size = frame.rect.size;
            float scale = Mathf.Max(.1f, Mathf.Min((size.x - 490) / 1180, size.y / 990));
            var center = Vector2.right * 210;
            if (focus >= 0)
            {
                var target = planets[focus];
                float radius = Mathf.Min(.46f * size.x, 1.1f * size.y);
                float initial = scale;
                scale *= Mathf.Pow(radius * 3 / (target.diameter * scale), zoom);
                center = Vector2.Lerp(center, new Vector2(radius, .41f * size.y - radius), zoom)
                    - Position(target, focus, t) * (scale - initial * (1 - zoom));
            }
            Place(star, center, 230 * scale, 1 - zoom);
            for (int i = 0; i < planets.Count; i++)
            {
                var b = planets[i];
                float d = b.diameter * scale;
                if (focus == i && zoom > 0) b.disk.rectTransform.SetAsLastSibling();
                var pos = center + Position(b, i, t) * scale;
                Place(b.ring, center, (224 + 122 * i) * scale, 1 - zoom);
                b.ring.rectTransform.sizeDelta *= new Vector2(1, .77f);
                b.ring.material.SetFloat("_Focus", focus == i ? 1 : 0);
                Place(b.disk, pos, d, focus == i ? 1 : 1 - zoom);
                b.disk.material.SetFloat("_Turn", Mathf.Repeat(b.phase + t * b.spin, 1f));
                b.disk.material.SetFloat("_Focus", focus == i && formation >= 1 ? 1 - zoom : 0);
                b.disk.material.SetFloat("_Form", focus == i ? formation : 1);
                for (int j = 0; j < b.moons.Length; j++)
                {
                    float angle = b.phase * 5 + j * 3 + t * (.51f - .17f * j);
                    Place(b.moons[j], pos + Orbit(angle) * d * (.6f + j * .18f),
                        d * (.18f - .04f * j), (1 - zoom) * (focus == i ? formation : 1));
                }
            }
        }

        public void Dispose()
        {
            closed = true;
            frame.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(frame.gameObject);
            foreach (var mat in materials) UnityEngine.Object.Destroy(mat);
            foreach (var b in planets) if (b.map) UnityEngine.Object.Destroy(b.map);
        }
    }
}
