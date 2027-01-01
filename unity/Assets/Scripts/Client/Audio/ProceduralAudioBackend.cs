using System;
using System.Collections.Generic;
using BallKick.SimCore.Audio;
using UnityEngine;

namespace BallKick.Game.Client.Audio
{
    /// <summary>
    /// Zero-binary runtime procedural AudioClip synthesizer + pooled AudioSource backend.
    /// Produces crisp, punchy impact SFX without committing raw .wav files and fails
    /// gracefully under headless runners or suspended WebGL AudioContexts.
    /// </summary>
    public sealed class ProceduralAudioBackend : MonoBehaviour, IAudioPlaybackBackend
    {
        private const int SampleRate = 22050;
        private const int SourcePoolSize = 12;

        private readonly Dictionary<AudioCueId, AudioClip> _clips = new Dictionary<AudioCueId, AudioClip>();
        private readonly List<AudioSource> _sources = new List<AudioSource>(SourcePoolSize);
        private int _nextSource;

        public void Initialize()
        {
            if (_sources.Count > 0) return;
            for (int i = 0; i < SourcePoolSize; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                _sources.Add(src);
            }

            // Synthesize lightweight procedural clips once at startup.
            _clips[AudioCueId.KickLaunch] = BuildThumpClip("SfxKickLaunch", 0.14f, 175f, 52f, 0.25f);
            _clips[AudioCueId.BounceSoft] = BuildThumpClip("SfxBounceSoft", 0.08f, 140f, 80f, 0.08f);
            _clips[AudioCueId.BounceHard] = BuildThumpClip("SfxBounceHard", 0.12f, 210f, 65f, 0.20f);
            _clips[AudioCueId.ShatterGlass] = BuildShatterClip("SfxShatterGlass", 0.30f, 0.85f, 1900f);
            _clips[AudioCueId.ShatterCeramic] = BuildShatterClip("SfxShatterCeramic", 0.22f, 0.72f, 950f);
            _clips[AudioCueId.ShatterElectronics] = BuildShatterClip("SfxShatterElec", 0.32f, 0.90f, 420f);
            _clips[AudioCueId.Explosion] = BuildExplosionClip("SfxExplosion", 0.58f);
            _clips[AudioCueId.SmackBurst] = BuildToneClip("SfxSmackBurst", 0.18f, 340f, 760f);
            _clips[AudioCueId.WindowShatter] = BuildShatterClip("SfxWindowShatter", 0.45f, 0.95f, 2400f);
            _clips[AudioCueId.AuthorityBonk] = BuildToneClip("SfxAuthBonk", 0.22f, 520f, 160f);
            _clips[AudioCueId.TargetHit] = BuildToneClip("SfxTargetHit", 0.16f, 520f, 740f);
            _clips[AudioCueId.TargetBullseye] = BuildToneClip("SfxBullseye", 0.32f, 660f, 1180f);
            _clips[AudioCueId.LevelUp] = BuildToneClip("SfxLevelUp", 0.44f, 440f, 880f);
        }

        public void Preload(AudioCueId cue, string assetKey)
        {
            // R2 Asset cache hook: procedural clip stays active until remote clip is wired.
        }

        public void Play(AudioPlayCommand command)
        {
            if (_sources.Count == 0 || !_clips.TryGetValue(command.Cue, out var clip) || clip == null)
            {
                return;
            }
            var src = _sources[_nextSource];
            _nextSource = (_nextSource + 1) % _sources.Count;
            src.pitch = Mathf.Clamp(command.Pitch, 0.6f, 1.8f);
            src.volume = Mathf.Clamp01(command.Gain);
            src.PlayOneShot(clip, src.volume);
        }

        public void StopAll()
        {
            for (int i = 0; i < _sources.Count; i++)
            {
                if (_sources[i] != null) _sources[i].Stop();
            }
        }

        private void OnDestroy()
        {
            foreach (var kv in _clips)
            {
                if (kv.Value != null) Destroy(kv.Value);
            }
            _clips.Clear();
        }

        private static AudioClip BuildThumpClip(string name, float durSec, float startHz, float endHz, float noiseMix)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * durSec));
            var data = new float[count];
            var rng = new System.Random(name.GetHashCode());
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)count;
                float env = Mathf.Pow(1f - t, 2.2f);
                float hz = Mathf.Lerp(startHz, endHz, t);
                phase += (2f * Mathf.PI * hz) / SampleRate;
                float tone = Mathf.Sin(phase);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * noiseMix * Mathf.Pow(1f - t, 4f);
                data[i] = Mathf.Clamp((tone * 0.8f + noise) * env, -1f, 1f);
            }
            var clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildShatterClip(string name, float durSec, float noiseGain, float ringHz)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * durSec));
            var data = new float[count];
            var rng = new System.Random(name.GetHashCode());
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)count;
                float env = Mathf.Pow(1f - t, 1.9f);
                float burst = (float)(rng.NextDouble() * 2.0 - 1.0) * noiseGain;
                float ring = Mathf.Sin(2f * Mathf.PI * ringHz * (i / (float)SampleRate)) * 0.25f * Mathf.Pow(1f - t, 3.0f);
                data[i] = Mathf.Clamp((burst * 0.65f + ring) * env, -1f, 1f);
            }
            var clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildExplosionClip(string name, float durSec)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * durSec));
            var data = new float[count];
            var rng = new System.Random(42069);
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)count;
                float env = Mathf.Pow(1f - t, 1.55f);
                float subHz = Mathf.Lerp(95f, 28f, t);
                phase += (2f * Mathf.PI * subHz) / SampleRate;
                float sub = Mathf.Sin(phase) * 0.72f;
                float rumble = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.55f;
                data[i] = Mathf.Clamp((sub + rumble) * env, -1f, 1f);
            }
            var clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildToneClip(string name, float durSec, float startHz, float endHz)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * durSec));
            var data = new float[count];
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)count;
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t * 6f)) * Mathf.Pow(1f - t, 1.3f);
                if (t > 0.16f) env = Mathf.Pow(1f - t, 1.3f);
                float hz = Mathf.Lerp(startHz, endHz, t);
                phase += (2f * Mathf.PI * hz) / SampleRate;
                data[i] = Mathf.Clamp(Mathf.Sin(phase) * env * 0.65f, -1f, 1f);
            }
            var clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
