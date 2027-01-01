using System;
using BallKick.SimCore.Steps;

namespace BallKick.SimCore.World
{
    public readonly struct WorldFfaLocomotionResult
    {
        public bool Allowed { get; }
        public float ActualMetersMoved { get; }
        public int StepsConsumed { get; }
        public int StepsRemaining { get; }
        public bool OutOfStepsFallbackActive { get; }
        public string StatusLabel { get; }

        public WorldFfaLocomotionResult(
            bool allowed,
            float actualMetersMoved,
            int stepsConsumed,
            int stepsRemaining,
            bool outOfStepsFallbackActive,
            string statusLabel)
        {
            Allowed = allowed;
            ActualMetersMoved = actualMetersMoved;
            StepsConsumed = stepsConsumed;
            StepsRemaining = stepsRemaining;
            OutOfStepsFallbackActive = outOfStepsFallbackActive;
            StatusLabel = statusLabel ?? string.Empty;
        }
    }

    /// <summary>
    /// Step-gated World FFA locomotion & zero-step fallback rules.
    /// - Configurable whole-number centimeters-per-step scalar.
    /// - Kicking stays free even at 0 steps.
    /// - Zero steps never soft-locks the player: Home Range / Hub return stays free.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class WorldFfaRulesController
    {
        public int CmPerStep { get; private set; }
        public bool CanKickForFree => true;
        public bool CanTeleportHomeRangeForFree => true;
        public float MetersPerStep => CmPerStep / 100f;

        private float _fractionalMetersCarry;

        public WorldFfaRulesController(int cmPerStep = 100)
        {
            SetCmPerStep(cmPerStep);
        }

        public void SetCmPerStep(int cmPerStep)
        {
            CmPerStep = cmPerStep < 25 ? 25 : (cmPerStep > 500 ? 500 : cmPerStep);
        }

        public WorldFfaLocomotionResult TryConsumeWalkDistance(StepBudgetLedger ledger, float requestedMeters)
        {
            if (ledger == null || requestedMeters <= 0f)
            {
                int rem = ledger != null ? ledger.AvailableSteps : 0;
                return new WorldFfaLocomotionResult(true, 0f, 0, rem, rem == 0, FormatStatusLabel(rem));
            }

            float totalMeters = _fractionalMetersCarry + requestedMeters;
            int neededSteps = (int)System.Math.Floor(totalMeters / MetersPerStep);

            if (neededSteps <= 0)
            {
                _fractionalMetersCarry = totalMeters;
                return new WorldFfaLocomotionResult(
                    true,
                    requestedMeters,
                    0,
                    ledger.AvailableSteps,
                    ledger.AvailableSteps == 0,
                    FormatStatusLabel(ledger.AvailableSteps));
            }

            if (ledger.AvailableSteps <= 0)
            {
                return new WorldFfaLocomotionResult(
                    false,
                    0f,
                    0,
                    0,
                    outOfStepsFallbackActive: true,
                    FormatStatusLabel(0));
            }

            if (ledger.TrySpendSteps(neededSteps, out int remaining))
            {
                _fractionalMetersCarry = totalMeters - (neededSteps * MetersPerStep);
                return new WorldFfaLocomotionResult(
                    true,
                    requestedMeters,
                    neededSteps,
                    remaining,
                    remaining == 0,
                    FormatStatusLabel(remaining));
            }

            // Spend whatever partial steps remain cleanly without going negative.
            int partial = ledger.AvailableSteps;
            ledger.TrySpendSteps(partial, out int zeroLeft);
            float moved = System.Math.Max(0f, (partial * MetersPerStep) - _fractionalMetersCarry);
            _fractionalMetersCarry = 0f;
            return new WorldFfaLocomotionResult(
                moved > 0f,
                moved,
                partial,
                zeroLeft,
                outOfStepsFallbackActive: true,
                FormatStatusLabel(zeroLeft));
        }

        public void ResetCarry() => _fractionalMetersCarry = 0f;

        public static string FormatStatusLabel(int stepsRemaining)
        {
            if (stepsRemaining <= 0)
            {
                return "0 steps left — Kicking & Home Range stay free!";
            }
            return $"Steps remaining: {stepsRemaining}";
        }
    }
}
