using System;
using System.Collections.Generic;
using System.Linq;
using BallKick.SimCore.Landscapes;
using BallKick.SimCore.Math;

namespace BallKick.SimCore.Multiplayer
{
    /// <summary>
    /// Coordinates multiple active clients sharing ONE Daily Event room:
    /// - Throttled outbound presence heartbeats (default 10 Hz / 100 ms)
    /// - Inbound remote peer state + RoomPresenceBridge synchronization
    /// - Deduplicated remote SharedDamageDelta forwarding to StructureHealthResolver
    /// - Automatic ghost downgrade when a peer disconnects or times out
    /// </summary>
    public sealed class SharedRoomSessionController
    {
        public string LocalClientId { get; }
        public string DisplayName { get; set; }
        public string ActiveRoomId { get; private set; } = "daily_event_shared";
        public int HeartbeatIntervalMs { get; set; } = 100;
        public int StalePeerTimeoutMs { get; set; } = 5000;
        public bool IsConnected => _transport != null && _transport.IsConnected;

        public RoomPresenceBridge Presence { get; }
        private ISharedRoomTransport _transport;
        private readonly Dictionary<string, RemotePeerState> _peers = new Dictionary<string, RemotePeerState>(StringComparer.Ordinal);
        private readonly HashSet<string> _seenDamageKeys = new HashSet<string>(StringComparer.Ordinal);
        private int _sequence;
        private int _lastHeartbeatMs = -1000;

        public IReadOnlyCollection<RemotePeerState> RemotePeers => _peers.Values;
        public int TotalRemoteDamageApplied { get; private set; }

        public SharedRoomSessionController(
            string localClientId,
            string displayName,
            RoomPresenceBridge presence,
            ISharedRoomTransport transport = null)
        {
            LocalClientId = string.IsNullOrWhiteSpace(localClientId) ? "local_player" : localClientId;
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Kicker" : displayName;
            Presence = presence ?? new RoomPresenceBridge(24);
            _transport = transport;
        }

        public void SetTransport(ISharedRoomTransport transport)
        {
            _transport = transport;
            if (_transport != null && !string.IsNullOrEmpty(ActiveRoomId))
            {
                _transport.Connect(ActiveRoomId, LocalClientId);
                Presence.Reconnect();
            }
        }

        public void JoinRoom(string windowId)
        {
            Presence.JoinSharedRoom(windowId);
            ActiveRoomId = Presence.ActiveSharedRoomId;
            _peers.Clear();
            _seenDamageKeys.Clear();
            TotalRemoteDamageApplied = 0;
            _lastHeartbeatMs = -1000;
            _transport?.Connect(ActiveRoomId, LocalClientId);
        }

        public void LeaveRoom(int nowMs)
        {
            if (_transport != null && _transport.IsConnected)
            {
                _transport.Publish(new RoomSyncEnvelope(
                    ActiveRoomId,
                    LocalClientId,
                    DisplayName,
                    ++_sequence,
                    RoomMessageKind.PeerLeft,
                    SimVec3.Zero,
                    SimVec3.Zero,
                    false,
                    false,
                    false,
                    0,
                    0,
                    "classic_soccer",
                    nowMs));
                _transport.Disconnect();
            }
            Presence.SimulateDisconnectFallback();
        }

        public void PublishPresenceIfDue(
            int nowMs,
            SimVec3 playerPos,
            SimVec3 ballPos,
            bool ballInFlight,
            int recentDamageInt,
            string skinId,
            bool isTuningDirty,
            bool force = false)
        {
            if (_transport == null || !_transport.IsConnected) return;
            if (!force && (nowMs - _lastHeartbeatMs) < HeartbeatIntervalMs) return;

            _lastHeartbeatMs = nowMs;
            _transport.Publish(new RoomSyncEnvelope(
                ActiveRoomId,
                LocalClientId,
                DisplayName,
                ++_sequence,
                RoomMessageKind.PresenceState,
                playerPos,
                ballPos,
                ballInFlight,
                false,
                isTuningDirty,
                recentDamageInt,
                0,
                skinId,
                nowMs));
        }

        public void PublishSharedDamage(
            int nowMs,
            int damageDeltaInt,
            int totalDamageInt,
            SimVec3 ballPos,
            string skinId,
            bool isTuningDirty)
        {
            if (_transport == null || !_transport.IsConnected) return;
            if (isTuningDirty || damageDeltaInt <= 0) return;

            _transport.Publish(new RoomSyncEnvelope(
                ActiveRoomId,
                LocalClientId,
                DisplayName,
                ++_sequence,
                RoomMessageKind.SharedDamageDelta,
                ballPos,
                ballPos,
                true,
                false,
                false,
                totalDamageInt,
                damageDeltaInt,
                skinId,
                nowMs));
        }

