using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Broadcast
{
    public enum DirectorCameraTrackMode : byte
    {
        WideEstablish = 0,
        FollowBall = 1,
        TightImpact = 2,
        SlowMoClimax = 3,
        OutroRecapCard = 4
    }

    public readonly struct DirectorCameraCut
    {
        public readonly int OutputStartMs;
        public readonly int OutputEndMs;
        public readonly int SourceStartMs;
        public readonly int SourceEndMs;
        public readonly int DramaIndex;
        public readonly int PlaybackRatePct;
        public readonly DirectorCameraTrackMode Mode;

        public DirectorCameraCut(
            int outputStartMs,
            int outputEndMs,
            int sourceStartMs,
            int sourceEndMs,
            int dramaIndex,
            int playbackRatePct,
            DirectorCameraTrackMode mode)
        {
            OutputStartMs = outputStartMs;
            OutputEndMs = outputEndMs;
            SourceStartMs = sourceStartMs;
            SourceEndMs = sourceEndMs;
            DramaIndex = dramaIndex;
            PlaybackRatePct = playbackRatePct;
            Mode = mode;
        }
    }

    public sealed class DirectorTimeline
    {
        public string MatchId { get; }
        public int TargetDurationMs { get; }
        public int AspectWidth { get; }
        public int AspectHeight { get; }
        public string WatermarkUrl { get; }
        public IReadOnlyList<DirectorCameraCut> Cuts { get; }
        public int PeakDramaIndex { get; }

        public DirectorTimeline(
            string matchId,
            int targetDurationMs,
            int aspectWidth,
            int aspectHeight,
            string watermarkUrl,
            IReadOnlyList<DirectorCameraCut> cuts,
            int peakDramaIndex)
        {
            MatchId = matchId;
            TargetDurationMs = targetDurationMs;
            AspectWidth = aspectWidth;
            AspectHeight = aspectHeight;
            WatermarkUrl = watermarkUrl;
            Cuts = cuts;
            PeakDramaIndex = peakDramaIndex;
        }
    }

    /// <summary>
    /// Scores Ball-Kick events into Drama Index values [0, 100] and generates a normalized
    /// 9:16 vertical DirectorTimeline (55s–65s, 4.0s anti-whip cut cooldown, slow-mo on top-3 peaks,
    /// and recap outro watermark pointing at hub.sunshade.icu/recap/{match_id}).
    /// </summary>
    public sealed class BallKickDramaDirector
    {
        public const int MinReelDurationMs = 55_000;
        public const int MaxReelDurationMs = 65_000;
        public const int DefaultTargetDurationMs = 60_000;
        public const int MinCameraCutCooldownMs = 4_000;
        public const int SlowMoRatePct = 40;
        public const int NormalRatePct = 100;
        public const int TopPeakSlowMoCount = 3;

        public int ScoreSample(KickTelemetrySample sample)
        {
            int score = 10;
            switch (sample.EventType)
            {
                case TelemetrySampleEventType.Kick:
                    score += 20;
                    break;
                case TelemetrySampleEventType.Bounce:
                    score += 12 + sample.BounceIndex * 4;
                    break;
                case TelemetrySampleEventType.PropBreak:
                    score += 28;
                    break;
                case TelemetrySampleEventType.HazardBonk:
                    score += 38;
                    break;
                case TelemetrySampleEventType.Explosion:
                    score += 48;
                    break;
                case TelemetrySampleEventType.AirCombo:
                    score += 55;
                    break;
                case TelemetrySampleEventType.AuthorityKnee:
                    score += 60;
                    break;
            }

            if (sample.DamageDeltaUsdCents >= 50_000) score += 20;
            else if (sample.DamageDeltaUsdCents >= 10_000) score += 10;
            else if (sample.DamageDeltaUsdCents >= 1_000) score += 5;

            if (sample.BounceIndex >= 5) score += 12;
            else if (sample.BounceIndex >= 2) score += 6;

            return score > 100 ? 100 : score;
        }

        public DirectorTimeline BuildTimeline(
            string matchId,
            IReadOnlyList<KickTelemetrySample> samples,
            int requestedDurationMs = DefaultTargetDurationMs,
            string hubRecapHost = "hub.sunshade.icu")
        {
            if (string.IsNullOrWhiteSpace(matchId))
            {
                throw new ArgumentException("MatchId is required.", nameof(matchId));
            }
            if (samples == null) throw new ArgumentNullException(nameof(samples));

            int targetDurationMs = ClampDuration(requestedDurationMs);
            string watermark = $"https://{hubRecapHost}/recap/{Uri.EscapeDataString(matchId)}";

            if (samples.Count == 0)
            {
                return new DirectorTimeline(
                    matchId,
                    targetDurationMs,
                    1080,
                    1920,
                    watermark,
                    new[]
                    {
                        new DirectorCameraCut(0, targetDurationMs, 0, 0, 0, NormalRatePct, DirectorCameraTrackMode.OutroRecapCard)
                    },
                    0);
            }

            // Divide reel into uniform beats >= 4,000 ms to enforce anti-whip cooldown strictly.
            int maxCuts = targetDurationMs / MinCameraCutCooldownMs;
            int cutCount = System.Math.Max(1, System.Math.Min(maxCuts, 12));
            int cutDurationMs = targetDurationMs / cutCount;

            int minTime = samples[0].TimeMs;
            int maxTime = samples[samples.Count - 1].TimeMs;
            int totalSourceSpan = System.Math.Max(1, maxTime - minTime);

            var peakScores = new int[cutCount];
            var peakSourceMs = new int[cutCount];
            var peakModes = new DirectorCameraTrackMode[cutCount];
            int overallPeak = 0;

            for (int c = 0; c < cutCount; c++)
            {
                int bucketStart = minTime + (int)((long)totalSourceSpan * c / cutCount);
                int bucketEnd = (c == cutCount - 1)
                    ? maxTime + 1
                    : minTime + (int)((long)totalSourceSpan * (c + 1) / cutCount);

                int bestScore = 0;
                int bestTime = bucketStart;
                TelemetrySampleEventType bestType = TelemetrySampleEventType.None;

                for (int i = 0; i < samples.Count; i++)
                {
                    KickTelemetrySample s = samples[i];
                    if (s.TimeMs < bucketStart || s.TimeMs >= bucketEnd) continue;
                    int d = ScoreSample(s);
                    if (d > bestScore)
                    {
                        bestScore = d;
                        bestTime = s.TimeMs;
                        bestType = s.EventType;
                    }
                }

                peakScores[c] = bestScore;
                peakSourceMs[c] = bestTime;
                if (bestScore > overallPeak) overallPeak = bestScore;

                peakModes[c] = c == 0
                    ? DirectorCameraTrackMode.WideEstablish
                    : c == cutCount - 1
                        ? DirectorCameraTrackMode.OutroRecapCard
                        : (bestType == TelemetrySampleEventType.Explosion
                            || bestType == TelemetrySampleEventType.PropBreak
                            || bestType == TelemetrySampleEventType.AuthorityKnee)
                            ? DirectorCameraTrackMode.TightImpact
                            : DirectorCameraTrackMode.FollowBall;
            }

            // Pick top-3 peak cuts (excluding outro card) for slow-mo highlight treatment.
            var slowMoSet = new HashSet<int>();
            var ranked = new List<int>();
            for (int c = 0; c < cutCount - 1; c++) ranked.Add(c);
            ranked.Sort((a, b) => peakScores[b].CompareTo(peakScores[a]));
            for (int i = 0; i < ranked.Count && i < TopPeakSlowMoCount; i++)
            {
                if (peakScores[ranked[i]] > 0)
                {
                    slowMoSet.Add(ranked[i]);
                }
            }

            int availableSourceSpan = maxTime - minTime;
            var cuts = new List<DirectorCameraCut>(cutCount);
            int cursor = 0;
            for (int c = 0; c < cutCount; c++)
            {
                int end = (c == cutCount - 1) ? targetDurationMs : cursor + cutDurationMs;
                bool isOutro = c == cutCount - 1;
                bool isSlowMo = !isOutro && slowMoSet.Contains(c);
                int outputSpan = end - cursor;
                int desiredSrcSpan = isOutro ? 0 : (isSlowMo ? outputSpan * SlowMoRatePct / 100 : outputSpan);
                int clampedSrcSpan = System.Math.Min(desiredSrcSpan, availableSourceSpan);

                int srcStart;
                int srcEnd;
                if (isOutro)
                {
                    srcStart = maxTime;
                    srcEnd = maxTime;
                }
                else
                {
                    srcStart = peakSourceMs[c] - (clampedSrcSpan / 2);
                    if (srcStart < minTime) srcStart = minTime;
                    if (srcStart + clampedSrcSpan > maxTime) srcStart = maxTime - clampedSrcSpan;
                    srcEnd = srcStart + clampedSrcSpan;
                }

                DirectorCameraTrackMode mode = isSlowMo && c != 0
                    ? DirectorCameraTrackMode.SlowMoClimax
                    : peakModes[c];

                cuts.Add(new DirectorCameraCut(
                    cursor,
                    end,
                    srcStart,
                    srcEnd,
                    peakScores[c],
                    isSlowMo ? SlowMoRatePct : NormalRatePct,
                    mode));

                cursor = end;
            }

            return new DirectorTimeline(
                matchId,
                targetDurationMs,
                1080,
                1920,
                watermark,
                cuts,
                overallPeak);
        }

        private static int ClampDuration(int ms)
        {
            if (ms < MinReelDurationMs) return MinReelDurationMs;
            if (ms > MaxReelDurationMs) return MaxReelDurationMs;
            return ms;
        }
    }
}
