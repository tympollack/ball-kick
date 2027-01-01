using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Broadcast
{
    public enum ChaosDropType : byte
    {
        SpawnRubberDuck = 1,
        GustWind = 2,
        ConfettiBlast = 3,
        MiniFenceBird = 4,
        SlickFloor = 5
    }

    public readonly struct ChaosDropCommand
    {
        public readonly string CommandId;
        public readonly string ViewerHandle;
        public readonly ChaosDropType DropType;
        public readonly int IntensityPct;
        public readonly int TimestampMs;

        public ChaosDropCommand(
            string commandId,
            string viewerHandle,
            ChaosDropType dropType,
            int intensityPct,
            int timestampMs)
        {
            CommandId = commandId;
            ViewerHandle = viewerHandle;
            DropType = dropType;
            IntensityPct = intensityPct;
            TimestampMs = timestampMs;
        }
    }

    public readonly struct ChaosDropResult
    {
        public readonly bool Accepted;
        public readonly string Reason;

        public ChaosDropResult(bool accepted, string reason)
        {
            Accepted = accepted;
            Reason = reason;
        }
    }

    public sealed class WebRtcPipPresenceState
    {
        public string Transport { get; } = "webrtc_pip";
        public bool IsConnected { get; set; }
        public bool IsMuted { get; set; }
        public bool IsMirrored { get; set; }
        public string Corner { get; set; } = "top_right";
        public int LastSyncTimeMs { get; set; }
    }

    /// <summary>
    /// Cooldown-gated, rate-limited audience chaos drop queue with instant performer kill-switch
    /// and a V1 creator WebRTC PiP state seam.
    /// </summary>
    public sealed class AudienceChaosDropQueue
    {
        private readonly Queue<ChaosDropCommand> _accepted = new Queue<ChaosDropCommand>();
        private readonly Queue<int> _windowTimestampsMs = new Queue<int>();
        private readonly HashSet<string> _seenCommandIds = new HashSet<string>(StringComparer.Ordinal);

        public int MaxDropsPerMinute { get; }
        public int CooldownMs { get; }
        public int MaxQueueDepth { get; }
        public bool KillSwitchActive { get; private set; }
        public int PendingCount => _accepted.Count;
        public int DroppedCount { get; private set; }
        public WebRtcPipPresenceState CreatorPip { get; } = new WebRtcPipPresenceState();

        private int _lastAcceptedMs = int.MinValue;

        public AudienceChaosDropQueue(
            int maxDropsPerMinute = 6,
            int cooldownMs = 3_000,
            int maxQueueDepth = 8)
        {
            if (maxDropsPerMinute <= 0) throw new ArgumentOutOfRangeException(nameof(maxDropsPerMinute));
            if (cooldownMs < 0) throw new ArgumentOutOfRangeException(nameof(cooldownMs));
            if (maxQueueDepth <= 0) throw new ArgumentOutOfRangeException(nameof(maxQueueDepth));

            MaxDropsPerMinute = maxDropsPerMinute;
            CooldownMs = cooldownMs;
            MaxQueueDepth = maxQueueDepth;
        }

        public void SetKillSwitch(bool active)
        {
            KillSwitchActive = active;
            if (active)
            {
                DroppedCount += _accepted.Count;
                _accepted.Clear();
            }
        }

        public ChaosDropResult TryEnqueue(ChaosDropCommand cmd)
        {
            if (KillSwitchActive)
            {
                DroppedCount++;
                return new ChaosDropResult(false, "kill_switch_active");
            }

            if (string.IsNullOrWhiteSpace(cmd.CommandId)
                || string.IsNullOrWhiteSpace(cmd.ViewerHandle)
                || !Enum.IsDefined(typeof(ChaosDropType), cmd.DropType)
                || cmd.IntensityPct < 1
                || cmd.IntensityPct > 100
                || cmd.TimestampMs < 0)
            {
                DroppedCount++;
                return new ChaosDropResult(false, "invalid_payload");
            }

            if (!_seenCommandIds.Add(cmd.CommandId))
            {
                DroppedCount++;
                return new ChaosDropResult(false, "duplicate_command");
            }

            if (_accepted.Count >= MaxQueueDepth)
            {
                DroppedCount++;
                return new ChaosDropResult(false, "queue_full");
            }

            if (_lastAcceptedMs != int.MinValue && cmd.TimestampMs - _lastAcceptedMs < CooldownMs)
            {
                DroppedCount++;
                return new ChaosDropResult(false, "cooldown_active");
            }

            while (_windowTimestampsMs.Count > 0 && cmd.TimestampMs - _windowTimestampsMs.Peek() >= 60_000)
            {
                _windowTimestampsMs.Dequeue();
            }

            if (_windowTimestampsMs.Count >= MaxDropsPerMinute)
            {
                DroppedCount++;
                return new ChaosDropResult(false, "rate_limit_exceeded");
            }

            _accepted.Enqueue(cmd);
            _windowTimestampsMs.Enqueue(cmd.TimestampMs);
            _lastAcceptedMs = cmd.TimestampMs;
            return new ChaosDropResult(true, "accepted");
        }

        public bool TryDequeue(out ChaosDropCommand cmd)
        {
            if (_accepted.Count > 0 && !KillSwitchActive)
            {
                cmd = _accepted.Dequeue();
                return true;
            }
            cmd = default;
            return false;
        }
    }
}
