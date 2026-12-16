using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Sunucu tarafı maç yöneticisi: kafaları doğurur, elemeleri sayar, yeniden doğurur.
    /// Prototipte tüm oyuncular botdur (YGD TKM-FR-010: 2 takım × 10).
    /// </summary>
    public sealed class MatchManager : MonoBehaviour
    {
        [SerializeField] Head headPrefab;
        [SerializeField] Material[] teamMaterials;

        static readonly Vector3 HoldingArea = new(0f, -50f, 0f);

        readonly List<Head> _heads = new();
        readonly int[] _kills = new int[GameConfig.Teams];
        readonly System.Random _rng = new(1234);

        public IReadOnlyList<Head> Heads => _heads;
        public int KillsOf(int team) => _kills[team];
        public int TotalKills { get; private set; }

        public void StartMatch()
        {
            for (var team = 0; team < GameConfig.Teams; team++)
            for (var i = 0; i < GameConfig.PlayersPerTeam; i++)
            {
                var head = Instantiate(headPrefab, SpawnPoint(team, i), Quaternion.identity);
                head.Match = this;
                head.GetComponent<BotBrain>().Match = this;
                head.GetComponent<Renderer>().sharedMaterial = teamMaterials[team];
                head.NetworkObject.Spawn(true);
                head.Team.Value = (byte)team;
                head.Slot.Value = (byte)_heads.Count;
                head.Look.Value = Look.Random(_rng);
                _heads.Add(head);
            }
        }

        Vector3 SpawnPoint(int team, int index)
        {
            var basePos = (ArenaBuilder.Current ?? MapCatalog.ById(MapCatalog.DefaultId)).Spawn(team);
            var offset = new Vector3((index % 5 - 2) * 1.6f, 0f, (index / 5) * 1.6f * (team == 0 ? 1f : -1f));
            return basePos + offset + Vector3.up * 0.6f;
        }

        /// <summary>
        /// Oyuncunun harita isteği (OYN-FR-070, prototip: bağlanan oyuncu seçer). Sunucuda başka oyuncu yoksa maç
        /// istenen haritada baştan başlar; varsa harita değişmez (maç sürerken harita değişmez).
        /// </summary>
        public void RequestMap(ulong clientId, byte mapId)
        {
            if (mapId >= MapCatalog.All.Length || ArenaBuilder.Current?.Id == mapId) return;
            if (OtherPlayerPresent(clientId, "harita")) return;
            ChangeMap(MapCatalog.ById(mapId));
        }

        /// <summary>Tema isteği (KRK-FR-080; prototip: harita gibi bağlanan oyuncu seçer, AK-020).</summary>
        public void RequestTheme(ulong clientId, byte theme)
        {
            if (theme >= Theme.Names.Length || theme == Theme.Current) return;
            if (OtherPlayerPresent(clientId, "tema")) return;
            Theme.Set(theme);
            Knockheads.Net.MapSync.Broadcast();
            Debug.Log($"[Server] tema: {Theme.Names[theme]}");
        }

        bool OtherPlayerPresent(ulong clientId, string what)
        {
            foreach (var h in _heads)
                if (!h.IsOwnedByServer && h.OwnerClientId != clientId)
                {
                    Debug.Log($"[Server] {what} isteği reddedildi: maçta başka oyuncu var");
                    return true;
                }
            return false;
        }

        public void ChangeMap(MapDef map)
        {
            ArenaBuilder.Instance.Build(map);
            for (var t = 0; t < _kills.Length; t++) _kills[t] = 0;
            TotalKills = 0;
            for (var i = 0; i < _heads.Count; i++)
            {
                var h = _heads[i];
                h.Kills.Value = 0;
                h.Respawn(SpawnPoint(h.Team.Value, i / GameConfig.Teams));
            }
            Knockheads.Net.MapSync.Broadcast();
            Debug.Log($"[Server] maç {map.Name} haritasında yeniden başladı");
        }

        /// <summary>İstemciye boştaki bir kafayı verir; takımlar sırayla doldurulur.</summary>
        public void AssignPlayer(ulong clientId, ushort look)
        {
            var assigned = 0;
            foreach (var h in _heads)
            {
                if (h.IsOwnedByServer) continue;
                if (h.OwnerClientId == clientId) return;
                assigned++;
            }

            var team = assigned % GameConfig.Teams;
            Head pick = null;
            foreach (var h in _heads)
                if (h.IsOwnedByServer && (pick == null || h.Team.Value == team && pick.Team.Value != team)) pick = h;
            if (pick == null) return;

            pick.NetworkObject.ChangeOwnership(clientId);
            pick.Look.Value = look;
            pick.OnAssignedToPlayer();
            Debug.Log($"[Server] istemci {clientId} -> kafa {pick.Slot.Value} (takım {pick.Team.Value}), yüz: {Look.Describe(look)}");
        }

        public Head NearestEnemy(Head self)
        {
            Head best = null;
            var bestDist = float.MaxValue;
            foreach (var h in _heads)
            {
                if (h == self || !h.Alive.Value || h.Team.Value == self.Team.Value) continue;
                var d = (h.transform.position - self.transform.position).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = h; }
            }
            return best;
        }

        public void OnHeadKilled(Head victim, Head killer)
        {
            if (killer != null && killer.Team.Value != victim.Team.Value)
            {
                _kills[killer.Team.Value]++;
                killer.Kills.Value++;
                TotalKills++;
            }
            victim.Kill(HoldingArea + Vector3.right * _heads.IndexOf(victim) * 2f);
            StartCoroutine(RespawnAfterDelay(victim));
        }

        IEnumerator RespawnAfterDelay(Head head)
        {
            yield return new WaitForSeconds(GameConfig.RespawnDelay);
            if (head != null && head.IsSpawned)
                head.Respawn(SpawnPoint(head.Team.Value, Random.Range(0, GameConfig.PlayersPerTeam)));
        }

        /// <summary>Son kayıttan beri en hızlı kafanın yatay hızı (m/sn; hızlanma denetimi için).</summary>
        public float TakeMaxSpeed() { var v = _maxSpeed; _maxSpeed = 0f; return v; }
        float _maxSpeed;

        void FixedUpdate()
        {
            foreach (var h in _heads)
                if (h.Alive.Value)
                {
                    var v = h.Velocity; v.y = 0f;
                    if (v.magnitude > _maxSpeed) _maxSpeed = v.magnitude;
                }
        }

        void Update()
        {
            // Duvarı aşıp düşen kafaları geri getir (prototip güvenliği)
            foreach (var h in _heads)
                if (h.Alive.Value && h.transform.position.y < -5f)
                    OnHeadKilled(h, null);
        }
    }
}
