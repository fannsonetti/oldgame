using UnityEngine;

namespace Primal
{
    public enum AudioChannel { Music, Ambience, Effects }

    /// <summary>Keeps an AudioSource's volume at baseVolume × channel volume × fade. Master is AudioListener.volume.</summary>
    [RequireComponent(typeof(AudioSource))]
    public class ChannelVolume : MonoBehaviour
    {
        public AudioChannel channel;
        [Range(0, 1)] public float baseVolume = 1f;
        [HideInInspector] public float fade = 1f;
        AudioSource src;

        public static float Get(AudioChannel c)
        {
            var d = GameSettings.Data;
            return c == AudioChannel.Music ? d.musicVolume : c == AudioChannel.Ambience ? d.ambienceVolume : d.effectsVolume;
        }

        void Awake() => src = GetComponent<AudioSource>();
        void Update() => src.volume = baseVolume * Get(channel) * fade;
    }

    /// <summary>2D one-shot player for interface sounds.</summary>
    public static class UIAudio
    {
        static AudioSource src;
        public static AudioClip hover, select, back;

        public static void Play(AudioClip clip, float volume = 1f)
        {
            if (!clip) return;
            if (!src)
            {
                var go = new GameObject("UI Audio") { hideFlags = HideFlags.HideInHierarchy };
                Object.DontDestroyOnLoad(go);
                src = go.AddComponent<AudioSource>();
                src.spatialBlend = 0; src.playOnAwake = false; src.ignoreListenerPause = true;
            }
            src.pitch = Random.Range(0.97f, 1.03f);
            src.PlayOneShot(clip, volume * ChannelVolume.Get(AudioChannel.Effects));
        }

        public static void Hover() => Play(hover, 0.35f);
        public static void Select() => Play(select, 0.7f);
        public static void Back() => Play(back, 0.6f);
    }
}
