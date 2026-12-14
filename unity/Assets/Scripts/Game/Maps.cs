using System.Collections.Generic;
using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Savaş alanı (harita) tanımı (YGD OYN-FR-060…080). Yerleşim sabit tohumdan üretilir: aynı harita her maçta,
    /// sunucuda ve istemcide aynı geometriyle kurulur. Boylar AK-016 önerisi (60 / 90 / 120 m).
    /// </summary>
    public sealed class MapDef
    {
        public byte Id;
        public string Key, Name;
        public float Size;        // kare alanın kenarı (m)
        public int Seed;
        public int Obstacles;
        public int Ramps;
        public int ZoneRotation;  // zemin bölgelerinin dönüşü (0–3): haritalar zemin düzeniyle de ayrışsın

        public float Half => Size / 2f;

        /// <summary>Takımın doğuş merkezi: kuzey ve güney kenarına yakın, ortada.</summary>
        public Vector3 Spawn(int team) => new(0f, 0f, (team == 0 ? -1f : 1f) * (Half - 6f));
    }

    public static class MapCatalog
    {
        public static readonly MapDef[] All =
        {
            new() { Id = 0, Key = "kucuk", Name = "Küçük Meydan", Size = 60f, Seed = 42, Obstacles = 14, Ramps = 2 },
            new() { Id = 1, Key = "orta", Name = "Orta Vadi", Size = 90f, Seed = 7, Obstacles = 30, Ramps = 4, ZoneRotation = 1 },
            new() { Id = 2, Key = "buyuk", Name = "Büyük Ova", Size = 120f, Seed = 99, Obstacles = 52, Ramps = 6, ZoneRotation = 2 },
        };

        public const byte DefaultId = 1;

        public static MapDef ById(int id) => id >= 0 && id < All.Length ? All[id] : All[DefaultId];

        public static MapDef ByKey(string key)
        {
            foreach (var m in All) if (m.Key == key) return m;
            return All[DefaultId];
        }
    }

    /// <summary>
    /// Haritayı çalışma anında kurar (sahnede tek örnek). Malzemeler sahne üreticisinden gelir.
    /// </summary>
    public sealed class ArenaBuilder : MonoBehaviour
    {
        [SerializeField] Material[] groundMaterials = new Material[4]; // Earth, Rock, Desert, Water
        [SerializeField] Material wallMaterial, obstacleMaterial;

        public static ArenaBuilder Instance { get; private set; }
        public static MapDef Current { get; private set; }

        /// <summary>Harita değişti (istemci kamera vb. için).</summary>
        public static event System.Action<MapDef> Changed;

        Transform _root;

        void Awake() => Instance = this;

        public void Build(MapDef map)
        {
            if (Current == map && _root != null) return;
            if (_root != null) Destroy(_root.gameObject);
            _root = new GameObject($"Arena_{map.Key}").transform;
            Current = map;

            var half = map.Half;
            var q = half; // bölge kenarı = alanın yarısı

            // Zemin: 4 bölge (OYN-FR-030); haritaya göre döndürülür
            var centers = new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) };
            var types = new[] { GroundType.Earth, GroundType.Rock, GroundType.Desert, GroundType.Water };
            for (var i = 0; i < 4; i++)
            {
                var type = types[(i + map.ZoneRotation) % 4];
                var c = centers[i] * (q / 2f);
                var go = Box($"Ground_{type}", new Vector3(c.x, -0.5f, c.y), new Vector3(q, 1, q), groundMaterials[(int)type]);
                go.AddComponent<GroundZone>().Type = type;
                go.layer = Projectile.Layers.Ground; // istemci mermileri yalnız bu katmana çarpar
            }

            // Dış duvarlar (OYN-FR-010)
            Box("Wall_N", new Vector3(0, 1.5f, half + 0.5f), new Vector3(map.Size + 2, 3, 1), wallMaterial);
            Box("Wall_S", new Vector3(0, 1.5f, -half - 0.5f), new Vector3(map.Size + 2, 3, 1), wallMaterial);
            Box("Wall_E", new Vector3(half + 0.5f, 1.5f, 0), new Vector3(1, 3, map.Size), wallMaterial);
            Box("Wall_W", new Vector3(-half - 0.5f, 1.5f, 0), new Vector3(1, 3, map.Size), wallMaterial);

            // Engeller ve rampalar (OYN-FR-020): sabit tohum; doğuş bölgeleri boş bırakılır
            var rng = new System.Random(map.Seed);
            var spawnClear = 9f;
            var placed = 0;
            for (var tries = 0; placed < map.Obstacles && tries < map.Obstacles * 20; tries++)
            {
                var size = new Vector3(Range(rng, 1.5f, 4.5f), Range(rng, 1f, 2.8f), Range(rng, 1.5f, 4.5f));
                var pos = new Vector3(Range(rng, -half + 4f, half - 4f), size.y / 2f, Range(rng, -half + 4f, half - 4f));
                if (Mathf.Abs(Mathf.Abs(pos.z) - (half - 6f)) < spawnClear && Mathf.Abs(pos.x) < spawnClear) continue;
                Box($"Obstacle_{placed}", pos, size, obstacleMaterial);
                placed++;
            }
            for (var i = 0; i < map.Ramps; i++)
            {
                var x = (i - (map.Ramps - 1) / 2f) * (map.Size / (map.Ramps + 1)) * 1.2f;
                var z = Range(rng, -half * 0.4f, half * 0.4f);
                var ramp = Box($"Ramp_{i}", new Vector3(x, 0.6f, z), new Vector3(3, 0.4f, 7), obstacleMaterial);
                ramp.transform.rotation = Quaternion.Euler(i % 2 == 0 ? 20f : -20f, 0, 0);
            }

            Debug.Log($"[Harita] {map.Name} ({map.Size:0}×{map.Size:0} m, {placed} engel, {map.Ramps} rampa)");
            Physics.SyncTransforms();
            Changed?.Invoke(map);
        }

        GameObject Box(string name, Vector3 pos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(_root);
            go.transform.position = pos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        static float Range(System.Random rng, float min, float max) => (float)(min + rng.NextDouble() * (max - min));
    }
}
