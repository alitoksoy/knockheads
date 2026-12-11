using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Knockheads.Game;
using Knockheads.Net;
using Unity.Netcode;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Knockheads.Metrics
{
    /// <summary>
    /// Sunucu ölçümleri (TAK-003): CPU, kare süresi, nesne sayısı, istemci başına gönderilen bant genişliği, RTT.
    /// Her aralıkta bir CSV satırı yazar; kapanışta özet basar.
    /// </summary>
    public sealed class ServerMetrics : MonoBehaviour
    {
        const float Interval = 5f;
        const float Warmup = 10f; // ilk saniyeler (bağlanma, doğma) özete katılmaz

        public string CsvPath { get; set; }
        public MatchManager Match { get; set; }

        readonly Stopwatch _wall = new();
        double _lastCpu, _lastWall;
        long _lastBytes;
        float _frameSum, _frameMax;
        int _frames;
        float _startTime;
        StreamWriter _csv;

        // özet
        double _sumCpu, _sumKbpsPerClient, _sumFrameMs;
        double _maxKbpsPerClient, _maxFrameMs, _maxCpu;
        int _samples, _maxProjectiles;

        void Start()
        {
            _wall.Start();
            _lastCpu = Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds;
            _startTime = Time.realtimeSinceStartup;
            if (!string.IsNullOrEmpty(CsvPath))
            {
                _csv = new StreamWriter(CsvPath, false, Encoding.UTF8);
                _csv.WriteLine("t_sec,clients,cpu_pct,frame_ms_avg,frame_ms_max,heads_alive,projectiles,kbps_per_client_avg,kbps_total,rtt_ms_avg,kills");
            }
            InvokeRepeating(nameof(Sample), Interval, Interval);
        }

        void Update()
        {
            var dt = Time.unscaledDeltaTime * 1000f;
            _frameSum += dt;
            _frames++;
            if (dt > _frameMax) _frameMax = dt;
        }

        void Sample()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return;

            var wall = _wall.Elapsed.TotalSeconds;
            var cpu = Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds;
            var span = wall - _lastWall;
            var cpuPct = (cpu - _lastCpu) / span * 100.0; // tek çekirdeğe göre yüzde
            _lastCpu = cpu;
            _lastWall = wall;

            var clients = nm.ConnectedClientsIds.Count(id => id != NetworkManager.ServerClientId);
            var bytes = MeteredTransport.TotalBytesSent;
            var kbpsTotal = (bytes - _lastBytes) * 8 / 1000.0 / span;
            _lastBytes = bytes;
            var kbpsPerClient = clients > 0 ? kbpsTotal / clients : 0;

            var transport = nm.NetworkConfig.NetworkTransport;
            var rtts = nm.ConnectedClientsIds.Where(id => id != NetworkManager.ServerClientId)
                .Select(id => (double)transport.GetCurrentRtt(id)).ToList();
            var rtt = rtts.Count > 0 ? rtts.Average() : 0;

            var frameAvg = _frames > 0 ? _frameSum / _frames : 0;
            var frameMax = _frameMax;
            _frameSum = 0; _frameMax = 0; _frames = 0;

            var alive = Match != null ? Match.Heads.Count(h => h.Alive.Value) : 0;
            var projectiles = Projectile.AliveCount;
            var kills = Match != null ? Match.TotalKills : 0;
            var t = Time.realtimeSinceStartup - _startTime;

            var line = string.Join(",", F(t), clients, F(cpuPct), F(frameAvg), F(frameMax), alive, projectiles,
                F(kbpsPerClient), F(kbpsTotal), F(rtt), kills);
            _csv?.WriteLine(line);
            _csv?.Flush();
            Debug.Log($"[Metrics] {line}");

            if (t < Warmup || clients == 0) return;
            _samples++;
            _sumCpu += cpuPct; _maxCpu = Mathf.Max((float)_maxCpu, (float)cpuPct);
            _sumKbpsPerClient += kbpsPerClient; _maxKbpsPerClient = Mathf.Max((float)_maxKbpsPerClient, (float)kbpsPerClient);
            _sumFrameMs += frameAvg; _maxFrameMs = Mathf.Max((float)_maxFrameMs, frameMax);
            _maxProjectiles = Mathf.Max(_maxProjectiles, projectiles);
        }

        public string Summary()
        {
            if (_samples == 0) return "[Summary] örnek yok";
            return "[Summary] " + string.Join(" ",
                $"samples={_samples}",
                $"cpu_avg={F(_sumCpu / _samples)}%", $"cpu_max={F(_maxCpu)}%",
                $"frame_ms_avg={F(_sumFrameMs / _samples)}", $"frame_ms_max={F(_maxFrameMs)}",
                $"kbps_per_client_avg={F(_sumKbpsPerClient / _samples)}", $"kbps_per_client_max={F(_maxKbpsPerClient)}",
                $"projectiles_max={_maxProjectiles}",
                $"kills={(Match != null ? Match.TotalKills : 0)}");
        }

        void OnDestroy()
        {
            _csv?.Dispose();
            _csv = null;
        }

        static string F(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
    }
}
