using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>What the local player hears of water: everything goes dull as the ears go under, over a low rumble, with a splash on the way in and out and one at each stroke on the surface.</summary>
    [RequireComponent(typeof(AudioListener))]
    public sealed class WaterSound : MonoBehaviour
    {
        const float Open = 22000, Muffled = 620;
        public PlayerMotor swimmer;
        PS1Renderer view; AudioLowPassFilter filter; AudioSource rumble, splash; float under, stroke; bool swimming, deep; AudioClip big, small, low;

        void Start()
        {
            view = GetComponent<PS1Renderer>(); filter = gameObject.AddComponent<AudioLowPassFilter>(); filter.cutoffFrequency = Open; filter.enabled = false;
            var random = new System.Random(7); low = Rumble(random); big = Splash(random, .9f, .5f); small = Splash(random, .35f, .22f);
            rumble = Source("Underwater"); rumble.clip = low; rumble.loop = true; splash = Source("Splash");
        }

        AudioSource Source(string name)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false); var source = go.AddComponent<AudioSource>(); source.playOnAwake = false; source.spatialBlend = 0; source.dopplerLevel = 0; return source;
        }

        void Update()
        {
            float want = view ? Mathf.InverseLerp(-.02f, .12f, view.Submerged) : 0; under = Mathf.MoveTowards(under, want, Time.unscaledDeltaTime * 5);
            filter.enabled = under > .001f; if (filter.enabled) filter.cutoffFrequency = Open * Mathf.Pow(Muffled / Open, Mathf.SmoothStep(0, 1, under)); // even steps in pitch
            rumble.volume = under * .5f * ChannelVolume.Get(AudioChannel.Ambience); if (under > 0 && !rumble.isPlaying) rumble.Play(); else if (under <= 0 && rumble.isPlaying) rumble.Stop();
            if (!swimmer) return;
            bool dived = swimmer.Dive > .5f;
            if (swimmer.Swimming && !swimming) Play(big, Mathf.InverseLerp(.5f, 7, -swimmer.VerticalSpeed) * .6f + .25f); else if (dived != deep && swimmer.Swimming) Play(small, .6f);
            swimming = swimmer.Swimming; deep = dived;
            if (swimming && !deep && swimmer.Speed > .6f) { stroke += Time.deltaTime * CharacterPresentation.StrokeRate(swimmer.Speed); if (stroke >= .5f) { stroke -= .5f; Play(small, swimmer.Sprinting ? .4f : .22f); } }
        }
        void Play(AudioClip clip, float volume) { splash.pitch = Random.Range(.88f, 1.1f); splash.PlayOneShot(clip, volume * ChannelVolume.Get(AudioChannel.Effects)); }

        void OnDestroy() { if (low) Destroy(low); if (big) Destroy(big); if (small) Destroy(small); }

        static AudioClip Rumble(System.Random random)
        {
            const int rate = 22050, length = rate * 5, fade = rate; var data = new float[length + fade]; float a = 0, b = 0;
            for (int i = 0; i < data.Length; i++) { a += ((float)random.NextDouble() * 2 - 1 - a) * .02f; b += (a - b) * .03f; data[i] = b * 9 * (1 + .35f * Mathf.Sin(i * 2 * Mathf.PI * 2 / length)); }
            for (int i = 0; i < fade; i++) { float t = i / (float)fade; data[i] = data[i] * t + data[length + i] * (1 - t); } // its end runs into its start
            System.Array.Resize(ref data, length); return Clip("Underwater", data, rate);
        }
        static AudioClip Splash(System.Random random, float seconds, float body)
        {
            const int rate = 22050; var data = new float[(int)(rate * seconds)]; float a = 0, b = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)data.Length, dull = Mathf.Lerp(.45f, .08f, t); a += ((float)random.NextDouble() * 2 - 1 - a) * dull; b += (a - b) * .02f;
                data[i] = Mathf.Clamp((a - b) * body * 2 * Mathf.Clamp01(t * 25) * Mathf.Pow(1 - t, 2.2f), -1, 1);
            }
            return Clip("Splash", data, rate);
        }
        static AudioClip Clip(string name, float[] data, int rate) { var clip = AudioClip.Create(name, data.Length, 1, rate, false); clip.SetData(data, 0); return clip; }
    }
}
