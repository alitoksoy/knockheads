using Knockheads.Net;
using Unity.Netcode;
using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Oyuncunun kafası. Tüm hareket, atış ve hasar kararları sunucuda verilir (YTD ADR-002, ADR-008).
    /// Sahibi olan istemci girdisini <see cref="SubmitInputRpc"/> ile gönderir; botlar doğrudan <see cref="SetInput"/> çağırır.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class Head : NetworkBehaviour
    {
        public readonly NetworkVariable<byte> Team = new();
        public readonly NetworkVariable<int> Hp = new(GameConfig.MaxHp);
        public readonly NetworkVariable<bool> Alive = new(true);
        public readonly NetworkVariable<byte> Slot = new(); // HeadSync paketindeki kısa kimlik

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
        bool _fire, _heavy;
        float _nextFire, _protectedUntil;
        int _heavyLeft = GameConfig.HeavyPerMatch;

        public MatchManager Match { get; set; }
        public Vector3 Velocity => _rb.linearVelocity;
        public bool IsProtected => Time.time < _protectedUntil;
        public int HeavyLeft => _heavyLeft;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
        }

        public override void OnNetworkSpawn()
        {
            // İstemcide fizik yok: konum HeadSync'ten gelir (TAK-003 optimizasyon 2)
            if (!IsServer) _rb.isKinematic = true;
            Spawned.Add(this);
        }

        public override void OnNetworkDespawn() => Spawned.Remove(this);

        public void SetInput(Vector2 move, Vector3 aim, bool fire, bool heavy)
        {
            _move = Vector2.ClampMagnitude(move, 1f);
            if (aim.sqrMagnitude > 0.0001f) _aim = aim.normalized;
            _fire = fire;
            _heavy = heavy;
        }

        [Rpc(SendTo.Server)]
        public void SubmitInputRpc(Vector2 move, Vector3 aim, bool fire, bool heavy, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
            SetInput(move, aim, fire, heavy);
        }

        void FixedUpdate()
        {
            if (!IsServer || !IsSpawned || !Alive.Value) return;

            var factor = GroundFactor();
            var wish = new Vector3(_move.x, 0f, _move.y) * (GameConfig.MaxSpeed * factor);
            var v = _rb.linearVelocity;
            var horizontal = new Vector3(v.x, 0f, v.z);
            var delta = Vector3.ClampMagnitude(wish - horizontal, GameConfig.Acceleration * Time.fixedDeltaTime);
            if (_move.sqrMagnitude > 0.01f) _rb.AddForce(delta, ForceMode.VelocityChange);

            if (_fire && Time.time >= _nextFire) Fire();
        }

        float GroundFactor()
        {
            if (Physics.Raycast(transform.position, Vector3.down, out var hit, 1.2f) &&
                hit.collider.TryGetComponent<GroundZone>(out var zone))
                return zone.SpeedFactor;
            return 1f;
        }

        void Fire()
        {
            _nextFire = Time.time + GameConfig.FireCooldown;
            var heavy = _heavy && _heavyLeft > 0;
            if (heavy) _heavyLeft--;

            var dir = (_aim + Vector3.up * GameConfig.ProjectileLift).normalized;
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
