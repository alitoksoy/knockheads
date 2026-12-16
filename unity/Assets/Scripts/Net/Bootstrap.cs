using System;
using System.Collections;
using Knockheads.Game;
using Knockheads.Metrics;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport;
using UnityEngine;

namespace Knockheads.Net
{
    /// <summary>
    /// Komut satırından sunucu veya gözlemci istemci başlatır (YTD ADR-002, ADR-008; TAK-003 prototipi).
    /// Sunucu:   -server [-port 7777] [-tick 30] [-physicsHz 30] [-duration 120] [-metrics yol.csv]
    /// İstemci:  -client [-ip 127.0.0.1] [-port 7777] [-tick 30] [-physicsHz 30] [-interp 0.05] [-play] [-duration 120]
    ///           -play: bir kafanın kontrolünü ister; girdiyi otopilot üretir, kendi kafası tahmin ve uzlaştırmayla yürür.
    /// Ağ koşulu (ikisinde de, geliştirme derlemesi gerekir): [-latency RTT_ms] [-jitter ms] [-loss yüzde]
    /// Grafik istemci: argümansız açılırsa bağlantı ekranı gösterir; ya da -client -play ile doğrudan bağlanır.
    /// Grafik istemcide girdi klavye ve fareden gelir (-autopilot ile otopilot); -shot yol.png ekran görüntüsü alır.
    /// -duration 0: süresiz.
    /// </summary>
    [RequireComponent(typeof(NetworkManager), typeof(MeteredTransport))]
    public sealed class Bootstrap : MonoBehaviour
    {
        [SerializeField] GameObject[] networkPrefabs;
        [SerializeField] MatchManager match;

        NetworkManager _nm;
        ServerMetrics _metrics;
        HeadSync _clientSync;
        int _connectAttempts;
        float _connectedAt;
        long _bytesAtConnect;
        float _connectSeconds = -1;

        // grafik istemci bağlantı ekranı
        bool _menu;
        string _menuIp = "127.0.0.1", _menuPort = "7777", _status = "";
        int _menuMap = MapCatalog.DefaultId;
        byte _desiredMap = 255; // istemcinin istediği harita (255: sunucudaki kalsın)
        byte DesiredMap => _desiredMap;
        byte _desiredTheme = 255; // istenen tema (KRK-FR-080; 255: sunucudaki kalsın)
        ushort _look;             // yüz seçimi (KRK-FR-070)
        int _menuTheme;
        GameObject _preview;      // menüde dönen karakter önizlemesi
        ushort _previewLook = ushort.MaxValue;
        int _previewTheme = -1;
        bool _play;

        const float ConnectTimeout = 5f;   // TAK-012: bu sürede bağlanamazsa yeniden dene
        const int MaxConnectAttempts = 3;

