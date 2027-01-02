using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace BallKick.SimCore.Broadcast
{
    public sealed class PackedReplayBundle
    {
        public string MatchId { get; }
        public int SampleCount { get; }
        public int TotalDamageUsdCents { get; }
        public byte[] CompressedPayload { get; }

        public int ByteLength => CompressedPayload.Length;

        public PackedReplayBundle(
            string matchId,
            int sampleCount,
            int totalDamageUsdCents,
            byte[] compressedPayload)
        {
            MatchId = matchId ?? throw new ArgumentNullException(nameof(matchId));
            SampleCount = sampleCount;
            TotalDamageUsdCents = totalDamageUsdCents;
            CompressedPayload = compressedPayload ?? throw new ArgumentNullException(nameof(compressedPayload));
        }
    }

    public sealed class UnpackedReplayClip
    {
        public string MatchId { get; }
        public int SampleRateHz { get; }
        public int TotalDamageUsdCents { get; }
        public IReadOnlyList<KickTelemetrySample> Samples { get; }

        public UnpackedReplayClip(
            string matchId,
            int sampleRateHz,
            int totalDamageUsdCents,
            KickTelemetrySample[] samples)
        {
            MatchId = matchId;
            SampleRateHz = sampleRateHz;
            TotalDamageUsdCents = totalDamageUsdCents;
            Samples = samples;
        }
    }

    /// <summary>
    /// Delta-encodes quantized ring buffer trajectories + break events using zig-zag varints
    /// and Deflate compression, keeping 60s chaotic clips strictly under the 120 KB ceiling.
    /// </summary>
    public static class ReplayDeltaPacker
    {
        public const int MaxClipBytes = 120 * 1024;
        private const uint MagicHeader = 0x424B5250; // "BKRP"
        private const byte FormatVersion = 1;

        public static PackedReplayBundle Pack(
            string matchId,
            KickTelemetryRingBuffer ring,
            int maxSamples = 0)
        {
            if (string.IsNullOrWhiteSpace(matchId))
            {
                throw new ArgumentException("MatchId is required.", nameof(matchId));
            }
            if (ring == null) throw new ArgumentNullException(nameof(ring));

            int available = ring.Count;
            int take = (maxSamples > 0 && maxSamples < available) ? maxSamples : available;
            int startIndex = available - take;

            int totalDamageCents = 0;
            byte[] compressed;

            using (var outStream = new MemoryStream())
            {
                using (var deflate = new DeflateStream(outStream, CompressionLevel.Optimal, leaveOpen: true))
                {
                    WriteUInt32(deflate, MagicHeader);
                    deflate.WriteByte(FormatVersion);
                    WriteString(deflate, matchId);
                    WriteVarInt(deflate, ring.SampleRateHz);
                    WriteVarInt(deflate, take);

                    int prevTick = 0, prevTime = 0, prevKick = 0;
                    int prevPx = 0, prevPy = 0, prevPz = 0;
                    int prevVx = 0, prevVy = 0, prevVz = 0;

                    for (int i = 0; i < take; i++)
                    {
                        KickTelemetrySample s = ring.GetChronological(startIndex + i);
                        totalDamageCents += s.DamageDeltaUsdCents;

                        WriteZigZag(deflate, s.TickIndex - prevTick);
                        WriteZigZag(deflate, s.TimeMs - prevTime);
                        WriteZigZag(deflate, s.KickId - prevKick);
                        WriteZigZag(deflate, s.BallPosXMm - prevPx);
                        WriteZigZag(deflate, s.BallPosYMm - prevPy);
                        WriteZigZag(deflate, s.BallPosZMm - prevPz);
                        WriteZigZag(deflate, s.BallVelXCmS - prevVx);
                        WriteZigZag(deflate, s.BallVelYCmS - prevVy);
                        WriteZigZag(deflate, s.BallVelZCmS - prevVz);
                        WriteZigZag(deflate, s.DamageDeltaUsdCents);
                        deflate.WriteByte(s.BounceIndex);
                        deflate.WriteByte((byte)s.EventType);

                        prevTick = s.TickIndex;
                        prevTime = s.TimeMs;
                        prevKick = s.KickId;
                        prevPx = s.BallPosXMm;
                        prevPy = s.BallPosYMm;
                        prevPz = s.BallPosZMm;
                        prevVx = s.BallVelXCmS;
                        prevVy = s.BallVelYCmS;
                        prevVz = s.BallVelZCmS;
                    }
                }
                compressed = outStream.ToArray();
            }

            if (compressed.Length > MaxClipBytes)
            {
                throw new InvalidOperationException(
                    $"Compressed replay exceeded {MaxClipBytes} bytes ({compressed.Length} bytes).");
            }

            return new PackedReplayBundle(matchId, take, totalDamageCents, compressed);
        }

        public static UnpackedReplayClip Unpack(byte[] compressedPayload)
        {
            if (compressedPayload == null || compressedPayload.Length == 0)
            {
                throw new ArgumentException("Payload cannot be empty.", nameof(compressedPayload));
            }

            using var inStream = new MemoryStream(compressedPayload);
            using var deflate = new DeflateStream(inStream, CompressionMode.Decompress);

            uint magic = ReadUInt32(deflate);
            if (magic != MagicHeader)
            {
                throw new InvalidDataException("Invalid replay magic header.");
            }
            int version = deflate.ReadByte();
            if (version != FormatVersion)
            {
                throw new InvalidDataException($"Unsupported replay version: {version}");
            }

            string matchId = ReadString(deflate);
            int sampleRateHz = ReadVarInt(deflate);
            int count = ReadVarInt(deflate);
            if (count < 0 || count > KickTelemetryRingBuffer.DefaultCapacity * 4)
            {
                throw new InvalidDataException($"Invalid replay sample count: {count}");
            }

            var samples = new KickTelemetrySample[count];
            int totalDamage = 0;
            int tick = 0, time = 0, kick = 0;
            int px = 0, py = 0, pz = 0;
            int vx = 0, vy = 0, vz = 0;

            for (int i = 0; i < count; i++)
            {
                tick += ReadZigZag(deflate);
                time += ReadZigZag(deflate);
                kick += ReadZigZag(deflate);
                px += ReadZigZag(deflate);
                py += ReadZigZag(deflate);
                pz += ReadZigZag(deflate);
                vx += ReadZigZag(deflate);
                vy += ReadZigZag(deflate);
                vz += ReadZigZag(deflate);
                int damage = ReadZigZag(deflate);
                byte bounce = ReadByteExact(deflate);
                var eventType = (TelemetrySampleEventType)ReadByteExact(deflate);

                totalDamage += damage;
                samples[i] = new KickTelemetrySample(
                    tick, time, kick, px, py, pz, vx, vy, vz, damage, bounce, eventType);
            }

            return new UnpackedReplayClip(matchId, sampleRateHz, totalDamage, samples);
        }

        private static void WriteUInt32(Stream s, uint value)
        {
            s.WriteByte((byte)(value & 0xFF));
            s.WriteByte((byte)((value >> 8) & 0xFF));
            s.WriteByte((byte)((value >> 16) & 0xFF));
            s.WriteByte((byte)((value >> 24) & 0xFF));
        }

        private static uint ReadUInt32(Stream s)
        {
            return (uint)ReadByteExact(s)
                | ((uint)ReadByteExact(s) << 8)
                | ((uint)ReadByteExact(s) << 16)
                | ((uint)ReadByteExact(s) << 24);
        }

        private static void WriteString(Stream s, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            WriteVarInt(s, bytes.Length);
            s.Write(bytes, 0, bytes.Length);
        }

        private static string ReadString(Stream s)
        {
            int len = ReadVarInt(s);
            if (len < 0 || len > 4096) throw new InvalidDataException("Invalid string length.");
            byte[] buf = new byte[len];
            int offset = 0;
            while (offset < len)
            {
                int read = s.Read(buf, offset, len - offset);
                if (read == 0) throw new EndOfStreamException();
                offset += read;
            }
            return Encoding.UTF8.GetString(buf);
        }

        private static void WriteZigZag(Stream s, int value)
        {
            uint encoded = (uint)((value << 1) ^ (value >> 31));
            WriteVarUInt(s, encoded);
        }

        private static int ReadZigZag(Stream s)
        {
            uint raw = ReadVarUInt(s);
            return (int)((raw >> 1) ^ (uint)-(int)(raw & 1));
        }

        private static void WriteVarInt(Stream s, int value) => WriteVarUInt(s, (uint)value);
        private static int ReadVarInt(Stream s) => (int)ReadVarUInt(s);

        private static void WriteVarUInt(Stream s, uint value)
        {
            while (value >= 0x80)
            {
                s.WriteByte((byte)((value & 0x7F) | 0x80));
                value >>= 7;
            }
            s.WriteByte((byte)value);
        }

        private static uint ReadVarUInt(Stream s)
        {
            uint result = 0;
            int shift = 0;
            while (shift <= 28)
            {
                byte b = ReadByteExact(s);
                result |= (uint)(b & 0x7F) << shift;
                if ((b & 0x80) == 0) return result;
                shift += 7;
            }
            throw new InvalidDataException("Varint overflow.");
        }

        private static byte ReadByteExact(Stream s)
        {
            int b = s.ReadByte();
            if (b < 0) throw new EndOfStreamException();
            return (byte)b;
        }
    }

    /// <summary>
    /// Bounded offline retry queue that stores packed replay bundles when uploads fail
    /// and drains them in FIFO order on reconnect.
    /// </summary>
    public sealed class TelemetryOutbox
    {
        private readonly Queue<PackedReplayBundle> _pending = new Queue<PackedReplayBundle>();
        private readonly int _maxQueued;

        public int PendingCount => _pending.Count;
        public int DroppedCount { get; private set; }

        public TelemetryOutbox(int maxQueued = 32)
        {
            if (maxQueued <= 0) throw new ArgumentOutOfRangeException(nameof(maxQueued));
            _maxQueued = maxQueued;
        }

        public void Enqueue(PackedReplayBundle bundle)
        {
            if (bundle == null) throw new ArgumentNullException(nameof(bundle));
            while (_pending.Count >= _maxQueued)
            {
                _pending.Dequeue();
                DroppedCount++;
            }
            _pending.Enqueue(bundle);
        }

        /// <summary>
        /// Attempts to upload pending bundles sequentially until the queue is empty or an upload returns false.
        /// </summary>
        public int Drain(Func<PackedReplayBundle, bool> uploader)
        {
            if (uploader == null) throw new ArgumentNullException(nameof(uploader));
            int uploaded = 0;
            while (_pending.Count > 0)
            {
                PackedReplayBundle next = _pending.Peek();
                if (!uploader(next))
                {
                    break;
                }
                _pending.Dequeue();
                uploaded++;
            }
            return uploaded;
        }
    }
}
