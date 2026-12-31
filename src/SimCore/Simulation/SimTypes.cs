using BallKick.SimCore.Math;

namespace BallKick.SimCore.Simulation
{
    public enum RunState
    {
        Ready,
        Running,
        Won,
        Lost,
    }

    public enum SimEventType
    {
        KickLaunched,
        KickCancelled,
        WallBounce,
        PropBounced,
        PropShattered,
        EnvironmentDamaged,
        ExplosionDetonated,
        BallRecalled,
        WindowShattered,
        BallOutOfBounds,
        BallReturnedFromOob,
        KickShanked,
        RunStarted,
        RunWon,
        RunLost,
    }

    public readonly struct SimEvent
    {
        public long Tick { get; }
        public SimEventType Type { get; }
        public string? PropId { get; }
        public SimVec3 Position { get; }
        public float ImpactSpeedMps { get; }
        public int ComboMultiplier { get; }
        public int CostDeltaCents { get; }
        public long KickId { get; }

        public SimEvent(
            long tick,
            SimEventType type,
            string? propId,
            SimVec3 position,
            float impactSpeedMps,
            int comboMultiplier,
            int costDeltaCents,
            long kickId = 0)
        {
            Tick = tick;
            Type = type;
            PropId = propId;
            Position = position;
            ImpactSpeedMps = impactSpeedMps;
            ComboMultiplier = comboMultiplier;
            CostDeltaCents = costDeltaCents;
            KickId = kickId;
        }
    }

    public sealed class PropDefinition
    {
        public string PropId { get; }
        public string Name { get; }
        public string MaterialId { get; }
        public SimVec3 Center { get; }
        public SimVec3 HalfExtents { get; }
        public int ReplacementCostCents { get; }
        public bool IsBreakable { get; }
        public float? BreakSpeedMps { get; }

        public PropDefinition(
            string propId,
            string name,
            string materialId,
            SimVec3 center,
            SimVec3 halfExtents,
            int replacementCostCents,
            bool isBreakable,
            float? breakSpeedMps = null)
        {
            PropId = propId;
            Name = name;
            MaterialId = materialId;
            Center = center;
            HalfExtents = halfExtents;
            ReplacementCostCents = replacementCostCents;
            IsBreakable = isBreakable;
            BreakSpeedMps = breakSpeedMps;
        }
    }

    public readonly struct PropSnapshot
    {
        public string PropId { get; }
        public string MaterialId { get; }
        public SimVec3 Center { get; }
        public SimVec3 HalfExtents { get; }
        public bool IsShattered { get; }
        public bool IsBreakable { get; }
        public int ReplacementCostCents { get; }

        public PropSnapshot(
            string propId,
            string materialId,
            SimVec3 center,
            SimVec3 halfExtents,
            bool isShattered,
            bool isBreakable,
            int replacementCostCents)
        {
            PropId = propId;
            MaterialId = materialId;
            Center = center;
            HalfExtents = halfExtents;
            IsShattered = isShattered;
            IsBreakable = isBreakable;
            ReplacementCostCents = replacementCostCents;
        }
    }

    public readonly struct WorldSnapshot
    {
        public long Tick { get; }
        public RunState RunState { get; }
        public Ball.BallState Ball { get; }
        public int TotalCostCents { get; }
        public int ComboMultiplier { get; }
        public int PeakComboMultiplier { get; }
        public int KicksTaken { get; }
        public int ShatteredCount { get; }
        public int BreakableTotalCount { get; }
        public float TimeRemainingSeconds { get; }
        public PropSnapshot[] Props { get; }

        public WorldSnapshot(
            long tick,
            RunState runState,
            Ball.BallState ball,
            int totalCostCents,
            int comboMultiplier,
            int peakComboMultiplier,
            int kicksTaken,
            int shatteredCount,
            int breakableTotalCount,
            float timeRemainingSeconds,
            PropSnapshot[] props)
        {
            Tick = tick;
            RunState = runState;
            Ball = ball;
            TotalCostCents = totalCostCents;
            ComboMultiplier = comboMultiplier;
            PeakComboMultiplier = peakComboMultiplier;
            KicksTaken = kicksTaken;
            ShatteredCount = shatteredCount;
            BreakableTotalCount = breakableTotalCount;
            TimeRemainingSeconds = timeRemainingSeconds;
            Props = props;
        }
    }
}
