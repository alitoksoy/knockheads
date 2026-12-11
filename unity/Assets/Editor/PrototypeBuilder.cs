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
        const float ArenaSize = 60f;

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

            BuildArena();
            var spawns = new[] { Marker("Spawn_Team0", new Vector3(0, 0, -25)), Marker("Spawn_Team1", new Vector3(0, 0, 25)) };

            var netGo = new GameObject("Network");
            var nm = netGo.AddComponent<NetworkManager>();
            var transport = netGo.AddComponent<MeteredTransport>();
            nm.NetworkConfig = new NetworkConfig { NetworkTransport = transport, TickRate = 30 };

            var match = netGo.AddComponent<MatchManager>();
            Set(match, "headPrefab", headPrefab.GetComponent<Head>());
            SetArray(match, "teamSpawns", spawns);
            SetArray(match, "teamMaterials", new Object[] { team0, team1 });

            var bootstrap = netGo.AddComponent<Bootstrap>();
            SetArray(bootstrap, "networkPrefabs", new Object[] { headPrefab });
            Set(bootstrap, "match", match);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[Builder] sahne ve prefablar üretildi");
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
            // Geliştirme Mac'i Intel (x86_64); varsayılan Apple Silicon derlemesi burada çalışmaz.
            UnityEditor.OSXStandalone.UserBuildSettings.architecture = UnityEditor.Build.OSArchitecture.x64;

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/Mac/Knockheads.app",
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
            rb.linearDamping = 0.5f;
            rb.angularDamping = 0.5f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.freezeRotation = true;
            AddNetworking(go);
            go.GetComponent<NetworkObject>().DontDestroyWithOwner = true; // istemci ayrılınca kafa bota döner
            var head = go.AddComponent<Head>();
            Set(head, "projectilePrefab", projectile);
            go.AddComponent<BotBrain>();

            // Gözler: kafanın baktığı yönü gösterir (yalnız görsel, çarpıştırıcısız)
            var eyeMat = Mat("Eye", new Color(0.08f, 0.08f, 0.08f));
            foreach (var side in new[] { -1f, 1f })
            {
                var eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                eye.name = side < 0 ? "EyeL" : "EyeR";
                Object.DestroyImmediate(eye.GetComponent<Collider>());
                eye.transform.SetParent(go.transform, false);
                eye.transform.localPosition = new Vector3(0.17f * side, 0.12f, 0.42f);
                eye.transform.localScale = Vector3.one * 0.18f;
                eye.GetComponent<Renderer>().sharedMaterial = eyeMat;
            }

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
        static void AddNetworking(GameObject go) => go.AddComponent<NetworkObject>();

        // --- arena ---

        static void BuildArena()
        {
            var arena = new GameObject("Arena").transform;
            var half = ArenaSize / 2f;
            var q = ArenaSize / 2f;

            // Dört zemin bölgesi (OYN-FR-030)
            Ground(arena, GroundType.Earth, new Vector3(-q / 2, -0.5f, -q / 2), new Color(0.45f, 0.32f, 0.2f));
            Ground(arena, GroundType.Rock, new Vector3(q / 2, -0.5f, -q / 2), new Color(0.5f, 0.5f, 0.5f));
            Ground(arena, GroundType.Desert, new Vector3(-q / 2, -0.5f, q / 2), new Color(0.9f, 0.8f, 0.5f));
            Ground(arena, GroundType.Water, new Vector3(q / 2, -0.5f, q / 2), new Color(0.3f, 0.55f, 0.8f));

            // Dış duvarlar (OYN-FR-010)
            var wallMat = Mat("Wall", new Color(0.25f, 0.25f, 0.3f));
            Box(arena, "Wall_N", new Vector3(0, 1.5f, half + 0.5f), new Vector3(ArenaSize + 2, 3, 1), wallMat);
            Box(arena, "Wall_S", new Vector3(0, 1.5f, -half - 0.5f), new Vector3(ArenaSize + 2, 3, 1), wallMat);
            Box(arena, "Wall_E", new Vector3(half + 0.5f, 1.5f, 0), new Vector3(1, 3, ArenaSize), wallMat);
            Box(arena, "Wall_W", new Vector3(-half - 0.5f, 1.5f, 0), new Vector3(1, 3, ArenaSize), wallMat);

            // Engeller ve rampalar (OYN-FR-020); sabit tohum, her derlemede aynı yerleşim
            var obstacleMat = Mat("Obstacle", new Color(0.6f, 0.6f, 0.55f));
            var rng = new System.Random(42);
            for (var i = 0; i < 14; i++)
            {
                var size = new Vector3(Range(rng, 1.5f, 4f), Range(rng, 1f, 2.5f), Range(rng, 1.5f, 4f));
                var pos = new Vector3(Range(rng, -22f, 22f), size.y / 2, Range(rng, -14f, 14f));
                Box(arena, $"Obstacle_{i}", pos, size, obstacleMat);
            }
            Ramp(arena, "Ramp_A", new Vector3(-10, 0.6f, 0), obstacleMat, 20f);
            Ramp(arena, "Ramp_B", new Vector3(10, 0.6f, 0), obstacleMat, -20f);
        }

        static void Ground(Transform parent, GroundType type, Vector3 center, Color color)
        {
            var q = ArenaSize / 2f;
            var go = Box(parent, $"Ground_{type}", center, new Vector3(q, 1, q), Mat($"Ground_{type}", color));
            go.AddComponent<GroundZone>().Type = type;
            go.layer = Projectile.Layers.Ground; // istemci mermileri yalnız bu katmana çarpar
        }

        static void Ramp(Transform parent, string name, Vector3 pos, Material mat, float angle)
        {
            var go = Box(parent, name, pos, new Vector3(3, 0.4f, 7), mat);
            go.transform.rotation = Quaternion.Euler(angle, 0, 0);
        }

        static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent);
            go.transform.position = pos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.isStatic = true;
            return go;
        }

        static Transform Marker(string name, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.position = pos;
            return go.transform;
        }

        // --- yardımcılar ---

        static float Range(System.Random rng, float min, float max) => (float)(min + rng.NextDouble() * (max - min));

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
