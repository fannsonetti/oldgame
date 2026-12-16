using System.Collections;
using UnityEngine;

namespace Primal
{
    /// <summary>Menu soundscape: fire crackle at the fire, wind bed, sparse music, and distant animal calls around the camp.</summary>
    public class AmbienceDirector : MonoBehaviour
    {
        public Transform fire;
        public AudioClip fireLoop, windLoop, musicLoop;
        public AudioClip[] distantCalls;
        public Vector2 callInterval = new Vector2(10f, 24f);
        public float fadeInSeconds = 4f;
        public float musicDelay = 3f;

        ChannelVolume fireVol, windVol, musicVol;
        AudioSource callSrc;

        void Start()
        {
            fireVol = Loop("Fire", fireLoop, AudioChannel.Ambience, 0.7f, fire ? fire : transform, true);
            windVol = Loop("Wind & Forest", windLoop, AudioChannel.Ambience, 0.45f, transform, false);
            musicVol = Loop("Music", musicLoop, AudioChannel.Music, 0.5f, transform, false, autoPlay: false);

            var go = new GameObject("Distant Calls", typeof(AudioSource));
            go.transform.SetParent(transform, false);
            callSrc = go.GetComponent<AudioSource>();
            callSrc.spatialBlend = 1; callSrc.rolloffMode = AudioRolloffMode.Linear; callSrc.minDistance = 10; callSrc.maxDistance = 140;
            callSrc.dopplerLevel = 0; callSrc.playOnAwake = false;

            StartCoroutine(FadeIn());
            StartCoroutine(Calls());
        }

        ChannelVolume Loop(string name, AudioClip clip, AudioChannel ch, float vol, Transform parent, bool spatial, bool autoPlay = true)
        {
            if (!clip) return null;
            var go = new GameObject(name, typeof(AudioSource), typeof(ChannelVolume));
            go.transform.SetParent(parent, false);
            var s = go.GetComponent<AudioSource>();
            s.clip = clip; s.loop = true; s.playOnAwake = false;
            s.spatialBlend = spatial ? 1 : 0; s.minDistance = 2; s.maxDistance = 30; s.dopplerLevel = 0;
            s.time = Random.Range(0, clip.length * 0.9f);
            var cv = go.GetComponent<ChannelVolume>();
            cv.channel = ch; cv.baseVolume = vol; cv.fade = 0;
            if (autoPlay) s.Play();
            return cv;
        }

        IEnumerator FadeIn()
        {
            for (float t = 0; t < 1; t += Time.unscaledDeltaTime / fadeInSeconds)
            {
                if (fireVol) fireVol.fade = t;
                if (windVol) windVol.fade = t;
                yield return null;
            }
            if (fireVol) fireVol.fade = 1;
            if (windVol) windVol.fade = 1;
            yield return new WaitForSecondsRealtime(musicDelay);
            if (!musicVol) yield break;
            musicVol.GetComponent<AudioSource>().Play();
            for (float t = 0; t < 1; t += Time.unscaledDeltaTime / 8f) { musicVol.fade = t; yield return null; }
            musicVol.fade = 1;
        }

        IEnumerator Calls()
        {
            if (distantCalls == null || distantCalls.Length == 0) yield break;
            yield return new WaitForSecondsRealtime(6f);
            while (true)
            {
                var clip = distantCalls[Random.Range(0, distantCalls.Length)];
                var dir = Quaternion.Euler(0, Random.Range(0f, 360f), 0) * Vector3.forward;
                callSrc.transform.position = transform.position + dir * Random.Range(30f, 60f) + Vector3.up * 4;
                callSrc.pitch = Random.Range(0.92f, 1.06f);
                callSrc.PlayOneShot(clip, ChannelVolume.Get(AudioChannel.Ambience) * Random.Range(0.6f, 0.9f));
                yield return new WaitForSecondsRealtime(Random.Range(callInterval.x, callInterval.y));
            }
        }

        /// <summary>Used by the menu when leaving the scene.</summary>
        public IEnumerator FadeOut(float seconds)
        {
            var sources = GetComponentsInChildren<ChannelVolume>();
            var fireSources = fire ? fire.GetComponentsInChildren<ChannelVolume>() : new ChannelVolume[0];
            for (float t = 1; t > 0; t -= Time.unscaledDeltaTime / seconds)
            {
                foreach (var s in sources) s.fade = Mathf.Min(s.fade, t);
                foreach (var s in fireSources) s.fade = Mathf.Min(s.fade, t);
                yield return null;
            }
        }
    }
}
