using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>Haritanın çevre teması (YGD OYN-FR-100, AK-024).</summary>
    public enum SceneryKind : byte { City, Village, Farm }

    /// <summary>
    /// Engelleri ve dış duvarları temaya uygun nesneler olarak süsler: şehirde bina, konteyner, beton blok; köyde düz
    /// damlı ev, taş duvar, odun yığını; çiftlikte ahır, saman yığını, sandık. Yalnız görseldir: parçaların çarpıştırıcısı
    /// yoktur, engelin kutu çarpıştırıcısı aynı kalır ve görünüş kutunun içine sığar (çatılar en çok 0,35 m'lik sığ eğimle,
    /// üst yüzey kutunun üstüdür). Sunucuda çağrılmaz. Prototip şekilleri; kalıcı modeller AK-024.
    /// </summary>
    public static class Scenery
    {
        const float RoofHeight = 0.35f;

        static Transform _root;
        static Vector3? _adSide;

        /// <summary>Bu yüzde reklam panosu var mı (OYN-FR-090): pencere, kapı ve süs konmaz.</summary>
        static bool HasAd(Vector3 n) => _adSide.HasValue && Vector3.Dot(_adSide.Value, n) > 0.5f;

        /// <summary>Süsleme parçalarının toplandığı nesne (statik birleştirme için ayrı tutulur).</summary>
        public static Transform Begin(Transform arena)
        {
            _root = new GameObject("Scenery").transform;
            _root.SetParent(arena);
            return _root;
        }

        /// <summary>Parçaları tek çizimde toplamaya yakın birleştirir (mobilde çizim çağrısı azalır).</summary>
        public static void End()
        {
            if (_root != null) StaticBatchingUtility.Combine(_root.gameObject);
            _root = null;
        }

        // --- engeller ---

        /// <summary>Engel kutusu: merkez pos (y = boy/2), boyut size. rng yalnız görünüş seçimi içindir.</summary>
        public static void DressObstacle(GameObject box, Vector3 pos, Vector3 size, SceneryKind kind, System.Random rng, Vector3? adSide = null)
        {
            _adSide = adSide;
            var tall = size.y >= 2f;
            var longest = Mathf.Max(size.x, size.z);
            switch (kind)
            {
                case SceneryKind.City:
                    if (tall) Building(box, pos, size, rng);
                    else if (longest >= 3f) Container(box, pos, size, rng);
                    else Barrier(box, pos, size);
                    break;
                case SceneryKind.Village:
                    if (tall) House(box, pos, size, rng);
                    else if (rng.Next(2) == 0) StoneWall(box, pos, size, rng);
                    else WoodPile(box, pos, size);
                    break;
                default:
                    if (tall) Barn(box, pos, size, rng);
                    else if (rng.Next(3) > 0) HayStack(box, pos, size);
                    else Crate(box, pos, size);
                    break;
            }
        }

        static void Building(GameObject box, Vector3 pos, Vector3 size, System.Random rng)
        {
            Color[] walls = { new(0.68f, 0.33f, 0.27f), new(0.85f, 0.8f, 0.68f), new(0.55f, 0.62f, 0.7f), new(0.78f, 0.7f, 0.55f) };
            Body(box, Pick(walls, rng));
            var glass = new Color(0.22f, 0.32f, 0.45f);
            var doorSide = DoorSide(rng.Next(4), size);
            for (var s = 0; s < 4; s++)
            {
                var (n, t, w, d) = Side(size, s);
                if (HasAd(n)) continue;
                var cols = Mathf.Max(1, Mathf.FloorToInt(w / 1.1f));
                var rows = Mathf.Max(1, Mathf.FloorToInt((size.y - 0.5f) / 0.9f));
                for (var r = 0; r < rows; r++)
                for (var c = 0; c < cols; c++)
                {
                    var u = (c + 0.5f) / cols * w - w / 2f;
                    var v = 0.75f + r * 0.9f;
                    if (s == doorSide && r == 0 && c == cols / 2) continue; // kapı yeri
                    if (v + 0.3f > size.y - 0.15f) continue;
                    FacePart(pos, n, t, d, u, v, new Vector2(0.55f, 0.5f), glass);
                }
                if (s == doorSide) FacePart(pos, n, t, d, ((cols / 2) + 0.5f) / cols * w - w / 2f, 0.6f, new Vector2(0.7f, 1.2f), new Color(0.3f, 0.22f, 0.16f));
                // üst kenar bandı
                FacePart(pos, n, t, d, 0f, size.y - 0.08f, new Vector2(w + 0.02f, 0.16f), new Color(0.35f, 0.35f, 0.38f), 0.04f);
            }
        }

        static void Container(GameObject box, Vector3 pos, Vector3 size, System.Random rng)
        {
            Color[] colors = { new(0.85f, 0.4f, 0.15f), new(0.15f, 0.4f, 0.65f), new(0.2f, 0.55f, 0.3f), new(0.7f, 0.15f, 0.15f) };
            var c = Pick(colors, rng);
            Body(box, c);
            var rib = c * 0.75f;
            rib.a = 1f;
            var longX = size.x >= size.z;
            for (var s = 0; s < 4; s++)
            {
                var (n, t, w, d) = Side(size, s);
                var isLong = longX ? Mathf.Abs(n.z) > 0.5f : Mathf.Abs(n.x) > 0.5f;
                if (isLong)
                {
                    var count = Mathf.FloorToInt(w / 0.35f);
                    for (var i = 1; i < count; i++)
                        FacePart(pos, n, t, d, i * w / count - w / 2f, size.y / 2f, new Vector2(0.08f, size.y - 0.1f), rib);
                }
                else
                {
                    // kapı: iki kanat çizgisi ve kilit kolları
                    FacePart(pos, n, t, d, 0f, size.y / 2f, new Vector2(0.05f, size.y - 0.1f), rib);
                    FacePart(pos, n, t, d, -w * 0.2f, size.y / 2f, new Vector2(0.05f, size.y - 0.15f), new Color(0.75f, 0.75f, 0.75f), 0.05f);
                    FacePart(pos, n, t, d, w * 0.2f, size.y / 2f, new Vector2(0.05f, size.y - 0.15f), new Color(0.75f, 0.75f, 0.75f), 0.05f);
                }
            }
        }

        static void Barrier(GameObject box, Vector3 pos, Vector3 size)
        {
            Body(box, new Color(0.66f, 0.66f, 0.64f));
            var yellow = new Color(0.95f, 0.78f, 0.1f);
            var black = new Color(0.12f, 0.12f, 0.12f);
            for (var s = 0; s < 4; s++)
            {
                var (n, t, w, d) = Side(size, s);
                var stripes = Mathf.Max(2, Mathf.FloorToInt(w / 0.4f));
                for (var i = 0; i < stripes; i++)
                    FacePart(pos, n, t, d, (i + 0.5f) * w / stripes - w / 2f, size.y - 0.25f, new Vector2(w / stripes, 0.3f), i % 2 == 0 ? yellow : black);
            }
        }

        static void House(GameObject box, Vector3 pos, Vector3 size, System.Random rng)
        {
            Color[] walls = { new(0.93f, 0.88f, 0.78f), new(0.85f, 0.74f, 0.58f), new(0.96f, 0.95f, 0.91f) };
            var wallH = size.y - RoofHeight;
            Walls(box, pos, size, wallH, Pick(walls, rng));
            Roof(pos, size, new Color(0.72f, 0.3f, 0.2f), 0.15f);
            var frame = new Color(0.25f, 0.45f, 0.7f);
            var doorSide = DoorSide(rng.Next(4), size);
            for (var s = 0; s < 4; s++)
            {
                var (n, t, w, d) = Side(size, s);
                if (HasAd(n)) continue;
                if (s == doorSide)
                {
                    FacePart(pos, n, t, d, 0f, 0.65f, new Vector2(0.75f, 1.3f), new Color(0.45f, 0.3f, 0.18f));
                    continue;
                }
                var count = w > 2.8f ? 2 : 1;
                for (var i = 0; i < count; i++)
                {
                    var u = count == 1 ? 0f : (i == 0 ? -w * 0.25f : w * 0.25f);
                    var v = Mathf.Min(wallH * 0.55f, wallH - 0.5f);
                    FacePart(pos, n, t, d, u, v, new Vector2(0.62f, 0.62f), frame);
                    FacePart(pos, n, t, d, u, v, new Vector2(0.44f, 0.44f), new Color(0.18f, 0.22f, 0.28f), 0.04f);
                }
            }
        }

        static void StoneWall(GameObject box, Vector3 pos, Vector3 size, System.Random rng)
        {
            Body(box, new Color(0.66f, 0.6f, 0.5f));
            for (var s = 0; s < 4; s++)
            {
                var (n, t, w, d) = Side(size, s);
                var stones = Mathf.FloorToInt(w * size.y * 1.2f);
                for (var i = 0; i < stones; i++)
                {
                    var sw = 0.25f + (float)rng.NextDouble() * 0.3f;
                    var sh = 0.15f + (float)rng.NextDouble() * 0.15f;
                    var u = ((float)rng.NextDouble() - 0.5f) * (w - sw);
                    var v = sh / 2f + (float)rng.NextDouble() * (size.y - 0.15f - sh);
                    var g = 0.42f + (float)rng.NextDouble() * 0.38f;
                    FacePart(pos, n, t, d, u, v, new Vector2(sw, sh), new Color(g, g * 0.92f, g * 0.8f), 0.04f);
                }
            }
            // kapak taşları: üst yüzey kutunun üstü kalır
            Part(PrimitiveType.Cube, new Vector3(pos.x, size.y - 0.06f, pos.z), new Vector3(size.x + 0.08f, 0.12f, size.z + 0.08f),
                new Color(0.7f, 0.68f, 0.64f));
        }

        static void WoodPile(GameObject box, Vector3 pos, Vector3 size)
        {
            Body(box, new Color(0.4f, 0.28f, 0.18f));
            var longX = size.x >= size.z;
            var shortSide = longX ? size.z : size.x;
            var cols = Mathf.Clamp(Mathf.RoundToInt(shortSide / 0.45f), 2, 6);
            var rows = Mathf.Clamp(Mathf.RoundToInt(size.y / 0.45f), 2, 5);
            var r = Mathf.Min(shortSide / cols, size.y / rows) * 0.46f;
            var axis = longX ? Vector3.right : Vector3.forward;
            var across = longX ? Vector3.forward : Vector3.right;
            var half = (longX ? size.x : size.z) / 2f;
            var rot = Quaternion.FromToRotation(Vector3.up, axis);
            foreach (var end in new[] { -1f, 1f })
                for (var row = 0; row < rows; row++)
                for (var col = 0; col < cols; col++)
                {
                    var offset = (col + 0.5f) / cols * shortSide - shortSide / 2f + (row % 2 == 0 ? 0f : r * 0.3f);
                    var p = new Vector3(pos.x, (row + 0.5f) * size.y / rows, pos.z) + across * offset + axis * (end * (half + 0.01f));
                    Part(PrimitiveType.Cylinder, p, new Vector3(r * 2f, 0.02f, r * 2f), new Color(0.82f, 0.66f, 0.45f), rot);
                }
        }

        static void Barn(GameObject box, Vector3 pos, Vector3 size, System.Random rng)
        {
            Color[] reds = { new(0.62f, 0.16f, 0.12f), new(0.5f, 0.12f, 0.1f) };
            var wallH = size.y - RoofHeight;
            Walls(box, pos, size, wallH, Pick(reds, rng));
            Roof(pos, size, new Color(0.3f, 0.3f, 0.32f), 0.15f);
            var white = new Color(0.95f, 0.94f, 0.9f);
            var longX = size.x >= size.z;
            var doorSide = longX ? (rng.Next(2) == 0 ? 0 : 1) : (rng.Next(2) == 0 ? 2 : 3);
            if (HasAd(Side(size, doorSide).n)) doorSide ^= 1; // panonun karşı yüzü
            for (var s = 0; s < 4; s++)
            {
                var (n, t, w, d) = Side(size, s);
                // köşe dikmeleri ve üst kuşak
                FacePart(pos, n, t, d, -w / 2f + 0.06f, wallH / 2f, new Vector2(0.12f, wallH), white);
                FacePart(pos, n, t, d, w / 2f - 0.06f, wallH / 2f, new Vector2(0.12f, wallH), white);
                FacePart(pos, n, t, d, 0f, wallH - 0.06f, new Vector2(w, 0.12f), white);
                if (s != doorSide || HasAd(n)) continue;
                var dw = Mathf.Min(1.8f, w * 0.5f);
                var dh = Mathf.Min(1.8f, wallH - 0.2f);
                FacePart(pos, n, t, d, 0f, dh / 2f, new Vector2(dw, dh), new Color(0.55f, 0.14f, 0.1f), 0.03f);
                FacePart(pos, n, t, d, -dw / 2f, dh / 2f, new Vector2(0.1f, dh), white, 0.05f);
                FacePart(pos, n, t, d, dw / 2f, dh / 2f, new Vector2(0.1f, dh), white, 0.05f);
                FacePart(pos, n, t, d, 0f, dh, new Vector2(dw + 0.1f, 0.1f), white, 0.05f);
                // kapıdaki X
                var diag = Mathf.Sqrt(dw * dw + dh * dh);
                var angle = Mathf.Atan2(dh, dw) * Mathf.Rad2Deg;
                FacePart(pos, n, t, d, 0f, dh / 2f, new Vector2(diag - 0.1f, 0.09f), white, 0.05f, angle);
                FacePart(pos, n, t, d, 0f, dh / 2f, new Vector2(diag - 0.1f, 0.09f), white, 0.05f, -angle);
            }
        }

        static void HayStack(GameObject box, Vector3 pos, Vector3 size)
        {
            Body(box, new Color(0.88f, 0.75f, 0.35f));
            var line = new Color(0.72f, 0.58f, 0.24f);
            for (var s = 0; s < 4; s++)
            {
                var (n, t, w, d) = Side(size, s);
                var rows = Mathf.Max(1, Mathf.RoundToInt(size.y / 0.5f));
                for (var r = 1; r < rows; r++) FacePart(pos, n, t, d, 0f, r * size.y / rows, new Vector2(w, 0.05f), line);
                var cols = Mathf.Max(1, Mathf.RoundToInt(w / 1f));
                for (var c = 1; c < cols; c++) FacePart(pos, n, t, d, c * w / cols - w / 2f, size.y / 2f, new Vector2(0.05f, size.y), line);
                // bağ ipleri
                FacePart(pos, n, t, d, -w * 0.25f, size.y / 2f, new Vector2(0.03f, size.y), new Color(0.35f, 0.25f, 0.15f), 0.03f);
                FacePart(pos, n, t, d, w * 0.25f, size.y / 2f, new Vector2(0.03f, size.y), new Color(0.35f, 0.25f, 0.15f), 0.03f);
            }
        }

        static void Crate(GameObject box, Vector3 pos, Vector3 size)
        {
            Body(box, new Color(0.66f, 0.5f, 0.3f));
            var frame = new Color(0.45f, 0.32f, 0.18f);
            for (var s = 0; s < 4; s++)
            {
                var (n, t, w, d) = Side(size, s);
                FacePart(pos, n, t, d, -w / 2f + 0.08f, size.y / 2f, new Vector2(0.16f, size.y), frame);
                FacePart(pos, n, t, d, w / 2f - 0.08f, size.y / 2f, new Vector2(0.16f, size.y), frame);
                FacePart(pos, n, t, d, 0f, 0.08f, new Vector2(w, 0.16f), frame);
                FacePart(pos, n, t, d, 0f, size.y - 0.08f, new Vector2(w, 0.16f), frame);
                var iw = w - 0.32f;
                var ih = size.y - 0.32f;
                FacePart(pos, n, t, d, 0f, size.y / 2f, new Vector2(Mathf.Sqrt(iw * iw + ih * ih), 0.12f), frame, 0.02f,
                    Mathf.Atan2(ih, iw) * Mathf.Rad2Deg);
            }
        }

        // --- dış duvarlar ---

        /// <summary>Dış duvarın iç yüzü: duvar merkezi, boyutu ve alanın içine bakan yön.</summary>
        public static void DressWall(GameObject wall, Vector3 center, Vector3 size, Vector3 inward, SceneryKind kind, float half)
        {
            _adSide = null;
            // duvar panoları (ArenaBuilder) −half+10'dan 20 m arayla, 7 m eninde: dikmeler panoların içinden çıkmasın
            bool NearAd(float x)
            {
                if (x < -half + 6f || x > half - 6f) return false;
                var m = Mathf.Repeat(x - (-half + 10f), 20f);
                return Mathf.Min(m, 20f - m) < 4.2f;
            }
            var along = Mathf.Abs(inward.x) > 0.5f ? Vector3.forward : Vector3.right;
            var length = Mathf.Abs(inward.x) > 0.5f ? size.z : size.x;
            var faceDist = Mathf.Abs(Vector3.Dot(size, inward)) / 2f;
            var basePos = new Vector3(center.x, 0f, center.z);
            switch (kind)
            {
                case SceneryKind.City:
                    Body(wall, new Color(0.62f, 0.62f, 0.6f));
                    for (var x = -length / 2f + 3f; x < length / 2f; x += 6f)
                        if (!NearAd(x)) FacePart(basePos, inward, along, faceDist, x, size.y / 2f, new Vector2(0.6f, size.y), new Color(0.5f, 0.5f, 0.49f), 0.1f);
                    Part(PrimitiveType.Cube, new Vector3(center.x, size.y - 0.08f, center.z), Vector3.Scale(size, Abs(along)) + Abs(inward) * (Mathf.Abs(Vector3.Dot(size, inward)) + 0.15f) + Vector3.up * 0.16f,
                        new Color(0.75f, 0.75f, 0.73f));
                    break;
                case SceneryKind.Village:
                    Body(wall, new Color(0.58f, 0.55f, 0.5f));
                    FacePart(basePos, inward, along, faceDist, 0f, 0.25f, new Vector2(length, 0.5f), new Color(0.48f, 0.46f, 0.42f), 0.04f);
                    Part(PrimitiveType.Cube, new Vector3(center.x, size.y - 0.08f, center.z), Vector3.Scale(size, Abs(along)) + Abs(inward) * (Mathf.Abs(Vector3.Dot(size, inward)) + 0.15f) + Vector3.up * 0.16f,
                        new Color(0.68f, 0.66f, 0.6f));
                    break;
                default:
                    Body(wall, new Color(0.52f, 0.37f, 0.22f));
                    for (var y = 0.5f; y < size.y; y += 0.5f)
                        FacePart(basePos, inward, along, faceDist, 0f, y, new Vector2(length, 0.04f), new Color(0.35f, 0.24f, 0.14f), 0.01f);
                    for (var x = -length / 2f + 2.5f; x < length / 2f; x += 5f)
                        if (!NearAd(x)) FacePart(basePos, inward, along, faceDist, x, size.y / 2f, new Vector2(0.3f, size.y), new Color(0.4f, 0.28f, 0.16f), 0.08f);
                    break;
            }
        }

        // --- yardımcılar ---

        /// <summary>Kapı panolu yüze düşerse karşı yüze alınır.</summary>
        static int DoorSide(int s, Vector3 size) => HasAd(Side(size, s).n) ? s ^ 1 : s;

        static Vector3 Abs(Vector3 v) => new(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        static Color Pick(Color[] colors, System.Random rng) => colors[rng.Next(colors.Length)];

        static void Body(GameObject box, Color color) => box.GetComponent<Renderer>().sharedMaterial = FaceBuilder.Mat(color);

        /// <summary>Çatılı yapı: kutunun kendisi gizlenir (çarpıştırıcı kalır), duvar ayrı parçadır.</summary>
        static void Walls(GameObject box, Vector3 pos, Vector3 size, float height, Color color)
        {
            box.GetComponent<Renderer>().enabled = false;
            Part(PrimitiveType.Cube, new Vector3(pos.x, height / 2f, pos.z), new Vector3(size.x, height, size.z), color);
        }

        /// <summary>Sığ beşik çatı: saçak altı duvar üstünde, mahya kutunun üstünde.</summary>
        static void Roof(Vector3 pos, Vector3 size, Color color, float overhang)
        {
            var longX = size.x >= size.z;
            var go = new GameObject("Roof");
            go.transform.SetParent(_root);
            go.transform.SetPositionAndRotation(new Vector3(pos.x, size.y - RoofHeight, pos.z), longX ? Quaternion.Euler(0, 90, 0) : Quaternion.identity);
            go.transform.localScale = new Vector3((longX ? size.z : size.x) + overhang * 2f, RoofHeight, (longX ? size.x : size.z) + overhang * 2f);
            go.AddComponent<MeshFilter>().sharedMesh = PrismMesh();
            go.AddComponent<MeshRenderer>().sharedMaterial = FaceBuilder.Mat(color);
        }

        /// <summary>Bir yan yüz: dış normal, yüz boyunca yön, yüz genişliği ve merkezden yüze uzaklık.</summary>
        static (Vector3 n, Vector3 t, float w, float d) Side(Vector3 size, int s) => s switch
        {
            0 => (Vector3.forward, Vector3.right, size.x, size.z / 2f),
            1 => (Vector3.back, Vector3.right, size.x, size.z / 2f),
            2 => (Vector3.right, Vector3.forward, size.z, size.x / 2f),
            _ => (Vector3.left, Vector3.forward, size.z, size.x / 2f),
        };

        /// <summary>Yüze yapışık ince levha: u yüz boyunca, v yerden yükseklik (merkez).</summary>
        static void FacePart(Vector3 center, Vector3 n, Vector3 t, float d, float u, float v, Vector2 size, Color color,
            float thickness = 0.02f, float rollDeg = 0f)
        {
            if (HasAd(n)) return; // panonun altında kalmasın (duvarlarda _adSide boş)
            var p = new Vector3(center.x, v, center.z) + n * (d + thickness / 2f) + t * u;
            var rot = Quaternion.LookRotation(n, Vector3.up) * Quaternion.Euler(0, 0, rollDeg);
            Part(PrimitiveType.Cube, p, new Vector3(size.x, size.y, thickness), color, rot);
        }

        static void Part(PrimitiveType type, Vector3 pos, Vector3 scale, Color color, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(_root);
            go.transform.SetPositionAndRotation(pos, rot ?? Quaternion.identity);
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = FaceBuilder.Mat(color);
        }

        static Mesh _prism;

        /// <summary>Üçgen prizma: taban x −0,5…0,5, y 0…1 (mahya), z −0,5…0,5. Düz gölgeli.</summary>
        static Mesh PrismMesh()
        {
            if (_prism != null) return _prism;
            Vector3 a = new(-0.5f, 0, -0.5f), b = new(0.5f, 0, -0.5f), c = new(0, 1, -0.5f);
            Vector3 a2 = new(-0.5f, 0, 0.5f), b2 = new(0.5f, 0, 0.5f), c2 = new(0, 1, 0.5f);
            var verts = new[]
            {
                a, c, b,            // ön alın
                a2, b2, c2,         // arka alın
                a, a2, c2, a, c2, c, // sol eğim
                b, c, c2, b, c2, b2, // sağ eğim
                a, b, b2, a, b2, a2, // alt
            };
            var tris = new int[verts.Length];
            for (var i = 0; i < tris.Length; i++) tris[i] = i;
            _prism = new Mesh { name = "RoofPrism", vertices = verts, triangles = tris };
            _prism.RecalculateNormals();
            _prism.RecalculateBounds();
            return _prism;
        }
    }
}
