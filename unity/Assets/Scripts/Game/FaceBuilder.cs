using System.Collections.Generic;
using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Yüz parçalarını ve tavuk görünümünü basit şekillerden kurar (YGD KRK-FR-070/080). Yalnız görseldir:
    /// parçaların çarpıştırıcısı yoktur, kafanın isabet küresi (yarıçap 0,5) değişmez. Kafanın önü yerel +z.
    /// Sanat yönü belirlenince (AK-019) bu parçalar modellerle değiştirilecek.
    /// </summary>
    public static class FaceBuilder
    {
        public const string RootName = "Face";
        const float R = 0.5f; // kafa yarıçapı

        static readonly Color Black = new(0.06f, 0.06f, 0.07f);
        static readonly Color White = new(0.97f, 0.97f, 0.95f);
        static readonly Color Pink = new(1f, 0.55f, 0.65f);
        static readonly Color Red = new(0.9f, 0.12f, 0.1f);
        static readonly Color Orange = new(1f, 0.62f, 0.08f);
        static readonly Color Gold = new(1f, 0.8f, 0.15f);
        static readonly Color Brown = new(0.35f, 0.2f, 0.1f);

        static readonly Dictionary<Color, Material> Mats = new();
        static Mesh _cone;

        /// <summary>Kafanın yüzünü (ya da tavuğunu) yeniden kurar ve canlandırıcıyı döndürür.</summary>
        public static FaceAnimator Build(Transform head, ushort look, byte theme, Color teamColor)
        {
            var old = head.Find(RootName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var root = new GameObject(RootName).transform;
            root.SetParent(head, false);
            var anim = root.gameObject.AddComponent<FaceAnimator>();
            var dark = teamColor * 0.72f; dark.a = 1f;
            var chicken = theme == Theme.Chicken;
            var accessory = Look.Get(look, Look.Accessory);

            Eyes(root, anim, Look.Get(look, Look.Eyes), dark);
            if (chicken) Chicken(root, anim, dark, accessory == 0);
            else
            {
                Nose(root, Look.Get(look, Look.Nose), dark);
                Mouth(root, Look.Get(look, Look.Mouth));
            }
            Accessory(root, anim, accessory);
            return anim;
        }

        // --- parçalar ---

        static void Eyes(Transform root, FaceAnimator anim, int kind, Color lid)
        {
            if (kind == 6) // tepegöz
            {
                var c = Surface(16f, 0f, 0.93f);
                Part(root, PrimitiveType.Sphere, c, Vector3.one * 0.36f, White);
                anim.AddPupil(Part(root, PrimitiveType.Sphere, Surface(16f, 0f, 1.17f), Vector3.one * 0.15f, Black), 0.06f);
                return;
            }
            foreach (var side in new[] { -1f, 1f })
            {
                var yaw = 20f * side;
                switch (kind)
                {
                    case 0: // boncuk
                        Part(root, PrimitiveType.Sphere, Surface(14f, yaw, 0.96f), Vector3.one * 0.17f, Black);
                        break;
                    case 1: // fırıl fırıl (oynak göz)
                        Part(root, PrimitiveType.Sphere, Surface(15f, yaw, 0.94f), Vector3.one * 0.27f, White);
                        anim.AddPupil(Part(root, PrimitiveType.Sphere, Surface(15f, yaw, 1.19f), Vector3.one * 0.12f, Black), 0.07f);
                        break;
                    case 2: // uykulu: göz kapağı yarıya inmiş
                        Part(root, PrimitiveType.Sphere, Surface(13f, yaw, 0.95f), Vector3.one * 0.2f, White);
                        Part(root, PrimitiveType.Sphere, Surface(9f, yaw, 1.13f), new Vector3(0.08f, 0.06f, 0.05f), Black);
                        Part(root, PrimitiveType.Sphere, Surface(17f, yaw, 0.97f), new Vector3(0.23f, 0.12f, 0.21f), lid);
                        break;
                    case 3: // kızgın
                        Part(root, PrimitiveType.Sphere, Surface(12f, yaw, 0.96f), Vector3.one * 0.15f, Black);
                        Part(root, PrimitiveType.Cube, Surface(25f, yaw, 1.0f), new Vector3(0.2f, 0.045f, 0.05f), Black, new Vector3(0, 0, -24f * side));
                        break;
                    case 4: // şaşı: göz bebekleri burna kaçmış
                        Part(root, PrimitiveType.Sphere, Surface(14f, yaw, 0.94f), Vector3.one * 0.23f, White);
                        Part(root, PrimitiveType.Sphere, Surface(side < 0 ? 12f : 17f, yaw - 9f * side, 1.16f), Vector3.one * 0.1f, Black);
                        break;
                    case 5: // güneş gözlüğü
                        Part(root, PrimitiveType.Cube, Surface(13f, 19f * side, 1.01f), new Vector3(0.22f, 0.14f, 0.04f), Black);
                        break;
                }
            }
            if (kind == 5) Part(root, PrimitiveType.Cube, Surface(15f, 0f, 1.03f), new Vector3(0.12f, 0.03f, 0.03f), Black);
        }

        static void Nose(Transform root, int kind, Color dark)
        {
            switch (kind)
            {
                case 1: Part(root, PrimitiveType.Sphere, Surface(-2f, 0f, 1.0f), Vector3.one * 0.1f, dark); break;
                case 2: Part(root, PrimitiveType.Sphere, Surface(-2f, 0f, 1.06f), Vector3.one * 0.21f, Red); break;
                case 3: Part(root, PrimitiveType.Cylinder, Surface(-2f, 0f, 1.38f), new Vector3(0.07f, 0.2f, 0.07f), dark, new Vector3(90f, 0, 0)); break;
                case 4:
                    Part(root, PrimitiveType.Cylinder, Surface(-3f, 0f, 1.02f), new Vector3(0.18f, 0.03f, 0.13f), Pink, new Vector3(90f, 0, 0));
                    foreach (var s in new[] { -1f, 1f })
                        Part(root, PrimitiveType.Sphere, Surface(-3f, 4f * s, 1.08f), Vector3.one * 0.04f, Black);
                    break;
                case 5: Part(root, PrimitiveType.Sphere, Surface(-4f, 0f, 1.0f), new Vector3(0.22f, 0.17f, 0.17f), dark); break;
            }
        }

        static void Mouth(Transform root, int kind)
        {
            switch (kind)
            {
                case 0: Arc(root, 1f); break;
                case 1:
                    Part(root, PrimitiveType.Cube, Surface(-24f, 0f, 0.98f), new Vector3(0.3f, 0.1f, 0.05f), White);
                    Part(root, PrimitiveType.Cube, Surface(-24f, 0f, 1.0f), new Vector3(0.31f, 0.012f, 0.05f), Black);
                    break;
                case 2: Part(root, PrimitiveType.Sphere, Surface(-26f, 0f, 0.98f), new Vector3(0.1f, 0.14f, 0.06f), Black); break;
                case 3:
                    Arc(root, 1f);
                    Part(root, PrimitiveType.Sphere, Surface(-33f, 2f, 1.0f), new Vector3(0.1f, 0.13f, 0.05f), Pink, new Vector3(-20f, 0, 0));
                    break;
                case 4:
                    foreach (var s in new[] { -1f, 1f })
                        Part(root, PrimitiveType.Sphere, Surface(-13f, 8f * s, 1.02f), new Vector3(0.19f, 0.07f, 0.07f), Brown, new Vector3(0, 0, 14f * s));
                    Part(root, PrimitiveType.Sphere, Surface(-27f, 0f, 0.98f), new Vector3(0.07f, 0.05f, 0.04f), Black);
                    break;
                case 5: Arc(root, -1f); break;
                case 6:
                    Part(root, PrimitiveType.Cube, Surface(-22f, 0f, 0.99f), new Vector3(0.2f, 0.02f, 0.04f), Black);
                    foreach (var s in new[] { -1f, 1f })
                        Part(root, PrimitiveType.Cube, Surface(-27f, 2.6f * s, 1.0f), new Vector3(0.045f, 0.08f, 0.03f), White);
                    break;
            }
        }

        /// <summary>Beş noktalı gülümseme (curve 1) ya da somurtma (-1).</summary>
        static void Arc(Transform root, float curve)
        {
            for (var i = -2; i <= 2; i++)
                Part(root, PrimitiveType.Sphere, Surface(-24f + curve * i * i * 1.8f, i * 9f, 0.98f), Vector3.one * 0.065f, Black);
        }

        static void Accessory(Transform root, FaceAnimator anim, int kind)
        {
            switch (kind)
            {
                case 1: // parti şapkası
                    Cone(root, new Vector3(0.05f, 0.42f, 0f), new Vector3(0.34f, 0.46f, 0.34f), new Color(0.95f, 0.3f, 0.75f), new Vector3(0, 0, -12f));
                    Part(root, PrimitiveType.Sphere, new Vector3(-0.045f, 0.87f, 0f), Vector3.one * 0.1f, Gold);
                    break;
                case 2: // taç
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.45f, 0), new Vector3(0.4f, 0.05f, 0.4f), Gold);
                    for (var i = 0; i < 5; i++)
                    {
                        var a = i * Mathf.PI * 2f / 5f;
                        Cone(root, new Vector3(Mathf.Sin(a) * 0.16f, 0.48f, Mathf.Cos(a) * 0.16f), new Vector3(0.09f, 0.17f, 0.09f), Gold, Vector3.zero);
                    }
                    Part(root, PrimitiveType.Sphere, new Vector3(0, 0.47f, 0.2f), Vector3.one * 0.06f, Red);
                    break;
                case 3: // pervaneli şapka
                    Part(root, PrimitiveType.Sphere, new Vector3(0, 0.34f, 0), new Vector3(0.6f, 0.34f, 0.6f), new Color(1f, 0.85f, 0.1f));
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.55f, 0), new Vector3(0.03f, 0.05f, 0.03f), Black);
                    var rotor = new GameObject("Rotor").transform;
                    rotor.SetParent(root, false);
                    rotor.localPosition = new Vector3(0, 0.6f, 0);
                    Part(rotor, PrimitiveType.Cube, Vector3.zero, new Vector3(0.44f, 0.015f, 0.07f), Red);
                    Part(rotor, PrimitiveType.Cube, Vector3.zero, new Vector3(0.07f, 0.015f, 0.44f), new Color(0.2f, 0.5f, 1f));
                    anim.AddSpinner(rotor);
                    break;
                case 4: // anten
                    foreach (var s in new[] { -1f, 1f })
                    {
                        var stalk = new GameObject("Antenna").transform;
                        stalk.SetParent(root, false);
                        stalk.localPosition = new Vector3(0.12f * s, 0.44f, 0f);
                        stalk.localRotation = Quaternion.Euler(0, 0, -22f * s);
                        Part(stalk, PrimitiveType.Cylinder, new Vector3(0, 0.15f, 0), new Vector3(0.025f, 0.15f, 0.025f), Black);
                        Part(stalk, PrimitiveType.Sphere, new Vector3(0, 0.32f, 0), Vector3.one * 0.09f, Red);
                        anim.AddSpring(stalk);
                    }
                    break;
                case 5: // silindir şapka
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.44f, 0), new Vector3(0.58f, 0.012f, 0.58f), Black);
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.64f, 0), new Vector3(0.34f, 0.2f, 0.34f), Black);
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.49f, 0), new Vector3(0.345f, 0.035f, 0.345f), Red);
                    break;
            }
        }

        static void Chicken(Transform root, FaceAnimator anim, Color dark, bool comb)
        {
            Cone(root, Surface(-2f, 0f, 0.86f), new Vector3(0.17f, 0.26f, 0.17f), Orange, new Vector3(90f, 0, 0)); // gaga
            Part(root, PrimitiveType.Sphere, Surface(-24f, 0f, 0.98f), new Vector3(0.08f, 0.15f, 0.07f), Red);     // gıdı
            if (comb)
            {
                Part(root, PrimitiveType.Sphere, new Vector3(0, 0.5f, 0.15f), new Vector3(0.09f, 0.16f, 0.14f), Red);
                Part(root, PrimitiveType.Sphere, new Vector3(0, 0.56f, 0.02f), new Vector3(0.09f, 0.2f, 0.16f), Red);
                Part(root, PrimitiveType.Sphere, new Vector3(0, 0.51f, -0.12f), new Vector3(0.09f, 0.15f, 0.13f), Red);
            }
            foreach (var s in new[] { -1f, 1f })
            {
                var wing = new GameObject("Wing").transform; // kanat: omuzdan döner
                wing.SetParent(root, false);
                wing.localPosition = new Vector3(0.42f * s, 0.1f, -0.02f);
                Part(wing, PrimitiveType.Sphere, new Vector3(0.05f * s, -0.12f, 0f), new Vector3(0.12f, 0.34f, 0.42f), dark);
                anim.AddWing(wing, s);
                Part(root, PrimitiveType.Cube, new Vector3(0.15f * s, -0.49f, 0.12f), new Vector3(0.09f, 0.03f, 0.2f), Orange); // ayak
            }
            for (var i = -1; i <= 1; i++) // kuyruk tüyleri
                Part(root, PrimitiveType.Sphere, new Vector3(0.06f * i, 0.2f, -0.46f), new Vector3(0.07f, 0.34f, 0.14f), dark, new Vector3(-35f, 0, 22f * i));
        }

        // --- yardımcılar ---

        /// <summary>Küre yüzeyinde nokta: up derece yukarı, yaw derece yana; scale 1 = yüzey.</summary>
        static Vector3 Surface(float up, float yaw, float scale) =>
            Quaternion.Euler(-up, yaw, 0f) * Vector3.forward * (R * scale);

        static Transform Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Color color, Vector3 euler = default)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            // yüzey parçaları yüzeyin normaline döner (gözlük, dişler); ek dönüş bunun üstüne
            var outward = parent.name == RootName && pos.sqrMagnitude > 0.04f && Mathf.Abs(pos.normalized.y) < 0.75f
                ? Quaternion.LookRotation(pos.normalized, Vector3.up) : Quaternion.identity;
            t.localRotation = outward * Quaternion.Euler(euler);
            t.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = Mat(color);
            return t;
        }

        static void Cone(Transform parent, Vector3 pos, Vector3 scale, Color color, Vector3 euler)
        {
            var go = new GameObject("Cone");
            go.AddComponent<MeshFilter>().sharedMesh = ConeMesh();
            go.AddComponent<MeshRenderer>().sharedMaterial = Mat(color);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
        }

        public static Material Mat(Color color)
        {
            if (Mats.TryGetValue(color, out var m) && m != null) return m; // sahne değişiminde silinmiş olabilir
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(shader) { color = color };
            Mats[color] = m;
            return m;
        }

        /// <summary>Taban yarıçapı 0,5 (y = 0), tepe y = 1.</summary>
        public static Mesh ConeMesh()
        {
            if (_cone != null) return _cone;
            const int n = 16;
            var v = new List<Vector3>();
            var tris = new List<int>();
            for (var i = 0; i < n; i++)
            {
                float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
                var p0 = new Vector3(Mathf.Sin(a0) * 0.5f, 0, Mathf.Cos(a0) * 0.5f);
                var p1 = new Vector3(Mathf.Sin(a1) * 0.5f, 0, Mathf.Cos(a1) * 0.5f);
                var b = v.Count;
                v.Add(p0); v.Add(Vector3.up); v.Add(p1);      // yan
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 1); // dışa bakan yüz (Unity: saat yönü)
                v.Add(p0); v.Add(p1); v.Add(Vector3.zero);    // taban
                tris.Add(b + 3); tris.Add(b + 5); tris.Add(b + 4);
            }
            _cone = new Mesh { name = "Cone" };
            _cone.SetVertices(v);
            _cone.SetTriangles(tris, 0);
            _cone.RecalculateNormals();
            _cone.RecalculateBounds();
            return _cone;
        }
    }
}
