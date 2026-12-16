using System.IO;
using Knockheads.Game;
using Knockheads.Net;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Knockheads.EditorTools
{
    /// <summary>
    /// TAK-003 prototip sahnesini, prefabları ve Mac derlemesini kodla üretir.
    /// Unity -batchmode -nographics -quit -projectPath unity -executeMethod Knockheads.EditorTools.PrototypeBuilder.BuildAll
    /// </summary>
    public static class PrototypeBuilder
    {
        const string Root = "Assets/Prototype";
        const string ScenePath = "Assets/Scenes/Prototype.unity";

        [MenuItem("Knockheads/Prototip sahnesini üret")]
        public static void BuildScene()
        {
            Directory.CreateDirectory(Root);
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath)!);

            var bouncy = Asset(new PhysicsMaterial("Bouncy")
            {
                bounciness = 0.6f, dynamicFriction = 0.3f, staticFriction = 0.3f,
                bounceCombine = PhysicsMaterialCombine.Maximum,
            }, "Bouncy.physicMaterial");

            var team0 = Mat("Team0", new Color(0.9f, 0.25f, 0.2f));
            var team1 = Mat("Team1", new Color(0.2f, 0.45f, 0.95f));
            var projectileMat = Mat("Projectile", new Color(1f, 1f, 1f, 0.5f));

            // Kafa: sürtünmesiz (dönme kapalı), böylece yatay hareket yalnız ivme ve sönümle değişir ve istemci
            // kendi hareketini sunucuyla tutarlı tahmin edebilir (ADR-008).
            var headPhysics = Asset(new PhysicsMaterial("Head")
            {
                bounciness = 0.6f, dynamicFriction = 0f, staticFriction = 0f,
                bounceCombine = PhysicsMaterialCombine.Maximum, frictionCombine = PhysicsMaterialCombine.Minimum,
            }, "Head.physicMaterial");

            // Mermi: sürtünmesiz, dönmesiz, canlı sekme — zeminde hız kaybetmeden kayar (oyun testi geri bildirimi)
            var projectilePhysics = Asset(new PhysicsMaterial("Projectile")
            {
                bounciness = 0.8f, dynamicFriction = 0f, staticFriction = 0f,
                bounceCombine = PhysicsMaterialCombine.Maximum, frictionCombine = PhysicsMaterialCombine.Minimum,
            }, "Projectile.physicMaterial");
            var projectilePrefab = BuildProjectilePrefab(projectilePhysics, projectileMat);
            var headPrefab = BuildHeadPrefab(headPhysics, team0, projectilePrefab);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var cam = Camera.main!;
            cam.transform.SetPositionAndRotation(new Vector3(0, 45, -40), Quaternion.Euler(50, 0, 0));

            // Arena sahnede değil, çalışma anında harita tanımından kurulur (OYN-FR-060); burada yalnız malzemeler
            var arenaGo = new GameObject("ArenaBuilder");
            var arena = arenaGo.AddComponent<ArenaBuilder>();
            SetArray(arena, "groundMaterials", new Object[]
            {
                Mat("Ground_Earth", new Color(0.45f, 0.32f, 0.2f)), Mat("Ground_Rock", new Color(0.5f, 0.5f, 0.5f)),
                Mat("Ground_Desert", new Color(0.9f, 0.8f, 0.5f)), Mat("Ground_Water", new Color(0.3f, 0.55f, 0.8f)),
            });
            Set(arena, "wallMaterial", Mat("Wall", new Color(0.25f, 0.25f, 0.3f)));
            Set(arena, "obstacleMaterial", Mat("Obstacle", new Color(0.6f, 0.6f, 0.55f)));

            var netGo = new GameObject("Network");
            var nm = netGo.AddComponent<NetworkManager>();
            var transport = netGo.AddComponent<MeteredTransport>();
            nm.NetworkConfig = new NetworkConfig { NetworkTransport = transport, TickRate = 30 };

            var match = netGo.AddComponent<MatchManager>();
            Set(match, "headPrefab", headPrefab.GetComponent<Head>());
            SetArray(match, "teamMaterials", new Object[] { team0, team1 });

            var bootstrap = netGo.AddComponent<Bootstrap>();
            SetArray(bootstrap, "networkPrefabs", new Object[] { headPrefab });
            Set(bootstrap, "match", match);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[Builder] sahne ve prefablar üretildi");
        }

        /// <summary>-macOut yol: çalışan sunucunun uygulamasının üstüne yazmamak için başka klasöre derle.</summary>
        static string MacOutput()
        {
            var args = System.Environment.GetCommandLineArgs();
            var i = System.Array.IndexOf(args, "-macOut");
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : "Builds/Mac/Knockheads.app";
        }

        [MenuItem("Knockheads/Mac derlemesi")]
        public static void BuildMac()
        {
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.productName = "Knockheads";
            ApplyIcon();
            // Geliştirme Mac'i Intel (x86_64); varsayılan Apple Silicon derlemesi burada çalışmaz.
            UnityEditor.OSXStandalone.UserBuildSettings.architecture = UnityEditor.Build.OSArchitecture.x64;

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = MacOutput(),
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.Development, // ağ simülatörü yalnız geliştirme derlemesinde var
            });
            var s = report.summary;
            Debug.Log($"[Builder] derleme {s.result}, {s.totalSize / (1024 * 1024)} MB, {s.totalTime.TotalSeconds:0} sn");
            if (s.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        /// <summary>
        /// iPhone için Xcode projesi üretir (Builds/iOS). iOS Build Support modülü gerekir; komut satırında
        /// <c>-buildTarget iOS</c> ile çağrılmalı. <c>-iosSimulator</c> verilirse iOS Simülatörü için derlenir,
        /// <c>-team ABCDE12345</c> verilirse imza ekibi yazılır (yoksa Xcode'da seçilir).
        /// </summary>
        [MenuItem("Knockheads/iOS Xcode projesi")]
        public static void BuildIOS()
        {
            var args = System.Environment.GetCommandLineArgs();
            var simulator = System.Array.IndexOf(args, "-iosSimulator") >= 0;
            var teamIdx = System.Array.IndexOf(args, "-team");

            PlayerSettings.productName = "Knockheads";
            ApplyIcon();
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS, "com.alitoksoy.knockheads");
            PlayerSettings.bundleVersion = "0.1";
            PlayerSettings.iOS.buildNumber = "1";
            PlayerSettings.iOS.targetOSVersionString = "15.0";
            PlayerSettings.iOS.sdkVersion = simulator ? iOSSdkVersion.SimulatorSDK : iOSSdkVersion.DeviceSDK;
            PlayerSettings.iOS.appleEnableAutomaticSigning = true;
            if (teamIdx >= 0 && teamIdx + 1 < args.Length) PlayerSettings.iOS.appleDeveloperTeamID = args[teamIdx + 1];
            PlayerSettings.iOS.requiresPersistentWiFi = true;
            PlayerSettings.iOS.hideHomeButton = true;
            // yalnız yatay
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = simulator ? "Builds/iOSSimulator" : "Builds/iOS",
                target = BuildTarget.iOS,
                options = BuildOptions.Development, // ağ simülatörü ve kayıtlar masaüstüyle aynı
            });
            var s = report.summary;
            Debug.Log($"[Builder] iOS derlemesi {s.result} ({(simulator ? "simülatör" : "cihaz")}), {s.totalTime.TotalSeconds:0} sn");
            if (s.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        public static void BuildAll()
        {
            BuildScene();
            BuildMac();
        }

        // --- prefablar ---

        static Projectile BuildProjectilePrefab(PhysicsMaterial bouncy, Material mat)
        {
            var go = Sphere("Projectile", bouncy, mat);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.5f;
            rb.linearDamping = 0f;
            rb.angularDamping = 0f;
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            go.AddComponent<Projectile>(); // ağ nesnesi değil; olaylarla senkronlanır
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{Root}/Projectile.prefab");
            Object.DestroyImmediate(go);
            return prefab.GetComponent<Projectile>();
        }

        static GameObject BuildHeadPrefab(PhysicsMaterial bouncy, Material mat, Projectile projectile)
        {
            var go = Sphere("Head", bouncy, mat);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 1f;
            rb.linearDamping = GameConfig.HeadDamping;
            rb.angularDamping = 0.5f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.freezeRotation = true;
            AddNetworking(go);
            go.GetComponent<NetworkObject>().DontDestroyWithOwner = true; // istemci ayrılınca kafa bota döner
            var head = go.AddComponent<Head>();
            Set(head, "projectilePrefab", projectile);
            go.AddComponent<BotBrain>();

            // Yüz parçaları istemcide çalışma anında kurulur (HeadVisual, FaceBuilder; KRK-FR-070)

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{Root}/Head.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        static GameObject Sphere(string name, PhysicsMaterial physicsMat, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere); // çap 1 m: kafa ve mermi aynı boy (FZK-FR-010)
            go.name = name;
            go.GetComponent<SphereCollider>().sharedMaterial = physicsMat;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        /// <summary>Yalnız NetworkObject: konum HeadSync ile, mermiler olaylarla senkronlanır (TAK-003).</summary>
        /// <summary>GNL-FR-060: IconMaker'ın ürettiği simge varsa tüm platformlarda varsayılan simge olur
        /// (Unity gereken boyutları kendisi üretir).</summary>
        static void ApplyIcon()
        {
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconMaker.IconPath);
            if (icon == null) { Debug.LogWarning($"[Simge] {IconMaker.IconPath} yok, varsayılan Unity simgesi kalır"); return; }
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        }

        static void AddNetworking(GameObject go) => go.AddComponent<NetworkObject>();

        // --- arena ---

        // --- yardımcılar ---

        static Material Mat(string name, Color color)
        {
            var path = $"{Root}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) { existing.color = color; return existing; }
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader) { color = color };
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static T Asset<T>(T obj, string file) where T : Object
        {
            var path = $"{Root}/{file}";
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) { EditorUtility.CopySerialized(obj, existing); return existing; }
            AssetDatabase.CreateAsset(obj, path);
            return obj;
        }

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            prop.arraySize = values.Length;
            for (var i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
