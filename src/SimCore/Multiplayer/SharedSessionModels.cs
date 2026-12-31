using System;
using System.Collections.Generic;
using BallKick.SimCore.Landscapes;
using BallKick.SimCore.Math;

namespace BallKick.SimCore.Multiplayer
{
    public enum RoomMessageKind
    {
        PresenceState,
        SharedDamageDelta,
        PeerLeft
    }

    /// <summary>
    /// Wire-friendly envelope exchanged across all clients inside the single
    /// shared Daily Event room. Whole-number damage and sequence IDs ensure
    /// deterministic deduplication and cross-platform parity.
    /// </summary>
    public sealed class RoomSyncEnvelope
    {
        public string RoomId { get; }
        public string SenderId { get; }
        public string DisplayName { get; }
        public int Sequence { get; }
        public RoomMessageKind Kind { get; }
        public SimVec3 PlayerPosition { get; }
        public SimVec3 BallPosition { get; }
        public bool BallInFlight { get; }
        public bool IsFriend { get; }
        public bool IsTuningDirty { get; }
        public int RecentDamageInt { get; }
        public int DamageDeltaInt { get; }
        public string SkinId { get; }
        public int TimestampMs { get; }

        public RoomSyncEnvelope(
            string roomId,
            string senderId,
            string displayName,
            int sequence,
            RoomMessageKind kind,
            SimVec3 playerPosition,
            SimVec3 ballPosition,
            bool ballInFlight,
            bool isFriend,
            bool isTuningDirty,
            int recentDamageInt,
            int damageDeltaInt,
            string skinId,
            int timestampMs)
        {
            RoomId = roomId ?? "daily_event_shared";
            SenderId = senderId ?? "unknown";
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Kicker" : displayName;
            Sequence = sequence;
            Kind = kind;
            PlayerPosition = playerPosition;
            BallPosition = ballPosition;
            BallInFlight = ballInFlight;
            IsFriend = isFriend;
            IsTuningDirty = isTuningDirty;
            RecentDamageInt = recentDamageInt < 0 ? 0 : recentDamageInt;
            DamageDeltaInt = damageDeltaInt < 0 ? 0 : damageDeltaInt;
            SkinId = string.IsNullOrWhiteSpace(skinId) ? "classic_soccer" : skinId;
            TimestampMs = timestampMs;
        }
    }

    public sealed class RemotePeerState
    {
        public string ClientId { get; }
        public string DisplayName { get; set; }
        public SimVec3 PlayerPosition { get; set; }
        public SimVec3 BallPosition { get; set; }
        public bool BallInFlight { get; set; }
        public bool IsLive { get; set; }
        public bool IsFriend { get; set; }
        public int RecentDamageInt { get; set; }
        public string SkinId { get; set; }
        public int LastSeenMs { get; set; }

        public RemotePeerState(string clientId, string displayName)
        {
            ClientId = clientId;
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Kicker" : displayName;
            SkinId = "classic_soccer";
        }
    }

    /// <summary>
    /// Abstraction over any room transport (offline loopback hub, Supabase Realtime
    /// Phoenix WebSocket, or WebGL REST relay bridge). Zero UnityEngine imports.
    /// </summary>
    public interface ISharedRoomTransport
    {
        string RoomId { get; }
        string LocalClientId { get; }
        bool IsConnected { get; }
        void Connect(string roomId, string localClientId);
        void Disconnect();
        void Publish(RoomSyncEnvelope envelope);
        IReadOnlyList<RoomSyncEnvelope> DrainIncoming();
    }
}
