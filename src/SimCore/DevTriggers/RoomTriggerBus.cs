using System;
using System.Collections.Generic;
using BallKick.SimCore.Config;

namespace BallKick.SimCore.DevTriggers
{
    public enum RoomTriggerCommand
    {
        RotateSeed = 1,
        ToggleWindowPause = 2,
        AddWindowSeconds = 3,
        CloseRoomNow = 4,
        SetHpToOne = 5,
        ResetYard = 6,
        SpawnDummyGhost = 7,
        SimulateDisconnect = 8,
        ToggleChaosMode = 9,
        ForceWarn = 10,
        ForceChase = 11,
        ForceKneeStagger = 12,
    }

    public readonly struct TriggerLogEntry
    {
        public RoomTriggerCommand Command { get; }
        public long EpochSeconds { get; }
        public string Payload { get; }

        public TriggerLogEntry(RoomTriggerCommand command, long epochSeconds, string payload)
        {
            Command = command;
            EpochSeconds = epochSeconds;
            Payload = payload ?? string.Empty;
        }
    }

    /// <summary>
    /// Decoupled typed trigger bus so DevOverlay buttons never mutate Unity objects directly.
    /// Every fired trigger marks ConfigRegistry.IsTuningDirty = true (Sandbox / Tuned).
    /// </summary>
    public sealed class RoomTriggerBus
    {
        private readonly ConfigRegistry _config;
        private readonly Dictionary<RoomTriggerCommand, Action<string>> _handlers = new Dictionary<RoomTriggerCommand, Action<string>>();
        private readonly List<TriggerLogEntry> _log = new List<TriggerLogEntry>();

        public IReadOnlyList<TriggerLogEntry> Log => _log;

        public RoomTriggerBus(ConfigRegistry config)
        {
            _config = config;
        }

        public void Register(RoomTriggerCommand command, Action<string> handler)
        {
            _handlers[command] = handler;
        }

        public bool Fire(RoomTriggerCommand command, string payload = "", long? epochSeconds = null)
        {
            _config?.MarkTuningDirty();
            long ts = epochSeconds ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            _log.Add(new TriggerLogEntry(command, ts, payload));
            if (_log.Count > 64) _log.RemoveAt(0);

            if (_handlers.TryGetValue(command, out var handler) && handler != null)
            {
                handler(payload);
                return true;
            }
            return false;
        }
    }
}
