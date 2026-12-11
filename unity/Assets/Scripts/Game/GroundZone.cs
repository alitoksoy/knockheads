using UnityEngine;

namespace Knockheads.Game
{
    public enum GroundType { Earth, Rock, Desert, Water }

    /// <summary>
    /// Zemin türü ve hız katsayısı (YGD OYN-FR-030). Katsayılar: toprak 1,0, kayalık 0,9, çöl 0,8, su 0,65.
    /// </summary>
    public sealed class GroundZone : MonoBehaviour
    {
        public GroundType Type;

        public float SpeedFactor => Factor(Type);

        public static float Factor(GroundType type) => type switch
        {
            GroundType.Rock => 0.9f,
            GroundType.Desert => 0.8f,
            GroundType.Water => 0.65f,
            _ => 1f,
        };
    }
}