        /// <summary>
        /// Drains all inbound messages, updates remote peers + RoomPresenceBridge,
        /// applies deduplicated remote damage deltas to sharedStructure (when clean),
        /// and downgrades silent peers to ghost status.
        /// </summary>
        public int Tick(int nowMs, StructureHealthResolver sharedStructure = null)
        {
            int damageAppliedThisTick = 0;

            if (_transport != null && _transport.IsConnected)
            {
                var incoming = _transport.DrainIncoming();
                for (int i = 0; i < incoming.Count; i++)
                {
                    var env = incoming[i];
                    if (env == null || string.Equals(env.SenderId, LocalClientId, StringComparison.Ordinal))
                        continue;

                    if (!string.Equals(env.RoomId, ActiveRoomId, StringComparison.Ordinal))
                        continue;

                    if (!_peers.TryGetValue(env.SenderId, out var peer))
                    {
                        peer = new RemotePeerState(env.SenderId, env.DisplayName);
                        _peers[env.SenderId] = peer;
                    }

                    peer.DisplayName = env.DisplayName;
                    peer.LastSeenMs = nowMs;

                    if (env.Kind == RoomMessageKind.PeerLeft)
                    {
                        peer.IsLive = false;
                        Presence.RecordGhostOrLiveEntry(
                            peer.ClientId,
                            isLive: false,
                            isFriend: peer.IsFriend,
                            recentDamageInt: peer.RecentDamageInt,
                            ToCheckpoint(nowMs, peer));
                        continue;
                    }

                    peer.IsLive = true;
                    peer.IsFriend = env.IsFriend;
                    peer.PlayerPosition = env.PlayerPosition;
                    peer.BallPosition = env.BallPosition;
                    peer.BallInFlight = env.BallInFlight;
                    peer.RecentDamageInt = System.Math.Max(peer.RecentDamageInt, env.RecentDamageInt);
                    peer.SkinId = env.SkinId;

                    Presence.RecordGhostOrLiveEntry(
                        peer.ClientId,
                        isLive: true,
                        isFriend: peer.IsFriend,
                        recentDamageInt: peer.RecentDamageInt,
                        ToCheckpoint(nowMs, peer));

                    if (env.Kind == RoomMessageKind.SharedDamageDelta && !env.IsTuningDirty && env.DamageDeltaInt > 0)
                    {
                        string dedupeKey = $"{env.SenderId}:{env.Sequence}";
                        if (_seenDamageKeys.Add(dedupeKey))
                        {
                            damageAppliedThisTick += env.DamageDeltaInt;
                            TotalRemoteDamageApplied += env.DamageDeltaInt;
                            sharedStructure?.ApplyDamage(env.SenderId, env.DamageDeltaInt);
                        }
                    }
                }
            }

            foreach (var peer in _peers.Values)
            {
                if (peer.IsLive && (nowMs - peer.LastSeenMs) > StalePeerTimeoutMs)
                {
                    peer.IsLive = false;
                    Presence.RecordGhostOrLiveEntry(
                        peer.ClientId,
                        isLive: false,
                        isFriend: peer.IsFriend,
                        recentDamageInt: peer.RecentDamageInt,
                        ToCheckpoint(peer.LastSeenMs, peer));
                }
            }

            return damageAppliedThisTick;
        }

        private static GhostCheckpoint ToCheckpoint(int tickMs, RemotePeerState peer) =>
            new GhostCheckpoint(
                tickMs,
                (int)System.Math.Round(peer.BallPosition.X * 100f),
                (int)System.Math.Round(peer.BallPosition.Y * 100f),
                (int)System.Math.Round(peer.BallPosition.Z * 100f),
                peer.SkinId,
                peer.RecentDamageInt);

        public IReadOnlyList<RemotePeerState> GetVisibleRemotePeers()
        {
            var visibleIds = new HashSet<string>(Presence.GetVisibleBalls().Select(v => v.PlayerId), StringComparer.Ordinal);
            return _peers.Values
                .Where(p => visibleIds.Contains(p.ClientId))
                .OrderByDescending(p => p.IsFriend)
                .ThenByDescending(p => p.IsLive)
                .ThenByDescending(p => p.RecentDamageInt)
                .ToList();
        }
    }
}
