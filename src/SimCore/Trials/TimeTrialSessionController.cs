using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Trials
{
    public enum TrialMode
    {
        ClearAllTargets,
        MaxDamageIn60s,
    }

    public enum TrialPhase
    {
        Ready,
        Active,
        Cleared,
        Failed,
        Summary,
    }

    public enum ParMedal
    {
        None,
        Bronze,
        Silver,
        Gold,
    }

    public sealed class TrialParConfig
    {
        public float GoldTimeSeconds { get; }
        public float SilverTimeSeconds { get; }
        public float BronzeTimeSeconds { get; }
        public int GoldDamageUsd { get; }
        public int SilverDamageUsd { get; }
        public int BronzeDamageUsd { get; }

        public TrialParConfig(
            float goldTimeSeconds = 18f,
            float silverTimeSeconds = 28f,
            float bronzeTimeSeconds = 42f,
            int goldDamageUsd = 2000,
            int silverDamageUsd = 1300,
            int bronzeDamageUsd = 700)
        {
            GoldTimeSeconds = goldTimeSeconds;
            SilverTimeSeconds = silverTimeSeconds;
            BronzeTimeSeconds = bronzeTimeSeconds;
            GoldDamageUsd = goldDamageUsd;
            SilverDamageUsd = silverDamageUsd;
            BronzeDamageUsd = bronzeDamageUsd;
        }
    }

    /// <summary>
    /// Manages Clear-All-Targets and Max-Damage-In-60s Time Trial lifecycles,
    /// Gold/Silver/Bronze par medals, PB split deltas, and instant resets.
    /// </summary>
    public sealed class TimeTrialSessionController
    {
        public string RoomId { get; private set; }
        public TrialMode Mode { get; private set; }
        public TrialPhase Phase { get; private set; } = TrialPhase.Ready;
        public TrialParConfig Par { get; private set; }
        public ParMedal Medal { get; private set; } = ParMedal.None;
        public float? PersonalBestSplitDeltaSeconds { get; private set; }

        private readonly Dictionary<string, float> _personalBestTimes = new Dictionary<string, float>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _personalBestDamage = new Dictionary<string, int>(StringComparer.Ordinal);

        public TimeTrialSessionController(string roomId, TrialMode mode = TrialMode.ClearAllTargets, TrialParConfig? par = null)
        {
            RoomId = roomId;
            Mode = mode;
            Par = par ?? new TrialParConfig();
        }

        public void Configure(string roomId, TrialMode mode, TrialParConfig par)
        {
            RoomId = roomId;
            Mode = mode;
            Par = par;
            Reset();
        }

        public void StartRun()
        {
            if (Phase == TrialPhase.Ready)
            {
                Phase = TrialPhase.Active;
            }
        }

        public void CompleteCleared(float elapsedSeconds, int totalDamageUsd)
        {
            if (Phase != TrialPhase.Active) return;

            Phase = TrialPhase.Cleared;
            string key = $"{RoomId}::{Mode}";

            if (Mode == TrialMode.ClearAllTargets)
            {
                Medal = elapsedSeconds <= Par.GoldTimeSeconds ? ParMedal.Gold
                    : elapsedSeconds <= Par.SilverTimeSeconds ? ParMedal.Silver
                    : elapsedSeconds <= Par.BronzeTimeSeconds ? ParMedal.Bronze
                    : ParMedal.None;

                if (_personalBestTimes.TryGetValue(key, out float prevBest))
                {
                    PersonalBestSplitDeltaSeconds = elapsedSeconds - prevBest;
                    if (elapsedSeconds < prevBest) _personalBestTimes[key] = elapsedSeconds;
                }
                else
                {
                    PersonalBestSplitDeltaSeconds = 0f;
                    _personalBestTimes[key] = elapsedSeconds;
                }
            }
            else
            {
                Medal = totalDamageUsd >= Par.GoldDamageUsd ? ParMedal.Gold
                    : totalDamageUsd >= Par.SilverDamageUsd ? ParMedal.Silver
                    : totalDamageUsd >= Par.BronzeDamageUsd ? ParMedal.Bronze
                    : ParMedal.None;

                if (_personalBestDamage.TryGetValue(key, out int prevDmg))
                {
                    if (totalDamageUsd > prevDmg) _personalBestDamage[key] = totalDamageUsd;
                }
                else
                {
                    _personalBestDamage[key] = totalDamageUsd;
                }
                PersonalBestSplitDeltaSeconds = 0f;
            }
        }

        public void CompleteFailed(int totalDamageUsd)
        {
            if (Phase != TrialPhase.Active) return;

            if (Mode == TrialMode.MaxDamageIn60s)
            {
                CompleteCleared(60f, totalDamageUsd);
                return;
            }

            Phase = TrialPhase.Failed;
            Medal = ParMedal.None;
            PersonalBestSplitDeltaSeconds = null;
        }

        public void OpenSummary()
        {
            if (Phase == TrialPhase.Cleared || Phase == TrialPhase.Failed)
            {
                Phase = TrialPhase.Summary;
            }
        }

        public float? GetPersonalBestTime(string roomId, TrialMode mode)
        {
            return _personalBestTimes.TryGetValue($"{roomId}::{mode}", out float best) ? best : null;
        }

        public int? GetPersonalBestDamage(string roomId, TrialMode mode)
        {
            return _personalBestDamage.TryGetValue($"{roomId}::{mode}", out int best) ? best : null;
        }

        public void Reset()
        {
            Phase = TrialPhase.Ready;
            Medal = ParMedal.None;
            PersonalBestSplitDeltaSeconds = null;
        }
    }
}
