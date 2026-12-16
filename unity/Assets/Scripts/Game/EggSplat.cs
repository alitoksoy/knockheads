using System.Collections.Generic;
using UnityEngine;

namespace Knockheads.Game
{
    // Unity bileşeni: dosya adı sınıf adıyla aynı olmalı
    /// <summary>
    /// Tavuk temasında kırılan yumurta (YGD FZK-FR-080): kabuk parçaları saçılır, sarısı ve akı yere yayılır;
    /// yumurta bir kafanın dibinde kırıldıysa sarısı kısa süre o kafanın üstünde akar. Yalnız istemcide, yalnız görsel.
    /// </summary>
    public sealed class EggSplat : MonoBehaviour
    {
        public static readonly Color Shell = new(1f, 0.96f, 0.86f);
        static readonly Color Yolk = new(1f, 0.72f, 0.08f);
        static readonly Color EggWhite = new(0.98f, 0.98f, 0.93f);
        const float ShardLife = 1.3f, PuddleLife = 5f, HeadLife = 3f;
        const int MaxActive = 40; // çok yumurtada eski birikintiler erken kalkar

        static readonly List<EggSplat> Active = new();

        struct Shard { public Transform T; public Vector3 Vel, Spin; public Vector3 Scale; }
        readonly List<Shard> _shards = new();
        Transform _yolk, _white;
        Vector3 _yolkVel;
        float _groundY, _born, _life, _landedAt = -1f;
        bool _onHead;

        public static void Spawn(Vector3 pos, Vector3 vel, Color shell)
        {
            if (Active.Count >= MaxActive) Active[0]._life = 0f; // en eskisini hemen kaldır
            var go = new GameObject("EggSplat");
            go.transform.position = pos;
            go.AddComponent<EggSplat>().Init(pos, vel, shell);
        }

