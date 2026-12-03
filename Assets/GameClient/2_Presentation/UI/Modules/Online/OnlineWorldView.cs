using System;
using System.Collections.Generic;
using Cinemachine;
using Game.GamePlay;
using Game.GamePlay.Online;
using MAnimSystem;
using UnityEngine;

namespace Game.UI
{
    /// <summary>按显示帧更新联机角色、目标与相机。</summary>
    internal sealed class OnlineWorldView : IDisposable
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        private readonly Camera _camera;
        private readonly CinemachineVirtualCamera _followCameraPrefab;
        private readonly Material _material;
        private readonly OnlineCharacterPresentation _characters;
        private readonly OnlineActionPilot _actionPilot;
        private readonly OnlineAuthorityActions _authorityActions;
        private readonly IReadOnlyDictionary<int, OnlineAuthorityActions> _characterActions;
        private readonly float? _mapAimRange;
        private readonly MaterialPropertyBlock _properties = new();
        private readonly Dictionary<long, ActorView> _actors = new();
        private readonly List<long> _removed = new();
        private GameObject _root;
        private Transform _combatTarget;
        private ulong? _targetRevision;
        private CinemachineVirtualCamera _followCamera;
        private CinemachinePOV _cameraAim;
        private string _horizontalLookAxis;
        private string _verticalLookAxis;

        public OnlineWorldView(Camera camera, Material material, OnlineCharacterPresentation characters,
            OnlineActionPilot actionPilot, CinemachineVirtualCamera followCameraPrefab,
            OnlineAuthorityActions authorityActions, IReadOnlyDictionary<int, OnlineAuthorityActions> characterActions = null,
            float? mapAimRange = null)
        {
            _camera = camera;
            _followCameraPrefab = followCameraPrefab;
            _material = material;
            _characters = characters;
            _actionPilot = actionPilot;
            _authorityActions = authorityActions;
            _characterActions = characterActions;
            _mapAimRange = mapAimRange;
        }

        public void Render(OnlineWorldSession world, float deltaTime, OnlineCharacter activeCharacter, bool acceptsInput)
        {
            if (!world.IsInWorld)
            {
                Dispose();
                return;
            }

            if (_root == null)
            {
                _root = new GameObject("Online Plaza");
                if (_followCameraPrefab == null) CreateDebugArena(world.ArenaHalfSize);
            }
            _removed.Clear();
            foreach (var entry in _actors)
                if (!world.Actors.ContainsKey(entry.Key))
                    _removed.Add(entry.Key);
            foreach (var entityId in _removed)
            {
                if (_actors[entityId].UsesActionPilot) _actionPilot.Detach();
                _actors[entityId].Destroy();
                _actors.Remove(entityId);
            }

            RenderCombatTarget(world.CombatTarget);
            var weight = 1f - Mathf.Exp(-18f * deltaTime);
            long remoteTimeUs = world.RemotePresentationUs;
            foreach (var entry in world.Actors)
            {
                var state = entry.Value;
                bool isLocal = entry.Key == world.LocalEntityId;
                var pose = state.Pose;
                var position = new Vector3(pose.X, 0, pose.Z);
                var rotation = Quaternion.Euler(0, pose.Yaw, 0);
                if (!_actors.TryGetValue(entry.Key, out var actor))
                {
                    actor = CreateActor(state, isLocal, position, rotation, isLocal ? activeCharacter : null, world.CombatTarget);
                    _actors.Add(entry.Key, actor);
                }

                if (actor.UsesAuthorityPlayback)
                {
                    if ((isLocal && world.TryGetPredicted(out var frame)) || state.TryGetPresentation(remoteTimeUs, out frame))
                        actor.RenderAuthority(frame, state);
                    continue;
                }

                actor.Root.SetPositionAndRotation(Vector3.Lerp(actor.Root.position, position, weight),
                    Quaternion.Slerp(actor.Root.rotation, rotation, weight));
                actor.UpdateAnimation(state, _actionPilot);
            }

            if (_actors.TryGetValue(world.LocalEntityId, out var local))
                UpdateCamera(local, acceptsInput);
        }

        public (int ActionId, ulong Instance)? GetPresentedAction(long entityId) =>
            _actors.TryGetValue(entityId, out var actor) ? actor.PresentedAction : null;

