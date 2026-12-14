using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ben10.PhaseZero
{
    /// <summary>Small synthesized placeholder SFX; no commercial show audio is bundled.</summary>
    public sealed class ProceduralAudio : MonoBehaviour
    {
        private const int SampleRate = 22050;
        private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        private AudioSource source;
        private uint noiseState = 10101;

        public AudioClip BeamLoop { get; private set; }

        public void Initialize(PhaseZeroAssets assets)
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat("PhaseZero.MasterVolume", 0.65f));

            clips["transform"] = assets.Track(CreateClip("Transform", 0.7f, (t, d) =>
            {
                float u = t / d;
                float frequency = Mathf.Lerp(150f, 920f, u * u);
                return (Mathf.Sin(2f*Mathf.PI*frequency*t) * 0.45f + Mathf.Sin(2f*Mathf.PI*frequency*1.5f*t)*0.18f) * Mathf.Sin(u*Mathf.PI);
            }));
            clips["melee"] = assets.Track(CreateClip("Melee", 0.14f, (t, d) =>
                (Noise()*0.55f + Mathf.Sin(2f*Mathf.PI*95f*t)*0.45f) * Mathf.Exp(-t*24f)));
            clips["hit"] = assets.Track(CreateClip("Hit", 0.11f, (t, d) =>
                (Noise()*0.4f + Mathf.Sin(2f*Mathf.PI*180f*t)*0.35f) * Mathf.Exp(-t*32f)));
            clips["spit"] = assets.Track(CreateClip("AcidSpit", 0.28f, (t, d) =>
                (Noise()*0.25f + Mathf.Sin(2f*Mathf.PI*Mathf.Lerp(420f,95f,t/d)*t)*0.4f) * Mathf.Sin(Mathf.PI*t/d)));
            clips["absorb"] = assets.Track(CreateClip("Absorb", 0.38f, (t, d) =>
                (Mathf.Sin(2f*Mathf.PI*660f*t)*0.3f + Mathf.Sin(2f*Mathf.PI*990f*t)*0.22f) * Mathf.Exp(-t*5f)));
            clips["ui"] = assets.Track(CreateClip("Ui", 0.07f, (t, d) => Mathf.Sin(2f*Mathf.PI*720f*t)*0.25f*Mathf.Exp(-t*45f)));
            clips["step"] = assets.Track(CreateClip("Step", 0.07f, (t, d) => (Noise()*0.25f + Mathf.Sin(2f*Mathf.PI*70f*t)*0.3f)*Mathf.Exp(-t*48f)));
            clips["complete"] = assets.Track(CreateClip("MissionComplete", 1.25f, (t, d) =>
            {
                int note = Mathf.Clamp(Mathf.FloorToInt(t / 0.22f), 0, 4);
                float[] frequencies = { 392f, 523.25f, 659.25f, 783.99f, 1046.5f };
                float local = t - note * 0.22f;
                return (Mathf.Sin(2f*Mathf.PI*frequencies[note]*t)*0.32f + Mathf.Sin(2f*Mathf.PI*frequencies[note]*2f*t)*0.08f) * Mathf.Exp(-local*4.5f);
            }));
            clips["fail"] = assets.Track(CreateClip("MissionFailed", 0.9f, (t, d) =>
                Mathf.Sin(2f*Mathf.PI*Mathf.Lerp(260f,75f,t/d)*t)*0.35f*(1f-t/d)));

            BeamLoop = assets.Track(CreateClip("BeamLoop", 0.5f, (t, d) =>
                Mathf.Sin(2f*Mathf.PI*110f*t)*0.16f + Mathf.Sin(2f*Mathf.PI*220f*t)*0.09f + Noise()*0.035f));
        }

        public void Play(string id, float volume = 1f)
        {
            if (source != null && clips.TryGetValue(id, out AudioClip clip))
                source.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        public void SetVolume(float volume)
        {
            volume = Mathf.Clamp01(volume);
            AudioListener.volume = volume;
            PlayerPrefs.SetFloat("PhaseZero.MasterVolume", volume);
            PlayerPrefs.Save();
        }

        private AudioClip CreateClip(string name, float duration, Func<float, float, float> generator)
        {
            int count = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[count];
            for (int i = 0; i < count; i++)
                samples[i] = Mathf.Clamp(generator((float)i / SampleRate, duration), -0.95f, 0.95f);
            // Tiny fade prevents clicks at loop/sample boundaries.
            int fade = Math.Min(32, count / 4);
            for (int i = 0; i < fade; i++)
            {
                samples[i] *= (float)i / fade;
                samples[count - 1 - i] *= (float)i / fade;
            }
            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private float Noise()
        {
            noiseState = noiseState * 1664525u + 1013904223u;
            return (noiseState / (float)uint.MaxValue) * 2f - 1f;
        }
    }
}
