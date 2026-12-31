using System;
using System.Collections.Generic;
using System.Linq;

namespace BallKick.SimCore.Landscapes
{
    /// <summary>
    /// Routes ALL currently logged-in players into ONE single shared active Daily Event room,
    /// upgrading overlapping entrants from async ghost relays to live presence while strictly
    /// enforcing maxVisibleBalls (prioritizing friends and highest recent integer damage).
    /// Graceful offline fallback keeps local solo kicking completely unblocked.
    /// </summary>
    public sealed class RoomPresenceBridge
    {
        public string ActiveSharedRoomId { get; private set; } = "daily_event_shared";
        public int MaxVisibleBalls { get; set; }
        public bool IsConnected { get; private set; } = true;

        private readonly Dictionary<string, VisiblePresenceEntry> _entries = new Dictionary<string, VisiblePresenceEntry>(StringComparer.Ordinal);

        public int TotalEntrants => _entries.Count;
        public int LiveCount => _entries.Values.Count(e => e.IsLive);

        public RoomPresenceBridge(int maxVisibleBalls = 24)
        {
            MaxVisibleBalls = maxVisibleBalls < 1 ? 1 : maxVisibleBalls;
        }

        public void JoinSharedRoom(string windowId)
        {
            ActiveSharedRoomId = string.IsNullOrEmpty(windowId) ? "daily_event_shared" : $"daily_event::{windowId}";
        }

        public void RecordGhostOrLiveEntry(string playerId, bool isLive, bool isFriend, int recentDamageInt, GhostCheckpoint checkpoint)
        {
            bool effectiveLive = isLive && IsConnected;
            if (_entries.TryGetValue(playerId, out var existing))
            {
                existing.IsLive = effectiveLive;
                existing.IsFriend = isFriend;
                existing.RecentDamageInt = recentDamageInt;
                existing.LatestCheckpoint = checkpoint;
            }
            else
            {
                _entries[playerId] = new VisiblePresenceEntry(playerId, effectiveLive, isFriend, recentDamageInt, checkpoint);
            }
        }

        public void SimulateDisconnectFallback()
        {
            IsConnected = false;
            foreach (var entry in _entries.Values)
            {
                entry.IsLive = false;
            }
        }

        public void Reconnect()
        {
            IsConnected = true;
        }

        public IReadOnlyList<VisiblePresenceEntry> GetVisibleBalls()
        {
            return _entries.Values
                .OrderByDescending(e => e.IsFriend)
                .ThenByDescending(e => e.IsLive)
                .ThenByDescending(e => e.RecentDamageInt)
                .Take(MaxVisibleBalls)
                .ToList();
        }

        public void Clear() => _entries.Clear();
    }
}
