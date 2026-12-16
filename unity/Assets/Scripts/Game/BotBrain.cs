using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Prototip botu: en yakın rakibe yaklaşır, belli mesafede yan yan dolaşır ve öngörülü nişanla ateş eder.
    /// Yalnız sunucuda çalışır.
    /// <see cref="Level"/>: Zor (ölçüm koşuları; menzildeki hedefe şarjör bittikçe sürekli ateş) ya da Kolay
    /// (oyun testi; hedef değişince tepki süresi, kısa seriler arasında ara, daha kısa menzil, daha kötü nişan).
    /// Tam zorluk sistemi (Kolay/Orta/Zor) ileride.
    /// </summary>
    [RequireComponent(typeof(Head))]
    public sealed class BotBrain : MonoBehaviour
    {
        public enum Difficulty { Easy, Hard }

        /// <summary>Sunucuda -botLevel easy|hard; varsayılan Zor (ölçüm betikleriyle uyumlu).</summary>
        public static Difficulty Level = Difficulty.Hard;

        const float PreferredRange = 9f;
        const float RetargetEvery = 0.5f;
        float FireRange => Level == Difficulty.Easy ? 14f : 18f;

        // Kolay: tepki ve seri/ara düzeni
        float _fireAllowedAt;   // hedef değişince tepki süresi
        float _burstEnd, _pauseEnd;

        Head _self;
        Head _target;
        float _nextRetarget;
        float _strafeSign;
        float _accuracyNoise;
        float _nextJump, _jumpUntil; // KRK-FR-090: ara sıra ve takılınca zıplar

        public MatchManager Match { get; set; }

        void Awake()
        {
            _self = GetComponent<Head>();
            _strafeSign = Random.value < 0.5f ? -1f : 1f;
            _accuracyNoise = Level == Difficulty.Easy ? Random.Range(0.15f, 0.35f) : Random.Range(0.05f, 0.2f);
        }

        void Update()
        {
            if (!_self.IsOwnedByServer) return; // oyuncu kontrolünde
            if (Match == null || !_self.Alive.Value) { _self.SetInput(Vector2.zero, Vector3.forward, false, AmmoConfig.Basic); return; }

            if (Time.time >= _nextRetarget || _target == null || !_target.Alive.Value)
            {
                var previous = _target;
                _target = Match.NearestEnemy(_self);
                if (_target != previous) _fireAllowedAt = Time.time + Random.Range(0.5f, 1f); // Kolay: tepki süresi
                _nextRetarget = Time.time + RetargetEvery;
                if (Random.value < 0.1f) _strafeSign = -_strafeSign;
            }

            if (_target == null) { _self.SetInput(Vector2.zero, Vector3.forward, false, AmmoConfig.Basic); return; }

            var toTarget = _target.transform.position - transform.position;
            toTarget.y = 0f;
            var dist = toTarget.magnitude;
            var dir = dist > 0.01f ? toTarget / dist : Vector3.forward;
            var side = Vector3.Cross(Vector3.up, dir) * _strafeSign;

            var moveWorld = dist > PreferredRange ? dir + side * 0.3f : side - dir * 0.2f;
            var move = new Vector2(moveWorld.x, moveWorld.z);

            // Öngörülü nişan + bot başına sabit sapma
            var flight = dist / GameConfig.ProjectileSpeed;
            var lead = toTarget + _target.Velocity * flight;
            var aim = (lead.normalized + Random.insideUnitSphere * _accuracyNoise);
            aim.y = 0f;

            var fire = dist < FireRange && (Level == Difficulty.Hard || EasyTrigger());
            var heavy = fire && _self.HeavyLeft > 0 && Random.value < (Level == Difficulty.Easy ? 0.02f : 0.05f);
            _self.SetInput(move, aim, fire, heavy ? AmmoConfig.Heavy : AmmoConfig.Basic, 0f, WantsJump());
        }

        /// <summary>Kısa süre istenir (sunucu yerde gördüğü adımda uygular): rastgele aralıkla ya da engele takılınca.</summary>
        bool WantsJump()
        {
            var now = Time.time;
            var v = _self.Velocity;
            var stuck = v.x * v.x + v.z * v.z < 1f;
            if (now >= _nextJump || stuck && Random.value < 0.02f)
            {
                _jumpUntil = now + Random.Range(0.05f, 0.4f); // bazen basılı tutup daha yükseğe
                _nextJump = now + (Level == Difficulty.Easy ? Random.Range(4f, 9f) : Random.Range(2f, 5f));
            }
            return now < _jumpUntil;
        }

        /// <summary>Kolay: tepki süresi dolduysa 0,5–1 sn'lik seriler, aralarında 1,5–3 sn ara.</summary>
        bool EasyTrigger()
        {
            var now = Time.time;
            if (now < _fireAllowedAt) return false;
            if (now < _burstEnd) return true;
            if (now < _pauseEnd) return false;
            _burstEnd = now + Random.Range(0.5f, 1f);
            _pauseEnd = _burstEnd + Random.Range(1.5f, 3f);
            return true;
        }
    }
}