        void Start()
        {
            _nm = GetComponent<NetworkManager>();
            var transport = GetComponent<MeteredTransport>();
            foreach (var prefab in networkPrefabs) _nm.AddNetworkPrefab(prefab);

            var isServer = HasArg("-server");
            var isClient = HasArg("-client");
            var graphical = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            if (!isServer && !isClient)
            {
                if (graphical && !Application.isEditor) // bağlantı ekranı; son kullanılan sunucu hatırlanır
                {
                    _menu = true;
                    _play = true;
                    _menuIp = PlayerPrefs.GetString("server", _menuIp);
                    _menuMap = Mathf.Clamp(PlayerPrefs.GetInt("map", MapCatalog.DefaultId), 0, MapCatalog.All.Length - 1);
                    _menuTheme = Mathf.Clamp(PlayerPrefs.GetInt("theme", Theme.Head), 0, Theme.Names.Length - 1);
                    _look = PlayerPrefs.HasKey("look") ? (ushort)PlayerPrefs.GetInt("look") : Look.Random(new System.Random());
                }
                return;
            }

            var port = (ushort)IntArg("-port", 7777);
            var tick = IntArg("-tick", 30);
            var physicsHz = IntArg("-physicsHz", 30);
            var duration = IntArg("-duration", graphical ? 0 : 120);

            Application.runInBackground = true;
            _nm.NetworkConfig.TickRate = (uint)tick;
            Time.fixedDeltaTime = 1f / physicsHz; // istemci ve sunucu aynı fizik adımını kullanır (TAK-012)

            if (isServer)
            {
                Application.targetFrameRate = physicsHz;
                Head.InputBufferTarget = Mathf.Max(1, IntArg("-inputBuffer", 1));
                GameConfig.PlayersPerTeam = Mathf.Clamp(IntArg("-teamSize", GameConfig.PlayersPerTeam), 1, 16);
                BotBrain.Level = StringArg("-botLevel", "hard") == "easy" ? BotBrain.Difficulty.Easy : BotBrain.Difficulty.Hard;
                Debug.Log($"[Server] takım başına {GameConfig.PlayersPerTeam} kafa, botlar {BotBrain.Level}");
                for (var t = 0; t < AmmoConfig.Count; t++)
                {
                    var arg = StringArg($"-ammo{t}", null);
                    if (arg != null && !AmmoConfig.TryOverride(t, arg)) Debug.LogError($"[Server] -ammo{t} geçersiz: {arg} (biçim: kapasite,aralıkMs,doldurmaMs)");
                    Debug.Log($"[Server] mühimmat {AmmoConfig.Types[t]}");
                }
                transport.SetConnectionData("0.0.0.0", port, "0.0.0.0");
                if (!_nm.StartServer()) { Debug.LogError("[Server] başlatılamadı"); Quit(1); return; }
                ApplyNetworkConditions(transport, "Server");

                _metrics = gameObject.AddComponent<ServerMetrics>();
                _metrics.Match = match;
                _metrics.CsvPath = StringArg("-metrics", null);
                var map = MapCatalog.ByKey(StringArg("-map", MapCatalog.ById(MapCatalog.DefaultId).Key));
                ArenaBuilder.Instance.Build(map);
                Theme.Set(Theme.ByKey(StringArg("-tema", "kafa")));
                Debug.Log($"[Server] tema {Theme.Names[Theme.Current]}");
                MapSync.StartServer(_nm);
                match.StartMatch();
                var sync = gameObject.AddComponent<HeadSync>();
                sync.Match = match;
                sync.StartServer(_nm, (uint)tick);
                InvokeRepeating(nameof(LogHead0), 5f, 5f);
                Debug.Log($"[Server] port {port}, tick {tick} Hz, fizik {physicsHz} Hz, süre {duration} sn");
            }
            else
            {
                _play = HasArg("-play");
                Scope.ForceForTest = HasArg("-scope");
                if (HasArg("-map")) _desiredMap = MapCatalog.ByKey(StringArg("-map", "")).Id;
                if (HasArg("-tema")) _desiredTheme = Theme.ByKey(StringArg("-tema", ""));
                _look = HasArg("-look") ? Look.Parse(StringArg("-look", "")) : Look.Random(new System.Random());
                StartClientMode(StringArg("-ip", "127.0.0.1"), port, tick);
            }

            if (duration > 0) StartCoroutine(StopAfter(duration));
            var shot = StringArg("-shot", null);
            if (shot != null) StartCoroutine(Screenshot(shot, IntArg("-shotAfter", 10)));
        }

        void StartClientMode(string ip, ushort port, int tick)
        {
            var transport = GetComponent<MeteredTransport>();
            Application.runInBackground = true;
            _nm.NetworkConfig.TickRate = (uint)tick;
            Time.fixedDeltaTime = 1f / IntArg("-physicsHz", 30);
            Application.targetFrameRate = 60;
            NetClock.ExtraDelay = float.TryParse(StringArg("-interp", null), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var interp) ? interp : 0.05f;
            transport.SetConnectionData(ip, port);
            if (_clientSync == null) _clientSync = gameObject.AddComponent<HeadSync>();
            _nm.OnClientStarted += () => MapSync.StartClient(_nm);
            _nm.OnClientConnectedCallback += id => Debug.Log($"[Client] bağlandı, id {id}");
            _nm.OnClientDisconnectCallback += _ =>
            {
                Debug.Log("[Client] bağlantı koptu");
                _status = "Bağlantı koptu";
            };
            Projectile.Layers.ConfigureClient();

            var graphical = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            if (graphical)
            {
                OwnerPrediction.Human = !HasArg("-autopilot");
                // Telefonda dokunmatik; masaüstünde -touch ile fare tek parmak gibi denenir
                TouchControls.Enabled = Application.isMobilePlatform || HasArg("-touch");
                if (TouchControls.Enabled && GetComponent<TouchControls>() == null) gameObject.AddComponent<TouchControls>();
                if (Application.isMobilePlatform) Application.targetFrameRate = 60;
                OwnerPrediction.SelectedWeapon = Mathf.Clamp(IntArg("-weapon", 1) - 1, 0, AmmoConfig.Count - 1); // test için başlangıç seçimi (1 = temel)
                var cam = Camera.main;
                if (cam != null && cam.GetComponent<CameraFollow>() == null) cam.gameObject.AddComponent<CameraFollow>();
                var camArg = StringArg("-camera", Application.isMobilePlatform ? "chase" : "");
                CameraFollow.SetMode(camArg == "chase" ? CameraFollow.Mode.Chase : CameraFollow.Mode.TopDown);
                if (GetComponent<ClientHud>() == null) gameObject.AddComponent<ClientHud>().Nm = _nm;
            }

            StartCoroutine(ConnectWithRetry(transport, (uint)tick));
            if (!graphical) InvokeRepeating(nameof(LogClientProjectiles), 5f, 5f);
        }

