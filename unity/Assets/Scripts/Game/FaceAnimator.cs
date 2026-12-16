using System.Collections.Generic;
using UnityEngine;

namespace Knockheads.Game
{
    // Unity bileşeni: dosya adı sınıf adıyla aynı olmalı
    /// <summary>
    /// Yüz parçalarının küçük canlandırmaları (KRK-FR-070/080): oynak göz bebekleri ve antenler kafanın ivmesiyle
    /// sallanır, pervane döner, tavuğun kanatları atışta ve koşarken çırpar. Yalnız görsel.
    /// </summary>
    public sealed class FaceAnimator : MonoBehaviour
    {
        struct Pupil { public Transform T; public Vector3 Base; public float Range; public Vector3 Offset, Vel; }
        struct Spring { public Transform T; public Quaternion Base; public Vector2 Angle, Vel; }
        struct Wing { public Transform T; public float Side; }

        readonly List<Pupil> _pupils = new();
        readonly List<Spring> _springs = new();
        readonly List<Transform> _spinners = new();
        readonly List<Wing> _wings = new();
        Vector3 _lastPos, _lastVel;
        float _flapUntil, _flapPhase, _spin;
        bool _started;

        public void AddPupil(Transform t, float range) => _pupils.Add(new Pupil { T = t, Base = t.localPosition, Range = range });
        public void AddSpring(Transform t) => _springs.Add(new Spring { T = t, Base = t.localRotation });
        public void AddSpinner(Transform t) => _spinners.Add(t);
        public void AddWing(Transform t, float side) => _wings.Add(new Wing { T = t, Side = side });

        /// <summary>Atış: kanat çırpma.</summary>
        public void Flap() => _flapUntil = Time.time + 0.45f;

        void LateUpdate()
        {
            var dt = Mathf.Max(Time.deltaTime, 0.0001f);
            var pos = transform.position;
            if (!_started) { _lastPos = pos; _started = true; }
            var vel = (pos - _lastPos) / dt;
            if (vel.sqrMagnitude > 900f) vel = _lastVel; // ışınlanma (yeniden doğma) sarsmasın
            var accel = (vel - _lastVel) / dt;
            _lastPos = pos;
            _lastVel = vel;
            var localAccel = transform.InverseTransformDirection(accel);
            var speed = new Vector2(vel.x, vel.z).magnitude;

            // göz bebekleri: ivmenin tersine kayar, yayla merkeze döner
            for (var i = 0; i < _pupils.Count; i++)
            {
                var p = _pupils[i];
                p.Vel += (-p.Offset * 160f - p.Vel * 7f - new Vector3(localAccel.x, localAccel.y, 0f) * 0.012f) * dt;
                p.Offset += p.Vel * dt;
                p.Offset.z = 0f;
                if (p.Offset.magnitude > p.Range) { p.Offset = p.Offset.normalized * p.Range; p.Vel *= -0.4f; }
                p.T.localPosition = p.Base + p.Offset;
                _pupils[i] = p;
            }

            // antenler: aynı yay, açı olarak
            for (var i = 0; i < _springs.Count; i++)
            {
                var s = _springs[i];
                s.Vel += (-s.Angle * 120f - s.Vel * 5f + new Vector2(localAccel.z, -localAccel.x) * 1.5f) * dt;
                s.Angle += s.Vel * dt;
                s.Angle = Vector2.ClampMagnitude(s.Angle, 40f);
                s.T.localRotation = Quaternion.Euler(s.Angle.x, 0f, s.Angle.y) * s.Base;
                _springs[i] = s;
            }

            _spin += (540f + speed * 90f) * dt;
            foreach (var t in _spinners) t.localRotation = Quaternion.Euler(0f, _spin, 0f);

            var flapping = Time.time < _flapUntil || speed > 9f;
            _flapPhase += dt * (flapping ? 22f : 3f);
            var amp = flapping ? 40f : 4f;
            foreach (var w in _wings)
                w.T.localRotation = Quaternion.Euler(0f, 0f, w.Side * (10f + Mathf.Sin(_flapPhase) * amp + amp * 0.5f));
        }
    }
}
