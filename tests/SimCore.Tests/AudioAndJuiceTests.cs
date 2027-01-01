using BallKick.SimCore.Audio;
using BallKick.SimCore.Feedback;
using BallKick.SimCore.Math;
using Xunit;

namespace BallKick.SimCore.Tests
{
    public sealed class AudioAndJuiceTests
    {
        [Fact]
        public void AudioImpactController_ScalesPitchGainEnforcesLimiterAndRunsHeadless()
        {
            var backend = new NullAudioPlaybackBackend();
            var audio = new AudioImpactController(backend, maxConcurrentVoices: 4);

            // Soft vs hard impulse scales pitch and gain monotonically.
            Assert.True(audio.TriggerImpact(AudioCueId.BounceSoft, impulseSpeedMps: 2f, priority: 1));
            var soft = backend.LastCommand;
            Assert.True(audio.TriggerImpact(AudioCueId.BounceHard, impulseSpeedMps: 20f, priority: 1));
            var hard = backend.LastCommand;
            Assert.True(hard.Gain > soft.Gain);
            Assert.True(hard.Pitch > soft.Pitch);

            // Separate buses & mute toggle.
            audio.SetVolumePct(AudioBus.Master, 50);
            audio.SetVolumePct(AudioBus.Sfx, 50);
            float expected = 0.25f;
            Assert.Equal(expected, audio.ComputeEffectiveGain(AudioBus.Sfx, 1.0f), 3);

            audio.SetMuted(true);
            Assert.False(audio.TriggerImpact(AudioCueId.Explosion, 24f, priority: 5));
            audio.SetMuted(false);

            // Voice-count limiter caps active voices during explosion spam.
            audio.TriggerImpact(AudioCueId.Explosion, 24f, priority: 5);
            audio.TriggerImpact(AudioCueId.Explosion, 24f, priority: 5);
            audio.TriggerImpact(AudioCueId.Explosion, 24f, priority: 5);
            audio.TriggerImpact(AudioCueId.Explosion, 24f, priority: 5);
            Assert.Equal(4, audio.ActiveVoiceCount);
            Assert.False(audio.TriggerImpact(AudioCueId.BounceSoft, 4f, priority: 1)); // lower priority dropped
            Assert.True(audio.DroppedByLimiterCount >= 1);

            // Advancing clock frees voices cleanly.
            audio.AdvanceTime(1.0f);
            Assert.Equal(0, audio.ActiveVoiceCount);

            // R2 preload hook runs headless without throwing.
            audio.PreloadCue(AudioCueId.Explosion, "sfx/explosion_01");
            Assert.Equal(1, audio.PreloadedCueCount);
        }

        [Fact]
        public void JuiceFeedbackController_PoolsTagsSkipsUnsupportedHapticsAndHonorsReduceMotion()
        {
            var haptics = new NullHapticsBackend();
            var juice = new JuiceFeedbackController(haptics);

            for (int i = 0; i < JuiceFeedbackController.MaxFloatingTags + 6; i++)
            {
                juice.TriggerDamageFeedback(new SimVec3(0f, 1f, 3f), 100 + i, isHighlight: true, HapticStrength.Heavy);
            }
            Assert.Equal(JuiceFeedbackController.MaxFloatingTags, juice.ActiveTagCount);
            Assert.Equal(0, juice.HapticPulsesSent); // skipped gracefully on unsupported backend
            Assert.True(juice.FlashAlpha > 0f);

            // ReduceMotion suppresses flashes.
            juice.Clear();
            juice.ReduceMotion = true;
            juice.TriggerDamageFeedback(new SimVec3(0f, 1f, 3f), 500, isHighlight: true);
            Assert.Equal(0f, juice.FlashAlpha);

            // Stepping expires tags cleanly.
            juice.Step(2.0f);
            Assert.Equal(0, juice.ActiveTagCount);
        }
    }
}
