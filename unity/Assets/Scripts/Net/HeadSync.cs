using System.Collections.Generic;
using Knockheads.Game;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Knockheads.Net
{
    /// <summary>
    /// Sunucudan her istemciye, her tick'te tek, sıkıştırılmış ve güvenilmez bir mesaj (TAK-003 optimizasyon 2, bant iyileştirmesi):
    /// <code>
    /// [ushort tick]
    /// [byte n] n × kafa: [byte slot][short x,y,z cm]           — yalnız hareket edenler, her 10 tick'te hepsi
    /// [byte var]  varsa sahip durumu: [ushort girdi sırası][short x,y,z cm][short vx,vy,vz cm/sn][byte canlı]
    /// [byte m] m × mermi olayı: [byte tür|ağır|çarpma türü][ushort id][short zaman ms (tick'e göre)] + türe göre:
    ///     atış:  [byte atıcı slot][short x,y,z cm][short vx,vy,vz cm/sn]
    ///     sekme: [byte sıra][short x,y,z cm][short vx,vy,vz cm/sn]
    ///     bitiş: (yok)  — yalnız sekme sınırıyla biten mermi; ömrü dolanı istemci kendisi siler
    /// </code>
    /// Mermi olayları art arda iki pakette gönderilir: tek paket kaybı anında telafi edilir, garantili teslimin
    /// yeniden gönderim gecikmesi olmaz. İki paket birden kaybolursa (≈ kayıp²) istemci ilk sekme olayından mermiyi
    /// yeniden kurar. Tick NGO'nun sunucu tick'idir; istemci her şeyi <see cref="NetClock.Render"/> anına göre gösterir.
    /// </summary>
    public sealed class HeadSync : MonoBehaviour
    {
        const string MessageName = "kh.tick";
        const int KeyframeEvery = 10;
        const float CmPerMeter = 100f;
        const float TeleportDistance = 5f;
        const int MaxPacketBytes = 1100; // UTP güvenilmez yük sınırının altında; artan olaylar sonraki tick'e kalır

        const byte EventFire = 0, EventBounce = 1, EventEnd = 2;

        public MatchManager Match { get; set; }

        NetworkManager _nm;
        bool _server;
        readonly Dictionary<int, Vector3Int> _lastSent = new();
        double _sendInterval = 1.0 / 30;

        public static int LastPacketBytes { get; private set; }

        // --- sunucu: mermi olayları ---

        struct ProjectileEvent
        {
            public byte Type, Kind, Seq, ShooterSlot;
            public bool Heavy;
            public ushort Id;
            public double Time;
            public Vector3Int Pos, Vel;
        }

        static HeadSync _serverInstance;
        readonly List<ProjectileEvent> _pending = new();   // henüz gönderilmedi
        readonly List<ProjectileEvent> _resend = new();    // geçen tick gönderildi, bir kez daha gidecek

        public static void QueueFire(ushort id, int shooterSlot, Vector3 pos, Vector3 vel, bool heavy, double time) =>
            _serverInstance?._pending.Add(new ProjectileEvent
            {
                Type = EventFire, Id = id, ShooterSlot = (byte)shooterSlot, Heavy = heavy, Time = time,
                Pos = Quantize(pos), Vel = Quantize(vel),
            });

        public static void QueueBounce(ushort id, byte kind, byte seq, bool heavy, Vector3 pos, Vector3 vel, double time) =>
            _serverInstance?._pending.Add(new ProjectileEvent
            {
                Type = EventBounce, Id = id, Kind = kind, Seq = seq, Heavy = heavy, Time = time,
                Pos = Quantize(pos), Vel = Quantize(vel),
            });

        public static void QueueEnd(ushort id, double time) =>
            _serverInstance?._pending.Add(new ProjectileEvent { Type = EventEnd, Id = id, Time = time });

        // --- sunucu: bölüm başına bant ölçümü (istemci başına) ---

        static long _bytesHeader, _bytesHeads, _bytesOwner, _bytesFire, _bytesBounce, _bytesEnd, _packets;
        static double _clientSeconds;
        static int _eventsDeferred;

        public static string BandwidthSummary()
        {
            if (_clientSeconds <= 0) return "[Bandwidth] veri yok";
            string K(long b) => $"{b * 8 / 1000.0 / _clientSeconds:0.0}";
            var total = _bytesHeader + _bytesHeads + _bytesOwner + _bytesFire + _bytesBounce + _bytesEnd;
            return $"[Bandwidth] kbps/istemci yük={K(total)} başlık={K(_bytesHeader)} kafalar={K(_bytesHeads)} sahip={K(_bytesOwner)} " +
                   $"atış={K(_bytesFire)} sekme={K(_bytesBounce)} bitiş={K(_bytesEnd)} paket_ort={(double)total / System.Math.Max(1, _packets):0}B " +
                   $"ertelenen_olay={_eventsDeferred}";
        }

        // --- istemci ---

        readonly Dictionary<int, List<(double t, Vector3 p)>> _buffers = new();
        readonly Dictionary<ushort, float> _seenFire = new();  // yinelenen atış olayı ve biten mermiyi yeniden kurmama
        readonly Dictionary<ushort, float> _ended = new();
        float _nextCleanup;

        int _ticksExpected, _ticksReceived, _arrivals;
        int? _lastTick;
        float _lastArrival;
        double _arrivalSum, _arrivalSqSum;
        long _renderSamples, _underruns;
        public static int RebuiltFromBounce { get; private set; }

        public string ClientSummary()
        {
            var loss = _ticksExpected > 0 ? 100.0 * (1 - (double)_ticksReceived / _ticksExpected) : 0;
            var mean = _arrivals > 0 ? _arrivalSum / _arrivals : 0;
            var jitter = _arrivals > 1 ? System.Math.Sqrt(System.Math.Max(0, _arrivalSqSum / _arrivals - mean * mean)) : 0;
            var underrun = _renderSamples > 0 ? 100.0 * _underruns / _renderSamples : 0;
            return $"snap_loss={loss:0.0}% arrival_ms={mean * 1000:0.0} arrival_jitter_ms={jitter * 1000:0.0} underrun={underrun:0.0}% " +
                   $"proj_rebuilt={RebuiltFromBounce}";
        }

        public void StartServer(NetworkManager nm, uint tickRate)
        {
            _nm = nm;
            _server = true;
            _serverInstance = this;
            _sendInterval = 1.0 / tickRate;
            _nm.NetworkTickSystem.Tick += OnServerTick;
        }

        public void StartClient(NetworkManager nm, uint tickRate)
        {
            _nm = nm;
            _sendInterval = 1.0 / tickRate;
            _nm.CustomMessagingManager.RegisterNamedMessageHandler(MessageName, OnPacket);
        }

        void OnDestroy()
        {
            if (_serverInstance == this) _serverInstance = null;
            if (_nm == null) return;
            if (_server && _nm.NetworkTickSystem != null) _nm.NetworkTickSystem.Tick -= OnServerTick;
            if (!_server && _nm.CustomMessagingManager != null) _nm.CustomMessagingManager.UnregisterNamedMessageHandler(MessageName);
        }

        // --- sunucu ---

        readonly List<(byte slot, Vector3Int q)> _headsThisTick = new();
        readonly List<ProjectileEvent> _sendThisTick = new();

        void OnServerTick()
        {
            if (Match == null) return;
            var clients = _nm.ConnectedClientsIds;
            if (clients.Count == 0) { _pending.Clear(); _resend.Clear(); return; }

            var tick = _nm.ServerTime.Tick;
            var tickTime = tick * _sendInterval;

            // Kafalar: bir kez hesapla, her istemciye aynısı
            var keyframe = tick % KeyframeEvery == 0;
            var heads = Match.Heads;
            _headsThisTick.Clear();
            for (var slot = 0; slot < heads.Count; slot++)
            {
                var q = Quantize(heads[slot].transform.position);
                if (!keyframe && _lastSent.TryGetValue(slot, out var last) && last == q) continue;
                _lastSent[slot] = q;
                _headsThisTick.Add(((byte)slot, q));
            }

            // Olaylar: geçen tick'tekilerin ikinci kopyası + yeniler (bütçe aşılırsa yeniler sonraki tick'e kalır)
            var headBytes = 3 + _headsThisTick.Count * 7;
            var budget = MaxPacketBytes - headBytes - 16 - 1;
            _sendThisTick.Clear();
            var used = 0;
            foreach (var e in _resend) { if (used + EventSize(e) > budget) break; _sendThisTick.Add(e); used += EventSize(e); }
            var sentNew = 0;
            foreach (var e in _pending) { if (used + EventSize(e) > budget) break; _sendThisTick.Add(e); used += EventSize(e); sentNew++; }
            _resend.Clear();
            for (var i = 0; i < sentNew; i++) _resend.Add(_pending[i]);
            _pending.RemoveRange(0, sentNew);
            _eventsDeferred += _pending.Count;

            foreach (var clientId in clients)
            {
                using var writer = new FastBufferWriter(MaxPacketBytes + 64, Allocator.Temp);
                writer.WriteValueSafe((ushort)tick);
                _bytesHeader += 2;

                var start = writer.Position;
                writer.WriteValueSafe((byte)_headsThisTick.Count);
                foreach (var (slot, q) in _headsThisTick)
                {
                    writer.WriteValueSafe(slot);
                    WriteVec(writer, q);
                }
                _bytesHeads += writer.Position - start;

                start = writer.Position;
                var own = OwnedHead(clientId);
                writer.WriteValueSafe((byte)(own != null ? 1 : 0));
                if (own != null)
                {
                    writer.WriteValueSafe((ushort)own.LastAppliedSeq);
                    WriteVec(writer, Quantize(own.transform.position));
                    WriteVec(writer, Quantize(own.Velocity));
                    writer.WriteValueSafe((byte)(own.Alive.Value ? 1 : 0));
                }
                _bytesOwner += writer.Position - start;

                writer.WriteValueSafe((byte)_sendThisTick.Count);
                _bytesHeader += 1;
                foreach (var e in _sendThisTick)
                {
                    start = writer.Position;
                    writer.WriteValueSafe((byte)(e.Type | (e.Heavy ? 4 : 0) | (e.Kind << 3)));
                    writer.WriteValueSafe(e.Id);
                    var offsetMs = System.Math.Clamp((int)System.Math.Round((e.Time - tickTime) * 1000), short.MinValue, short.MaxValue);
                    writer.WriteValueSafe((short)offsetMs);
                    if (e.Type == EventFire) writer.WriteValueSafe(e.ShooterSlot);
                    else if (e.Type == EventBounce) writer.WriteValueSafe(e.Seq);
                    if (e.Type != EventEnd)
                    {
                        WriteVec(writer, e.Pos);
                        WriteVec(writer, e.Vel);
                    }
                    var size = writer.Position - start;
                    if (e.Type == EventFire) _bytesFire += size;
                    else if (e.Type == EventBounce) _bytesBounce += size;
                    else _bytesEnd += size;
                }

                LastPacketBytes = writer.Position;
                _packets++;
                _nm.CustomMessagingManager.SendNamedMessage(MessageName, clientId, writer, NetworkDelivery.Unreliable);
            }
            _clientSeconds += clients.Count * _sendInterval;
        }

        static int EventSize(ProjectileEvent e) => e.Type == EventEnd ? 5 : 18;

        Head OwnedHead(ulong clientId)
        {
            foreach (var h in Match.Heads)
                if (!h.IsOwnedByServer && h.OwnerClientId == clientId) return h;
            return null;
        }

        static void WriteVec(FastBufferWriter w, Vector3Int q)
        {
            w.WriteValueSafe((short)q.x);
            w.WriteValueSafe((short)q.y);
            w.WriteValueSafe((short)q.z);
        }

        static Vector3 ReadVec(FastBufferReader r)
        {
            r.ReadValueSafe(out short x);
            r.ReadValueSafe(out short y);
            r.ReadValueSafe(out short z);
            return new Vector3(x, y, z) / CmPerMeter;
        }

        static Vector3Int Quantize(Vector3 p) => new(
            Mathf.Clamp(Mathf.RoundToInt(p.x * CmPerMeter), short.MinValue, short.MaxValue),
            Mathf.Clamp(Mathf.RoundToInt(p.y * CmPerMeter), short.MinValue, short.MaxValue),
            Mathf.Clamp(Mathf.RoundToInt(p.z * CmPerMeter), short.MinValue, short.MaxValue));

        // --- istemci ---

        void OnPacket(ulong sender, FastBufferReader reader)
        {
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

            // 16 bitlik tick'i istemcinin sunucu tick tahmini çevresinde aç
            var localTick = _nm.ServerTime.Tick;
            var fullTick = localTick + (short)(ushort)(tick - (ushort)localTick);
            var t = fullTick * _sendInterval;

            reader.ReadValueSafe(out byte count);
            for (var i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out byte slot);
                var p = ReadVec(reader);

                if (!_buffers.TryGetValue(slot, out var buf)) _buffers[slot] = buf = new List<(double, Vector3)>(8);
                if (buf.Count > 0)
                {
                    var (lastT, lastP) = buf[^1];
                    if (t <= lastT) continue; // sırası bozuk ya da yinelenen paket
                    // Işınlanma (ölüm/doğma): ara değer bulmadan atla
                    if ((p - lastP).sqrMagnitude > TeleportDistance * TeleportDistance) buf.Clear();
                    // Duran kafa yeniden hareket ediyor: boşluğu son konumla doldur, eski noktadan süzülmesin
                    else if (t - lastT > _sendInterval * 1.5) buf.Add((t - _sendInterval, lastP));
                }
                buf.Add((t, p));
                if (buf.Count > 8) buf.RemoveRange(0, buf.Count - 8);
            }

            reader.ReadValueSafe(out byte hasOwner);
            if (hasOwner != 0)
            {
                reader.ReadValueSafe(out ushort seq16);
                var pos = ReadVec(reader);
                var vel = ReadVec(reader);
                reader.ReadValueSafe(out byte alive);
                OwnerPrediction pred = null;
                foreach (var h in Head.All)
                    if (h.IsOwner && h.TryGetComponent(out pred)) break;
                if (pred != null)
                {
                    // 16 bitlik sırayı istemcinin son gönderdiği sıra çevresinde aç (sunucu ondan ileride olamaz)
                    var cur = pred.CurrentSeq;
                    var full = cur - (ushort)((ushort)cur - seq16);
                    pred.OnServerState(full, pos, vel, alive != 0);
                }
            }

            reader.ReadValueSafe(out byte events);
            for (var i = 0; i < events; i++)
            {
                reader.ReadValueSafe(out byte head);
                reader.ReadValueSafe(out ushort id);
                reader.ReadValueSafe(out short offsetMs);
                var type = (byte)(head & 3);
                var heavy = (head & 4) != 0;
                var kind = (byte)((head >> 3) & 3);
                var time = t + offsetMs / 1000.0;

                if (type == EventEnd)
                {
                    if (Projectile.Active.TryGetValue(id, out var ended)) ended.QueueEnd(time);
                    _ended[id] = Time.time;
                    continue;
                }

                reader.ReadValueSafe(out byte extra);
                var pos = ReadVec(reader);
                var vel = ReadVec(reader);

                if (type == EventFire)
                {
                    if (_seenFire.ContainsKey(id) || _ended.ContainsKey(id)) continue; // ikinci kopya
                    _seenFire[id] = Time.time;
                    Launch(id, Head.BySlot(extra), pos, vel, heavy, time);
                }
                else
                {
                    if (Projectile.Active.TryGetValue(id, out var p)) p.QueueCorrection(time, pos, vel, kind, extra);
                    else if (!_ended.ContainsKey(id) && !_seenFire.ContainsKey(id))
                    {
                        // Atış olayının iki kopyası da kayboldu: mermiyi bu sekmeden kur
                        _seenFire[id] = Time.time;
                        RebuiltFromBounce++;
                        Launch(id, null, pos, vel, heavy, time);
                    }
                }
            }

            if (Time.time >= _nextCleanup)
            {
                _nextCleanup = Time.time + 5f;
                Cleanup(_seenFire);
                Cleanup(_ended);
            }
        }

        static readonly List<ushort> Expired = new();

        static void Cleanup(Dictionary<ushort, float> map)
        {
            Expired.Clear();
            foreach (var (k, v) in map) if (Time.time - v > GameConfig.ProjectileLifetime + 5f) Expired.Add(k);
            foreach (var k in Expired) map.Remove(k);
        }

        static void Launch(ushort id, Head shooter, Vector3 pos, Vector3 vel, bool heavy, double time)
        {
            var prefab = shooter != null ? shooter.ProjectilePrefab : Head.All.Count > 0 ? Head.All[0].ProjectilePrefab : null;
            if (prefab == null) return;
            Instantiate(prefab, pos, Quaternion.identity).LaunchClient(id, shooter, pos, vel, heavy, time);
        }

        void Update()
        {
            if (_server || _nm == null || !_nm.IsConnectedClient) return;
            var renderTime = NetClock.Render;

            foreach (var (slot, buf) in _buffers)
            {
                var head = Head.BySlot(slot);
                if (head == null || buf.Count == 0 || head.IsOwner) continue; // kendi kafası tahminle yürür
                head.transform.position = Sample(buf, renderTime);

                // Tampon boşalması: yakın zamanda hareket eden kafa için gösterim zamanı en yeni noktayı geçti
                var newest = buf[^1].t;
                if (buf.Count >= 2 && renderTime - newest < 0.5 && buf[^1].p != buf[^2].p)
                {
                    _renderSamples++;
                    if (renderTime > newest) _underruns++;
                }
            }
        }

        static Vector3 Sample(List<(double t, Vector3 p)> buf, double time)
        {
            if (time <= buf[0].t) return buf[0].p;
            for (var i = 1; i < buf.Count; i++)
            {
                if (time > buf[i].t) continue;
                var (t0, p0) = buf[i - 1];
                var (t1, p1) = buf[i];
                return Vector3.Lerp(p0, p1, (float)((time - t0) / System.Math.Max(t1 - t0, 0.0001)));
            }
            return buf[^1].p; // en yeni noktayı geçtik: ileri tahmin yok, beklet
        }
    }
}
