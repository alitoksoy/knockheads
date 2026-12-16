using System.Collections.Generic;
using Knockheads.Net;
using Unity.Netcode;
using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Oyuncunun kafası. Tüm hareket, atış ve hasar kararları sunucuda verilir (YTD ADR-002, ADR-008).
    /// Sahibi olan istemci sıra numaralı girdisini <see cref="SubmitInputsRpc"/> ile gönderir; sunucu girdileri kuyruğa alır,
    /// her fizik adımında birini uygular; hangi girdiyi uyguladığı ve kafanın durumu sahibine tick paketiyle gider
    /// (<see cref="HeadSync"/>) (istemci tahmini ve uzlaştırma için). Botlar doğrudan <see cref="SetInput"/> çağırır.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class Head : NetworkBehaviour
    {
        public readonly NetworkVariable<byte> Team = new();
        public readonly NetworkVariable<int> Hp = new(GameConfig.MaxHp);
        public readonly NetworkVariable<bool> Alive = new(true);
        public readonly NetworkVariable<byte> Slot = new(); // HeadSync paketindeki kısa kimlik
        public readonly NetworkVariable<byte> HeavyLeftNet = new(GameConfig.HeavyPerMatch);
        public readonly NetworkVariable<ushort> Kills = new();
        /// <summary>Yüz seçimi (KRK-FR-070, <see cref="Game.Look"/>); botlara rastgele verilir.</summary>
        public readonly NetworkVariable<ushort> Look = new();
        /// <summary>Şarjör durumu; yalnız sahibi okur (MHM-FR-060 göstergesi), botlarınki hiçbir istemciye gitmez.</summary>
        public readonly NetworkVariable<MagazineState> Magazine = new(default, NetworkVariableReadPermission.Owner);

        static readonly System.Collections.Generic.List<Head> Spawned = new();
        public static System.Collections.Generic.IReadOnlyList<Head> All => Spawned;

        /// <summary>Slot değeri ağdan sonradan gelebildiği için kayıt yerine arama (20 kafa için ucuz).</summary>
        public static Head BySlot(int slot)
        {
            foreach (var h in Spawned) if (h.Slot.Value == slot) return h;
            return null;
        }

        [SerializeField] Projectile projectilePrefab;

        Rigidbody _rb;
        Collider _collider;
        Vector2 _move;
        bool _jump;
        Movement.JumpState _jumpState; // KRK-FR-090
        public static int Jumps { get; private set; }
        // ölçüm: zıplamada kalkış noktasına göre en yüksek yükseliş ve alanın merkezinden en uzak konum (görünmez sınır)
        public static float MaxJumpRise { get; private set; }
        public static float MaxAbsXZ { get; private set; }
        float _jumpStartY = float.NaN;
        Vector3 _aim = Vector3.forward;
        float _pitch;
        bool _fire;
        int _weapon; // seçili mühimmat (AmmoConfig indeksi)
        float _protectedUntil;

        // sunucu: mühimmat türü başına şarjör (MHM-FR-050…060)
        readonly int[] _rounds = new int[AmmoConfig.Count];
        readonly double[] _nextShotAt = new double[AmmoConfig.Count];
        readonly double[] _reloadEnd = new double[AmmoConfig.Count];
        static int _shotsBlockedByMagazine;
        public static int ShotsFired { get; private set; }
        public static int ShotsBlocked => _shotsBlockedByMagazine;

        public MatchManager Match { get; set; }
        public Vector3 Velocity => _rb.linearVelocity;
        public bool IsProtected => Time.time < _protectedUntil;
        public int HeavyLeft => HeavyLeftNet.Value;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _collider = GetComponent<Collider>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) FillMagazines();
            // İstemcide fizik yok: konum HeadSync'ten gelir (TAK-003 optimizasyon 2)
            if (!IsServer)
            {
                _rb.isKinematic = true;
                ApplyTeamColor(0, Team.Value);
                Team.OnValueChanged += ApplyTeamColor;
                gameObject.AddComponent<HeadVisual>();
            }
            Spawned.Add(this);
        }

        public override void OnNetworkDespawn()
        {
            Team.OnValueChanged -= ApplyTeamColor;
            Spawned.Remove(this);
        }

        void ApplyTeamColor(byte _, byte team) =>
            GetComponent<Renderer>().material.color = GameConfig.TeamColors[team % GameConfig.TeamColors.Length];

        public void SetInput(Vector2 move, Vector3 aim, bool fire, int weapon, float pitchDeg = 0f, bool jump = false)
        {
            _jump = jump;
            _pitch = Mathf.Clamp(pitchDeg, 0f, GameConfig.MaxAimPitch);
            _move = Vector2.ClampMagnitude(move, 1f);
            if (aim.sqrMagnitude > 0.0001f) _aim = aim.normalized;
            _fire = fire;
            _weapon = weapon;
        }

        // --- oyuncu kontrolü (ADR-008: istemci tahmini ve sunucu uzlaştırması) ---

        const int MaxInputQueue = 4; // fazlası gecikme demek: en eskiler atılır

        readonly SortedDictionary<uint, InputFrame> _inputQueue = new();
        uint _lastAppliedSeq;
        InputFrame _lastInput;
        bool _hasPlayerInput;
        bool _buffering;

        /// <summary>Kuyruk boşalınca tüketime yeniden başlamak için gereken girdi sayısı (titreşim tamponu, -inputBuffer).</summary>
        public static int InputBufferTarget = 1;

        // sunucu ölçümleri (tüm oyuncu kafaları)
        static int _inputsApplied, _inputsStarved, _inputsDropped, _queueSamples;
        static long _queueLenSum;

        public static string InputSummary() =>
            $"[InputSummary] applied={_inputsApplied} starved={_inputsStarved} dropped={_inputsDropped} " +
            $"queue_avg={(_queueSamples > 0 ? (double)_queueLenSum / _queueSamples : 0):0.00}";

        /// <summary>Herhangi bir kafa üzerinden çağrılır; sunucu istemciye boştaki bir kafayı verir.</summary>
        [Rpc(SendTo.Server, RequireOwnership = false)]
        public void RequestControlRpc(byte desiredMap = 255, byte desiredTheme = 255, ushort look = 0, RpcParams rpcParams = default)
        {
            if (Match == null) return;
            var client = rpcParams.Receive.SenderClientId;
            if (desiredMap != 255) Match.RequestMap(client, desiredMap);
            if (desiredTheme != 255) Match.RequestTheme(client, desiredTheme);
            Match.AssignPlayer(client, look);
        }

        /// <summary>Girdi ve önceki iki girdi birlikte gönderilir; kaybolan paket sonrakiyle telafi edilir.</summary>
        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable)]
        public void SubmitInputsRpc(uint seq, InputFrame current, InputFrame previous1, InputFrame previous2, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || IsOwnedByServer) return;
            Enqueue(seq, current);
            if (seq >= 1) Enqueue(seq - 1, previous1);
            if (seq >= 2) Enqueue(seq - 2, previous2);
        }

        void Enqueue(uint seq, InputFrame frame)
        {
            if (seq == 0 || (_hasPlayerInput && seq <= _lastAppliedSeq)) return;
            _inputQueue.TryAdd(seq, frame);
        }

        /// <summary>Sunucu: son uygulanan girdinin sıra numarası; sahibine tick paketiyle gider (<see cref="HeadSync"/>).</summary>
        public uint LastAppliedSeq => _lastAppliedSeq;

        public Projectile ProjectilePrefab => projectilePrefab;

        public override void OnGainedOwnership()
        {
            if (IsServer)
            {
                // istemci ayrıldı, kafa bota döndü
                _inputQueue.Clear();
                _hasPlayerInput = false;
                SetInput(Vector2.zero, Vector3.forward, false, AmmoConfig.Basic);
            }
            else if (IsOwner && !TryGetComponent<OwnerPrediction>(out _))
            {
                gameObject.AddComponent<OwnerPrediction>();
                Debug.Log($"[Client] kafa {Slot.Value} kontrolümde (takım {Team.Value})");
            }
        }

        public override void OnLostOwnership()
        {
            if (!IsServer && TryGetComponent<OwnerPrediction>(out var prediction)) Destroy(prediction);
        }

        void ServerPlayerStep()
        {
            while (_inputQueue.Count > MaxInputQueue)
            {
                using var e = _inputQueue.Keys.GetEnumerator();
                e.MoveNext();
                _inputQueue.Remove(e.Current);
                _inputsDropped++;
            }

            _queueLenSum += _inputQueue.Count;
            _queueSamples++;

            if (_buffering && _inputQueue.Count >= InputBufferTarget) _buffering = false;

            if (!_buffering && _inputQueue.Count > 0)
            {
                using var e = _inputQueue.GetEnumerator();
                e.MoveNext();
                var (seq, frame) = (e.Current.Key, e.Current.Value);
                _inputQueue.Remove(seq);
                _lastAppliedSeq = seq;
                _lastInput = frame;
                _hasPlayerInput = true;
                _inputsApplied++;
            }
            else if (_hasPlayerInput)
            {
                if (Alive.Value) _inputsStarved++; // girdi yok ya da tampon doluyor: son girdi tekrarlanır (ölüyken istemci göndermez)
                if (_inputQueue.Count == 0) _buffering = true;
            }

            SetInput(_lastInput.Move, _lastInput.Aim, _lastInput.Fire, _lastInput.Weapon, _lastInput.AimPitch, _lastInput.Jump);
        }

        void FixedUpdate()
        {
            if (!IsServer || !IsSpawned) return;
            if (!IsOwnedByServer) ServerPlayerStep();
            if (!Alive.Value) return;

            // KRK-FR-090: yalnız bir şeyin üstündeyken; istemci tahmini aynı kuralı uygular (OwnerPrediction.Step)
            var v = _rb.linearVelocity;
            var vy = v.y;
            var pos = _rb.position;
            if (Movement.JumpStep(ref _jumpState, ref v, _jump, pos, _collider))
            {
                Jumps++;
                _jumpStartY = pos.y;
            }
            else if (!float.IsNaN(_jumpStartY))
            {
                MaxJumpRise = Mathf.Max(MaxJumpRise, pos.y - _jumpStartY);
                if (v.y < 0f && _jumpState.Cooldown == 0) _jumpStartY = float.NaN; // inişte ölçüm biter
            }
            MaxAbsXZ = Mathf.Max(MaxAbsXZ, Mathf.Max(Mathf.Abs(pos.x), Mathf.Abs(pos.z)));
            if (v.y != vy) _rb.linearVelocity = v;

            var delta = Movement.VelocityChange(_rb.linearVelocity, _move, Movement.GroundFactor(transform.position), Time.fixedDeltaTime);
            if (delta != Vector3.zero) _rb.AddForce(delta, ForceMode.VelocityChange);

            UpdateMagazines();
            if (_fire) TryFire();
        }

        void FillMagazines()
        {
            for (var t = 0; t < AmmoConfig.Count; t++)
            {
                _rounds[t] = AmmoConfig.Types[t].MagazineSize;
                _nextShotAt[t] = 0;
                _reloadEnd[t] = 0;
            }
            PublishMagazine();
        }

        /// <summary>Sunucu: doldurması biten şarjörü doldur.</summary>
        void UpdateMagazines()
        {
            var changed = false;
            for (var t = 0; t < AmmoConfig.Count; t++)
            {
                if (_reloadEnd[t] <= 0 || NetClock.Now < _reloadEnd[t]) continue;
                _rounds[t] = AmmoConfig.Types[t].MagazineSize;
                _reloadEnd[t] = 0;
                changed = true;
            }
            if (changed) PublishMagazine();
        }

        /// <summary>Sunucu: kafa bir oyuncuya verildiğinde şarjör durumunu ona gönder.</summary>
        public void OnAssignedToPlayer() => PublishMagazine();

        void PublishMagazine()
        {
            if (IsOwnedByServer) return; // bot: kimse göstermiyor, ağ trafiği olmasın
            var state = new MagazineState();
            for (var t = 0; t < AmmoConfig.Count; t++)
            {
                var cfg = AmmoConfig.Types[t];
                state.Set(t, (byte)_rounds[t], (byte)cfg.MagazineSize, (float)_reloadEnd[t], cfg.ReloadMs / 1000f);
            }
            Magazine.Value = state;
        }

        /// <summary>
        /// Sunucu: atış isteğini seçili mühimmatın şarjör kurallarıyla değerlendirir. Başka türe kendiliğinden
        /// geçilmez: seçili tür boşsa, dolduruluyorsa ya da (ağırda) maç hakkı bittiyse atış yapılmaz.
        /// İstemci hakkı biten türden kendisi temel mühimmata döner.
        /// </summary>
        void TryFire()
        {
            var type = _weapon;
            if (type < 0 || type >= AmmoConfig.Count) return;
            if (type == AmmoConfig.Heavy && HeavyLeftNet.Value == 0) { _shotsBlockedByMagazine++; return; }
            var now = NetClock.Now;
            if (_rounds[type] <= 0 || now < _nextShotAt[type]) { _shotsBlockedByMagazine++; return; }

            var cfg = AmmoConfig.Types[type];
            _rounds[type]--;
            _nextShotAt[type] = now + cfg.ShotIntervalMs / 1000.0;
            if (_rounds[type] == 0) _reloadEnd[type] = now + cfg.ReloadMs / 1000.0;
            PublishMagazine();
            ShotsFired++;
            Fire(type);
        }

        /// <summary>Atış yönü (istemcideki dürbün düşüş tahmini de bunu kullanır). Açı verilmemişse hafif yukarı.</summary>
        public static Vector3 ShotDirection(Vector3 aim, float pitchDeg) => pitchDeg < 1f
            ? (aim + Vector3.up * GameConfig.ProjectileLift).normalized
            : (aim * Mathf.Cos(pitchDeg * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(pitchDeg * Mathf.Deg2Rad)).normalized;

        void Fire(int ammo)
        {
            if (ammo == AmmoConfig.Heavy) HeavyLeftNet.Value--;

            var dir = ShotDirection(_aim, _pitch);
            var spawnPos = transform.position + dir * 1.05f; // kafa yarıçapı 0,5 + mermi yarıçapı 0,5
            var speed = GameConfig.ProjectileSpeed * AmmoConfig.Types[ammo].SpeedMultiplier;
            var velocity = dir * speed + _rb.linearVelocity; // FZK-FR-020: oyuncunun hızı eklenir

            var id = _nextProjectileId++;
            Instantiate(projectilePrefab, spawnPos, Quaternion.identity).Launch(id, this, velocity, (byte)ammo);
            HeadSync.QueueFire(id, Slot.Value, spawnPos, velocity, (byte)ammo, NetClock.Now);
        }

        // Mermi olayları tick paketiyle gider (HeadSync): sıkıştırılmış, zaman damgalı, iki kopya (bant iyileştirmesi)
        static ushort _nextProjectileId;

        /// <summary>Sunucu: merminin çarpması sonucu hasar.</summary>
        public void TakeHit(Head shooter, int damage)
        {
            if (!IsServer || !Alive.Value || IsProtected) return;
            if (shooter != null && shooter.Team.Value == Team.Value) return; // dost ateşi hasar vermez, itme fizikle olur

            Hp.Value = Mathf.Max(0, Hp.Value - damage);
            if (Hp.Value == 0) Match?.OnHeadKilled(this, shooter);
        }

        /// <summary>Sunucu: elenme ve yeniden doğma (KRK-FR-030).</summary>
        public void Kill(Vector3 holdingPosition)
        {
            Alive.Value = false;
            _rb.linearVelocity = Vector3.zero;
            _rb.isKinematic = true;
            MoveTo(holdingPosition);
        }

        void MoveTo(Vector3 position)
        {
            transform.position = position;
            _rb.position = position;
        }

        public void Respawn(Vector3 position)
        {
            FillMagazines(); // yeniden doğan kafa dolu şarjörle başlar
            MoveTo(position);
            _rb.isKinematic = false;
            _rb.linearVelocity = Vector3.zero;
            Hp.Value = GameConfig.MaxHp;
            Alive.Value = true;
            _protectedUntil = Time.time + GameConfig.SpawnProtection;
        }
    }
}
