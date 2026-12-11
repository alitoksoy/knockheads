using System.Collections.Generic;
using Knockheads.Net;
using Unity.Netcode;
using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Oyuncunun kafası. Tüm hareket, atış ve hasar kararları sunucuda verilir (YTD ADR-002, ADR-008).
    /// Sahibi olan istemci sıra numaralı girdisini <see cref="SubmitInputsRpc"/> ile gönderir; sunucu girdileri kuyruğa alır,
    /// her fizik adımında birini uygular ve sahibine <see cref="OwnerStateRpc"/> ile hangi girdiyi uyguladığını ve kafanın
    /// durumunu bildirir (istemci tahmini ve uzlaştırma için). Botlar doğrudan <see cref="SetInput"/> çağırır.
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
        Vector2 _move;
        Vector3 _aim = Vector3.forward;
        float _pitch;
        bool _fire, _heavy;
        float _nextFire, _protectedUntil;

        public MatchManager Match { get; set; }
        public Vector3 Velocity => _rb.linearVelocity;
        public bool IsProtected => Time.time < _protectedUntil;
        public int HeavyLeft => HeavyLeftNet.Value;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
        }

        public override void OnNetworkSpawn()
        {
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

        public void SetInput(Vector2 move, Vector3 aim, bool fire, bool heavy, float pitchDeg = 0f)
        {
            _pitch = Mathf.Clamp(pitchDeg, 0f, GameConfig.MaxAimPitch);
            _move = Vector2.ClampMagnitude(move, 1f);
            if (aim.sqrMagnitude > 0.0001f) _aim = aim.normalized;
            _fire = fire;
            _heavy = heavy;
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
        public void RequestControlRpc(RpcParams rpcParams = default) => Match?.AssignPlayer(rpcParams.Receive.SenderClientId);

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

        /// <summary>Sahibine: son uygulanan girdinin sıra numarası ve bu girdiden sonraki kafa durumu.</summary>
        [Rpc(SendTo.Owner, Delivery = RpcDelivery.Unreliable)]
        void OwnerStateRpc(uint seq, Vector3 position, Vector3 velocity, bool alive)
        {
            if (TryGetComponent<OwnerPrediction>(out var prediction)) prediction.OnServerState(seq, position, velocity, alive);
        }

        public override void OnGainedOwnership()
        {
            if (IsServer)
            {
                // istemci ayrıldı, kafa bota döndü
                _inputQueue.Clear();
                _hasPlayerInput = false;
                SetInput(Vector2.zero, Vector3.forward, false, false);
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
            // Önceki adımın sonucu: son uygulanan girdi (henüz yoksa 0) ve fizik adımından sonraki durum.
            // Girdi gelmeden de gönderilir: istemci tahmine ilk durumla başlar.
            OwnerStateRpc(_lastAppliedSeq, _rb.position, _rb.linearVelocity, Alive.Value);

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

            SetInput(_lastInput.Move, _lastInput.Aim, _lastInput.Fire, _lastInput.Heavy, _lastInput.AimPitch);
        }

        void FixedUpdate()
        {
            if (!IsServer || !IsSpawned) return;
            if (!IsOwnedByServer) ServerPlayerStep();
            if (!Alive.Value) return;

            var delta = Movement.VelocityChange(_rb.linearVelocity, _move, Movement.GroundFactor(transform.position), Time.fixedDeltaTime);
            if (delta != Vector3.zero) _rb.AddForce(delta, ForceMode.VelocityChange);

            if (_fire && Time.time >= _nextFire) Fire();
        }

        void Fire()
        {
            _nextFire = Time.time + GameConfig.FireCooldown;
            var heavy = _heavy && HeavyLeftNet.Value > 0;
            if (heavy) HeavyLeftNet.Value--;

            // Açı verilmemişse hafif yukarı; verilmişse nişan yönü o açıyla yükseltilir
            var dir = _pitch < 1f
                ? (_aim + Vector3.up * GameConfig.ProjectileLift).normalized
                : (_aim * Mathf.Cos(_pitch * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(_pitch * Mathf.Deg2Rad)).normalized;
            var spawnPos = transform.position + dir * 1.05f; // kafa yarıçapı 0,5 + mermi yarıçapı 0,5
            var speed = GameConfig.ProjectileSpeed * (heavy ? GameConfig.HeavySpeedMultiplier : 1f);
            var velocity = dir * speed + _rb.linearVelocity; // FZK-FR-020: oyuncunun hızı eklenir

            var id = _nextProjectileId++;
            Instantiate(projectilePrefab, spawnPos, Quaternion.identity).Launch(id, this, velocity, heavy);
            FireEventRpc(id, spawnPos, velocity, heavy, (float)NetClock.Now);
        }

        // --- mermi olayları (TAK-003: mermi ağ nesnesi değil, olay olarak gönderilir;
        //     TAK-012: her olay sunucu zamanıyla damgalanır, istemci gösterim saatine göre uygular) ---

        static ushort _nextProjectileId;

        [Rpc(SendTo.NotServer)]
        void FireEventRpc(ushort id, Vector3 position, Vector3 velocity, bool heavy, float time)
        {
            Instantiate(projectilePrefab, position, Quaternion.identity)
                .LaunchClient(id, this, position, velocity, heavy, time);
        }

        // Garantili: kaybolan sekme olayı, yalnız zemine çarpan istemci mermisinin duvardan geçmesi demek (TAK-012)
        [Rpc(SendTo.NotServer)]
        public void ProjectileBounceRpc(ushort id, Vector3 position, Vector3 velocity, float time, byte kind, byte seq)
        {
            if (Projectile.Active.TryGetValue(id, out var p)) p.QueueCorrection(time, position, velocity, kind, seq);
        }

        [Rpc(SendTo.NotServer)]
        public void ProjectileEndRpc(ushort id, float time)
        {
            if (Projectile.Active.TryGetValue(id, out var p)) p.QueueEnd(time);
        }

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
            MoveTo(position);
            _rb.isKinematic = false;
            _rb.linearVelocity = Vector3.zero;
            Hp.Value = GameConfig.MaxHp;
            Alive.Value = true;
            _protectedUntil = Time.time + GameConfig.SpawnProtection;
        }
    }
}