        private void RenderCombatTarget(OnlineCombatTarget target)
        {
            if (target == null) return;
            if (_combatTarget == null)
            {
                _combatTarget = CreatePrimitive(PrimitiveType.Capsule, "Combat target", _root.transform, Color.white);
                _combatTarget.localPosition = new Vector3(target.X, target.Y, target.Z);
                _combatTarget.localScale = new Vector3(target.Radius * 2f, target.HalfHeight, target.Radius * 2f);
            }
            if (_targetRevision == target.Revision) return;

            _targetRevision = target.Revision;
            var healthColor = Color.Lerp(new Color(0.25f, 0.25f, 0.28f), new Color(1f, 0.47f, 0.18f), target.Hp / target.MaxHp);
            _properties.SetColor(BaseColor, healthColor);
            _combatTarget.GetComponent<Renderer>().SetPropertyBlock(_properties);
        }

        private void UpdateCamera(ActorView local, bool acceptsInput)
        {
            if (_followCameraPrefab == null)
            {
                var focus = local.Root.position;
                _camera.transform.position = focus + new Vector3(0, 17, -15);
                _camera.transform.LookAt(focus);
                return;
            }

            if (_followCamera == null)
            {
                _followCamera = UnityEngine.Object.Instantiate(_followCameraPrefab, _root.transform);
                _followCamera.Follow = local.FollowTarget;
                _followCamera.LookAt = local.LookAtTarget;
                _cameraAim = _followCamera.GetCinemachineComponent<CinemachinePOV>();
                if (_cameraAim != null)
                {
                    _horizontalLookAxis = _cameraAim.m_HorizontalAxis.m_InputAxisName;
                    _verticalLookAxis = _cameraAim.m_VerticalAxis.m_InputAxisName;
                }
            }

            if (_cameraAim == null) return;
            _cameraAim.m_HorizontalAxis.m_InputAxisName = acceptsInput ? _horizontalLookAxis : string.Empty;
            _cameraAim.m_VerticalAxis.m_InputAxisName = acceptsInput ? _verticalLookAxis : string.Empty;
            if (!acceptsInput)
            {
                _cameraAim.m_HorizontalAxis.m_InputAxisValue = 0f;
                _cameraAim.m_VerticalAxis.m_InputAxisValue = 0f;
            }
        }

        private ActorView CreateActor(OnlineWorldActor actor, bool isLocal, Vector3 position, Quaternion rotation,
            OnlineCharacter activeCharacter, OnlineCombatTarget combatState)
        {
            var root = new GameObject($"Actor {actor.Pose.EntityId} / {actor.CharacterDefinitionId}").transform;
            root.SetParent(_root.transform, false);
            root.SetPositionAndRotation(position, rotation);
            var definitionId = actor.CharacterDefinitionId;
            var entry = _characters?.Find(definitionId);
            OnlineAuthorityActions authority = null;
            if (_characterActions != null)
                _characterActions.TryGetValue(definitionId, out authority);
            else if (_authorityActions?.Supports(definitionId) == true)
                authority = _authorityActions;

            bool hasAnimation = _characterActions != null ? authority != null : entry?.Idle != null && entry.Move != null;
            if (entry?.Model != null && hasAnimation &&
                entry.Model.GetComponentInChildren<CharacterEntity>(true) == null)
            {
                // 只实例化美术模型，外层节点接收角色控制器提交的根运动。
                root.gameObject.SetActive(false);
                var model = UnityEngine.Object.Instantiate(entry.Model, root, false);
                var animator = model.GetComponentInChildren<Animator>(true);
                if (animator != null)
                {
                    model.tag = "Untagged";
                    foreach (var collider in model.GetComponentsInChildren<Collider>(true))
                        collider.enabled = false;
                    animator.applyRootMotion = false;
                    animator.fireEvents = false;
                    if (authority != null)
                    {
                        root.gameObject.SetActive(true);
                        var playback = new OnlineAuthorityPlayback(root.gameObject, animator, authority, _combatTarget, combatState, _mapAimRange);
                        var cameraPoints = model.GetComponentInChildren<CameraPointBinder>(true);
                        return new ActorView(root, null, null, cameraPoints, authorityPlayback: playback);
                    }
                    if (isLocal && _actionPilot?.Supports(actor.CharacterDefinitionId) == true)
                    {
                        root.gameObject.SetActive(true);
                        _actionPilot.Attach(animator.gameObject, activeCharacter?.Level ?? 1);
                        var cameraPoints = model.GetComponentInChildren<CameraPointBinder>(true);
                        return new ActorView(root, null, null, cameraPoints, usesActionPilot: true);
                    }

                    var animation = animator.GetComponent<AnimComponent>() ?? animator.gameObject.AddComponent<AnimComponent>();
                    root.gameObject.SetActive(true);
                    return new ActorView(root, animation, entry);
                }
                model.SetActive(false);
                UnityEngine.Object.Destroy(model);
                root.gameObject.SetActive(true);
            }

            var color = isLocal ? new Color(0.19f, 0.87f, 0.91f) : new Color(1f, 0.6f, 0.19f);
            var capsule = CreatePrimitive(PrimitiveType.Capsule, "Placeholder", root, color);
            capsule.localPosition = Vector3.up;
            var forward = CreatePrimitive(PrimitiveType.Cube, "Facing", capsule, Color.white);
            forward.localPosition = new Vector3(0, 0.2f, 0.44f);
            forward.localScale = new Vector3(0.22f, 0.22f, 0.34f);
            return new ActorView(root, null, null);
        }

