using System;
using System.Collections.Generic;
using System.Linq;

namespace BallKick.SimCore.Multiplayer
{
    /// <summary>
    /// In-memory multi-client message bus for zero-network tests, local dual-client
    /// simulation, and Unity DevOverlay peer bots. Routes every published envelope
    /// to all other connected clients subscribed to the same room ID.
    /// </summary>
    public sealed class LoopbackSharedRoomHub
    {
        private readonly object _gate = new object();
        private readonly Dictionary<string, List<LoopbackSharedRoomTransport>> _rooms =
            new Dictionary<string, List<LoopbackSharedRoomTransport>>(StringComparer.Ordinal);

        public LoopbackSharedRoomTransport CreateClient() => new LoopbackSharedRoomTransport(this);

        internal void Join(LoopbackSharedRoomTransport client, string roomId)
        {
            lock (_gate)
            {
                if (!_rooms.TryGetValue(roomId, out var list))
                {
                    list = new List<LoopbackSharedRoomTransport>();
                    _rooms[roomId] = list;
                }
                if (!list.Contains(client)) list.Add(client);
            }
        }

        internal void Leave(LoopbackSharedRoomTransport client, string roomId)
        {
            lock (_gate)
            {
                if (_rooms.TryGetValue(roomId, out var list))
                {
                    list.Remove(client);
                    if (list.Count == 0) _rooms.Remove(roomId);
                }
            }
        }

        internal void Broadcast(LoopbackSharedRoomTransport sender, RoomSyncEnvelope envelope)
        {
            lock (_gate)
            {
                if (!_rooms.TryGetValue(envelope.RoomId, out var list)) return;
                for (int i = 0; i < list.Count; i++)
                {
                    var target = list[i];
                    if (ReferenceEquals(target, sender)) continue;
                    if (!target.IsConnected) continue;
                    target.EnqueueIncoming(envelope);
                }
            }
        }

        public int ConnectedCount(string roomId)
        {
            lock (_gate)
            {
                return _rooms.TryGetValue(roomId, out var list) ? list.Count(c => c.IsConnected) : 0;
            }
        }
    }

    public sealed class LoopbackSharedRoomTransport : ISharedRoomTransport
    {
        private readonly LoopbackSharedRoomHub _hub;
        private readonly object _inboxGate = new object();
        private readonly List<RoomSyncEnvelope> _inbox = new List<RoomSyncEnvelope>();

        public string RoomId { get; private set; } = string.Empty;
        public string LocalClientId { get; private set; } = string.Empty;
        public bool IsConnected { get; private set; }

        public LoopbackSharedRoomTransport(LoopbackSharedRoomHub hub)
        {
            _hub = hub ?? throw new ArgumentNullException(nameof(hub));
        }

        public void Connect(string roomId, string localClientId)
        {
            if (IsConnected && !string.IsNullOrEmpty(RoomId))
            {
                _hub.Leave(this, RoomId);
            }
            RoomId = string.IsNullOrWhiteSpace(roomId) ? "daily_event_shared" : roomId;
            LocalClientId = string.IsNullOrWhiteSpace(localClientId) ? Guid.NewGuid().ToString("N") : localClientId;
            IsConnected = true;
            _hub.Join(this, RoomId);
        }

        public void Disconnect()
        {
            if (!IsConnected) return;
            IsConnected = false;
            _hub.Leave(this, RoomId);
        }

        public void Publish(RoomSyncEnvelope envelope)
        {
            if (!IsConnected || envelope == null) return;
            _hub.Broadcast(this, envelope);
        }

        internal void EnqueueIncoming(RoomSyncEnvelope envelope)
        {
            lock (_inboxGate)
            {
                _inbox.Add(envelope);
            }
        }

        public IReadOnlyList<RoomSyncEnvelope> DrainIncoming()
        {
            lock (_inboxGate)
            {
                if (_inbox.Count == 0) return Array.Empty<RoomSyncEnvelope>();
                var copy = _inbox.ToArray();
                _inbox.Clear();
                return copy;
            }
        }
    }
}
