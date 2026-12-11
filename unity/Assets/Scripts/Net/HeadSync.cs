using System.Collections.Generic;
using Knockheads.Game;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Knockheads.Net
{
    /// <summary>
    /// Kafa konumlarını NetworkTransform yerine tek, sıkıştırılmış anlık görüntü mesajıyla yollar (TAK-003 optimizasyon 2).
    /// Paket: [ushort tick][byte adet] + kafa başına [byte slot][short x][short y][short z] (santimetre).
    /// Sunucu her tick'te yalnız hareket eden kafaları, her <see cref="KeyframeEvery"/> tick'te hepsini gönderir; teslim güvenilmez.
    /// İstemci gelen konumları alış zamanıyla tamponlar ve <see cref="InterpDelay"/> geriden ara değer bularak gösterir.
    /// </summary>
    public sealed class HeadSync : MonoBehaviour
    {
        const string MessageName = "kh.heads";
        const int KeyframeEvery = 10;
        const float CmPerMeter = 100f;
        const float TeleportDistance = 5f;

        public static float InterpDelay = 0.1f;

        public MatchManager Match { get; set; }

        NetworkManager _nm;
        bool _server;
        ushort _tick;
        readonly Dictionary<int, Vector3Int> _lastSent = new();

        // istemci tamponu: slot -> (alış zamanı, konum) listesi
        readonly Dictionary<int, List<(float t, Vector3 p)>> _buffers = new();
        float _sendInterval = 1f / 30f;

        public static int LastPacketBytes { get; private set; }

        // istemci ölçümleri (gecikmeli ağ testi)
        int _ticksExpected, _ticksReceived, _arrivals;
        int? _lastTick;
        float _lastArrival;
        double _arrivalSum, _arrivalSqSum;
        long _renderSamples, _underruns;

        public string ClientSummary()
        {
            var loss = _ticksExpected > 0 ? 100.0 * (1 - (double)_ticksReceived / _ticksExpected) : 0;
            var mean = _arrivals > 0 ? _arrivalSum / _arrivals : 0;
            var jitter = _arrivals > 1 ? System.Math.Sqrt(System.Math.Max(0, _arrivalSqSum / _arrivals - mean * mean)) : 0;
            var underrun = _renderSamples > 0 ? 100.0 * _underruns / _renderSamples : 0;
            return $"snap_loss={loss:0.0}% arrival_ms={mean * 1000:0.0} arrival_jitter_ms={jitter * 1000:0.0} underrun={underrun:0.0}%";
        }

        public void StartServer(NetworkManager nm, uint tickRate)
        {
            _nm = nm;
            _server = true;
            _sendInterval = 1f / tickRate;
            _nm.NetworkTickSystem.Tick += OnServerTick;
        }

        public void StartClient(NetworkManager nm, uint tickRate)
        {
            _nm = nm;
            _sendInterval = 1f / tickRate;
            _nm.CustomMessagingManager.RegisterNamedMessageHandler(MessageName, OnSnapshot);
        }

        void OnDestroy()
        {
            if (_nm == null) return;
            if (_server && _nm.NetworkTickSystem != null) _nm.NetworkTickSystem.Tick -= OnServerTick;
            if (!_server && _nm.CustomMessagingManager != null) _nm.CustomMessagingManager.UnregisterNamedMessageHandler(MessageName);
        }

        // --- sunucu ---

        void OnServerTick()
        {
            if (Match == null || _nm.ConnectedClientsIds.Count == 0) return;
            var keyframe = _tick % KeyframeEvery == 0;
            var heads = Match.Heads;

            using var writer = new FastBufferWriter(3 + heads.Count * 7, Allocator.Temp);
            writer.WriteValueSafe(_tick);
            var countPos = writer.Position;
            writer.WriteValueSafe((byte)0);
            byte count = 0;

            for (var slot = 0; slot < heads.Count; slot++)
            {
                var q = Quantize(heads[slot].transform.position);
                if (!keyframe && _lastSent.TryGetValue(slot, out var last) && last == q) continue;
                _lastSent[slot] = q;
                writer.WriteValueSafe((byte)slot);
                writer.WriteValueSafe((short)q.x);
                writer.WriteValueSafe((short)q.y);
                writer.WriteValueSafe((short)q.z);
                count++;
            }
            _tick++;
            if (count == 0) return;

            var end = writer.Position;
            writer.Seek(countPos);
            writer.WriteValueSafe(count);
            writer.Seek(end);
            LastPacketBytes = end;
            _nm.CustomMessagingManager.SendNamedMessageToAll(MessageName, writer, NetworkDelivery.Unreliable);
        }

        static Vector3Int Quantize(Vector3 p) => new(
            Mathf.Clamp(Mathf.RoundToInt(p.x * CmPerMeter), short.MinValue, short.MaxValue),
            Mathf.Clamp(Mathf.RoundToInt(p.y * CmPerMeter), short.MinValue, short.MaxValue),
            Mathf.Clamp(Mathf.RoundToInt(p.z * CmPerMeter), short.MinValue, short.MaxValue));

        // --- istemci ---

        void OnSnapshot(ulong sender, FastBufferReader reader)
        {
            var now = Time.time;
            reader.ReadValueSafe(out ushort tick);

            var real = Time.realtimeSinceStartup;
            if (_lastTick.HasValue)
            {
                var gap = (ushort)(tick - _lastTick.Value);
                if (gap is > 0 and < 1000) // sıra dışı/yinelenen paketleri sayma
                {
                    _ticksExpected += gap;
                    _ticksReceived++;
                    var dt = real - _lastArrival;
                    _arrivals++;
                    _arrivalSum += dt;
                    _arrivalSqSum += dt * dt;
                    _lastTick = tick;
                    _lastArrival = real;
                }
            }
            else
            {
                _lastTick = tick;
                _lastArrival = real;
            }
            reader.ReadValueSafe(out byte count);
            for (var i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out byte slot);
                reader.ReadValueSafe(out short x);
                reader.ReadValueSafe(out short y);
                reader.ReadValueSafe(out short z);
                var p = new Vector3(x, y, z) / CmPerMeter;

                if (!_buffers.TryGetValue(slot, out var buf)) _buffers[slot] = buf = new List<(float, Vector3)>(8);

                if (buf.Count > 0)
                {
                    var (lastT, lastP) = buf[^1];
                    // Işınlanma (ölüm/doğma): ara değer bulmadan atla
                    if ((p - lastP).sqrMagnitude > TeleportDistance * TeleportDistance) buf.Clear();
                    // Duran kafa yeniden hareket ediyor: boşluğu son konumla doldur, eski noktadan süzülmesin
                    else if (now - lastT > _sendInterval * 1.5f) buf.Add((now - _sendInterval, lastP));
                }
                buf.Add((now, p));
                if (buf.Count > 8) buf.RemoveRange(0, buf.Count - 8);
            }
        }

        void Update()
        {
            if (_server || _nm == null || !_nm.IsConnectedClient) return;
            var renderTime = Time.time - InterpDelay;

            foreach (var (slot, buf) in _buffers)
            {
                var head = Head.BySlot(slot);
                if (head == null || buf.Count == 0) continue;
                head.transform.position = Sample(buf, renderTime);

                // Tampon boşalması: yakın zamanda hareket eden kafa için gösterim zamanı en yeni noktayı geçti
                var newest = buf[^1].t;
                if (buf.Count >= 2 && Time.time - newest < 0.5f && buf[^1].p != buf[^2].p)
                {
                    _renderSamples++;
                    if (renderTime > newest) _underruns++;
                }
            }
        }

        static Vector3 Sample(List<(float t, Vector3 p)> buf, float time)
        {
            if (time <= buf[0].t) return buf[0].p;
            for (var i = 1; i < buf.Count; i++)
            {
                if (time > buf[i].t) continue;
                var (t0, p0) = buf[i - 1];
                var (t1, p1) = buf[i];
                return Vector3.Lerp(p0, p1, (time - t0) / Mathf.Max(t1 - t0, 0.0001f));
            }
            return buf[^1].p; // en yeni noktayı geçtik: ileri tahmin yok, beklet
        }
    }
}
