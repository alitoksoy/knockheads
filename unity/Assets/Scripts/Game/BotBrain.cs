using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Prototip botu: en yakın rakibe yaklaşır, belli mesafede yan yan dolaşır ve öngörülü nişanla ateş eder.
    /// Yalnız sunucuda çalışır. Zorluk seviyeleri (Kolay/Orta/Zor) sonraki adımda eklenecek.
    /// </summary>
    [RequireComponent(typeof(Head))]
    public sealed class BotBrain : MonoBehaviour
    {
        const float PreferredRange = 9f;
        const float FireRange = 18f;
        const float RetargetEvery = 0.5f;

        Head _self;
        Head _target;
        float _nextRetarget;
        float _strafeSign;
        float _accuracyNoise;

        public MatchManager Match { get; set; }

        void Awake()
        {
            _self = GetComponent<Head>();
            _strafeSign = Random.value < 0.5f ? -1f : 1f;
            _accuracyNoise = Random.Range(0.05f, 0.2f);
        }

        void Update()
        {
            if (!_self.IsOwnedByServer) return; // oyuncu kontrolünde
            if (Match == null || !_self.Alive.Value) { _self.SetInput(Vector2.zero, Vector3.forward, false, AmmoConfig.Basic); return; }

            if (Time.time >= _nextRetarget || _target == null || !_target.Alive.Value)
            {
                _target = Match.NearestEnemy(_self);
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

            var fire = dist < FireRange;
            var heavy = fire && _self.HeavyLeft > 0 && Random.value < 0.05f;
            _self.SetInput(move, aim, fire, heavy ? AmmoConfig.Heavy : AmmoConfig.Basic);
        }
    }
}
