using Knockheads.Game;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Knockheads.Net
{
    /// <summary>
    /// Haritayı istemcilere bildirir (OYN-FR-060/070): bağlanan istemciye ve harita değişince herkese güvenilir
    /// "kh.map" mesajıyla harita kimliği ve maçın teması (KRK-FR-080) gider; istemci aynı tanımdan arenayı kurar.
    /// Oyuncunun harita isteği kontrol isteğiyle birlikte gelir (Head.RequestControlRpc).
    /// </summary>
    public static class MapSync
    {
        const string MessageName = "kh.map";
        static NetworkManager _nm;

        public static void StartServer(NetworkManager nm)
        {
            _nm = nm;
            nm.OnClientConnectedCallback += id => { if (id != NetworkManager.ServerClientId) SendTo(id); };
        }

        public static void StartClient(NetworkManager nm)
        {
            _nm = nm;
            nm.CustomMessagingManager.RegisterNamedMessageHandler(MessageName, (_, reader) =>
            {
                reader.ReadValueSafe(out byte id);
                reader.ReadValueSafe(out byte theme);
                var map = MapCatalog.ById(id);
                Debug.Log($"[Client] harita: {map.Name}, tema: {Theme.Names[Mathf.Min(theme, Theme.Names.Length - 1)]}");
                ArenaBuilder.Instance?.Build(map);
                Theme.Set(theme);
            });
        }

        public static void Broadcast()
        {
            if (_nm == null || !_nm.IsServer) return;
            foreach (var id in _nm.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId) SendTo(id);
        }

        static void SendTo(ulong clientId)
        {
            if (ArenaBuilder.Current == null) return;
            using var writer = new FastBufferWriter(2, Allocator.Temp);
            writer.WriteValueSafe(ArenaBuilder.Current.Id);
            writer.WriteValueSafe(Theme.Current); // KRK-FR-080
            _nm.CustomMessagingManager.SendNamedMessage(MessageName, clientId, writer, NetworkDelivery.ReliableSequenced);
        }
    }
}
