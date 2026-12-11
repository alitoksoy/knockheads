using System;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;

namespace Knockheads.Net
{
    /// <summary>
    /// Unity Transport'u sarar ve gönderilen yük baytlarını istemci başına sayar (TAK-003 ölçümü).
    /// Sayılan, NGO'nun transport'a verdiği yüktür; UDP/UTP başlıkları ve yeniden gönderimler dahil değildir.
    /// </summary>
    public sealed class MeteredTransport : UnityTransport
    {
        public static readonly Dictionary<ulong, long> BytesSentTo = new();
        public static long TotalBytesSent { get; private set; }
        public static long TotalSends { get; private set; }

        public override void Send(ulong clientId, ArraySegment<byte> payload, NetworkDelivery networkDelivery)
        {
            BytesSentTo.TryGetValue(clientId, out var current);
            BytesSentTo[clientId] = current + payload.Count;
            TotalBytesSent += payload.Count;
            TotalSends++;
            base.Send(clientId, payload, networkDelivery);
        }
    }
}
