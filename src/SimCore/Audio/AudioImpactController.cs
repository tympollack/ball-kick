using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Audio
{
    public enum AudioBus
    {
        Master = 0,
        Sfx = 1,
        Ambience = 2,
    }

    public enum AudioCueId
    {
        KickLaunch = 0,
        BounceSoft = 1,
        BounceHard = 2,
        ShatterGlass = 3,
        ShatterCeramic = 4,
        ShatterElectronics = 5,
        Explosion = 6,
        SmackBurst = 7,
        WindowShatter = 8,
        AuthorityBonk = 9,
        TargetHit = 10,
        TargetBullseye = 11,
        LevelUp = 12,
        AmbienceLoop = 13,
    }

    public readonly struct AudioPlayCommand
    {
        public AudioCueId Cue { get; }
        public AudioBus Bus { get; }
        public float Gain { get; }
        public float Pitch { get; }
        public int Priority { get; }
        public float EstimatedDurationSec { get; }

        public AudioPlayCommand(
            AudioCueId cue,
            AudioBus bus,
            float gain,
            float pitch,
            int priority,
            float estimatedDurationSec)
        {
            Cue = cue;
            Bus = bus;
            Gain = gain;
            Pitch = pitch;
            Priority = priority;
            EstimatedDurationSec = estimatedDurationSec;
        }
    }

    public interface IAudioPlaybackBackend
    {
        void Preload(AudioCueId cue, string assetKey);
        void Play(AudioPlayCommand command);
        void StopAll();
    }

    /// <summary>
    /// Headless-safe no-op backend for unit tests and audio-less environments.
    /// </summary>
    public sealed class NullAudioPlaybackBackend : IAudioPlaybackBackend
    {
        public int PreloadedCount { get; private set; }
        public int PlayedCount { get; private set; }
        public AudioPlayCommand LastCommand { get; private set; }

        public void Preload(AudioCueId cue, string assetKey) => PreloadedCount++;

        public void Play(AudioPlayCommand command)
        {
            PlayedCount++;
            LastCommand = command;
        }

        public void StopAll() { }
    }

    /// <summary>
    /// Pure-C# velocity-scaled impact SFX mixer with separate Master/SFX/Ambience buses,
    /// R2 cache preload hook, and strict voice-count limiting so massive explosions never
    /// clip speakers. Zero UnityEngine dependencies; safe under headless test runners.
    /// </summary>
    public sealed class AudioImpactController
    {
        public const int DefaultMaxVoices = 12;

        private sealed class ActiveVoice
        {
            public int Priority;
            public double EndsAtSec;
        }

        private readonly IAudioPlaybackBackend _backend;
        private readonly List<ActiveVoice> _activeVoices = new List<ActiveVoice>(DefaultMaxVoices);
        private readonly Dictionary<AudioCueId, string> _preloadedKeys = new Dictionary<AudioCueId, string>();
        private double _clockSec;

        public int MaxConcurrentVoices { get; }
        public int MasterVolumePct { get; private set; } = 85;
        public int SfxVolumePct { get; private set; } = 90;
        public int AmbienceVolumePct { get; private set; } = 55;
        public bool IsMuted { get; private set; }
        public int ActiveVoiceCount => _activeVoices.Count;
        public int DroppedByLimiterCount { get; private set; }
        public int TotalPlayedCount { get; private set; }
        public int PreloadedCueCount => _preloadedKeys.Count;

        public AudioImpactController(IAudioPlaybackBackend backend = null, int maxConcurrentVoices = DefaultMaxVoices)
        {
            _backend = backend ?? new NullAudioPlaybackBackend();
            MaxConcurrentVoices = maxConcurrentVoices < 1 ? 1 : maxConcurrentVoices;
        }

        public void SetVolumePct(AudioBus bus, int pct)
        {
            int clamped = pct < 0 ? 0 : (pct > 100 ? 100 : pct);
            switch (bus)
            {
                case AudioBus.Master: MasterVolumePct = clamped; break;
                case AudioBus.Sfx: SfxVolumePct = clamped; break;
                case AudioBus.Ambience: AmbienceVolumePct = clamped; break;
            }
        }

        public void SetMuted(bool muted) => IsMuted = muted;

        public void PreloadCue(AudioCueId cue, string assetKey)
        {
            if (string.IsNullOrWhiteSpace(assetKey)) return;
            _preloadedKeys[cue] = assetKey;
            try
            {
                _backend.Preload(cue, assetKey);
            }
            catch (Exception)
            {
                // Ignore preload backend errors cleanly in headless/offline environments.
            }
        }

        public void AdvanceTime(float dtSeconds)
        {
            if (dtSeconds <= 0f) return;
            _clockSec += dtSeconds;
            PruneExpiredVoices();
        }

        public float ComputeEffectiveGain(AudioBus bus, float baseGain)
        {
            if (IsMuted) return 0f;
            float master = MasterVolumePct / 100f;
            float busLevel = bus == AudioBus.Ambience
                ? (AmbienceVolumePct / 100f)
                : (bus == AudioBus.Sfx ? (SfxVolumePct / 100f) : 1f);
            float g = baseGain * master * busLevel;
            return g < 0f ? 0f : (g > 1f ? 1f : g);
        }

        public bool TriggerImpact(AudioCueId cue, float impulseSpeedMps, int priority = 1, AudioBus bus = AudioBus.Sfx)
        {
            PruneExpiredVoices();

            float norm = impulseSpeedMps <= 0f ? 0f : (impulseSpeedMps >= 24f ? 1f : impulseSpeedMps / 24f);
            float rawGain = 0.22f + (norm * 0.78f);
            float effectiveGain = ComputeEffectiveGain(bus, rawGain);
            if (effectiveGain <= 0.001f)
            {
                return false;
            }

            float pitch = 0.78f + (norm * 0.58f);
            float duration = EstimateDuration(cue);

            if (_activeVoices.Count >= MaxConcurrentVoices)
            {
                int evictIdx = FindLowestPriorityVoiceIndex();
                if (evictIdx >= 0 && _activeVoices[evictIdx].Priority <= priority)
                {
                    _activeVoices.RemoveAt(evictIdx);
                }
                else
                {
                    DroppedByLimiterCount++;
                    return false;
                }
            }

            _activeVoices.Add(new ActiveVoice
            {
                Priority = priority,
                EndsAtSec = _clockSec + duration,
            });

            var cmd = new AudioPlayCommand(cue, bus, effectiveGain, pitch, priority, duration);
            try
            {
                _backend.Play(cmd);
            }
            catch (Exception)
            {
                // Headless or suspended WebGL audio contexts never crash gameplay.
            }

            TotalPlayedCount++;
            return true;
        }

        public void TriggerMaterialShatter(string materialId, float impactSpeedMps)
        {
            AudioCueId cue = AudioCueId.ShatterCeramic;
            if (materialId == "glass") cue = AudioCueId.ShatterGlass;
            else if (materialId == "electronics") cue = AudioCueId.ShatterElectronics;
            TriggerImpact(cue, impactSpeedMps, priority: 3);
        }

        public void StopAll()
        {
            _activeVoices.Clear();
            try
            {
                _backend.StopAll();
            }
            catch (Exception)
            {
            }
        }

        private void PruneExpiredVoices()
        {
            for (int i = _activeVoices.Count - 1; i >= 0; i--)
            {
                if (_activeVoices[i].EndsAtSec <= _clockSec)
                {
                    _activeVoices.RemoveAt(i);
                }
            }
        }

        private int FindLowestPriorityVoiceIndex()
        {
            int bestIdx = -1;
            int lowestPrio = int.MaxValue;
            double earliestEnd = double.MaxValue;
            for (int i = 0; i < _activeVoices.Count; i++)
            {
                var v = _activeVoices[i];
                if (v.Priority < lowestPrio || (v.Priority == lowestPrio && v.EndsAtSec < earliestEnd))
                {
                    lowestPrio = v.Priority;
                    earliestEnd = v.EndsAtSec;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        private static float EstimateDuration(AudioCueId cue)
        {
            switch (cue)
            {
                case AudioCueId.Explosion: return 0.65f;
                case AudioCueId.WindowShatter: return 0.50f;
                case AudioCueId.LevelUp: return 0.55f;
                case AudioCueId.ShatterGlass:
                case AudioCueId.ShatterElectronics: return 0.35f;
                case AudioCueId.TargetBullseye: return 0.38f;
                default: return 0.22f;
            }
        }
    }
}
