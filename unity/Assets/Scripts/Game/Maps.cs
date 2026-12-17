using System.Collections.Generic;
using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Savaş alanı (harita) tanımı (YGD OYN-FR-060…080). Yerleşim sabit tohumdan üretilir: aynı harita her maçta,
    /// sunucuda ve istemcide aynı geometriyle kurulur. Boylar AK-016 önerisi (60 / 90 / 120 m).
    /// </summary>
    public sealed class MapDef
    {
        public byte Id;
        public string Key, Name;
        public float Size;        // kare alanın kenarı (m)
        public int Seed;
        public int Obstacles;
        public int Ramps;
        public int ZoneRotation;  // zemin bölgelerinin dönüşü (0–3): haritalar zemin düzeniyle de ayrışsın
        public SceneryKind Scenery; // çevre teması (OYN-FR-100): yalnız görünüş

        public float Half => Size / 2f;

        /// <summary>Takımın doğuş merkezi: kuzey ve güney kenarına yakın, ortada.</summary>
        public Vector3 Spawn(int team) => new(0f, 0f, (team == 0 ? -1f : 1f) * (Half - 6f));
    }

    public static class MapCatalog
    {
        public static readonly MapDef[] All =
        {
            new() { Id = 0, Key = "kucuk", Name = "Küçük Meydan", Size = 60f, Seed = 42, Obstacles = 14, Ramps = 2, Scenery = SceneryKind.City },
            new() { Id = 1, Key = "orta", Name = "Orta Vadi", Size = 90f, Seed = 7, Obstacles = 30, Ramps = 4, ZoneRotation = 1, Scenery = SceneryKind.Village },
            new() { Id = 2, Key = "buyuk", Name = "Büyük Ova", Size = 120f, Seed = 99, Obstacles = 52, Ramps = 6, ZoneRotation = 2, Scenery = SceneryKind.Farm },
        };

        public const byte DefaultId = 1;

        public static MapDef ById(int id) => id >= 0 && id < All.Length ? All[id] : All[DefaultId];

        public static MapDef ByKey(string key)
        {
            foreach (var m in All) if (m.Key == key) return m;
            return All[DefaultId];
        }
    }
}
