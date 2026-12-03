using System;

namespace Game.Editor.Online
{
    // 纯数据契约。Unity 资源引用只通过 GUID 和子资源 ID 追溯来源。
    [Serializable]
    internal class WorldActionExportData
    {
        public int schemaVersion;
        public string unityVersion;
        public int sampleRate;
        public int characterDefinitionId;
        public int rootActionId;
        public int shortMoveThresholdUs;
        public float moveDecelerationSeconds;
        public float residualDurationSeconds;
        public WorldActionExportSource[] sources;
        public WorldActionExportEntry[] actions;
    }

    [Serializable]
    internal sealed class WorldActionExportSource
    {
        public string path;
        public string guid;
        public string dependencyHash;
    }

    [Serializable]
    internal sealed class WorldActionExportEntry
    {
        public int actionId;
        public string actionGuid;
        public string timelineGuid;
        public string animationGuid;
        public long animationFileId;
        public int durationUs;
        public bool loop;
        public int animationDurationUs;
        public bool animationLoop;
        public int animationOffsetUs;
        public int completeActionId;
        public string localDeltaFilter;
        public int filterEndUs;
        public bool stopAtObstacle;
        public bool turnWithMoveDirection;
        public float turnSpeed;
        public int turnStartUs;
        public int turnEndUs;
        public int faceMoveOnEnterUntilUs;
        public WorldActionExportInterval[] perfectEvadeWindows = Array.Empty<WorldActionExportInterval>();
        public WorldActionExportWindow[] windows;
        public WorldActionExportRoute[] routes;
        public WorldActionExportTransition[] transitions;
        public WorldActionMotionSample[] rawMotion;
    }

    [Serializable]
    internal sealed class WorldActionExportInterval
    {
        public int startUs;
        public int endUs;
    }

    [Serializable]
    internal sealed class WorldActionExportWindow
    {
        public string tag;
        public int startUs;
        public int endUs;
        public bool automatic;
        public bool buffered;
    }

    [Serializable]
    internal sealed class WorldActionExportRoute
    {
        public string sourceGuid;
        public int order;
        public int priority;
        public string trigger;
        public string window;
        public bool requiresPressed;
        public bool requiresEvadeReleased;
        public bool requiresShortActionTime;
        public float turnAroundAngle;
        public bool requiresRawInput;
        public bool requiresResidualInput;
        public int targetActionId;
    }

    [Serializable]
    internal sealed class WorldActionExportTransition
    {
        public int targetActionId;
        public int blendUs;
        public int entryUs;
        public int completionExitUs;
        // 60 Hz 源相位的过渡样点。每组源在已完成上一次过渡时独立采样。
        public WorldActionTransitionSample[] samples;
    }

    [Serializable]
    internal sealed class WorldActionTransitionSample
    {
        public int sourcePhaseUs;
        public WorldActionMotionSample[] motion;
    }

    [Serializable]
    internal struct WorldActionMotionSample
    {
        public int timeUs;
        public int animationTimeUs;
        public int xMicrounits;
        public int zMicrounits;
        public int yawMilliDegrees;
    }

    [Serializable]
    internal sealed class WorldActionExportManifest
    {
        public int schemaVersion;
        public string exporterVersion;
        public string sha256;
        public int actionCount;
        public string transitionSampleBasis;
    }
}
