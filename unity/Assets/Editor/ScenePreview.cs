using System.IO;
using Knockheads.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Knockheads.EditorTools
{
    /// <summary>
    /// Haritaların görünüşünü denetlemek için resim çeker (OYN-FR-100): her harita için genel görünüm ve birkaç engelin
    /// yakın görünüşü. -executeMethod Knockheads.EditorTools.ScenePreview.Capture [-out klasör]; grafikli çalışmalı
    /// (-nographics olmadan).
    /// </summary>
    public static class ScenePreview
    {
        const string ScenePath = "Assets/Scenes/Prototype.unity";
        const int W = 1280, H = 720;

        public static void Capture()
        {
            var args = System.Environment.GetCommandLineArgs();
            var dir = "Builds/Preview";
            for (var i = 0; i < args.Length - 1; i++) if (args[i] == "-out") dir = args[i + 1];
            Directory.CreateDirectory(dir);
            ShaderUtil.allowAsyncCompilation = false; // editörde yeni gölgelendirici derlenene dek görünmez kalmasın

            foreach (var map in MapCatalog.All)
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                var arena = Object.FindFirstObjectByType<ArenaBuilder>();
                arena.Build(map);
                var camGo = new GameObject("PreviewCamera");
                var cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 50f;
                cam.farClipPlane = 400f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.55f, 0.75f, 0.95f);

                // genel görünüm: güney kenarından alanın ortasına
                Shoot(cam, new Vector3(0f, map.Size * 0.45f, -map.Half * 1.05f), new Vector3(0f, 0f, map.Half * 0.1f), Path.Combine(dir, $"{map.Key}_0_genel.jpg"));

                // yakın görünüşler: ilk birkaç engel, farklı yönlerden
                var shots = 0;
                foreach (Transform child in GameObject.Find($"Arena_{map.Key}").transform)
                {
                    if (!child.name.StartsWith("Obstacle_") || shots >= 4) continue;
                    var p = child.position;
                    var dirOut = Quaternion.Euler(0f, 35f + shots * 90f, 0f) * Vector3.back;
                    Shoot(cam, p + dirOut * 7f + Vector3.up * 3.2f, p + Vector3.up * 0.6f, Path.Combine(dir, $"{map.Key}_{shots + 1}_engel.jpg"));
                    shots++;
                }
                // duvar
                Shoot(cam, new Vector3(map.Half * 0.4f, 2.5f, map.Half - 9f), new Vector3(map.Half * 0.55f, 1.5f, map.Half), Path.Combine(dir, $"{map.Key}_9_duvar.jpg"));
            }
            // ArenaBuilder çalışma anı katman ayarını yapar; editörde proje ayarına (DynamicsManager) yazılmasın
            Physics.IgnoreLayerCollision(Projectile.Layers.ServerProjectile, Projectile.Layers.HeadBarrier, false);
            Physics.IgnoreLayerCollision(Projectile.Layers.ClientProjectile, Projectile.Layers.HeadBarrier, false);
            Debug.Log($"[ScenePreview] resimler: {Path.GetFullPath(dir)}");
        }

        static void Shoot(Camera cam, Vector3 from, Vector3 at, string path)
        {
            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from, Vector3.up));
            var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(W, H, RenderTextureFormat.ARGB32, 24) { msaaSamples = 4 });
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (GraphicsSettings.currentRenderPipeline != null && RenderPipeline.SupportsRenderRequest(cam, request))
                RenderPipeline.SubmitRenderRequest(cam, request);
            else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(path, tex.EncodeToJPG(85));
            Object.DestroyImmediate(tex);
        }
    }
}
