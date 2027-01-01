using System.Collections.Generic;
using BallKick.SimCore.AI;

namespace BallKick.SimCore.Landscapes
{
    /// <summary>
    /// Rotates fictional Daily Event stages/seeds (den, yard, culdesac, park, plaza)
    /// inside ONE single shared active multiplayer event room (zero minPlayers/maxPlayers splitting).
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class LandscapeWindowController
    {
        public IReadOnlyList<EventStageConfig> Stages { get; }
        public int CurrentStageIndex { get; private set; }
        public int CurrentSeedIndex { get; private set; }
        public string WindowId { get; private set; } = string.Empty;
        public int RemainingSecondsInt { get; private set; }
        public int WarningThresholdSecondsInt { get; }
        public bool IsPaused { get; set; }
        public LandscapeWindowState State { get; private set; } = LandscapeWindowState.Open;
        public int RotationsCount { get; private set; }

        public EventStageConfig CurrentStage => Stages[CurrentStageIndex];
        public int CurrentSeedInt => CurrentStage.SeedPoolIds.Count > 0 ? CurrentStage.SeedPoolIds[CurrentSeedIndex % CurrentStage.SeedPoolIds.Count] : 104729;

        private readonly ShinGuardTracker _shinGuards;
        private int _accumulatedMs;

        public LandscapeWindowController(
            IReadOnlyList<EventStageConfig> stages = null,
            int warningThresholdSecondsInt = 30,
            ShinGuardTracker shinGuards = null)
        {
            Stages = stages != null && stages.Count > 0 ? stages : EventStageConfig.DefaultStages();
            WarningThresholdSecondsInt = warningThresholdSecondsInt < 5 ? 5 : warningThresholdSecondsInt;
            _shinGuards = shinGuards;
            OpenWindow(0, 0);
        }

        public void OpenWindow(int stageIndex, int seedIndex)
        {
            CurrentStageIndex = ((stageIndex % Stages.Count) + Stages.Count) % Stages.Count;
            CurrentSeedIndex = seedIndex < 0 ? 0 : seedIndex;
            RemainingSecondsInt = CurrentStage.OpenWindowSeconds;
            State = LandscapeWindowState.Open;
            _accumulatedMs = 0;
            WindowId = $"{CurrentStage.StageId}_{CurrentSeedInt}_{RotationsCount}";
        }

        public void AdvanceMs(int deltaMs)
        {
            if (IsPaused || deltaMs <= 0 || State == LandscapeWindowState.ClosedFinalizing) return;

            _accumulatedMs += deltaMs;
            while (_accumulatedMs >= 1000)
            {
                _accumulatedMs -= 1000;
                AdjustSeconds(-1);
                if (State == LandscapeWindowState.ClosedFinalizing) break;
            }
        }

        public void AdjustSeconds(int deltaSec)
        {
            RemainingSecondsInt += deltaSec;
            if (RemainingSecondsInt <= 0)
            {
                RemainingSecondsInt = 0;
                State = LandscapeWindowState.ClosedFinalizing;
                RotateToNextStage();
            }
            else if (RemainingSecondsInt <= WarningThresholdSecondsInt)
            {
                State = LandscapeWindowState.ClosingWarning;
            }
            else
            {
                State = LandscapeWindowState.Open;
            }
        }

        public void CloseWindowNow()
        {
            RemainingSecondsInt = 0;
            State = LandscapeWindowState.ClosedFinalizing;
            RotateToNextStage();
        }

        public void RotateSeedOnly()
        {
            string prev = WindowId;
            _shinGuards?.ResetWindow(prev);
            RotationsCount += 1;
            OpenWindow(CurrentStageIndex, CurrentSeedIndex + 1);
        }

        public void RotateToNextStage()
        {
            string prev = WindowId;
            _shinGuards?.ResetWindow(prev);
            RotationsCount += 1;
            OpenWindow(CurrentStageIndex + 1, CurrentSeedIndex + 1);
            State = LandscapeWindowState.Open;
        }
    }
}
