using System;

namespace BallKick.SimCore.Traversal
{
    public enum TraversalMode : byte
    {
        OnFoot = 0,
        WheelieGlide = 1,
        PuffMounted = 2
    }

    public readonly struct TraversalConfig
    {
        public int WheelieCruiseSpeedPct { get; }
        public bool WheelieAllowIndoors { get; }
        public bool WheelieAllowInActivePlayZone { get; }

        public int PuffCruiseSpeedPct { get; }
        public int PuffMountTriggerHoldMs { get; }
        public int PuffTransitionMs { get; }
        public bool PuffAllowIndoors { get; }
        public bool PuffAllowInActivePlayZone { get; }
        public bool PuffAllowMountsDuringChase { get; }
        public int ChaseMountSpeedPct { get; }
        public bool AutoDismountOnKickPress { get; }

        public int CmPerStepConsumedInt { get; }
        public bool DrainOnlyInsideActivePlayZone { get; }

        public static TraversalConfig Default => new TraversalConfig(wheelieCruiseSpeedPct: 135);

        public TraversalConfig(
            int wheelieCruiseSpeedPct = 135,
            bool wheelieAllowIndoors = false,
            bool wheelieAllowInActivePlayZone = true,
            int puffCruiseSpeedPct = 160,
            int puffMountTriggerHoldMs = 350,
            int puffTransitionMs = 220,
            bool puffAllowIndoors = false,
            bool puffAllowInActivePlayZone = false,
            bool puffAllowMountsDuringChase = false,
            int chaseMountSpeedPct = 100,
            bool autoDismountOnKickPress = true,
            int cmPerStepConsumedInt = 75,
            bool drainOnlyInsideActivePlayZone = true)
        {
            WheelieCruiseSpeedPct = wheelieCruiseSpeedPct < 10 ? 10 : wheelieCruiseSpeedPct;
            WheelieAllowIndoors = wheelieAllowIndoors;
            WheelieAllowInActivePlayZone = wheelieAllowInActivePlayZone;
            PuffCruiseSpeedPct = puffCruiseSpeedPct < 10 ? 10 : puffCruiseSpeedPct;
            PuffMountTriggerHoldMs = puffMountTriggerHoldMs < 0 ? 0 : puffMountTriggerHoldMs;
            PuffTransitionMs = puffTransitionMs < 0 ? 0 : puffTransitionMs;
            PuffAllowIndoors = puffAllowIndoors;
            PuffAllowInActivePlayZone = puffAllowInActivePlayZone;
            PuffAllowMountsDuringChase = puffAllowMountsDuringChase;
            ChaseMountSpeedPct = chaseMountSpeedPct < 10 ? 10 : chaseMountSpeedPct;
            AutoDismountOnKickPress = autoDismountOnKickPress;
            CmPerStepConsumedInt = cmPerStepConsumedInt < 1 ? 1 : cmPerStepConsumedInt;
            DrainOnlyInsideActivePlayZone = drainOnlyInsideActivePlayZone;
        }
    }

    public readonly struct MountDescriptor
    {
        public string MountItemId { get; }
        public bool MovementParityLocked { get; }
        public int RequestedSpeedPctOverride { get; }

        public MountDescriptor(string mountItemId, bool movementParityLocked, int requestedSpeedPctOverride = 0)
        {
            MountItemId = mountItemId ?? string.Empty;
            MovementParityLocked = movementParityLocked;
            RequestedSpeedPctOverride = requestedSpeedPctOverride;
        }
    }

    public readonly struct TraversalStepResult
    {
        public int StepsConsumedInt { get; }
        public int RemainderCmInt { get; }
        public int EffectiveSpeedPct { get; }
        public TraversalMode Mode { get; }
        public bool EmittedPuffDismounted { get; }
        public bool EmittedIndoorSqueakStop { get; }

        public TraversalStepResult(
            int stepsConsumedInt,
            int remainderCmInt,
            int effectiveSpeedPct,
            TraversalMode mode,
            bool emittedPuffDismounted,
            bool emittedIndoorSqueakStop)
        {
            StepsConsumedInt = stepsConsumedInt;
            RemainderCmInt = remainderCmInt;
            EffectiveSpeedPct = effectiveSpeedPct;
            Mode = mode;
            EmittedPuffDismounted = emittedPuffDismounted;
            EmittedIndoorSqueakStop = emittedIndoorSqueakStop;
        }
    }

    /// <summary>
    /// Pure-C# traversal controller governing OnFoot, WheelieGlide, and PuffMounted states.
    /// Charges 0 steps on wheelies/mounts/indoor/hub/trials/calm mode, carries exact integer
    /// centimeter remainders when walking in active play zones, enforces indoor & chase blocks,
    /// auto-dismounts on kick press, and enforces movement parity on locked mounts.
    /// </summary>
    public sealed class TraversalModeController
    {
        public TraversalConfig Config { get; set; }
        public TraversalMode Mode { get; private set; } = TraversalMode.OnFoot;
        public MountDescriptor ActiveMount { get; private set; } = new MountDescriptor("kick_scooter", true);
        public int RemainderCmInt { get; private set; }
        public long TotalStepsConsumedInt { get; private set; }