        IEnumerator Screenshot(string path, int afterSeconds)
        {
            yield return new WaitForSecondsRealtime(afterSeconds);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path);
            Debug.Log($"[Client] ekran görüntüsü {path}");
        }

        void OnGUI()
        {
            if (!_menu) { DestroyPreview(); return; }
            var scale = Screen.height / 720f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            var big = new GUIStyle(GUI.skin.textField) { fontSize = 26, alignment = TextAnchor.MiddleLeft };
            var btn = new GUIStyle(GUI.skin.button) { fontSize = 26 };
            var small = new GUIStyle(btn) { fontSize = 20 };
            var label = new GUIStyle(GUI.skin.label) { fontSize = 20 };
            var center = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
            var x = Screen.width / scale / 2f - 500f; // sol sütun: bağlantı ve harita
            var x1 = x + 520f;                        // sağ sütun: karakter
            GUI.Box(new Rect(x - 20, 120, 1040, 500), "");
            GUI.Label(new Rect(x, 130, 480, 40), "Knockheads — prototip", new GUIStyle(label) { fontSize = 28, fontStyle = FontStyle.Bold });
            // GNL-FR-050: ses açık/kapalı (kaydedilir)
            if (GUI.Button(new Rect(x + 340, 132, 140, 44), SoundFx.Muted ? "Ses: Kapalı" : "Ses: Açık", small))
            {
                SoundFx.Muted = !SoundFx.Muted;
                if (!SoundFx.Muted) SoundFx.Play(SoundFx.Kind.Jump, Camera.main != null ? Camera.main.transform.position : Vector3.zero);
            }
            GUI.Label(new Rect(x, 210, 100, 50), "Sunucu", label);
            _menuIp = GUI.TextField(new Rect(x + 100, 205, 250, 56), _menuIp, big);
            _menuPort = GUI.TextField(new Rect(x + 360, 205, 120, 56), _menuPort, big);
            if (GUI.Button(new Rect(x, 280, 480, 70), "Bağlan ve oyna", btn) && ushort.TryParse(_menuPort, out var port))
            {
                _menu = false;
                _status = "Bağlanıyor…";
                PlayerPrefs.SetString("server", _menuIp.Trim());
                PlayerPrefs.SetInt("map", _menuMap);
                PlayerPrefs.SetInt("theme", _menuTheme);
                PlayerPrefs.SetInt("look", _look);
                _desiredMap = (byte)_menuMap;
                _desiredTheme = (byte)_menuTheme;
                PlayerPrefs.Save();
                DestroyPreview();
                StartClientMode(_menuIp.Trim(), port, IntArg("-tick", 30));
                return;
            }
            // Harita seçimi (OYN-FR-070): sunucuda başka oyuncu yoksa maç bu haritada başlar
            GUI.Label(new Rect(x, 365, 480, 30), "Savaş alanı", label);
            for (var i = 0; i < MapCatalog.All.Length; i++)
            {
                var m = MapCatalog.All[i];
                var bw = 480f / MapCatalog.All.Length;
                if (Choice(new Rect(x + i * bw, 395, bw - 8, 64), $"{m.Name}\n{m.Size:0} m", i == _menuMap, small)) _menuMap = i;
            }
            GUI.Label(new Rect(x, 470, 480, 140),
                (Application.isMobilePlatform
                    ? "Sol: hareket   Sağ: sürükleyerek bakış ve açı\nATEŞ   ZIPLA   Seçiciyi kaydır: mühimmat\n"
                    : "WASD: hareket   Fare: nişan   Sol tık: ateş   Boşluk: zıpla\nQ / E / 1–4: mühimmat   V: kamera   M: ses   Esc: çık\n") + _status, label);

            // Karakter (KRK-FR-070) ve tema (KRK-FR-080): önizleme solda, tema ve rastgele sağda
            GUI.Label(new Rect(x1, 130, 480, 40), "Karakter", new GUIStyle(label) { fontSize = 28, fontStyle = FontStyle.Bold });
            UpdatePreview(new Vector2(x1 + 110, 275), scale);
            GUI.Label(new Rect(x1 + 240, 175, 240, 30), "Tema (maç için)", label);
            for (var t = 0; t < Theme.Names.Length; t++)
                if (Choice(new Rect(x1 + 240 + t * 120, 205, 112, 56), Theme.Names[t], t == _menuTheme, small)) _menuTheme = t;
            if (GUI.Button(new Rect(x1 + 240, 280, 232, 56), "Rastgele yüz", small)) _look = Look.Random(new System.Random());
            for (var p = 0; p < Look.Parts; p++)
            {
                var y = 395 + p * 54;
                var disabled = _menuTheme == Theme.Chicken && (p == Look.Nose || p == Look.Mouth); // tavukta gaga var
                GUI.Label(new Rect(x1, y, 110, 48), Look.PartNames[p], label);
                var value = Look.Get(_look, p);
                if (GUI.Button(new Rect(x1 + 110, y, 60, 48), "◀", small)) _look = Look.Set(_look, p, value - 1);
                GUI.Label(new Rect(x1 + 175, y, 240, 48), disabled ? $"({Look.Options[p][value]})" : Look.Options[p][value], center);
                if (GUI.Button(new Rect(x1 + 420, y, 60, 48), "▶", small)) _look = Look.Set(_look, p, value + 1);
            }
        }