        private void CreateDebugArena(float halfSize)
        {
            var floor = CreatePrimitive(PrimitiveType.Cube, "Ground", _root.transform, new Color(0.25f, 0.31f, 0.38f));
            floor.localPosition = new Vector3(0, -0.25f, 0);
            floor.localScale = new Vector3(2 * halfSize, 0.5f, 2 * halfSize);
            var origin = CreatePrimitive(PrimitiveType.Cube, "Origin", _root.transform, new Color(0.46f, 0.52f, 0.61f));
            origin.localScale = new Vector3(6, 0.04f, 6);
        }

        private Transform CreatePrimitive(PrimitiveType type, string name, Transform parent, Color color)
        {
            var primitive = GameObject.CreatePrimitive(type);
            primitive.name = name;
            primitive.transform.SetParent(parent, false);
            var collider = primitive.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                UnityEngine.Object.Destroy(collider);
            }
            var renderer = primitive.GetComponent<Renderer>();
            renderer.sharedMaterial = _material;
            _properties.SetColor(BaseColor, color);
            renderer.SetPropertyBlock(_properties);
            return primitive.transform;
        }

        public void Dispose()
        {
            if (_root != null)
            {
                _actionPilot?.Detach();
                foreach (var actor in _actors.Values) actor.DisposePlayback();
                _root.SetActive(false);
                UnityEngine.Object.Destroy(_root);
            }
            _root = null;
            _combatTarget = null;
            _targetRevision = null;
            _followCamera = null;
            _cameraAim = null;
            _actors.Clear();
        }

        private sealed class ActorView
        {
            public Transform Root { get; }
            public bool UsesActionPilot { get; }
            public bool UsesAuthorityPlayback => _authorityPlayback != null;
            public (int ActionId, ulong Instance)? PresentedAction => _authorityPlayback?.PresentedAction;
            public Transform FollowTarget { get; }
            public Transform LookAtTarget { get; }
            private readonly AnimComponent _animation;
            private readonly OnlineAuthorityPlayback _authorityPlayback;
            private readonly OnlineCharacterPresentation.Entry _entry;
            private AnimationClip _currentClip;
            private AnimState _oneShot;
            private ulong _seenAction;

            public ActorView(Transform root, AnimComponent animation, OnlineCharacterPresentation.Entry entry,
                CameraPointBinder cameraPoints = null, bool usesActionPilot = false, OnlineAuthorityPlayback authorityPlayback = null)
            {
                Root = root;
                _animation = animation;
                _authorityPlayback = authorityPlayback;
                _entry = entry;
                UsesActionPilot = usesActionPilot;
                FollowTarget = cameraPoints != null ? cameraPoints.FollowPoint : root;
                LookAtTarget = cameraPoints != null ? cameraPoints.LookAtPoint : root;
            }

            public void RenderAuthority(OnlineActionFrame frame, OnlineWorldActor state) =>
                _authorityPlayback.Render(frame, state);

            public void UpdateAnimation(OnlineWorldActor actor, OnlineActionPilot actionPilot)
            {
                if (_animation == null) return;
                if (actor.ActionRevision != _seenAction)
                {
                    _seenAction = actor.ActionRevision;
                    var actionClip = actionPilot?.FindReplicatedClip(actor.CharacterDefinitionId, actor.ActionId);
                    if (actionClip != null)
                    {
                        _oneShot = _animation.Play(actionClip, 0.08f, forceResetTime: true);
                        _currentClip = actionClip;
                    }
                }

                // 动作结束后按最新位姿快照恢复站立或移动。
                if (_oneShot != null && !_oneShot.IsDone) return;
                _oneShot = null;
                var clip = actor.IsMoving ? _entry.Move : _entry.Idle;
                if (_currentClip == clip) return;
                _animation.Play(clip, 0.12f);
                _currentClip = clip;
            }

            public void DisposePlayback() => _authorityPlayback?.Dispose();

            public void Destroy()
            {
                DisposePlayback();
                Root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(Root.gameObject);
            }
        }
    }
}