        public TraversalModeController(TraversalConfig? config = null)
        {
            Config = config ?? TraversalConfig.Default;
        }

        public bool TryToggleWheelie(bool isIndoors, bool inActivePlayZone)
        {
            if (Mode == TraversalMode.WheelieGlide)
            {
                Mode = TraversalMode.OnFoot;
                return true;
            }
            if (isIndoors && !Config.WheelieAllowIndoors) return false;
            if (inActivePlayZone && !Config.WheelieAllowInActivePlayZone) return false;
            Mode = TraversalMode.WheelieGlide;
            return true;
        }

        public bool TrySummonMount(
            MountDescriptor mount,
            int holdDurationMs,
            bool isIndoors,
            bool inActivePlayZone,
            bool isChaseActive)
        {
            if (holdDurationMs < Config.PuffMountTriggerHoldMs) return false;
            if (isIndoors && !Config.PuffAllowIndoors) return false;
            if (inActivePlayZone && !Config.PuffAllowInActivePlayZone) return false;
            if (isChaseActive && !Config.PuffAllowMountsDuringChase) return false;

            ActiveMount = mount;
            Mode = TraversalMode.PuffMounted;
            return true;
        }

        public bool DismissMount()
        {
            if (Mode != TraversalMode.PuffMounted) return false;
            Mode = TraversalMode.OnFoot;
            return true;
        }

        /// <summary>
        /// Pressing kick down immediately emits PuffDismounted and exits mount mode cleanly
        /// with zero extra buttons required.
        /// </summary>
        public bool HandleKickPressed()
        {
            if (Mode == TraversalMode.PuffMounted && Config.AutoDismountOnKickPress)
            {
                Mode = TraversalMode.OnFoot;
                return true;
            }
            return false;
        }

        public int GetEffectiveSpeedPct(bool isChaseActive)
        {
            switch (Mode)
            {
                case TraversalMode.WheelieGlide:
                    return Config.WheelieCruiseSpeedPct;
                case TraversalMode.PuffMounted:
                    // Parity-locked mounts strictly ignore any speed override (zero pay-to-win).
                    int baseSpeed = (!ActiveMount.MovementParityLocked && ActiveMount.RequestedSpeedPctOverride > 0)
                        ? ActiveMount.RequestedSpeedPctOverride
                        : Config.PuffCruiseSpeedPct;
                    return isChaseActive ? System.Math.Min(baseSpeed, Config.ChaseMountSpeedPct) : baseSpeed;
                default:
                    return 100;
            }
        }

        public TraversalStepResult AdvanceDistance(
            int distanceCmInt,
            bool isIndoors,
            bool inActivePlayZone,
            bool isChaseActive,
            bool isFreePlayContext = false)
        {
            bool emittedPuffDismount = false;
            bool emittedSqueakStop = false;

            if (isIndoors)
            {
                if (Mode == TraversalMode.PuffMounted && !Config.PuffAllowIndoors)
                {
                    Mode = TraversalMode.OnFoot;
                    emittedPuffDismount = true;
                }
                else if (Mode == TraversalMode.WheelieGlide && !Config.WheelieAllowIndoors)
                {
                    Mode = TraversalMode.OnFoot;
                    emittedSqueakStop = true;
                }
            }

            if (isChaseActive && Mode == TraversalMode.PuffMounted && !Config.PuffAllowMountsDuringChase)
            {
                Mode = TraversalMode.OnFoot;
                emittedPuffDismount = true;
            }

            if (inActivePlayZone)
            {
                if (Mode == TraversalMode.PuffMounted && !Config.PuffAllowInActivePlayZone)
                {
                    Mode = TraversalMode.OnFoot;
                    emittedPuffDismount = true;
                }
                else if (Mode == TraversalMode.WheelieGlide && !Config.WheelieAllowInActivePlayZone)
                {
                    Mode = TraversalMode.OnFoot;
                    emittedSqueakStop = true;
                }
            }

            int safeDist = distanceCmInt > 0 ? distanceCmInt : 0;
            int consumed = 0;

            bool shouldDrain = Mode == TraversalMode.OnFoot
                && !isFreePlayContext
                && (!Config.DrainOnlyInsideActivePlayZone || inActivePlayZone);

            if (shouldDrain && safeDist > 0)
            {
                int totalCm = RemainderCmInt + safeDist;
                consumed = totalCm / Config.CmPerStepConsumedInt;
                RemainderCmInt = totalCm % Config.CmPerStepConsumedInt;
                TotalStepsConsumedInt += consumed;
            }

            return new TraversalStepResult(
                consumed,
                RemainderCmInt,
                GetEffectiveSpeedPct(isChaseActive),
                Mode,
                emittedPuffDismount,
                emittedSqueakStop);
        }
    }
}
