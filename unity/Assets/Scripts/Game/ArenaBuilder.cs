using UnityEngine;

namespace Knockheads.Game
{
    // Unity bileşeni: dosya adı sınıf adıyla aynı olmalı (yoksa sahnede betik kayıp görünür ve level0 bozulur)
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

            // Çevre teması (OYN-FR-100): yalnız grafikli istemcide; çarpışma ve yerleşim aynı kalır
            var dress = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            if (dress) Scenery.Begin(_root);
            var sceneryRng = new System.Random(map.Seed + 2); // görünüş seçimi yerleşimi değiştirmesin

            // Dış duvarlar (OYN-FR-010)
            Wall("Wall_N", new Vector3(0, 1.5f, half + 0.5f), new Vector3(map.Size + 2, 3, 1), Vector3.back, map, dress);
            Wall("Wall_S", new Vector3(0, 1.5f, -half - 0.5f), new Vector3(map.Size + 2, 3, 1), Vector3.forward, map, dress);
            Wall("Wall_E", new Vector3(half + 0.5f, 1.5f, 0), new Vector3(1, 3, map.Size), Vector3.left, map, dress);
            Wall("Wall_W", new Vector3(-half - 0.5f, 1.5f, 0), new Vector3(1, 3, map.Size), Vector3.right, map, dress);
            // Görünmez üst sınır: zıplayan kafa (KRK-FR-090) engelden duvarı aşamasın; mermiler geçer
            Projectile.Layers.ConfigureBarrier();
            Barrier(new Vector3(0, 8f, half + 0.5f), new Vector3(map.Size + 2, 10, 1));
            Barrier(new Vector3(0, 8f, -half - 0.5f), new Vector3(map.Size + 2, 10, 1));
            Barrier(new Vector3(half + 0.5f, 8f, 0), new Vector3(1, 10, map.Size));
            Barrier(new Vector3(-half - 0.5f, 8f, 0), new Vector3(1, 10, map.Size));

            // Engeller ve rampalar (OYN-FR-020): sabit tohum; doğuş bölgeleri boş bırakılır
            var rng = new System.Random(map.Seed);
            var adRng = new System.Random(map.Seed + 1); // panolar yerleşimi değiştirmesin
            var spawnClear = 9f;
            var placed = 0;
            for (var tries = 0; placed < map.Obstacles && tries < map.Obstacles * 20; tries++)
            {
                var size = new Vector3(Range(rng, 1.5f, 4.5f), Range(rng, 1f, 2.8f), Range(rng, 1.5f, 4.5f));
                var pos = new Vector3(Range(rng, -half + 4f, half - 4f), size.y / 2f, Range(rng, -half + 4f, half - 4f));
                if (Mathf.Abs(Mathf.Abs(pos.z) - (half - 6f)) < spawnClear && Mathf.Abs(pos.x) < spawnClear) continue;
                var obstacle = Box($"Obstacle_{placed}", pos, size, obstacleMaterial);
                // reklam panosu (OYN-FR-090): geniş ve yüksek engellerin bir kısmında, rastgele bir yüzde
                Vector3? adSide = null; // panolu yüze pencere ve kapı konmaz
                if (size.y > 1.8f && Mathf.Max(size.x, size.z) > 3f && adRng.Next(3) == 0)
                {
                    var alongX = size.x >= size.z;
                    var side = adRng.Next(2) == 0 ? -1f : 1f;
                    var normal = alongX ? new Vector3(0, 0, side) : new Vector3(side, 0, 0);
                    var width = (alongX ? size.x : size.z) * 0.8f;
                    var face = pos + Vector3.Scale(normal, size * 0.5f);
                    Billboard(face, normal, new Vector2(width, Mathf.Min(1.2f, size.y * 0.5f)), size.y * 0.55f, placed);
                    adSide = normal;
                }
                if (dress) Scenery.DressObstacle(obstacle, pos, size, map.Scenery, sceneryRng, adSide);
                placed++;
            }
            for (var i = 0; i < map.Ramps; i++)
            {
                var x = (i - (map.Ramps - 1) / 2f) * (map.Size / (map.Ramps + 1)) * 1.2f;
                var z = Range(rng, -half * 0.4f, half * 0.4f);
                var ramp = Box($"Ramp_{i}", new Vector3(x, 0.6f, z), new Vector3(3, 0.4f, 7), obstacleMaterial);
                ramp.transform.rotation = Quaternion.Euler(i % 2 == 0 ? 20f : -20f, 0, 0);
            }

            // dış duvar panoları (OYN-FR-090): iç yüzde, aralıklı
            var n = 0;
            for (var d = -half + 10f; d <= half - 10f; d += 20f)
            {
                Billboard(new Vector3(d, 0, half), Vector3.back, new Vector2(7f, 1.8f), 1.5f, n++);
                Billboard(new Vector3(d, 0, -half), Vector3.forward, new Vector2(7f, 1.8f), 1.5f, n++);
                Billboard(new Vector3(half, 0, d), Vector3.left, new Vector2(7f, 1.8f), 1.5f, n++);
                Billboard(new Vector3(-half, 0, d), Vector3.right, new Vector2(7f, 1.8f), 1.5f, n++);
            }

