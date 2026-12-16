using System.IO;
using Knockheads.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Knockheads.EditorTools
{
    /// <summary>
    /// Uygulama simgesi (YGD GNL-FR-060): oyunun kendi kafa karakterinden üretilir (kalıcı tasarım AK-023).
    /// Kırmızı ve mavi iki kafa kafa kafaya; arkada sıcak renk geçişi, çarpışma yerinde sarı yıldız.
    /// Grafik aygıtı gerekir (-nographics olmadan):
    /// Unity -batchmode -quit -projectPath unity -executeMethod Knockheads.EditorTools.IconMaker.Make
    /// Çıktı <see cref="IconPath"/>; derlemeler (<see cref="PrototypeBuilder"/>) onu varsayılan simge yapar.
    /// </summary>
    public static class IconMaker
    {
        public const string IconPath = "Assets/Art/AppIcon.png";
        const int Size = 1024;

        [MenuItem("Knockheads/Uygulama simgesini üret")]
        public static void Make()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.6f);

            var lightGo = new GameObject("Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.25f;
            lightGo.transform.rotation = Quaternion.Euler(35f, -25f, 0f);

            var red = Head(new Vector3(-0.5f, 0f, 0f), 158f, GameConfig.TeamColors[0],
                Compose(eyes: 1, nose: 2, mouth: 1, accessory: 3)); // fırıl fırıl, palyaço, sırıtma, pervane
            var blue = Head(new Vector3(0.5f, 0f, 0f), -158f, GameConfig.TeamColors[1],
                Compose(eyes: 3, nose: 1, mouth: 2, accessory: 1)); // kızgın, düğme, şaşkın, parti şapkası

            var camGo = new GameObject("IconCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 26f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 50f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            camGo.transform.position = new Vector3(0f, 0.35f, -5.4f); // iOS köşeleri yuvarlar: kenarlarda pay
            camGo.transform.LookAt(new Vector3(0f, 0.12f, 0f));

            // saydamlık: siyah ve beyaz arka planla iki kez çizip farktan çıkarılır (boru hattından bağımsız)
            var black = Render(cam, Color.black);
            var white = Render(cam, Color.white);

            var star = new Vector2(Size * 0.5f, Size * 0.66f);
            var pixels = new Color[Size * Size];
            for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
            {
                var i = y * Size + x;
                var b = black[i];
                var w = white[i];
                var a = Mathf.Clamp01(1f - ((w.r - b.r) + (w.g - b.g) + (w.b - b.b)) / 3f);
                var fg = a > 0.001f ? new Color(b.r / a, b.g / a, b.b / a) : Color.black;
                var c = Color.Lerp(Background(x, y), fg, a);
                var s = StarCoverage(new Vector2(x, y) - star, 110f, 62f, 8);
                if (s > 0f) c = Color.Lerp(c, new Color(1f, 0.93f, 0.25f), s);
                var o = StarCoverage(new Vector2(x, y) - star, 126f, 74f, 8) - s; // kenar çizgisi
                if (o > 0f) c = Color.Lerp(c, new Color(0.35f, 0.2f, 0.05f), o);
                c.a = 1f; // iOS simgesi saydam olmamalı
                pixels[i] = c;
            }

            var tex = new Texture2D(Size, Size, TextureFormat.RGB24, false);
            tex.SetPixels(pixels);
            tex.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(IconPath)!);
            File.WriteAllBytes(IconPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(red);
            Object.DestroyImmediate(blue);

            AssetDatabase.ImportAsset(IconPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(IconPath) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Default;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.mipmapEnabled = false;
                importer.alphaSource = TextureImporterAlphaSource.None;
                importer.maxTextureSize = Size;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            Debug.Log($"[Simge] {IconPath} üretildi ({Size}×{Size})");
        }

        static ushort Compose(int eyes, int nose, int mouth, int accessory)
        {
            ushort look = 0;
            look = Look.Set(look, Look.Eyes, eyes);
            look = Look.Set(look, Look.Nose, nose);
            look = Look.Set(look, Look.Mouth, mouth);
            look = Look.Set(look, Look.Accessory, accessory);
            return look;
        }

        static GameObject Head(Vector3 pos, float yaw, Color color, ushort look)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.GetComponent<Renderer>().sharedMaterial = FaceBuilder.Mat(color);
            FaceBuilder.Build(go.transform, look, Theme.Head, color);
            return go;
        }

        static Color[] Render(Camera cam, Color background)
        {
            cam.backgroundColor = background;
            var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(Size, Size, RenderTextureFormat.ARGB32, 24) { msaaSamples = 8 });
            if (GraphicsSettings.currentRenderPipeline != null)
            {
                var request = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
                else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
            }
            else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }

            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = tex.GetPixels();
            Object.DestroyImmediate(tex);
            return px;
        }

        /// <summary>Ortası açık sarı, kenarları turuncu yuvarlak geçiş.</summary>
        static Color Background(int x, int y)
        {
            var d = Vector2.Distance(new Vector2(x, y), new Vector2(Size * 0.5f, Size * 0.55f)) / (Size * 0.75f);
            return Color.Lerp(new Color(1f, 0.86f, 0.42f), new Color(0.96f, 0.45f, 0.16f), Mathf.SmoothStep(0f, 1f, d));
        }

        /// <summary>Yıldız içinde mi (kenarda yumuşak geçiş, 0–1).</summary>
        static float StarCoverage(Vector2 p, float outer, float inner, int points)
        {
            var angle = Mathf.Atan2(p.y, p.x) + Mathf.PI / 2f;
            var sector = Mathf.PI * 2f / points;
            var t = Mathf.Repeat(angle, sector) / sector; // 0 uç, 0,5 iç köşe, 1 uç
            var tri = Mathf.Abs(t - 0.5f) * 2f;           // uçta 1, iç köşede 0
            var radius = Mathf.Lerp(inner, outer, tri);
            return Mathf.Clamp01(radius - p.magnitude + 0.5f);
        }
    }
}
