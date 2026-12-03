namespace UnityEngine {
    public static class Mathf {
        public static float Clamp(float value, float min, float max) => Math.Clamp(value, min, max);
        public static bool Approximately(float a, float b) => Math.Abs(a-b) < 0.000001f;
    }
}
namespace ATEditor { }
namespace Game.GamePlay {
    public enum AttributeId { ATK }
    public class CharacterEntity { }
    public class AttackWarningMarker { }
}
