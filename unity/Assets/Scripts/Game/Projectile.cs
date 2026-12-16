using System.Collections.Generic;
using Knockheads.Net;
using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Kafa ile aynı boyutta küre mermi (YGD FZK-FR-010). Ağ nesnesi değildir (TAK-003 optimizasyonu):
    /// sunucu kendi kopyasını simüle eder ve atış, sekme, bitiş olaylarını sunucu zamanıyla damgalayıp atıcının
    /// <see cref="Head"/> RPC'leriyle istemcilere yollar. Hasar ve sekme sayısı yalnız sunucuda hesaplanır.
    /// İstemci her olayı geliş anında değil, gösterim saati (<see cref="NetClock.Render"/>) olayın zamanına
    /// geldiğinde uygular; aradaki farkı balistik olarak ileri sarar (TAK-012 gecikme telafisi).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class Projectile : MonoBehaviour
    {
        const float ClientGrace = 1.5f; // bitiş olayı kaybolursa istemci kopyası en geç bu kadar sonra silinir

        public static readonly Dictionary<ushort, Projectile> Active = new();

        /// <summary>Fizik katmanları (adsız katman numaraları; TagManager'a dokunmadan).</summary>
        public static class Layers
        {
            public const int ClientProjectile = 8;
            public const int Ground = 10;
            public const int ServerProjectile = 9;
            public const int HeadBarrier = 11; // dış duvarların üstündeki görünmez sınır: yalnız kafaları durdurur

            /// <summary>Işın ve küre sorgularında görünmez sınırı saymamak için.</summary>
            public const int NoBarrier = ~(1 << HeadBarrier);

            /// <summary>Sunucu ve istemcide alan kurulurken çağrılır: mermiler görünmez sınıra çarpmaz.</summary>
            public static void ConfigureBarrier()
            {
                Physics.IgnoreLayerCollision(ServerProjectile, HeadBarrier, true);
                Physics.IgnoreLayerCollision(ClientProjectile, HeadBarrier, true);
            }

            /// <summary>İstemcide bir kez çağrılır: yerel mermi yalnız zemin katmanıyla çarpışır.</summary>
            public static void ConfigureClient()
            {
                for (var l = 0; l < 32; l++) Physics.IgnoreLayerCollision(ClientProjectile, l, l != Ground);
            }
        }
        public static int AliveCount => Active.Count;

        // istemci: sekme düzeltmesi uygulandığında yerel kopya sunucunun aynı andaki konumundan ne kadar uzaktaydı
        public static int Corrections { get; private set; }
        public static double CorrectionErrorSum { get; private set; }
        public static float CorrectionErrorMax { get; private set; }

        // tanı: hata, sunucudaki çarpma türüne (0 kafa, 1 engel/duvar, 2 mermi) ve önceki düzeltmenin kaybına göre
        public const byte KindHead = 0, KindObstacle = 1, KindProjectile = 2, KindDrift = 3;
        static readonly int[] KindCount = new int[4];
        static readonly double[] KindErrSum = new double[4];
        static readonly float[] KindErrMax = new float[4];

        /// <summary>Sunucu: çarpma olayı olmadan yatay hız bu kadar değişirse (itilme, kayan temas) düzeltme gönderilir.</summary>
        const float DriftThreshold = 1f;
        static int _afterLossCount, _bigErrors, _bigLogged, _late;
        static double _lateSum;
        static double _afterLossErrSum;
        static int _clientProjectileContacts, _clientObstacleContacts;

        public static string DiagnosticSummary()
        {
            string K(int k) => KindCount[k] == 0 ? "0" : $"{KindCount[k]}/{KindErrSum[k] / KindCount[k]:0.00}/{KindErrMax[k]:0.0}";
            var lossAvg = _afterLossCount > 0 ? _afterLossErrSum / _afterLossCount : 0;
            return $"err_by_kind(n/avg/max) head={K(KindHead)} obstacle={K(KindObstacle)} projectile={K(KindProjectile)} drift={K(KindDrift)} " +
                   $"after_loss={_afterLossCount}/{lossAvg:0.00} big_errors(>5m)={_bigErrors} " +
                   $"late(>1 adım)={_late}/{(_late > 0 ? _lateSum / _late * 1000 : 0):0}ms " +
                   $"client_contacts projectile={_clientProjectileContacts} obstacle={_clientObstacleContacts}";
        }

        Rigidbody _rb;
        Collider _collider;
        Renderer _renderer;
        Transform _egg; // tavuk teması: kürenin yerine yumurta görünür (FZK-FR-080)
        Color _shell;
        Head _shooter;
        ushort _id;
        bool _authoritative;
        byte _ammo; // AmmoConfig indeksi
        AmmoType Ammo => AmmoConfig.Types[_ammo];
        int _bounces;
        float _dieAt;
        bool _hasHit;

        // istemci zaman çizgisi
        bool _started, _serverEnded;
        double _startTime, _endTime = double.MaxValue;
        Vector3 _startPos, _startVel;
        readonly List<(double t, Vector3 p, Vector3 v, byte kind, byte seq)> _pending = new();
        byte _lastSeq;          // istemci: son uygulanan düzeltmenin sıra numarası
        byte _sentSeq;          // sunucu: gönderilen düzeltme sayısı
        Vector3 _lastVel;       // sunucu: önceki adımdaki hız (sürüklenme denetimi)
        bool _hasLastVel, _eventThisStep;
        int _clientContactsSinceCorrection;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _collider = GetComponent<Collider>();
            _renderer = GetComponent<Renderer>();
        }

        /// <summary>Sunucu: mermiyi hemen başlat.</summary>
        public void Launch(ushort id, Head shooter, Vector3 velocity, byte ammo)
        {
            Init(id, shooter, ammo, true);
            gameObject.layer = Layers.ServerProjectile;
            _rb.linearVelocity = velocity;
        }

        /// <summary>İstemci: mermi, gösterim saati atış zamanına gelince görünür.</summary>
        public void LaunchClient(ushort id, Head shooter, Vector3 position, Vector3 velocity, byte ammo, double fireTime)
        {
            Init(id, shooter, ammo, false);
            _startTime = fireTime;
            _endTime = fireTime + GameConfig.ProjectileLifetime; // ömrü dolanı istemci kendisi siler (bitiş olayı gitmez)
            _startPos = position;
            _startVel = velocity;
            SetVisible(false);

            // Yerel kopya yalnız zemine çarpar. Kafa, engel, duvar ve mermi sekmelerini sunucunun zaman damgalı olayı
            // belirler: yerel çarpışmalar sunucudakilerle aynı anda olmadığından yörüngeyi ayırıyordu (TAK-012 tanısı).
            gameObject.layer = Layers.ClientProjectile;
        }

        void Init(ushort id, Head shooter, byte ammo, bool authoritative)
        {
            _id = id;
            _shooter = shooter;
            _ammo = (byte)Mathf.Clamp(ammo, 0, AmmoConfig.Count - 1);
            _authoritative = authoritative;
            _rb.mass *= Ammo.MassMultiplier;
            if (!authoritative && _renderer != null && Ammo.Tint != Color.white) _renderer.material.color = Ammo.Tint;
            if (!authoritative && Theme.IsChicken) MakeEgg();
            _dieAt = Time.time + GameConfig.ProjectileLifetime + (authoritative ? 0f : ClientGrace);
            Active[id] = this;
        }

        /// <summary>İstemci: sunucunun sekme anındaki durumu; gösterim saati o ana gelince uygulanır.</summary>
        public void QueueCorrection(double time, Vector3 position, Vector3 velocity, byte kind, byte seq)
        {
            if (seq <= _lastSeq && _lastSeq != 0) return; // ikinci kopya ya da eski
            foreach (var pending in _pending) if (pending.seq == seq) return;
            var i = _pending.Count;
            while (i > 0 && _pending[i - 1].t > time) i--; // güvenilmez teslimde sıra bozulabilir
            _pending.Insert(i, (time, position, velocity, kind, seq));
        }

        public void QueueEnd(double time)
        {
            if (time < _endTime) _serverEnded = true; // çarpmayla bitti (ömür dolması olay göndermez)
            _endTime = System.Math.Min(_endTime, time);
        }

        /// <summary>İstemci: sunucunun bildirdiği çarpmanın sesi (GNL-FR-050).</summary>
        void ImpactSound(byte kind, Vector3 at, float speed)
        {
            var volume = Mathf.Clamp(0.35f + speed / 25f, 0.35f, 1f);
            var pitch = _ammo == AmmoConfig.Heavy ? 0.8f : 1f;
            switch (kind)
            {
                case KindHead: SoundFx.Play(SoundFx.Kind.HitHead, at, volume, pitch); break;
                case KindObstacle: SoundFx.Play(SoundFx.Kind.HitWall, at, volume, pitch); break;
                case KindProjectile: SoundFx.Play(SoundFx.Kind.HitProjectile, at, volume, pitch); break;
            }
        }

        /// <summary>İstemci: sunucuda çarpmayla biten merminin sesi; çarptığı yer olay türünü taşımaz, yakındaki kafaya bakılır.</summary>
        void EndSound()
        {
            var at = _rb.position;
            var nearHead = false;
            foreach (var h in Head.All)
                if (h != null && h.Alive.Value && h != _shooter && (h.transform.position - at).sqrMagnitude < 1.3f * 1.3f) { nearHead = true; break; }
            if (_egg != null)
            {
                SoundFx.Play(SoundFx.Kind.EggCrack, at, 0.9f);
                if (nearHead) SoundFx.Play(SoundFx.Kind.HitHead, at, 0.45f, 1.2f);
                return;
            }
            ImpactSound(nearHead ? KindHead : KindObstacle, at, _rb.linearVelocity.magnitude);
        }

        void FixedUpdate()
        {
            if (_authoritative)
            {
                if (Time.time >= _dieAt) { Remove(); return; } // ömür: istemci kendisi bilir
                DriftCheck();
                return;
            }

            if (Time.time >= _dieAt) { Remove(); return; }
            var now = NetClock.Render;

            if (!_started)
            {
                if (now < _startTime) return;
                var (p, v) = Ballistic(_startPos, _startVel, System.Math.Max(0, now - _startTime));
                _rb.isKinematic = false;
                _rb.position = p;
                transform.position = p;
                _rb.linearVelocity = v;
                SetVisible(true);
                _started = true;
                if (_shooter != null) _shooter.GetComponentInChildren<FaceAnimator>()?.Flap();
                // GNL-FR-050: atış sesi, görselle aynı anda (gösterim saati)
                var shotKind = _egg != null ? SoundFx.Kind.EggShot
                    : _ammo == AmmoConfig.Heavy ? SoundFx.Kind.HeavyShot : SoundFx.Kind.Shot;
                SoundFx.Play(shotKind, p, _shooter != null && _shooter.IsOwner ? 0.9f : 0.75f);
            }

            while (_pending.Count > 0 && _pending[0].t <= now)
            {
                var c = _pending[0];
                _pending.RemoveAt(0);
                var (p, v) = Ballistic(c.p, c.v, now - c.t);
                // Gerçek sapma: yerel kopyayı sekme anına geri sar ve sunucunun o andaki konumuyla karşılaştır.
                // (Düzeltme ancak sonraki fizik adımında uygulanabildiği için bu aradaki düz uçuş sapmaya sayılmaz.)
                var lag = now - c.t;
                var (back, _) = Ballistic(_rb.position, _rb.linearVelocity, -lag);
                var error = Vector3.Distance(back, c.p);
                if (lag > Time.fixedDeltaTime * 1.5) { _late++; _lateSum += lag; }
                Corrections++;
                CorrectionErrorSum += error;
                if (error > CorrectionErrorMax) CorrectionErrorMax = error;

                var k = System.Math.Min((int)c.kind, 3);
                KindCount[k]++;
                KindErrSum[k] += error;
                if (error > KindErrMax[k]) KindErrMax[k] = error;
                var lostBefore = c.seq != (byte)(_lastSeq + 1);
                if (lostBefore) { _afterLossCount++; _afterLossErrSum += error; }
                if (error > 5f)
                {
                    _bigErrors++;
                    if (_bigLogged++ < 15)
                        Debug.Log($"[Diag] büyük hata {error:0.0} m, tür {c.kind}, sıra {c.seq} (önceki {_lastSeq}), " +
                                  $"mermi yaşı {now - _startTime:0.00} sn, mühimmat {Ammo.Name}, düzeltmeden beri yerel temas {_clientContactsSinceCorrection}, " +
                                  $"yerel {_rb.position:F1} sunucu {p:F1}");
                }
                _lastSeq = c.seq;
                _clientContactsSinceCorrection = 0;
                ImpactSound(c.kind, p, c.v.magnitude);
                _rb.position = p;
                _rb.linearVelocity = v;
            }

            if (now >= _endTime) Remove();
        }

        /// <summary>İstemci: küre görselini yumurtayla değiştir; uzun ekseni uçuş yönüne döner.</summary>
        void MakeEgg()
        {
            _shell = Ammo.Tint == Color.white ? EggSplat.Shell : Color.Lerp(EggSplat.Shell, Ammo.Tint, 0.45f);
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            DestroyImmediate(go.GetComponent<Collider>());
            go.name = "Egg";
            _egg = go.transform;
            _egg.SetParent(transform, false);
            _egg.localScale = new Vector3(0.8f, 1.05f, 0.8f);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = FaceBuilder.Mat(_shell);
            _renderer.enabled = false;
            _renderer = r; // görünürlük artık yumurtada
        }

        void LateUpdate()
        {
            if (_egg == null) return;
            var v = _rb.linearVelocity;
            if (v.sqrMagnitude > 0.5f)
                _egg.rotation = Quaternion.LookRotation(v) * Quaternion.Euler(90f, Time.time * 200f % 360f, 0f);
        }

        /// <summary>Çarpışmasız kısa ileri sarma (dt genelde bir iki fizik adımı).</summary>
        static (Vector3 p, Vector3 v) Ballistic(Vector3 p, Vector3 v, double dt)
        {
            var t = (float)dt;
            var g = Physics.gravity;
            var np = p + v * t + 0.5f * t * t * g;
            var nv = v + g * t;
            // İleri sararken zeminin altına inme (geç gelen düzeltmede mermi zemini delip düşüyordu)
            if (t > 0f && np.y < Radius)
            {
                np.y = Radius + (Radius - np.y) * Bounciness;
                if (nv.y < 0f) nv.y = -nv.y * Bounciness;
            }
            return (np, nv);
        }

        const float Radius = 0.5f;      // zemin üst yüzeyi y = 0
        const float Bounciness = 0.8f;  // Projectile.physicMaterial ile aynı

        void SetVisible(bool visible)
        {
            _renderer.enabled = visible;
            _collider.enabled = visible;
            _rb.isKinematic = !visible;
        }

        void OnCollisionEnter(Collision collision)
        {
            if (!_authoritative)
            {
                // zemine sert düşüş: hafif "tok" (zemin teması istemcide yerel hesaplanır)
                if (_started && collision.collider.TryGetComponent<GroundZone>(out _) && Mathf.Abs(collision.relativeVelocity.y) > 4f)
                    SoundFx.Play(SoundFx.Kind.HitWall, _rb.position, 0.3f, 0.75f);
                if (collision.collider.TryGetComponent<Projectile>(out _)) { _clientProjectileContacts++; _clientContactsSinceCorrection++; }
                else if (!collision.collider.TryGetComponent<GroundZone>(out _)) { _clientObstacleContacts++; _clientContactsSinceCorrection++; }
                return;
            }

            if (!_hasHit && collision.collider.TryGetComponent<Head>(out var head) && head != _shooter)
            {
                _hasHit = true; // bir mermi en fazla bir kez hasar verir; itme fizikle devam eder
                head.TakeHit(_shooter, Ammo.Damage);
            }

            // Zemin teması sekme sayılmaz (mermi zeminde kayar/zıplar); istemcide de aynı hesaplanır, düzeltme gitmez.
            // Sekme sınırı yalnız kafa, engel, duvar ve mermi çarpmaları için.
            if (collision.collider.TryGetComponent<GroundZone>(out _)) return;

            // tavuk teması: yumurta ilk çarpmada kırılır, sekmez (FZK-FR-080)
            if (Theme.IsChicken || ++_bounces > Ammo.MaxBounces) End();
            else if (_shooter != null)
            {
                _eventThisStep = true;
                var kind = collision.collider.TryGetComponent<Head>(out _) ? KindHead
                    : collision.collider.TryGetComponent<Projectile>(out _) ? KindProjectile : KindObstacle;
                HeadSync.QueueBounce(_id, kind, ++_sentSeq, _ammo, _rb.position, _rb.linearVelocity, NetClock.Now);
            }
        }

        /// <summary>
        /// Sunucu: kafa ya da mermiyle temas sürerken itilme yeni çarpma olayı üretmez; sürtünmesiz mermi bu itmeyi
        /// koruyacağı için istemci kopyası ayrışır. Önceki adımda olay gönderilmediyse ve yatay hız belirgin değiştiyse
        /// düzeltme gönder (sekme sayılmaz). Zemin sürtünmesiz olduğundan zemin teması yatay hızı değiştirmez.
        /// </summary>
        void DriftCheck()
        {
            var v = _rb.linearVelocity;
            if (_hasLastVel && !_eventThisStep && _shooter != null)
            {
                var dx = v.x - _lastVel.x;
                var dz = v.z - _lastVel.z;
                if (dx * dx + dz * dz > DriftThreshold * DriftThreshold)
                    HeadSync.QueueBounce(_id, KindDrift, ++_sentSeq, _ammo, _rb.position, v, NetClock.Now);
            }
            _lastVel = v;
            _hasLastVel = true;
            _eventThisStep = false;
        }

        void End()
        {
            HeadSync.QueueEnd(_id, NetClock.Now); // yalnız sekme sınırıyla biten mermi
            Remove();
        }

        public void Remove()
        {
            if (!_authoritative && _started && _serverEnded) EndSound();
            if (!_authoritative && _started && _egg != null) EggSplat.Spawn(_rb.position, _rb.linearVelocity, _shell);
            if (Active.TryGetValue(_id, out var p) && p == this) Active.Remove(_id);
            Destroy(gameObject);
        }
    }
}
