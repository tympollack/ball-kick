using System;
using System.Collections.Generic;
using BallKick.SimCore.Math;
using BallKick.SimCore.Multiplayer;
using UnityEngine;
#if !UNITY_WEBGL
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
#endif

namespace BallKick.Game
{
    /// <summary>
    /// Optional zero-secret Supabase Realtime Phoenix-WebSocket transport for live
    /// shared Daily Event rooms. Credentials are supplied strictly via runtime env
    /// vars (BALLKICK_SUPABASE_URL / BALLKICK_SUPABASE_ANON_KEY); never hardcoded.
    /// On WebGL or offline mock mode, callers use LoopbackSharedRoomTransport instead.
    /// </summary>
    public sealed class SupabaseRealtimeRoomTransport : ISharedRoomTransport, IDisposable
    {
        public string RoomId { get; private set; } = string.Empty;
        public string LocalClientId { get; private set; } = string.Empty;
        public bool IsConnected { get; private set; }

        private readonly string _wsUrl;
        private readonly object _inboxGate = new object();
        private readonly List<RoomSyncEnvelope> _inbox = new List<RoomSyncEnvelope>();
        private int _refCounter = 1;

#if !UNITY_WEBGL
        private ClientWebSocket _ws;
        private CancellationTokenSource _cts;
#endif

        [Serializable]
        private struct WirePayload
        {
            public string room;
            public string sender;
            public string name;
            public int seq;
            public int kind;
            public float px, py, pz;
            public float bx, by, bz;
            public bool flight;
            public bool friend;
            public bool dirty;
            public int rDmg;
            public int dDmg;
            public string skin;
            public int ts;
        }

        public static bool TryCreateFromEnv(out SupabaseRealtimeRoomTransport transport)
        {
            transport = null;
            string url = Environment.GetEnvironmentVariable("BALLKICK_SUPABASE_URL");
            string anonKey = Environment.GetEnvironmentVariable("BALLKICK_SUPABASE_ANON_KEY");
            if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(anonKey))
            {
                return false;
            }
            string wsBase = url.Trim().TrimEnd('/')
                .Replace("https://", "wss://")
                .Replace("http://", "ws://");
            string wsUrl = $"{wsBase}/realtime/v1/websocket?apikey={Uri.EscapeDataString(anonKey.Trim())}&vsn=1.0.0";
            transport = new SupabaseRealtimeRoomTransport(wsUrl);
            return true;
        }

        public SupabaseRealtimeRoomTransport(string wsUrl)
        {
            _wsUrl = wsUrl;
        }

        public void Connect(string roomId, string localClientId)
        {
            Disconnect();
            RoomId = string.IsNullOrWhiteSpace(roomId) ? "daily_event_shared" : roomId;
            LocalClientId = string.IsNullOrWhiteSpace(localClientId) ? Guid.NewGuid().ToString("N") : localClientId;

#if !UNITY_WEBGL
            if (string.IsNullOrWhiteSpace(_wsUrl)) return;
            _cts = new CancellationTokenSource();
            _ws = new ClientWebSocket();
            IsConnected = true;
            _ = ConnectAndLoopAsync(_cts.Token);
#else
            IsConnected = false;
#endif
        }

        public void Disconnect()
        {
            IsConnected = false;
#if !UNITY_WEBGL
            try { _cts?.Cancel(); } catch (Exception) { }
            try { _ws?.Dispose(); } catch (Exception) { }
            _ws = null;
            _cts?.Dispose();
            _cts = null;
#endif
        }

        public void Publish(RoomSyncEnvelope env)
        {
#if !UNITY_WEBGL
            if (!IsConnected || _ws == null || _ws.State != WebSocketState.Open || env == null) return;
            var wire = new WirePayload
            {
                room = env.RoomId,
                sender = env.SenderId,
                name = env.DisplayName,
                seq = env.Sequence,
                kind = (int)env.Kind,
                px = env.PlayerPosition.X,
                py = env.PlayerPosition.Y,
                pz = env.PlayerPosition.Z,
                bx = env.BallPosition.X,
                by = env.BallPosition.Y,
                bz = env.BallPosition.Z,
                flight = env.BallInFlight,
                friend = env.IsFriend,
                dirty = env.IsTuningDirty,
                rDmg = env.RecentDamageInt,
                dDmg = env.DamageDeltaInt,
                skin = env.SkinId,
                ts = env.TimestampMs
            };
            string inner = JsonUtility.ToJson(wire);
            string topic = $"realtime:ballkick:{RoomId}";
            int r = _refCounter++;
            string frame = $"{{\"topic\":\"{topic}\",\"event\":\"broadcast\",\"payload\":{{\"type\":\"broadcast\",\"event\":\"room_sync\",\"payload\":{inner}}},\"ref\":\"{r}\"}}";
            _ = SendTextAsync(frame);
#endif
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

        public void Dispose() => Disconnect();

#if !UNITY_WEBGL
        private async Task ConnectAndLoopAsync(CancellationToken ct)
        {
            try
            {
                await _ws.ConnectAsync(new Uri(_wsUrl), ct);
                string topic = $"realtime:ballkick:{RoomId}";
                string join = $"{{\"topic\":\"{topic}\",\"event\":\"phx_join\",\"payload\":{{\"config\":{{\"broadcast\":{{\"self\":false}}}}}},\"ref\":\"{_refCounter++}\"}}";
                await SendTextAsync(join);

                var buffer = new byte[8192];
                var sb = new StringBuilder();
                while (!ct.IsCancellationRequested && _ws != null && _ws.State == WebSocketState.Open)
                {
                    var result = await _ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                    if (result.MessageType == WebSocketMessageType.Close) break;
                    sb.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                    if (result.EndOfMessage)
                    {
                        TryParseIncomingFrame(sb.ToString());
                        sb.Clear();
                    }
                }
            }
            catch (Exception)
            {
                // Graceful offline degradation: local solo kicking continues unblocked.
            }
            finally
            {
                IsConnected = false;
            }
        }

        private async Task SendTextAsync(string text)
        {
            try
            {
                if (_ws == null || _ws.State != WebSocketState.Open) return;
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                await _ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
            }
            catch (Exception)
            {
                IsConnected = false;
            }
        }

        private void TryParseIncomingFrame(string json)
        {
            int marker = json.IndexOf("\"event\":\"room_sync\"", StringComparison.Ordinal);
            if (marker < 0) return;
            int payloadKey = json.IndexOf("\"payload\":{", marker, StringComparison.Ordinal);
            if (payloadKey < 0) return;
            int start = payloadKey + "\"payload\":".Length;
            int depth = 0;
            int end = -1;
            for (int i = start; i < json.Length; i++)
            {
                if (json[i] == '{') depth++;
                else if (json[i] == '}')
                {
                    depth--;
                    if (depth == 0) { end = i; break; }
                }
            }
            if (end <= start) return;
            string inner = json.Substring(start, end - start + 1);
            try
            {
                var w = JsonUtility.FromJson<WirePayload>(inner);
                var env = new RoomSyncEnvelope(
                    w.room,
                    w.sender,
                    w.name,
                    w.seq,
                    (RoomMessageKind)w.kind,
                    new SimVec3(w.px, w.py, w.pz),
                    new SimVec3(w.bx, w.by, w.bz),
                    w.flight,
                    w.friend,
                    w.dirty,
                    w.rDmg,
                    w.dDmg,
                    w.skin,
                    w.ts);
                lock (_inboxGate)
                {
                    _inbox.Add(env);
                }
            }
            catch (Exception)
            {
                // Ignore malformed peer packets.
            }
        }
#endif
    }
}