            if (dress) Scenery.End();
            Debug.Log($"[Harita] {map.Name} ({map.Size:0}×{map.Size:0} m, {placed} engel, {map.Ramps} rampa, tema {map.Scenery})");
            Physics.SyncTransforms();
            Changed?.Invoke(map);
        }

        void Wall(string name, Vector3 pos, Vector3 size, Vector3 inward, MapDef map, bool dress)
        {
            var wall = Box(name, pos, size, wallMaterial);
            if (dress) Scenery.DressWall(wall, pos, size, inward, map.Scenery, map.Half);
        }

        void Barrier(Vector3 pos, Vector3 size)
        {
            var go = new GameObject("WallBarrier");
            go.transform.SetParent(_root);
            go.transform.position = pos;
            go.transform.localScale = size;
            go.AddComponent<BoxCollider>();
            go.layer = Projectile.Layers.HeadBarrier;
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

        // Yer tutucu reklamlar (AK-021: gerçek içerik sunucudan gelecek). Gerçek marka kullanılmaz.
        static readonly string[] AdTexts =
        {
            "REKLAM ALANI", "Kafa Kafaya\nSezon 1", "BURAYA\nREKLAMINIZ", "Taze Yumurta\nKooperatifi",
            "Pervaneli Şapka\nAtölyesi", "Bıyık Bakım\nSalonu",
        };
        static readonly Color[] AdColors =
        {
            new(0.95f, 0.8f, 0.2f), new(0.2f, 0.6f, 0.95f), new(0.95f, 0.35f, 0.3f), new(0.3f, 0.8f, 0.45f),
            new(0.7f, 0.4f, 0.9f), new(1f, 0.55f, 0.15f),
        };
        static Font _font;
        static Material _textMat;

        /// <summary>Derinlik sınayan yazı malzemesi (yazı önündeki engelin içinden görünmesin); yoksa yerleşik malzeme.</summary>
        static Material TextMaterial()
        {
            if (_textMat != null) return _textMat;
            var shader = Resources.Load<Shader>("Shaders/TextDepth");
            if (shader == null || !shader.isSupported) return _font.material;
            _textMat = new Material(shader) { mainTexture = _font.material.mainTexture };
            Font.textureRebuilt += f => { if (f == _font && _textMat != null) _textMat.mainTexture = f.material.mainTexture; };
            return _textMat;
        }

        /// <summary>
        /// Reklam panosu: yüzeye yapışık ince levha ve yazı (OYN-FR-090). Çarpıştırıcısı yoktur; geometri ve
        /// fizik değişmez. Sunucuda kurulmaz (görsel).
        /// </summary>
        void Billboard(Vector3 surface, Vector3 normal, Vector2 size, float centerY, int index)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var color = AdColors[index % AdColors.Length];
            var rot = Quaternion.LookRotation(-normal, Vector3.up); // +z duvara doğru: yazı içeriden okunur
            var basePos = new Vector3(surface.x, centerY, surface.z) + normal * 0.03f;

            var frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyImmediate(frame.GetComponent<Collider>());
            frame.name = "Ad";
            frame.transform.SetParent(_root);
            frame.transform.SetPositionAndRotation(basePos, rot);
            frame.transform.localScale = new Vector3(size.x, size.y, 0.04f);
            frame.GetComponent<Renderer>().sharedMaterial = FaceBuilder.Mat(color);

            var inner = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyImmediate(inner.GetComponent<Collider>());
            inner.transform.SetParent(_root);
            inner.transform.SetPositionAndRotation(basePos + normal * 0.02f, rot);
            inner.transform.localScale = new Vector3(size.x - 0.2f, size.y - 0.2f, 0.04f);
            inner.GetComponent<Renderer>().sharedMaterial = FaceBuilder.Mat(new Color(0.97f, 0.96f, 0.92f));

            if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_font == null) return;
            var text = new GameObject("AdText");
            text.transform.SetParent(_root);
            text.transform.SetPositionAndRotation(basePos + normal * 0.05f, rot);
            var tm = text.AddComponent<TextMesh>();
            tm.font = _font;
            tm.text = AdTexts[index % AdTexts.Length];
            tm.fontSize = 64;
            tm.characterSize = size.y * 0.055f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = color * 0.6f + new Color(0, 0, 0, 0.4f);
            text.GetComponent<MeshRenderer>().sharedMaterial = TextMaterial();
            // yazı levhadan taşmasın
            var bounds = text.GetComponent<MeshRenderer>().bounds.size;
            var width = Mathf.Max(Mathf.Abs(Vector3.Dot(bounds, rot * Vector3.right)), 0.01f);
            if (width > size.x * 0.9f) tm.characterSize *= size.x * 0.9f / width;
        }

        static float Range(System.Random rng, float min, float max) => (float)(min + rng.NextDouble() * (max - min));
    }
}
