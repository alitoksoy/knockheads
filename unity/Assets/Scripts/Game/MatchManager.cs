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
        [SerializeField] Transform[] teamSpawns;
        [SerializeField] Material[] teamMaterials;

        static readonly Vector3 HoldingArea = new(0f, -50f, 0f);

        readonly List<Head> _heads = new();
        readonly int[] _kills = new int[GameConfig.Teams];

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
                _heads.Add(head);
            }
        }

        Vector3 SpawnPoint(int team, int index)
        {
            var basePos = teamSpawns[team].position;
            var offset = new Vector3((index % 5 - 2) * 1.6f, 0f, (index / 5) * 1.6f * (team == 0 ? 1f : -1f));
            return basePos + offset + Vector3.up * 0.6f;
        }

        /// <summary>İstemciye boştaki bir kafayı verir; takımlar sırayla doldurulur.</summary>
        public void AssignPlayer(ulong clientId)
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
            pick.OnAssignedToPlayer();
            Debug.Log($"[Server] istemci {clientId} -> kafa {pick.Slot.Value} (takım {pick.Team.Value})");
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

        void Update()
        {
            // Duvarı aşıp düşen kafaları geri getir (prototip güvenliği)
            foreach (var h in _heads)
                if (h.Alive.Value && h.transform.position.y < -5f)
                    OnHeadKilled(h, null);
        }
    }
}
