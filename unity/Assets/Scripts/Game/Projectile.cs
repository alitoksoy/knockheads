using System.Collections.Generic;
using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Kafa ile aynı boyutta küre mermi (YGD FZK-FR-010). Ağ nesnesi değildir (TAK-003 optimizasyonu):
    /// sunucu kendi kopyasını simüle eder ve atış, sekme, bitiş olaylarını atıcının <see cref="Head"/> RPC'leriyle
    /// istemcilere yollar; istemci mermiyi yerelde simüle eder, sekmelerde sunucu konum ve hızıyla düzeltir.
    /// Hasar ve sekme sayısı yalnız sunucuda hesaplanır.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class Projectile : MonoBehaviour
    {
        const float ClientGrace = 1f; // bitiş olayı kaybolursa istemci kopyası en geç bu kadar sonra silinir

        public static readonly Dictionary<ushort, Projectile> Active = new();
        public static int AliveCount => Active.Count;

        // istemci: sekme düzeltmesi geldiğinde yerel kopya sunucudan ne kadar uzaktaydı (gecikme etkisi)
        public static int Corrections { get; private set; }
        public static double CorrectionErrorSum { get; private set; }
        public static float CorrectionErrorMax { get; private set; }

        Rigidbody _rb;
        Head _shooter;
        ushort _id;
        bool _authoritative;
        bool _heavy;
        int _bounces;
        float _dieAt;
        bool _hasHit;

        void Awake() => _rb = GetComponent<Rigidbody>();

        public void Launch(ushort id, Head shooter, Vector3 velocity, bool heavy, bool authoritative)
        {
            _id = id;
            _shooter = shooter;
            _heavy = heavy;
            _authoritative = authoritative;
            if (heavy) _rb.mass *= GameConfig.HeavyMassMultiplier;
            _rb.linearVelocity = velocity;
            _dieAt = Time.time + GameConfig.ProjectileLifetime + (authoritative ? 0f : ClientGrace);

            // İstemci kafaları geçmişten (ara değer gecikmesi + ağ gecikmesi) gösterir; yerel kopyanın onlara çarpması
            // sunucudan farklı bir sekmeye yol açar. Kafa çarpmasını sunucunun sekme düzeltmesi belirler.
            if (!authoritative)
            {
                var own = GetComponent<Collider>();
                foreach (var h in Head.All) Physics.IgnoreCollision(own, h.GetComponent<Collider>());
            }
            Active[id] = this;
        }

        /// <summary>İstemci: sunucunun sekme anındaki durumuna eşitle.</summary>
        public void Correct(Vector3 position, Vector3 velocity)
        {
            var error = Vector3.Distance(_rb.position, position);
            Corrections++;
            CorrectionErrorSum += error;
            if (error > CorrectionErrorMax) CorrectionErrorMax = error;
            _rb.position = position;
            _rb.linearVelocity = velocity;
        }

        void FixedUpdate()
        {
            if (Time.time < _dieAt) return;
            if (_authoritative) End();
            else Remove();
        }

        void OnCollisionEnter(Collision collision)
        {
            if (!_authoritative) return;

            if (!_hasHit && collision.collider.TryGetComponent<Head>(out var head) && head != _shooter)
            {
                _hasHit = true; // bir mermi en fazla bir kez hasar verir; itme fizikle devam eder
                head.TakeHit(_shooter, _heavy ? GameConfig.HeavyDamage : GameConfig.BaseDamage);
            }

            if (++_bounces > GameConfig.MaxBounces) End();
            // Zemin sekmesi istemcide de aynı hesaplanır; düzeltme yalnız kafa/engel/duvar çarpmasında gider
            else if (_shooter != null && !collision.collider.TryGetComponent<GroundZone>(out _))
                _shooter.ProjectileBounceRpc(_id, _rb.position, _rb.linearVelocity);
        }

        void End()
        {
            if (_shooter != null && _shooter.IsSpawned) _shooter.ProjectileEndRpc(_id);
            Remove();
        }

        public void Remove()
        {
            if (Active.TryGetValue(_id, out var p) && p == this) Active.Remove(_id);
            Destroy(gameObject);
        }
    }
}
