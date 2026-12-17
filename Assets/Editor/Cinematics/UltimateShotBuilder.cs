using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace ZZZ.Editor.Cinematics
{
    // 构图表只在制片时使用，运行时直接采样镜头曲线。
    internal sealed class UltimateShotBuilder
    {
        private readonly string roleName, label, modelName, startSuffix;
        private readonly string recipe, folder, actorAsset, motionPath;

        internal UltimateShotBuilder(string role, string displayName, string model, string start)
        {
            roleName = role;
            label = displayName;
            modelName = model;
            startSuffix = start;
            recipe = $"Assets/Editor/Cinematics/{role}/{role}Shots.csv";
            folder = $"Assets/Content/Unity/Cinematics/{role}";
            actorAsset = $"Assets/Content/Unity/Prefab/Role/ActionSystem/{role}.prefab";
            motionPath = $"Assets/Content/Source/RawArtAssets/Animation/Role/{role}/{model}_Ani.fbx";
        }

        private const int Fps = 60;
        private const float HalfHeight = 76.5f;
        private const float HalfWidth = 136f;

        internal void Open()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(folder + "/Pilot/" + roleName + "Preview.unity");
            Selection.activeGameObject = Object.FindObjectOfType<PlayableDirector>().gameObject;
        }

        internal void Generate()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var all = AssetDatabase.LoadAllAssetsAtPath(motionPath).OfType<AnimationClip>();
            var motions = new[] { startSuffix, "", "_End" }.Select(s => all.Single(c =>
                !c.name.StartsWith("__") && c.name.EndsWith("SwitchIn_Attack_Ex" + s))).ToArray();
            var shots = File.ReadAllLines(recipe, System.Text.Encoding.UTF8).Skip(1)
                .Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Split(','))
                .GroupBy(row => row[0]).Select(g => new Shot(g.ToArray())).ToArray();
            int total = motions.Sum(c => Mathf.RoundToInt(c.length * Fps));
            int next = 0;
            foreach (var shot in shots)
            {
                if (shot.First != next || shot.Last <= next) throw new InvalidDataException(shot.Name);
                next = shot.Last;
            }
            if (next != total) throw new InvalidDataException("分镜总长与动画不符");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/Pilot");
            AssetDatabase.CreateFolder(folder, Path.GetFileName(path));
            var actor = CreateActor();
            var output = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = output.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.07f, .14f, .23f);
            camera.nearClipPlane = .008f;
            var brain = output.AddComponent<CinemachineBrain>();
            brain.m_DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Style.Cut, 0);
            var sun = new GameObject("Key Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(35, 160, 0);

            var rig = new GameObject(roleName + " Cinematic");
            var director = rig.AddComponent<PlayableDirector>();
            var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            AssetDatabase.CreateAsset(timeline, path + "/" + roleName + "Ultimate.playable");
            timeline.editorSettings.frameRate = Fps;
            director.playableAsset = timeline;
            director.playOnAwake = true;
            director.extrapolationMode = DirectorWrapMode.Hold;
            var role = NewTrack(timeline, label + " · 动作");
            int frame = 0;
            foreach (var motion in motions)
            {
                int length = Mathf.RoundToInt(motion.length * Fps);
                AddClip(role, motion, frame, length);
                frame += length;
            }

            var cuts = timeline.CreateTrack<CinemachineTrack>(null, "机位切换");
            foreach (var shot in shots)
            {
                var root = new GameObject(shot.Name);
                root.transform.SetParent(rig.transform, false);
                var animator = root.AddComponent<Animator>();
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var lens = new GameObject("Lens");
                lens.transform.SetParent(root.transform, false);
                var vcam = lens.AddComponent<CinemachineVirtualCamera>();
                vcam.m_Lens.FieldOfView = shot.Fov;
                vcam.m_Lens.NearClipPlane = .008f;
                vcam.m_Priority = shot.First == 0 ? 10 : 0;
                var motion = shot.Bake(actor.gameObject, motions[0], lens.transform);
                AssetDatabase.CreateAsset(motion, path + "/" + shot.Name + ".anim");
                var track = NewTrack(timeline, shot.Name);
                AddClip(track, motion, shot.First, shot.Last - shot.First);
                director.SetGenericBinding(track, animator);

                var cut = cuts.CreateClip<CinemachineShot>();
                cut.start = shot.First / (double)Fps;
                cut.duration = (shot.Last - shot.First) / (double)Fps;
                cut.displayName = shot.Name;
                var asset = (CinemachineShot)cut.asset;
                var key = new PropertyName(roleName + "_" + shot.Name);
                asset.VirtualCamera = new ExposedReference<CinemachineVirtualCameraBase> { exposedName = key };
                director.SetReferenceValue(key, vcam);
                EditorUtility.SetDirty(asset);
                if (shot.First == 0)
                {
                    output.transform.SetPositionAndRotation(lens.transform.position, lens.transform.rotation);
                    camera.fieldOfView = shot.Fov;
                }
            }

            // 预览环境留在场景，避免把全屏层或主相机挂进可复用的机位预制体。
            var stage = CreateStage(path, timeline, total, out var stageTrack);
            motions[0].SampleAnimation(actor.gameObject, 0);
            EditorUtility.SetDirty(timeline);
            AssetDatabase.SaveAssets();
            PrefabUtility.SaveAsPrefabAssetAndConnect(rig, path + "/" + roleName + "Cinematic.prefab", InteractionMode.AutomatedAction);
            director.SetGenericBinding(role, actor);
            director.SetGenericBinding(cuts, brain);
            director.SetGenericBinding(stageTrack, stage);
            PrefabUtility.RecordPrefabInstancePropertyModifications(director);
            if (!EditorSceneManager.SaveScene(scene, path + "/" + roleName + "Preview.unity"))
                throw new IOException("预览场景保存失败");
            Selection.activeGameObject = rig;
            Debug.Log(label + "镜头样例已生成 " + path);
        }

        private Animator CreateActor()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(actorAsset);
            var actor = new GameObject(roleName);
            var model = source.transform.Find(modelName);
            Object.Instantiate(model.gameObject, actor.transform, false).name = model.name;
            var animator = actor.AddComponent<Animator>();
            animator.avatar = source.GetComponent<Animator>().avatar;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var skin in actor.GetComponentsInChildren<SkinnedMeshRenderer>())
                skin.updateWhenOffscreen = true;
            return animator;
        }

        private static AnimationTrack NewTrack(TimelineAsset timeline, string name)
        {
            var track = timeline.CreateTrack<AnimationTrack>(null, name);
            track.trackOffset = TrackOffset.ApplyTransformOffsets;
            return track;
        }

        private static void AddClip(AnimationTrack track, AnimationClip animation, int first, int length)
        {
            var clip = track.CreateClip(animation);
            clip.start = first / (double)Fps;
            clip.duration = length / (double)Fps;
            var asset = (AnimationPlayableAsset)clip.asset;
            asset.removeStartOffset = false;
            EditorUtility.SetDirty(asset);
            EditorUtility.SetDirty(track);
        }

        private Animator CreateStage(string path, TimelineAsset timeline, int total, out AnimationTrack track)
        {
            var stage = new GameObject("Preview Stage").AddComponent<Animator>();
            stage.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var clock = new AnimationClip { frameRate = Fps };
            float seconds = total / (float)Fps;
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(folder + "/" + roleName + "Stage.shader");
            Mesh mesh = null;
            for (int i = 0; i < 2; i++)
            {
                string name = i == 0 ? "Backdrop" : "Flash";
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.DestroyImmediate(quad.GetComponent<Collider>());
                quad.name = name;
                quad.transform.SetParent(stage.transform, false);
                var filter = quad.GetComponent<MeshFilter>();
                if (mesh == null)
                {
                    mesh = Object.Instantiate(filter.sharedMesh);
                    mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 200);
                    AssetDatabase.CreateAsset(mesh, path + "/Screen.asset");
                }
                filter.sharedMesh = mesh;
                var mat = new Material(shader) { renderQueue = i == 0 ? 1000 : 3990 };
                mat.SetFloat("_Overlay", i);
                AssetDatabase.CreateAsset(mat, path + "/" + name + ".mat");
                var renderer = quad.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.sharedMaterial = mat;
                AnimationUtility.SetEditorCurve(clock, EditorCurveBinding.FloatCurve(name, typeof(MeshRenderer),
                    "material._Seconds"), AnimationCurve.Linear(0, 0, seconds, seconds));
            }
            AssetDatabase.CreateAsset(clock, path + "/Stage.anim");
            track = NewTrack(timeline, "预览 · 背景与闪切");
            AddClip(track, clock, 0, total);
            return stage;
        }

        private sealed class Shot
        {
            public readonly string Name;
            public readonly int First, Last;
            public readonly float Fov;
            private readonly string anchor;
            private readonly AnimationCurve[] channels;

            public Shot(string[][] rows)
            {
                Name = rows[0][0];
                anchor = rows[0][1];
                Fov = float.Parse(rows[0][2], CultureInfo.InvariantCulture);
                First = int.Parse(rows[0][3]);
                Last = int.Parse(rows.Last()[3]);
                if (anchor != "eye" && anchor != "hip" && anchor != "stage")
                    throw new InvalidDataException("未知锚点 " + anchor);
                channels = new AnimationCurve[6];
                for (int c = 0; c < channels.Length; c++)
                {
                    var curve = new AnimationCurve();
                    foreach (var row in rows)
                    {
                        int f = int.Parse(row[3]);
                        float value = float.Parse(row[c + 4], CultureInfo.InvariantCulture);
                        if (curve.AddKey(f, value) != curve.length - 1)
                            throw new InvalidDataException(Name + " 构图帧重复或逆序");
                    }
                    for (int i = 0; i < curve.length; i++)
                    {
                        AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                        AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                    }
                    channels[c] = curve;
                }
            }

            public AnimationClip Bake(GameObject actor, AnimationClip start, Transform lens)
            {
                var bones = actor.GetComponentsInChildren<Transform>(true);
                Transform Bone(string name) => bones.Single(t => t.name == name);
                var head = Bone("Bip001 Head");
                var left = Bone("Skn_L_Eye");
                var right = Bone("Skn_R_Eye");
                var hip = Bone("Bip001 Pelvis");
                var curves = Enumerable.Range(0, 7).Select(i => new AnimationCurve()).ToArray();
                var previous = Quaternion.identity;
                for (int f = First; f <= Last; f++)
                {
                    // 高速段保留逐帧采样，静态舞台只在构图关键帧之间补少量插值点。
                    int step = anchor == "stage" ? 6 : f < 48 ? 3 : 1;
                    if ((f - First) % step != 0 && f != Last) continue;
                    Vector3 pivot = Vector3.up;
                    if (anchor != "stage")
                    {
                        start.SampleAnimation(actor, f / (float)Fps);
                        var eye = (left.position + right.position) * .5f;
                        var normal = Vector3.Cross(right.position - left.position, eye - head.position).normalized;
                        pivot = anchor == "eye" ? eye + normal * .083f : hip.position;
                    }
                    float depth = channels[2].Evaluate(f);
                    float yaw = channels[3].Evaluate(f) * Mathf.Deg2Rad;
                    float pitch = channels[4].Evaluate(f) * Mathf.Deg2Rad;
                    var back = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch),
                        Mathf.Cos(yaw) * Mathf.Cos(pitch));
                    var q = Quaternion.LookRotation(-back, Vector3.up) * Quaternion.AngleAxis(
                        channels[5].Evaluate(f), Vector3.forward);
                    if (Quaternion.Dot(q, previous) < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                    previous = q;
                    float unit = depth * Mathf.Tan(Fov * Mathf.Deg2Rad * .5f) / HalfHeight;
                    var p = pivot + q * new Vector3((HalfWidth - channels[0].Evaluate(f)) * unit,
                        (channels[1].Evaluate(f) - HalfHeight) * unit, -depth);
                    if (f == First) lens.SetLocalPositionAndRotation(p, q);
                    float time = (f - First) / (float)Fps;
                    for (int i = 0; i < 7; i++) curves[i].AddKey(time, i < 3 ? p[i] : q[i - 3]);
                }
                var clip = new AnimationClip { frameRate = Fps };
                for (int i = 0; i < 7; i++)
                {
                    string property = i < 3 ? "m_LocalPosition." + "xyz"[i] : "m_LocalRotation." + "xyzw"[i - 3];
                    AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Lens", typeof(Transform),
                        property), curves[i]);
                }
                clip.EnsureQuaternionContinuity();
                return clip;
            }
        }
    }
}
