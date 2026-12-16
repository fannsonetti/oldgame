using UnityEngine;

namespace Primal
{
    /// <summary>
    /// Where a waterfall meets its pool: spray thrown up from the impact, mist drifting off it and the roar of the falls,
    /// positional and on the ambience channel. Placed by the grassland pass at the foot of each falls; purely local, nothing networked.
    /// </summary>
    public sealed class WaterfallFx : MonoBehaviour
    {
        [Tooltip("Width of the falling sheet where it lands, metres (local x).")] public float width = 3;
        [Tooltip("Height of the drop, metres.")] public float drop = 8;
        static AudioClip roar; static Material puff;

        void Start()
        {
            var env = FindObjectOfType<CampsiteEnvironment>();
            if (!puff)
            {
                var shader = env && env.unlitShader ? env.unlitShader : Shader.Find("Primal/PS1 Unlit");
                if (shader)
                {
                    puff = new Material(shader) { name = "Waterfall spray", mainTexture = Resources.Load<Texture2D>("Camp/smoke"), renderQueue = 3000 };
                    puff.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); puff.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    puff.SetFloat("_ZWrite", 0); puff.SetFloat("_Cull", 0);
                }
            }
            float scale = Mathf.Clamp(drop / 8, .4f, 1.5f);
            // droplets: thrown up and out of the impact, falling back within a couple of metres
            Particles("Spray", 70 * scale, new ParticleSystem.MinMaxCurve(.45f, .9f), new ParticleSystem.MinMaxCurve(1.6f, 3.6f * scale), new ParticleSystem.MinMaxCurve(.05f, .12f),
                new Color(.92f, .96f, 1, .75f), 1.1f, 28, new Vector3(width, .2f, .8f), 1, .4f);
            // mist: slow, wide, rising and thinning
            Particles("Mist", 7 * scale, new ParticleSystem.MinMaxCurve(2.5f, 4.5f), new ParticleSystem.MinMaxCurve(.25f, .7f), new ParticleSystem.MinMaxCurve(.9f, 1.9f),
                new Color(.9f, .94f, .97f, .16f), -.015f, 55, new Vector3(width + 1.5f, .4f, 1.6f), 2.6f, 1.2f);

            var source = gameObject.AddComponent<AudioSource>();
            source.clip = roar ? roar : roar = Roar();
            source.loop = true; source.spatialBlend = 1; source.dopplerLevel = 0;
            source.rolloffMode = AudioRolloffMode.Logarithmic; source.minDistance = 4 + width; source.maxDistance = 110;
            source.time = Random.value * source.clip.length;
            var volume = gameObject.AddComponent<ChannelVolume>(); volume.channel = AudioChannel.Ambience; volume.baseVolume = Mathf.Clamp01(.55f + drop * .03f);
            source.Play();
        }

        void Particles(string name, float rate, ParticleSystem.MinMaxCurve life, ParticleSystem.MinMaxCurve speed, ParticleSystem.MinMaxCurve size,
            Color color, float gravity, float cone, Vector3 box, float grow, float lift)
        {
            var go = new GameObject(name, typeof(ParticleSystem)); go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * lift * .1f; go.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            var ps = go.GetComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.startLifetime = life; main.startSpeed = speed; main.startSize = size; main.startColor = color;
            main.gravityModifier = gravity; main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 400;
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            var emission = ps.emission; emission.rateOverTime = rate;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = cone; shape.radius = .01f;
            shape.scale = new Vector3(box.x, box.z, box.y); // the cone emits along local z; the system is turned to point up
            var fade = ps.colorOverLifetime; fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .15f), new GradientAlphaKey(.6f, .6f), new GradientAlphaKey(0, 1) });
            fade.color = g;
            var sizes = ps.sizeOverLifetime; sizes.enabled = true; sizes.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, grow));
            var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = puff; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
        }

        /// <summary>A falls' roar, synthesised and looped: deep rumbling noise under a broad hiss, surging slowly.</summary>
        static AudioClip Roar()
        {
            const int rate = 22050, length = rate * 4, blend = rate / 2;
            var raw = new float[length + blend]; var rng = new System.Random(31);
            float brown = 0, soft = 0, slow = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                float white = (float)rng.NextDouble() * 2 - 1;
                brown = (brown + .02f * white) / 1.02f;              // rumble
                soft += (white - soft) * .32f; slow += (soft - slow) * .015f; // hiss with the lowest part taken out
                float surge = 1 + .22f * Mathf.Sin(i * 2 * Mathf.PI * .37f / rate) * Mathf.Sin(i * 2 * Mathf.PI * .13f / rate);
                raw[i] = (brown * 3.4f + (soft - slow) * .6f) * surge;
            }
            var data = new float[length]; float peak = 1e-4f;
            for (int i = 0; i < length; i++)
            {
                data[i] = i < blend ? Mathf.Lerp(raw[length + i], raw[i], i / (float)blend) : raw[i]; // the tail fades into the head: a seamless loop
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            for (int i = 0; i < length; i++) data[i] *= .8f / peak;
            var clip = AudioClip.Create("Waterfall roar", length, 1, rate, false); clip.SetData(data, 0); return clip;
        }
    }
}
