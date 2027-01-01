using BallKick.SimCore.Math;

namespace BallKick.SimCore.Feedback
{
    public enum HapticStrength
    {
        Light = 0,
        Medium = 1,
        Heavy = 2,
    }

    public interface IHapticsBackend
    {
        bool IsSupported { get; }
        void Pulse(HapticStrength strength);
    }

    public sealed class NullHapticsBackend : IHapticsBackend
    {
        public bool IsSupported => false;
        public int IgnoredCount { get; private set; }
        public void Pulse(HapticStrength strength) => IgnoredCount++;
    }

    public readonly struct FloatingDamageTag
    {
        public bool Active { get; }
        public string Label { get; }
        public SimVec3 WorldPosition { get; }
        public float AgeSec { get; }
        public float MaxLifeSec { get; }
        public bool IsHighlight { get; }

        public float NormalizedLife => MaxLifeSec <= 0f ? 1f : (AgeSec / MaxLifeSec);

        public FloatingDamageTag(bool active, string label, SimVec3 worldPosition, float ageSec, float maxLifeSec, bool isHighlight)
        {
            Active = active;
            Label = label ?? string.Empty;
            WorldPosition = worldPosition;
            AgeSec = ageSec;
            MaxLifeSec = maxLifeSec;
            IsHighlight = isHighlight;
        }
    }

    /// <summary>
    /// Pooled floating +$ damage tags, screen flash intensity, and platform-guarded haptics.
    /// Strictly respects ReduceMotion and skips haptics gracefully on desktop/unsupported devices.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class JuiceFeedbackController
    {
        public const int MaxFloatingTags = 16;

        private readonly IHapticsBackend _haptics;
        private readonly FloatingDamageTag[] _tags = new FloatingDamageTag[MaxFloatingTags];
        private int _writeCursor;

        public bool HapticsEnabled { get; set; } = true;
        public bool ReduceMotion { get; set; }
        public float FlashAlpha { get; private set; }
        public int HapticPulsesSent { get; private set; }
        public int ActiveTagCount { get; private set; }

        public JuiceFeedbackController(IHapticsBackend haptics = null)
        {
            _haptics = haptics ?? new NullHapticsBackend();
        }

        public FloatingDamageTag GetTag(int index) => _tags[index];

        public void TriggerDamageFeedback(SimVec3 worldPos, int damageUsd, bool isHighlight = false, HapticStrength strength = HapticStrength.Medium)
        {
            string label = damageUsd > 0 ? $"+${damageUsd:N0}" : "BONK!";
            float maxLife = ReduceMotion ? 0.85f : 1.15f;
            // Offset upward slightly so tags never block ball trajectory sightlines.
            var pos = new SimVec3(worldPos.X, worldPos.Y + 0.55f, worldPos.Z);
            _tags[_writeCursor] = new FloatingDamageTag(true, label, pos, 0f, maxLife, isHighlight);
            _writeCursor = (_writeCursor + 1) % MaxFloatingTags;
            RecountActive();

            if (!ReduceMotion && isHighlight)
            {
                FlashAlpha = 0.28f;
            }

            TryPulseHaptic(strength);
        }

        public void TriggerCustomTag(SimVec3 worldPos, string label, bool isHighlight = false)
        {
            if (string.IsNullOrWhiteSpace(label)) return;
            float maxLife = ReduceMotion ? 0.85f : 1.10f;
            var pos = new SimVec3(worldPos.X, worldPos.Y + 0.65f, worldPos.Z);
            _tags[_writeCursor] = new FloatingDamageTag(true, label, pos, 0f, maxLife, isHighlight);
            _writeCursor = (_writeCursor + 1) % MaxFloatingTags;
            RecountActive();
        }

        public void TryPulseHaptic(HapticStrength strength)
        {
            if (!HapticsEnabled || ReduceMotion || !_haptics.IsSupported)
            {
                return;
            }
            _haptics.Pulse(strength);
            HapticPulsesSent++;
        }

        public void Step(float dtSeconds)
        {
            if (dtSeconds <= 0f) return;

            if (FlashAlpha > 0f)
            {
                FlashAlpha = System.Math.Max(0f, FlashAlpha - (dtSeconds * 1.4f));
            }

            int active = 0;
            float riseSpeed = ReduceMotion ? 0.25f : 1.15f;
            for (int i = 0; i < _tags.Length; i++)
            {
                var t = _tags[i];
                if (!t.Active) continue;
                float nextAge = t.AgeSec + dtSeconds;
                if (nextAge >= t.MaxLifeSec)
                {
                    _tags[i] = default;
                }
                else
                {
                    var nextPos = new SimVec3(t.WorldPosition.X, t.WorldPosition.Y + (riseSpeed * dtSeconds), t.WorldPosition.Z);
                    _tags[i] = new FloatingDamageTag(true, t.Label, nextPos, nextAge, t.MaxLifeSec, t.IsHighlight);
                    active++;
                }
            }
            ActiveTagCount = active;
        }

        public void Clear()
        {
            for (int i = 0; i < _tags.Length; i++) _tags[i] = default;
            _writeCursor = 0;
            ActiveTagCount = 0;
            FlashAlpha = 0f;
        }

        private void RecountActive()
        {
            int active = 0;
            for (int i = 0; i < _tags.Length; i++)
            {
                if (_tags[i].Active) active++;
            }
            ActiveTagCount = active;
        }
    }
}