        void Init(Vector3 pos, Vector3 vel, Color shell)
        {
            Active.Add(this);
            _born = Time.time;
            var rng = new System.Random(unchecked((int)(pos.x * 1000f) ^ (int)(pos.z * 7919f)));
            float Rnd(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            for (var i = 0; i < 10; i++)
            {
                var yellow = i >= 8; // birkaç damla sarı
                var t = Piece(PrimitiveType.Cube, yellow ? Yolk : shell);
                var scale = yellow ? Vector3.one * 0.08f : new Vector3(Rnd(0.1f, 0.2f), 0.03f, Rnd(0.08f, 0.16f));
                t.localScale = scale;
                t.position = pos + Random.insideUnitSphere * 0.25f;
                var dir = Random.onUnitSphere;
                _shards.Add(new Shard
                {
                    T = t, Scale = scale,
                    Vel = dir * Rnd(2f, 4.5f) + Vector3.up * Rnd(1.5f, 4f) + vel * 0.12f,
                    Spin = Random.onUnitSphere * Rnd(300f, 900f),
                });
            }

            // kafanın dibinde mi kırıldı? sarısı kafaya yapışır
            Head nearest = null;
            var best = 1.15f;
            foreach (var h in Head.All)
            {
                if (h == null || !h.Alive.Value) continue;
                var d = Vector3.Distance(h.transform.position, pos);
                if (d < best) { best = d; nearest = h; }
            }

            if (nearest != null)
            {
                _onHead = true;
                _life = HeadLife;
                var head = nearest.transform;
                var dir = pos - head.position;
                dir.y = Mathf.Max(dir.y, 0.15f);
                dir = dir.sqrMagnitude < 0.001f ? Vector3.up : dir.normalized;
                _white = Piece(PrimitiveType.Sphere, EggWhite);
                _white.SetParent(head, true);
                _white.position = head.position + dir * 0.47f;
                _white.rotation = Quaternion.LookRotation(dir);
                _white.localScale = new Vector3(0.55f, 0.45f, 0.08f);
                _yolk = Piece(PrimitiveType.Sphere, Yolk);
                _yolk.SetParent(head, true);
                _yolk.position = head.position + dir * 0.52f;
                _yolk.rotation = Quaternion.LookRotation(dir);
                _yolk.localScale = new Vector3(0.26f, 0.24f, 0.12f);
                return;
            }

            _life = PuddleLife;
            _groundY = GroundBelow(pos);
            _yolk = Piece(PrimitiveType.Sphere, Yolk);
            _yolk.position = pos;
            _yolk.localScale = Vector3.one * 0.3f;
            _yolkVel = vel * 0.08f + Vector3.up * 1.5f;
        }

        static float GroundBelow(Vector3 pos)
        {
            var hits = Physics.RaycastAll(pos + Vector3.up * 0.3f, Vector3.down, 20f);
            var y = 0f;
            var bestDist = float.MaxValue;
            foreach (var h in hits)
            {
                if (h.collider.GetComponent<Head>() != null || h.collider.GetComponent<Projectile>() != null) continue;
                if (h.distance < bestDist) { bestDist = h.distance; y = h.point.y; }
            }
            return y;
        }

        Transform Piece(PrimitiveType type, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = FaceBuilder.Mat(color);
            go.transform.SetParent(transform, true);
            return go.transform;
        }

        void Update()
        {
            var dt = Time.deltaTime;
            var age = Time.time - _born;
            var g = Physics.gravity.y;

            // kabuk parçaları
            for (var i = 0; i < _shards.Count; i++)
            {
                var s = _shards[i];
                if (s.T == null) continue;
                s.Vel.y += g * dt;
                var p = s.T.position + s.Vel * dt;
                var floor = _groundY + 0.02f;
                if (p.y < floor) { p.y = floor; s.Vel = new Vector3(s.Vel.x * 0.5f, -s.Vel.y * 0.3f, s.Vel.z * 0.5f); s.Spin *= 0.5f; }
                s.T.position = p;
                s.T.Rotate(s.Spin * dt, Space.World);
                var fade = Mathf.Clamp01((ShardLife - age) / 0.3f);
                s.T.localScale = s.Scale * fade;
                _shards[i] = s;
                if (age > ShardLife) { Destroy(s.T.gameObject); s.T = null; _shards[i] = s; }
            }

            if (_onHead)
            {
                // sarısı kafada yavaşça aşağı akar, sonra küçülür
                if (_yolk != null && _yolk.parent != null)
                {
                    var head = _yolk.parent;
                    var dir = (_yolk.position - head.position).normalized;
                    dir = Vector3.Slerp(dir, Vector3.down, dt * 0.25f);
                    _yolk.position = head.position + dir * 0.52f;
                    _yolk.rotation = Quaternion.LookRotation(dir);
                }
                Shrink(_yolk, age, _life);
                Shrink(_white, age, _life);
            }
            else if (_yolk != null)
            {
                if (_landedAt < 0f)
                {
                    _yolkVel.y += g * dt;
                    var p = _yolk.position + _yolkVel * dt;
                    if (p.y <= _groundY + 0.05f)
                    {
                        p.y = _groundY + 0.04f;
                        _landedAt = Time.time;
                        _white = Piece(PrimitiveType.Cylinder, EggWhite);
                        _white.position = new Vector3(p.x, _groundY + 0.012f, p.z);
                        _white.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                    }
                    _yolk.position = p;
                }
                else
                {
                    // birikinti yayılır
                    var k = Mathf.Clamp01((Time.time - _landedAt) / 0.25f);
                    _yolk.localScale = Vector3.Lerp(Vector3.one * 0.3f, new Vector3(0.42f, 0.07f, 0.42f), k);
                    if (_white != null) _white.localScale = Vector3.Lerp(new Vector3(0.3f, 0.005f, 0.3f), new Vector3(1.1f, 0.005f, 0.85f), k);
                }
                Shrink(_yolk, age, _life);
                Shrink(_white, age, _life);
            }

            if (age > Mathf.Max(_life, ShardLife)) Destroy(gameObject);
        }

        static void Shrink(Transform t, float age, float life)
        {
            if (t == null || age < life - 0.5f) return;
            t.localScale *= Mathf.Clamp01(1f - Time.deltaTime / Mathf.Max(0.05f, life - age));
        }

        void OnDestroy()
        {
            Active.Remove(this);
            // kafaya yapışan parçalar kafanın çocuğu: onları da kaldır
            if (_onHead)
            {
                if (_yolk != null) Destroy(_yolk.gameObject);
                if (_white != null) Destroy(_white.gameObject);
            }
        }
    }
}