        static bool Choice(Rect r, string text, bool selected, GUIStyle style)
        {
            var old = GUI.backgroundColor;
            if (selected) GUI.backgroundColor = new Color(1f, 0.8f, 0.2f);
            var clicked = GUI.Button(r, text, style);
            GUI.backgroundColor = old;
            return clicked;
        }

        /// <summary>Menüde seçili yüzle dönen bir kafa; GUI koordinatındaki noktanın önünde durur.</summary>
        void UpdatePreview(Vector2 guiCenter, float scale)
        {
            var cam = Camera.main;
            if (cam == null || Event.current.type != EventType.Repaint) return;
            if (_preview == null)
            {
                _preview = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _preview.name = "MenuPreview";
                Destroy(_preview.GetComponent<Collider>());
                _preview.GetComponent<Renderer>().sharedMaterial = FaceBuilder.Mat(GameConfig.TeamColors[0]);
            }
            if (_previewLook != _look || _previewTheme != _menuTheme)
            {
                FaceBuilder.Build(_preview.transform, _look, (byte)_menuTheme, GameConfig.TeamColors[0]);
                _previewLook = _look;
                _previewTheme = _menuTheme;
            }
            const float distance = 5f;
            var pos = cam.ScreenToWorldPoint(new Vector3(guiCenter.x * scale, Screen.height - guiCenter.y * scale, distance));
            _preview.transform.position = pos;
            _preview.transform.rotation = Quaternion.LookRotation(cam.transform.position - pos) *
                                          Quaternion.Euler(0f, Mathf.Sin(Time.time * 0.8f) * 40f, 0f);
            var visibleHeight = 2f * distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            _preview.transform.localScale = Vector3.one * (150f / 720f * visibleHeight); // ≈150 birim çap
        }

        void DestroyPreview()
        {
            if (_preview == null) return;
            Destroy(_preview);
            _preview = null;
            _previewLook = ushort.MaxValue;
        }

        void Update() => NetClock.Sync(_nm);

