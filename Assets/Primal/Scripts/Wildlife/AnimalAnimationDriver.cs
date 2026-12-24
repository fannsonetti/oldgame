using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>How an animal is moving this frame; everything animation needs, and what a guest is sent.</summary>
    public struct AnimalMotion { public float speed, injury; public bool run, downed, dead; public AnimalActivity activity; }

    /// <summary>
    /// Feeds an authored Animator. Only parameters the controller has are set, so a species lists no clips here: what
    /// its controller cannot show, it skips. A large animal's procedural layer (foot placement, weight, balance)
    /// subclasses this, reads <see cref="Animal.anatomy"/> and adjusts bones in LateUpdate on top of the clips.
    /// </summary>
    public class AnimalAnimationDriver : MonoBehaviour
    {
        protected Animator animator;
        readonly HashSet<string> has = new HashSet<string>();

        void Bind()
        {
            if (animator) return;
            animator = GetComponentInChildren<Animator>(); if (!animator) return;
            animator.applyRootMotion = false;
            foreach (var p in animator.parameters) has.Add(p.name);
        }

        public virtual void Drive(Animal animal, AnimalMotion m, float dt)
        {
            Bind(); if (!animator || !animator.enabled) return;
            var config = animal.species.animation;
            float clip = m.speed <= 0 ? 0 : m.run ? config.runClipSpeed : config.walkClipSpeed;
            if (has.Contains("Speed")) animator.SetFloat("Speed", clip, .08f, dt);
            Set("Injury", m.injury, dt);
            bool still = m.speed <= 0 && !m.dead && !m.downed;
            Set("Grazing", still && (m.activity == AnimalActivity.Eat || m.activity == AnimalActivity.Drink && !has.Contains("Drinking")));
            Set("Drinking", still && m.activity == AnimalActivity.Drink);
            Set("Resting", still && m.activity == AnimalActivity.Rest);
            Set("Alert", still && m.activity == AnimalActivity.Alert);
            Set("Attacking", still && m.activity == AnimalActivity.Attack);
            Set("LegBiting", still && m.activity == AnimalActivity.LegBite);
            Set("Downed", m.downed && !m.dead);
            Set("Dead", m.dead);
            // the clips are authored for one ground speed: play them at the rate the paws actually cover ground
            float authored = config.GroundSpeed(m.run, has.Contains("Injury") ? animator.GetFloat("Injury") : 0);
            animator.speed = clip > 0 ? Mathf.Clamp(m.speed / authored, .35f, 2.5f) : 1;
            Voice(animal.species.voice, m);
        }

        public virtual void Hit() { Bind(); if (animator && has.Contains("Hit")) animator.SetTrigger("Hit"); if (voiced != null) Say(voiced.alarm); }

        // ---------- voice: on every machine, from the motion it is shown with ----------
        AudioSource voice; AnimalSpecies.VoiceConfig voiced; float nextCall = -1; AnimalActivity was;
        void Voice(AnimalSpecies.VoiceConfig v, AnimalMotion m)
        {
            voiced = v;
            if (m.dead || v.calls.Length == 0 && !v.alarm) return;
            bool fright = m.activity == AnimalActivity.Flee && was != AnimalActivity.Flee; was = m.activity;
            if (nextCall < 0) nextCall = Time.time + Random.Range(0, v.callMax);
            if (fright && v.alarm) Say(v.alarm);
            else if (Time.time >= nextCall && v.calls.Length > 0 && m.activity != AnimalActivity.Flee && !m.downed) Say(v.calls[Random.Range(0, v.calls.Length)]);
            else return;
            nextCall = Time.time + Random.Range(v.callMin, v.callMax);
        }
        void Say(AudioClip clip)
        {
            if (!clip || voiced == null) return;
            if (!voice)
            {
                voice = gameObject.AddComponent<AudioSource>();
                voice.playOnAwake = false; voice.spatialBlend = 1; voice.rolloffMode = AudioRolloffMode.Linear;
                voice.minDistance = 2; voice.maxDistance = voiced.maxDistance; voice.dopplerLevel = 0;
            }
            voice.pitch = Random.Range(voiced.pitchMin, voiced.pitchMax);
            voice.PlayOneShot(clip, voiced.volume * ChannelVolume.Get(AudioChannel.Effects));
        }

        void Set(string name, bool value) { if (has.Contains(name)) animator.SetBool(name, value); }
        void Set(string name, float value, float dt) { if (has.Contains(name)) animator.SetFloat(name, value, .3f, dt); }
    }
}
