using System;
using System.Collections.Generic;
using System.Linq;
using Game.Online.Motion;
using SimpleJSON;

namespace Game.GamePlay.Online
{
    /// <summary>把已通过版本和哈希校验的发布数据转换为共享运动模型。</summary>
    internal sealed class OnlineMotionCatalog
    {
        public readonly IReadOnlyDictionary<int, WorldActionDefinition> Definitions;
        public readonly int ShortMoveThresholdUs;
        public readonly float MoveDecelerationSeconds;
        public readonly float ResidualDurationSeconds;
        private readonly HashSet<int> _strikeActionIds = new();
        public bool SupportsEvade { get; }

        public OnlineMotionCatalog(string json)
        {
            var data = JSON.Parse(json);
            if (data["sampleRate"].AsInt != WorldActionMotor.SampleRate)
                throw new InvalidOperationException("联机动作数据的采样率不支持预测。");
            ShortMoveThresholdUs = data["shortMoveThresholdUs"].AsInt;
            MoveDecelerationSeconds = data["moveDecelerationSeconds"].AsFloat;
            ResidualDurationSeconds = data["residualDurationSeconds"].AsFloat;
            int legacyStrike = data["strike"]["actionId"].AsInt;
            if (legacyStrike != 0) _strikeActionIds.Add(legacyStrike);
            foreach (var attack in data["attacks"].Children)
                _strikeActionIds.Add(attack["actionId"].AsInt);
            var definitions = new Dictionary<int, WorldActionDefinition>();
            foreach (var action in data["actions"].Children)
            {
                var definition = ReadAction(action);
                definition.SortRoutes();
                definitions.Add(definition.ActionId, definition);
            }
            Definitions = definitions;
            SupportsEvade = definitions.Values.Any(action => action.Routes.Any(route => route.Trigger == WorldActionTrigger.EvadeStarted));
        }

        public bool IsStrike(int actionId) => _strikeActionIds.Contains(actionId);

        private static WorldActionDefinition ReadAction(JSONNode node) => new()
        {
            ActionId = node["actionId"].AsInt,
            DurationUs = node["durationUs"].AsInt,
            Loop = node["loop"].AsBool,
            AnimationDurationUs = node["animationDurationUs"].AsInt,
            AnimationLoop = node["animationLoop"].AsBool,
            AnimationOffsetUs = node["animationOffsetUs"].AsInt,
            CompleteActionId = node["completeActionId"].AsInt,
            LocalDeltaFilter = Enum.Parse<WorldMotionFilter>(node["localDeltaFilter"].Value, ignoreCase: true),
            FilterEndUs = node["filterEndUs"].AsInt,
            StopAtObstacle = node["stopAtObstacle"].AsBool,
            TurnWithMoveDirection = node["turnWithMoveDirection"].AsBool,
            TurnSpeed = node["turnSpeed"].AsDouble,
            TurnStartUs = node["turnStartUs"].AsInt,
            TurnEndUs = node["turnEndUs"].AsInt,
            FaceMoveOnEnterUntilUs = node["faceMoveOnEnterUntilUs"].AsInt,
            PerfectEvadeWindows = node["perfectEvadeWindows"].Children.Select(window => new WorldActionInterval
            {
                StartUs = window["startUs"].AsInt,
                EndUs = window["endUs"].AsInt
            }).ToArray(),
            Windows = node["windows"].Children.Select(window => new WorldActionWindow
            {
                Tag = window["tag"].Value,
                StartUs = window["startUs"].AsInt,
                EndUs = window["endUs"].AsInt,
                Automatic = window["automatic"].AsBool,
                Buffered = window["buffered"].AsBool
            }).ToArray(),
            Routes = node["routes"].Children.Select(route => new WorldActionRoute
            {
                Order = route["order"].AsInt,
                Priority = route["priority"].AsInt,
                Trigger = Enum.Parse<WorldActionTrigger>(route["trigger"].Value, ignoreCase: true),
                Window = route["window"].Value,
                RequiresPressed = route["requiresPressed"].AsBool,
                RequiresEvadeReleased = route["requiresEvadeReleased"].AsBool,
                RequiresShortActionTime = route["requiresShortActionTime"].AsBool,
                TurnAroundAngle = route["turnAroundAngle"].AsFloat,
                RequiresRawInput = route["requiresRawInput"].AsBool,
                RequiresResidualInput = route["requiresResidualInput"].AsBool,
                TargetActionId = route["targetActionId"].AsInt
            }).ToArray(),
            Transitions = node["transitions"].Children.Select(edge => new WorldActionTransition
            {
                TargetActionId = edge["targetActionId"].AsInt,
                BlendUs = edge["blendUs"].AsInt,
                EntryUs = edge["entryUs"].AsInt,
                CompletionExitUs = edge["completionExitUs"].AsInt,
                Samples = edge["samples"].Children.Select(curve => new WorldBlendCurve
                {
                    SourcePhaseUs = curve["sourcePhaseUs"].AsInt,
                    Motion = ReadMotion(curve["motion"])
                }).ToArray()
            }).ToArray(),
            RawMotion = ReadMotion(node["rawMotion"])
        };

        private static WorldMotionSample[] ReadMotion(JSONNode samples) => samples.Children.Select(sample => new WorldMotionSample
        {
            TimeUs = sample["timeUs"].AsInt,
            AnimationTimeUs = sample["animationTimeUs"].AsInt,
            XMicrounits = sample["xMicrounits"].AsInt,
            ZMicrounits = sample["zMicrounits"].AsInt,
            YawMilliDegrees = sample["yawMilliDegrees"].AsInt
        }).ToArray();
    }
}