        /// <summary>
        /// TAK-012: kayıplı ağda bağlantı kurulumu ara sıra takılıyor (prototipte 12 denemede 1, hata vermeden).
        /// İstemci <see cref="ConnectTimeout"/> içinde bağlanamazsa kapatıp yeniden dener.
        /// </summary>
        IEnumerator ConnectWithRetry(UnityTransport transport, uint tick)
        {
            var started = Time.realtimeSinceStartup;
            for (_connectAttempts = 1; _connectAttempts <= MaxConnectAttempts; _connectAttempts++)
            {
                if (!_nm.StartClient()) { Debug.LogError("[Client] başlatılamadı"); Quit(1); yield break; }
                ApplyNetworkConditions(transport, "Client");
                _clientSync.StartClient(_nm, tick);

                var deadline = Time.realtimeSinceStartup + ConnectTimeout;
                while (!_nm.IsConnectedClient && Time.realtimeSinceStartup < deadline) yield return null;
                if (_nm.IsConnectedClient)
                {
                    _connectSeconds = Time.realtimeSinceStartup - started;
                    _connectedAt = Time.realtimeSinceStartup;
                    _bytesAtConnect = MeteredTransport.TotalBytesSent;
                    _status = "";
                    if (_play)
                    {
                        while (Head.All.Count == 0) yield return null;
                        Head.All[0].RequestControlRpc(DesiredMap, _desiredTheme, _look);
                    }
                    yield break;
                }

                Debug.LogWarning($"[Client] {ConnectTimeout} sn içinde bağlanamadı, deneme {_connectAttempts}/{MaxConnectAttempts}");
                _nm.Shutdown();
                while (_nm.ShutdownInProgress) yield return null;
                yield return null;
            }
            Debug.LogError("[Client] bağlantı kurulamadı");
            _status = "Bağlantı kurulamadı";
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) _menu = true;
        }

        void LogClientProjectiles() =>
            Debug.Log($"[Client] yerel mermi {Projectile.AliveCount}, kafa0 {Head.BySlot(0)?.transform.position.ToString("F2")}");

        void LogHead0() =>
            Debug.Log($"[Server] kafa0 {Head.BySlot(0)?.transform.position.ToString("F2")}, paket {HeadSync.LastPacketBytes} B, mermi {Projectile.AliveCount}, en hızlı {match.TakeMaxSpeed():0.0} m/sn");

        IEnumerator StopAfter(int seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            if (_metrics != null)
            {
                Debug.Log(_metrics.Summary());
                Debug.Log($"[Server] skor: takım0={match.KillsOf(0)} takım1={match.KillsOf(1)}");
                Debug.Log(Head.InputSummary() + $" jumps={Head.Jumps} jump_rise_max={Head.MaxJumpRise:0.00} max_abs_xz={Head.MaxAbsXZ:0.0}");
                Debug.Log(HeadSync.BandwidthSummary());
                Debug.Log($"[Ammo] atış={Head.ShotsFired} şarjörle_engellenen_istek={Head.ShotsBlocked}");
            }
            if (_clientSync != null)
            {
                Debug.Log(ClientSummary());
                Debug.Log("[ClientDiag] " + Projectile.DiagnosticSummary());
                var up = (MeteredTransport.TotalBytesSent - _bytesAtConnect) * 8 / 1000.0 / Mathf.Max(1f, Time.realtimeSinceStartup - _connectedAt);
                Debug.Log($"{OwnerPrediction.Summary()} kbps_up={up:0.0}");
            }
            _nm.Shutdown();
            Quit(0);
        }

        string ClientSummary()
        {
            var rtt = _nm.IsConnectedClient ? _nm.NetworkConfig.NetworkTransport.GetCurrentRtt(NetworkManager.ServerClientId) : 0;
            var n = Projectile.Corrections;
            var avg = n > 0 ? Projectile.CorrectionErrorSum / n : 0;
            return $"[ClientSummary] connect_attempts={_connectAttempts} connect_s={_connectSeconds:0.00} rtt_ms={rtt} {_clientSync.ClientSummary()} " +
                   $"proj_corrections={n} proj_err_avg_m={avg:0.00} proj_err_max_m={Projectile.CorrectionErrorMax:0.00}";
        }

        /// <summary>
        /// Unity Transport'un paket katmanı simülatörü: her yön RTT/2 gecikme, verilen titreşim ve kayıp.
        /// Kayıp UDP paketine uygulanır; güvenilir teslimat bunun üstünde çalışmaya devam eder.
        /// </summary>
        static void ApplyNetworkConditions(UnityTransport transport, string role)
        {
            var rtt = IntArg("-latency", 0);
            var jitter = IntArg("-jitter", 0);
            var loss = float.TryParse(StringArg("-loss", null), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var l) ? l : 0f;
            if (rtt == 0 && jitter == 0 && loss == 0) return;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            transport.GetNetworkDriver().ModifyNetworkSimulatorParameters(new NetworkSimulatorParameter
            {
                SendDelayMS = (uint)(rtt / 2),
                SendJitterMS = (uint)jitter,
                SendPacketLossPercent = loss,
            });
            Debug.Log($"[{role}] ağ koşulu: RTT {rtt} ms, titreşim {jitter} ms, kayıp %{loss} (yön başına)");
#else
            Debug.LogError("Ağ simülatörü yalnız geliştirme derlemesinde çalışır");
#endif
        }

        static void Quit(int code)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(code);
#endif
        }

        static bool HasArg(string name) => Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;

        static string StringArg(string name, string fallback)
        {
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }

        static int IntArg(string name, int fallback) =>
            int.TryParse(StringArg(name, null), out var v) ? v : fallback;
    }
}
