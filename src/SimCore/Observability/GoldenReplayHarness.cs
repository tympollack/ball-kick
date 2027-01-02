using System;
using System.Collections.Generic;
using BallKick.SimCore.Commands;
using BallKick.SimCore.Destruction;
using BallKick.SimCore.Levels;
using BallKick.SimCore.Materials;
using BallKick.SimCore.Math;
using BallKick.SimCore.Scoring;
using BallKick.SimCore.Simulation;

namespace BallKick.SimCore.Observability
{
    public sealed class GoldenReplayInput
    {
        public int Tick { get; set; }
        public float AimX { get; set; }
        public float AimY { get; set; }
        public float AimZ { get; set; }
        public float Charge01 { get; set; }
        public float SpinX { get; set; }
        public float SpinY { get; set; }
        public float SpinZ { get; set; }
    }

    public sealed class GoldenReplayResult
    {
        public string RoomId { get; }
        public int TotalDamageUsd { get; }
        public int MaxChain { get; }
        public int PropsBroken { get; }
        public IReadOnlyList<string> PropBreakSequence { get; }

        public GoldenReplayResult(
            string roomId,
            int totalDamageUsd,
            int maxChain,
            int propsBroken,
            IReadOnlyList<string> propBreakSequence)
        {
            RoomId = roomId;
            TotalDamageUsd = totalDamageUsd;
            MaxChain = maxChain;
            PropsBroken = propsBroken;
            PropBreakSequence = propBreakSequence;
        }
    }

    public sealed class ReplayParityComparison
    {
        public bool IsMatch => Differences.Count == 0;
        public IReadOnlyList<string> Differences { get; }

        public ReplayParityComparison(IReadOnlyList<string> differences)
        {
            Differences = differences;
        }
    }

    /// <summary>
    /// Headless golden replay regression runner. Replays recorded KickCommand[] streams
    /// against SimulationWorld and produces pinpointed diffs if physics constants drift.
    /// Zero UnityEngine imports.
    /// </summary>
    public static class GoldenReplayHarness
    {
        public static GoldenReplayResult Run(
            RoomDefinition room,
            IReadOnlyList<GoldenReplayInput> inputs,
            int totalTicks,
            SurfaceMaterialMatrix? materialsOverride = null)
        {
            if (room == null) throw new ArgumentNullException(nameof(room));
            if (inputs == null) throw new ArgumentNullException(nameof(inputs));

            var world = new SimulationWorld(
                room.Seed,
                room.Bounds,
                room.TeePosition,
                room.Props,
                room.RoundDurationSeconds,
                materialsOverride);

            var propsById = new Dictionary<string, PropDefinition>(StringComparer.Ordinal);
            for (int i = 0; i < room.Props.Count; i++)
            {
                PropDefinition def = room.Props[i];
                if (!string.IsNullOrEmpty(def.PropId))
                {
                    propsById[def.PropId] = def;
                }
            }

            var ledger = new DestructionLedgerReducer();
            var breakSequence = new List<string>();
            int nextInput = 0;
            long kickId = 1;

            for (int tick = 0; tick < totalTicks; tick++)
            {
                while (nextInput < inputs.Count && inputs[nextInput].Tick == tick)
                {
                    GoldenReplayInput rec = inputs[nextInput++];
                    var cmd = new KickCommand(
                        new SimVec3(rec.AimX, rec.AimY, rec.AimZ),
                        rec.Charge01,
                        new SimVec3(rec.SpinX, rec.SpinY, rec.SpinZ),
                        tick * 16L,
                        kickId++);
                    world.ApplyKick(cmd);
                }
                world.StepTicks(1);

                List<SimEvent> events = world.DrainEvents();
                for (int i = 0; i < events.Count; i++)
                {
                    SimEvent se = events[i];
                    if (se.Type != SimEventType.PropShattered || string.IsNullOrEmpty(se.PropId))
                    {
                        continue;
                    }
                    propsById.TryGetValue(se.PropId!, out PropDefinition? def);
                    int baseCostCents = def != null
                        ? def.ReplacementCostCents
                        : se.CostDeltaCents / System.Math.Max(1, se.ComboMultiplier);
                    var breakEv = new PropBreakEvent(
                        runId: room.RoomId,
                        propInstanceId: se.PropId!,
                        propId: se.PropId!,
                        label: def != null ? def.Name : se.PropId!,
                        materialId: def != null ? def.MaterialId : "prop",
                        baseCostCents: baseCostCents,
                        causedByKickId: se.KickId,
                        chainDepth: se.ComboMultiplier > 0 ? se.ComboMultiplier - 1 : 0,
                        position: se.Position,
                        impactSpeedMps: se.ImpactSpeedMps,
                        shardsAllocated: 0);
                    if (ledger.RecordBreak(breakEv))
                    {
                        breakSequence.Add(se.PropId!);
                    }
                }
            }

            return new GoldenReplayResult(
                room.RoomId,
                ledger.TotalDamageUsd,
                ledger.MaxChain,
                breakSequence.Count,
                breakSequence);
        }

        public static ReplayParityComparison Compare(GoldenReplayResult expected, GoldenReplayResult actual)
        {
            if (expected == null) throw new ArgumentNullException(nameof(expected));
            if (actual == null) throw new ArgumentNullException(nameof(actual));

            var diffs = new List<string>();
            if (!string.Equals(expected.RoomId, actual.RoomId, StringComparison.Ordinal))
            {
                diffs.Add($"room_id mismatch: expected '{expected.RoomId}', actual '{actual.RoomId}'");
            }
            if (expected.TotalDamageUsd != actual.TotalDamageUsd)
            {
                diffs.Add($"total_damage_usd mismatch: expected {expected.TotalDamageUsd}, actual {actual.TotalDamageUsd}");
            }
            if (expected.MaxChain != actual.MaxChain)
            {
                diffs.Add($"max_chain mismatch: expected {expected.MaxChain}, actual {actual.MaxChain}");
            }
            if (expected.PropsBroken != actual.PropsBroken)
            {
                diffs.Add($"props_broken mismatch: expected {expected.PropsBroken}, actual {actual.PropsBroken}");
            }

            int minLen = System.Math.Min(expected.PropBreakSequence.Count, actual.PropBreakSequence.Count);
            for (int i = 0; i < minLen; i++)
            {
                if (!string.Equals(expected.PropBreakSequence[i], actual.PropBreakSequence[i], StringComparison.Ordinal))
                {
                    diffs.Add($"break[{i}] mismatch: expected '{expected.PropBreakSequence[i]}', actual '{actual.PropBreakSequence[i]}'");
                }
            }

            return new ReplayParityComparison(diffs);
        }
    }
}
