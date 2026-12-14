using Knockheads.Game;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Knockheads.Net
{
    /// <summary>
    /// Haritayı istemcilere bildirir (OYN-FR-060/070): bağlanan istemciye ve harita değişince herkese güvenilir
    /// "kh.map" mesajıyla harita kimliği gider; istemci aynı tanımdan arenayı kurar.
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
                var map = MapCatalog.ById(id);
                Debug.Log($"[Client] harita: {map.Name}");
                ArenaBuilder.Instance?.Build(map);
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
            using var writer = new FastBufferWriter(1, Allocator.Temp);
            writer.WriteValueSafe(ArenaBuilder.Current.Id);
            _nm.CustomMessagingManager.SendNamedMessage(MessageName, clientId, writer, NetworkDelivery.ReliableSequenced);
        }
    }
}
