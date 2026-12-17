using System;
using UnityEngine;

namespace ATEditor
{
    [Serializable]
    [ClipDefinition(typeof(VFXTrack), "角色描边")]
    public sealed class OutlineClip : ClipBase
    {
        public CharacterOutlineProfile profile;
        [ActionAssetReference("profile")]
        public ActionAssetReference profileRef = new();
        public bool independent;
        public float seconds = 1;
        public bool overrideColor, overrideWidth, overrideIntensity, overridePriority;
        public Color color = Color.white;
        public float width = 3, intensity = 1;
        public int priority = 100;

        public OutlineClip() { clipName = "角色描边"; duration = 1; }
        public override ClipBase Clone()
        {
            var copy = (OutlineClip)MemberwiseClone();
            copy.clipId = Guid.NewGuid().ToString();
            copy.profileRef = new ActionAssetReference(profileRef.guid, profileRef.assetName, profileRef.assetPath);
            return copy;
        }
    }
}
