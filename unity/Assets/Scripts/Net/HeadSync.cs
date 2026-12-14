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
    /// [byte n] n × kafa (bit düzeyinde): slot 5 | x 14 | z 14 (cm, ±81,9 m; 120 m harita için) | zeminde mi 1 [+ y 16 cm]
    ///          — yalnız hareket edenler, her 10 tick'te hepsi; zemindeki kafa 4 bayt
    /// [byte var]  varsa sahip durumu (bit): sıra 16 | konum 3×14 cm | hız 3×11 (5 cm/sn) | canlı 1
    /// [byte m] m × mermi olayı (bit): tür 2 | mühimmat 2 | çarpma türü 2 | id 16 | zaman 8 (2 ms, tick'e göre) + türe göre:
    ///     atış:  atıcı slot 8 | konum 3×14 cm (±81,9 m) | hız 3×11 (5 cm/sn, ±51 m/sn)   → 14 bayt
    ///     sekme: sıra 8 | konum | hız                                                     → 14 bayt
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
        const float VelUnitsPerMps = 20f;  // 5 cm/sn
        const int GroundYCm = 50;          // zemindeki kafanın merkez yüksekliği; bu değer gönderilmez
        const int TimeUnitMs = 2;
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
            public byte Type, Kind, Seq, ShooterSlot, Ammo;
            public ushort Id;
            public double Time;
            public Vector3Int Pos, Vel; // Pos cm, Vel 5 cm/sn birimi
        }

        static HeadSync _serverInstance;
        readonly List<ProjectileEvent> _pending = new();   // henüz gönderilmedi
        readonly List<ProjectileEvent> _resend = new();    // geçen tick gönderildi, bir kez daha gidecek

        public static void QueueFire(ushort id, int shooterSlot, Vector3 pos, Vector3 vel, byte ammo, double time) =>
            _serverInstance?._pending.Add(new ProjectileEvent
            {
                Type = EventFire, Id = id, ShooterSlot = (byte)shooterSlot, Ammo = ammo, Time = time,
                Pos = Quantize(pos), Vel = QuantizeVel(vel),
            });

        public static void QueueBounce(ushort id, byte kind, byte seq, byte ammo, Vector3 pos, Vector3 vel, double time) =>
            _serverInstance?._pending.Add(new ProjectileEvent
            {
                Type = EventBounce, Id = id, Kind = kind, Seq = seq, Ammo = ammo, Time = time,
                Pos = Quantize(pos), Vel = QuantizeVel(vel),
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
            var headBytes = 3 + _headsThisTick.Count * 7; // kafa başına ≤ 50 bit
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
                {
                    var bw = writer.EnterBitwiseContext();
                    foreach (var (slot, q) in _headsThisTick)
                    {
                        var ground = q.y == GroundYCm;
                        Bits(ref bw, slot, 5);
                        Signed(ref bw, q.x, 14);
                        Signed(ref bw, q.z, 14);
                        Bits(ref bw, ground ? 1u : 0u, 1);
                        if (!ground) Signed(ref bw, q.y, 16);
                    }
                    bw.Dispose();
                }
                _bytesHeads += writer.Position - start;

                start = writer.Position;
                var own = OwnedHead(clientId);
                writer.WriteValueSafe((byte)(own != null ? 1 : 0));
                if (own != null)
                {
                    var bw = writer.EnterBitwiseContext();
                    Bits(ref bw, own.LastAppliedSeq & 0xFFFF, 16);
                    WritePos(ref bw, Quantize(own.transform.position));
                    WriteVel(ref bw, QuantizeVel(own.Velocity));
                    Bits(ref bw, own.Alive.Value ? 1u : 0u, 1);
                    bw.Dispose();
                }
                _bytesOwner += writer.Position - start;

                writer.WriteValueSafe((byte)_sendThisTick.Count);
                _bytesHeader += 1;
                start = writer.Position;
                {
                    var bw = writer.EnterBitwiseContext();
                    foreach (var e in _sendThisTick)
                    {
                        Bits(ref bw, e.Type, 2);
                        Bits(ref bw, e.Ammo, 2); // mühimmat türü (AmmoConfig, en çok 4)
                        Bits(ref bw, e.Kind, 2);
                        Bits(ref bw, e.Id, 16);
                        Signed(ref bw, (int)System.Math.Round((e.Time - tickTime) * 1000 / TimeUnitMs), 8);
                        if (e.Type == EventEnd) continue;
                        Bits(ref bw, e.Type == EventFire ? e.ShooterSlot : e.Seq, 8);
                        WritePos(ref bw, e.Pos);
                        WriteVel(ref bw, e.Vel);
                    }
                    bw.Dispose();
                }
                // tür başına pay: bit düzeyinde iç içe olduğu için olay boyutundan hesaplanır
                foreach (var e in _sendThisTick)
                {
                    if (e.Type == EventFire) _bytesFire += 14;
                    else if (e.Type == EventBounce) _bytesBounce += 14;
                    else _bytesEnd += 4;
                }
                _bytesHeader += writer.Position - start - EventsBytes(_sendThisTick); // hizalama artığı

                LastPacketBytes = writer.Position;
                _packets++;
                _nm.CustomMessagingManager.SendNamedMessage(MessageName, clientId, writer, NetworkDelivery.Unreliable);
            }
            _clientSeconds += clients.Count * _sendInterval;
        }

        static int EventsBytes(List<ProjectileEvent> events)
        {
            var bits = 0;
            foreach (var e in events) bits += e.Type == EventEnd ? 30 : 113; // gerçek bit sayısı (bütçe EventSize ile)
            return (bits + 7) / 8;
        }

        // --- bit düzeyinde kodlama ---

        static void Bits(ref BitWriter bw, uint value, int bits)
        {
            bw.TryBeginWriteBits(bits);
            bw.WriteBits(value, (uint)bits);
        }

        /// <summary>İşaretli değer: aralığa kırpılır, ötelenerek yazılır.</summary>
        static void Signed(ref BitWriter bw, int value, int bits)
        {
            var half = 1 << (bits - 1);
            Bits(ref bw, (uint)(System.Math.Clamp(value, -half, half - 1) + half), bits);
        }

        static void WritePos(ref BitWriter bw, Vector3Int cm)
        {
            Signed(ref bw, cm.x, 14);
            Signed(ref bw, cm.y, 14);
            Signed(ref bw, cm.z, 14);
        }

        static void WriteVel(ref BitWriter bw, Vector3Int units)
        {
            Signed(ref bw, units.x, 11);
            Signed(ref bw, units.y, 11);
            Signed(ref bw, units.z, 11);
        }

        static uint ReadBits(ref BitReader br, int bits)
        {
            br.TryBeginReadBits((uint)bits);
            br.ReadBits(out ulong v, (uint)bits);
            return (uint)v;
        }

        static int ReadSigned(ref BitReader br, int bits) => (int)ReadBits(ref br, bits) - (1 << (bits - 1));

        static Vector3 ReadPos(ref BitReader br) =>
            new Vector3(ReadSigned(ref br, 14), ReadSigned(ref br, 14), ReadSigned(ref br, 14)) / CmPerMeter;

        static Vector3 ReadVel(ref BitReader br) =>
            new Vector3(ReadSigned(ref br, 11), ReadSigned(ref br, 11), ReadSigned(ref br, 11)) / VelUnitsPerMps;

        static Vector3Int QuantizeVel(Vector3 v) => new(
            Mathf.RoundToInt(v.x * VelUnitsPerMps), Mathf.RoundToInt(v.y * VelUnitsPerMps), Mathf.RoundToInt(v.z * VelUnitsPerMps));

        static int EventSize(ProjectileEvent e) => e.Type == EventEnd ? 4 : 15; // 30 / 113 bit, yukarı yuvarlanmış

        Head OwnedHead(ulong clientId)
        {
            foreach (var h in Match.Heads)
                if (!h.IsOwnedByServer && h.OwnerClientId == clientId) return h;
            return null;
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
            var heads = new (byte slot, Vector3 p)[count];
            {
                var br = reader.EnterBitwiseContext();
                for (var i = 0; i < count; i++)
                {
                    var slot = (byte)ReadBits(ref br, 5);
                    var x = ReadSigned(ref br, 14);
                    var z = ReadSigned(ref br, 14);
                    var y = ReadBits(ref br, 1) == 1 ? GroundYCm : ReadSigned(ref br, 16);
                    heads[i] = (slot, new Vector3(x, y, z) / CmPerMeter);
                }
                br.Dispose();
            }
            foreach (var (slot, p) in heads)
            {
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
                uint seq16;
                Vector3 pos, vel;
                bool alive;
                {
                    var br = reader.EnterBitwiseContext();
                    seq16 = ReadBits(ref br, 16);
                    pos = ReadPos(ref br);
                    vel = ReadVel(ref br);
                    alive = ReadBits(ref br, 1) == 1;
                    br.Dispose();
                }
                OwnerPrediction pred = null;
                foreach (var h in Head.All)
                    if (h.IsOwner && h.TryGetComponent(out pred)) break;
                if (pred != null)
                {
                    // 16 bitlik sırayı istemcinin son gönderdiği sıra çevresinde aç (sunucu ondan ileride olamaz)
                    var cur = pred.CurrentSeq;
                    var full = cur - (ushort)((ushort)cur - (ushort)seq16);
                    pred.OnServerState(full, pos, vel, alive);
                }
            }

            reader.ReadValueSafe(out byte events);
            {
                var br = reader.EnterBitwiseContext();
                for (var i = 0; i < events; i++)
                {
                    var type = (byte)ReadBits(ref br, 2);
                    var ammo = (byte)ReadBits(ref br, 2);
                    var kind = (byte)ReadBits(ref br, 2);
                    var id = (ushort)ReadBits(ref br, 16);
                    var time = t + ReadSigned(ref br, 8) * TimeUnitMs / 1000.0;

                    if (type == EventEnd)
                    {
                        if (Projectile.Active.TryGetValue(id, out var ended)) ended.QueueEnd(time);
                        _ended[id] = Time.time;
                        continue;
                    }

                    var extra = (byte)ReadBits(ref br, 8);
                    var pos = ReadPos(ref br);
                    var vel = ReadVel(ref br);

                    if (type == EventFire)
                    {
                        if (_seenFire.ContainsKey(id) || _ended.ContainsKey(id)) continue; // ikinci kopya
                        _seenFire[id] = Time.time;
                        Launch(id, Head.BySlot(extra), pos, vel, ammo, time);
                    }
                    else
                    {
                        if (Projectile.Active.TryGetValue(id, out var p)) p.QueueCorrection(time, pos, vel, kind, extra);
                        else if (!_ended.ContainsKey(id) && !_seenFire.ContainsKey(id))
                        {
                            // Atış olayının iki kopyası da kayboldu: mermiyi bu sekmeden kur
                            _seenFire[id] = Time.time;
                            RebuiltFromBounce++;
                            Launch(id, null, pos, vel, ammo, time);
                        }
                    }
                }
                br.Dispose();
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

        static void Launch(ushort id, Head shooter, Vector3 pos, Vector3 vel, byte ammo, double time)
        {
            var prefab = shooter != null ? shooter.ProjectilePrefab : Head.All.Count > 0 ? Head.All[0].ProjectilePrefab : null;
            if (prefab == null) return;
            Instantiate(prefab, pos, Quaternion.identity).LaunchClient(id, shooter, pos, vel, ammo, time);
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
