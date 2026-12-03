using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ActionSystem.Editor;
using ActionSystem.InputSystem;
using ATEditor;
using ATEditor.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using NativeInput = UnityEngine.InputSystem.InputSystem;

namespace ActionSystem.Tests.Editor
{
    /// <summary>T08 专用隔离环境；只拥有临时对象／资产，不读取或覆盖角色配置。</summary>
    internal sealed class ClosureHarness : IDisposable
    {
        private readonly List<Object> _owned = new();
        private readonly List<IDisposable> _connections = new();
        public string Scratch { get; private set; }

        public T Own<T>(T value) where T : Object { _owned.Add(value); return value; }
        public T Connect<T>(T value) where T : IDisposable { _connections.Add(value); return value; }

        public static void Set(Object target, string field, Action<SerializedProperty> assign)
        {
            using var serialized = new SerializedObject(target);
            assign(serialized.FindProperty(field));
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static IEnumerator Wait(Task task)
        {
            double deadline = EditorApplication.timeSinceStartup + 15d;
            while (!task.IsCompleted && EditorApplication.timeSinceStartup < deadline) yield return null;
            Assert.IsTrue(task.IsCompleted, "定向异步操作未在 15 秒内结束。");
        }

        public InputBindingAsset Bindings(string primaryId = "primary", string codeName = "Primary")
        {
            var source = Own(ScriptableObject.CreateInstance<InputActionAsset>());
            var map = source.AddActionMap("T08");
            var a = map.AddAction("Primary", InputActionType.Button, "<Keyboard>/a", expectedControlLayout: "Button");
            var b = map.AddAction("Other", InputActionType.Button, "<Keyboard>/b", expectedControlLayout: "Button");
            var bindings = Own(ScriptableObject.CreateInstance<InputBindingAsset>());
            Set(bindings, "_sourceAsset", p => p.objectReferenceValue = source);
            using var serialized = new SerializedObject(bindings);
            var rows = serialized.FindProperty("_bindings");
            rows.arraySize = 2;
            for (int i = 0; i < 2; i++)
            {
                var definition = Own(ScriptableObject.CreateInstance<InputDefinition>());
                definition.name = i == 0 ? codeName : "Other";
                var row = rows.GetArrayElementAtIndex(i);
                row.FindPropertyRelative("_entryId").stringValue = i == 0 ? primaryId : "other";
                row.FindPropertyRelative("_codeName").stringValue = definition.name;
                row.FindPropertyRelative("_definition").objectReferenceValue = definition;
                row.FindPropertyRelative("_action").objectReferenceValue = Own(InputActionReference.Create(i == 0 ? a : b));
                row.FindPropertyRelative("_holdAction").objectReferenceValue = null;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return bindings;
        }

        public EventDefinition Event(InputBindingAsset bindings, string id = "lost", string codeName = "Lost")
        {
            var definition = Own(ScriptableObject.CreateInstance<EventDefinition>());
            using var serialized = new SerializedObject(bindings);
            var events = serialized.FindProperty("_events");
            int index = events.arraySize++;
            var row = events.GetArrayElementAtIndex(index);
            row.FindPropertyRelative("_entryId").stringValue = id;
            row.FindPropertyRelative("_codeName").stringValue = codeName;
            row.FindPropertyRelative("_definition").objectReferenceValue = definition;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return definition;
        }

        public void Persist(InputBindingAsset bindings)
        {
            Scratch = "Assets/ActionSystemClosureScratch_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", Scratch.Substring(7));
            string sourcePath = Scratch + "/Input.inputactions";
            File.WriteAllText(sourcePath, bindings.EditorSourceAsset.ToJson(), new UTF8Encoding(false));
            AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
            var source = AssetDatabase.LoadAssetAtPath<InputActionAsset>(sourcePath);
            var references = AssetDatabase.LoadAllAssetsAtPath(sourcePath).OfType<InputActionReference>()
                .Where(r => (r.hideFlags & HideFlags.HideInHierarchy) == 0).ToDictionary(r => r.action.id);
            using (var serialized = new SerializedObject(bindings))
            {
                serialized.FindProperty("_sourceAsset").objectReferenceValue = source;
                var rows = serialized.FindProperty("_bindings");
                for (int i = 0; i < rows.arraySize; i++)
                {
                    var property = rows.GetArrayElementAtIndex(i).FindPropertyRelative("_action");
                    var original = (InputActionReference)property.objectReferenceValue;
                    property.objectReferenceValue = references[original.action.id];
                }
                serialized.FindProperty("_generateAccessClass").boolValue = true;
                serialized.FindProperty("_generatedClassName").stringValue = "ClosureInputs";
                serialized.FindProperty("_generatedNamespace").stringValue = "ClosureGenerated";
                serialized.FindProperty("_generatedFilePath").stringValue = Scratch + "/ClosureInputs.cs";
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            foreach (var row in bindings.Bindings)
                AssetDatabase.CreateAsset(row.Definition, Scratch + "/" + row.CodeName + ".asset");
            foreach (var row in bindings.Events)
                AssetDatabase.CreateAsset(row.Definition, Scratch + "/" + row.CodeName + ".asset");
            AssetDatabase.CreateAsset(bindings, Scratch + "/Bindings.asset");
        }

        public ActionTimeline Timeline(string address = null, GameObject direct = null)
        {
            var timeline = Own(ScriptableObject.CreateInstance<ActionTimeline>());
            timeline.name = "T08 timeline";
            timeline.isLoop = true;
            Set(timeline, "duration", p => p.floatValue = 20f);
            var group = timeline.AddGroup("T08");
            if (address != null || direct != null)
            {
                var track = new VFXTrack();
                track.clips.Add(new VFXClip { StartTime = 10f, effectPrefab = direct,
                    vfxRef = new ActionAssetReference("", "", address ?? "") });
                group.tracks.Add(track);
            }
            return timeline;
        }

        public ActionConfigAsset Action(ActionTimeline timeline)
        {
            var action = Own(ScriptableObject.CreateInstance<ActionConfigAsset>());
            action.ID = 1; action.Name = "T08 action"; action.actionTimelineSO = timeline;
            action.CompleteMode = ActionCompleteMode.Stay;
            return action;
        }

        public ActionSystemHost Host(InputBindingAsset bindings, IAssetLoader loader)
        {
            var config = Own(ScriptableObject.CreateInstance<ActionSystemConfig>());
            Set(config, "_defaultInputBindings", p => p.objectReferenceValue = bindings);
            var host = Own(new GameObject("T08 host")).AddComponent<ActionSystemHost>();
            Set(host, "_initializeOnStart", p => p.boolValue = false);
            host.InitializeAsync(config, loader).GetAwaiter().GetResult();
            return host;
        }

        public ActionSystemPlayer Player() => Own(new GameObject("T08 player")).AddComponent<ActionSystemPlayer>();

        public void Dispose()
        {
            for (int i = _connections.Count - 1; i >= 0; i--) _connections[i].Dispose();
            for (int i = _owned.Count - 1; i >= 0; i--)
                if (_owned[i] != null && !AssetDatabase.Contains(_owned[i])) Object.DestroyImmediate(_owned[i]);
            if (Scratch != null && AssetDatabase.IsValidFolder(Scratch)) AssetDatabase.DeleteAsset(Scratch);
        }
    }

    internal sealed class ClosureDeferredLoader : IAssetLoader, IAssetAddressNormalizer, IDisposable
    {
        private readonly Dictionary<(string, Type, string), TaskCompletionSource<Object>> _pending = new();
        public int Calls { get; private set; }
        public bool Disposed { get; private set; }
        public Action OnRequest;
        public string NormalizeAddress(string address) => address.Replace('\\', '/');
        public T LoadAsset<T>(string guid, string address) where T : Object => throw new InvalidOperationException("T08 禁止偷偷同步加载。");
        public T LoadSubAsset<T>(string address, string name) where T : Object => throw new InvalidOperationException("T08 禁止偷偷同步加载。");
        public Task<T> LoadAssetAsync<T>(string address) where T : Object => Load<T>(address, "");
        public Task<T> LoadSubAssetAsync<T>(string address, string name) where T : Object => Load<T>(address, name);
        private async Task<T> Load<T>(string address, string name) where T : Object
        {
            Calls++;
            var completion = new TaskCompletionSource<Object>();
            _pending[(address, typeof(T), name)] = completion;
            OnRequest?.Invoke();
            return (T)await completion.Task;
        }
        public void Complete<T>(string address, T value, string sub = "") where T : Object =>
            _pending[(NormalizeAddress(address), typeof(T), sub)].SetResult(value);
        public void Fail<T>(string address) where T : Object =>
            _pending[(NormalizeAddress(address), typeof(T), "")].SetException(new IOException("T08 injected failure"));
        public void Dispose() => Disposed = true;
    }

    public sealed class ActionSystemClosureResourceTests
    {
        private ClosureHarness _h;
        [SetUp] public void SetUp() => _h = new ClosureHarness();
        [TearDown] public void TearDown() => _h.Dispose();

        [UnityTest]
        public IEnumerator Cache_MergesConcurrentReentrantAndCompletedRequests()
        {
            var backend = new ClosureDeferredLoader();
            var cache = _h.Connect(new CachedAssetLoader(backend));
            Task<GameObject> reentrant = null;
            backend.OnRequest = () => { backend.OnRequest = null; reentrant = cache.LoadAssetAsync<GameObject>("shared/fx"); };
            var first = cache.LoadAssetAsync<GameObject>("shared\\fx");
            var second = cache.LoadAssetAsync<GameObject>("shared/fx");
            Assert.AreSame(first, second); Assert.AreSame(first, reentrant);
            Assert.AreEqual(1, backend.Calls);
            Assert.Throws<InvalidOperationException>(() => cache.LoadAsset<GameObject>("", "shared/fx"));
            Assert.AreEqual(1, backend.Calls);
            var resource = _h.Own(new GameObject("T08 fx"));
            backend.Complete("shared/fx", resource);
            yield return ClosureHarness.Wait(first);
            Assert.AreSame(resource, first.Result); Assert.AreSame(resource, second.Result);
            Assert.AreSame(resource, cache.LoadAsset<GameObject>("", "shared/fx"));
            Assert.AreSame(resource, cache.LoadAssetAsync<GameObject>("shared/fx").Result);
            Assert.AreEqual(1, backend.Calls);
        }

        [UnityTest]
        public IEnumerator Cache_DistinguishesTypesAndFbxSubAssets()
        {
            var backend = new ClosureDeferredLoader();
            var cache = _h.Connect(new CachedAssetLoader(backend));
            var a = cache.LoadSubAssetAsync<UnityEngine.AnimationClip>("model", "Idle");
            var b = cache.LoadSubAssetAsync<UnityEngine.AnimationClip>("model", "Attack");
            var mask = cache.LoadSubAssetAsync<AvatarMask>("model", "Idle");
            Assert.AreEqual(3, backend.Calls);
            var idle = _h.Own(new UnityEngine.AnimationClip());
            var attack = _h.Own(new UnityEngine.AnimationClip());
            var avatarMask = _h.Own(new AvatarMask());
            backend.Complete("model", idle, "Idle"); backend.Complete("model", attack, "Attack");
            backend.Complete("model", avatarMask, "Idle");
            yield return ClosureHarness.Wait(Task.WhenAll(a, b, mask));
            Assert.AreSame(idle, a.Result); Assert.AreSame(attack, b.Result); Assert.AreSame(avatarMask, mask.Result);
        }

        [UnityTest]
        public IEnumerator Cache_FailureAndNullRetry_DisposalRejectsLateResults()
        {
            var backend = new ClosureDeferredLoader();
            var cache = _h.Connect(new CachedAssetLoader(backend));
            var failed = cache.LoadAssetAsync<GameObject>("fx"); backend.Fail<GameObject>("fx");
            yield return ClosureHarness.Wait(failed);
            Assert.IsTrue(failed.IsFaulted); Assert.IsInstanceOf<IOException>(failed.Exception.InnerException);
            var empty = cache.LoadAssetAsync<GameObject>("fx"); backend.Complete<GameObject>("fx", null);
            yield return ClosureHarness.Wait(empty); Assert.IsNull(empty.Result);
            var late = cache.LoadAssetAsync<GameObject>("fx"); Assert.AreEqual(3, backend.Calls);
            cache.Dispose(); backend.Complete("fx", _h.Own(new GameObject("late")));
            yield return ClosureHarness.Wait(late);
            Assert.IsTrue(late.IsFaulted); Assert.IsInstanceOf<ObjectDisposedException>(late.Exception.InnerException);
            Assert.Throws<ObjectDisposedException>(() => cache.LoadAssetAsync<GameObject>("fx"));
            Assert.IsFalse(backend.Disposed);
        }

        [UnityTest]
        public IEnumerator Timeline_SharedPreparationAndResourceCache_LeaveSourcesUnchanged()
        {
            var backend = new ClosureDeferredLoader();
            var session = _h.Connect(ActionSystemContext.BeginPreparationSession(backend));
            var source = _h.Timeline("shared"); var other = _h.Timeline("shared");
            var directResource = _h.Own(new GameObject("direct"));
            var direct = _h.Timeline("must-not-load", directResource);
            string before = EditorJsonUtility.ToJson(source);
            var first = session.PrepareAsync(source); var same = session.PrepareAsync(source);
            var another = session.PrepareAsync(other); var directTask = session.PrepareAsync(direct);
            Assert.AreSame(first, same); Assert.AreEqual(1, backend.Calls);
            var resource = _h.Own(new GameObject("shared")); backend.Complete("shared", resource);
            yield return ClosureHarness.Wait(Task.WhenAll(first, another, directTask));
            Assert.AreSame(first.Result, same.Result); Assert.AreNotSame(source, first.Result);
            Assert.AreNotSame(first.Result, another.Result);
            Assert.AreSame(resource, ((VFXClip)first.Result.AllTracks.First().clips[0]).effectPrefab);
            Assert.AreSame(resource, ((VFXClip)another.Result.AllTracks.First().clips[0]).effectPrefab);
            Assert.AreSame(directResource, ((VFXClip)directTask.Result.AllTracks.First().clips[0]).effectPrefab);
            Assert.AreEqual(before, EditorJsonUtility.ToJson(source)); Assert.AreEqual(1, backend.Calls);
            Assert.AreSame(first.Result, session.PrepareAsync(source).Result);
        }

        [UnityTest]
        public IEnumerator Timeline_FailureRetries_OldSessionCannotPopulateNewSession()
        {
            var backend = new ClosureDeferredLoader();
            var session = _h.Connect(ActionSystemContext.BeginPreparationSession(backend));
            var source = _h.Timeline("fx");
            var failed = session.PrepareAsync(source); backend.Fail<GameObject>("fx");
            yield return ClosureHarness.Wait(failed); Assert.IsTrue(failed.IsFaulted); _ = failed.Exception;
            var retry = session.PrepareAsync(source); Assert.AreEqual(2, backend.Calls);
            session.Dispose(); Assert.IsTrue(retry.IsCanceled);
            var newBackend = new ClosureDeferredLoader();
            var fresh = _h.Connect(ActionSystemContext.BeginPreparationSession(newBackend));
            var newTask = fresh.PrepareAsync(source);
            backend.Complete("fx", _h.Own(new GameObject("late")));
            yield return null;
            Assert.IsFalse(newTask.IsCompleted); Assert.IsFalse(fresh.TryGetPrepared(source, out _));
            newBackend.Complete("fx", _h.Own(new GameObject("fresh")));
            yield return ClosureHarness.Wait(newTask); Assert.IsFalse(newTask.IsFaulted);
            Assert.AreEqual(1, newBackend.Calls); Assert.IsFalse(backend.Disposed);
        }

        [Test]
        public void Graph_CollectsRouteSetsCompletionCyclesAndDistinctAssetsWithSameId()
        {
            var root = _h.Action(_h.Timeline()); var next = _h.Action(_h.Timeline());
            var end = _h.Action(_h.Timeline()); var extra = _h.Action(_h.Timeline());
            var set = _h.Own(ScriptableObject.CreateInstance<ActionRouteSetAsset>());
            set.Routes.Add(new ActionRoute { Targets = new() { new ActionRouteTarget { Action = next } } });
            root.RouteSets.Add(set); next.CompleteAction = end;
            end.Routes.Add(new ActionRoute { Targets = new() { new ActionRouteTarget { Action = root } } });
            var collected = ActionDependencyCollector.Collect(root, extra);
            CollectionAssert.AreEquivalent(new[] { root, next, end, extra }, collected);
        }
    }

    public sealed class ActionSystemClosureGenerationTests
    {
        private ClosureHarness _h;
        [SetUp] public void SetUp() { EditorApplication.LockReloadAssemblies(); _h = new ClosureHarness(); }
        [TearDown] public void TearDown() { try { _h.Dispose(); } finally { EditorApplication.UnlockReloadAssemblies(); } }

        // 与生成器同一元数据契约，用于验证缺失依赖；不是生产访问器。
        public sealed class AccessContract
        {
            [InputAccessMember("primary", false)] public InputDefinition Primary => null;
            [InputAccessMember("lost", true)] public EventDefinition Lost => null;
        }
        [InputAccessDependency(typeof(AccessContract), "Primary", "Lost")]
        public sealed class MovementDependency { }

        [Test]
        public void Dependency_RemovalDisablesOnlyDependentExtension_AndDisposedAccessFailsClearly()
        {
            var bindings = _h.Bindings(); var lost = _h.Event(bindings);
            var controller = _h.Connect(new ActionController(new ATEditorPlaybackAdapter(
                _h.Own(new GameObject("T08 controller")).AddComponent<ActionDirector>())));
            var original = _h.Connect(new ActionInputRuntime(controller, bindings, startEnabled: false));
            Assert.IsTrue(InputAccessDependencies.TryValidate(typeof(MovementDependency), original, out _));
            Assert.IsTrue(original.TryGetEvent("lost", out var actual)); Assert.AreSame(lost, actual);
            ClosureHarness.Set(bindings, "_bindings", p => p.DeleteArrayElementAtIndex(0));
            var updated = _h.Connect(new ActionInputRuntime(controller, bindings, startEnabled: false));
            Assert.IsFalse(InputAccessDependencies.TryValidate(typeof(MovementDependency), updated, out string reason));
            StringAssert.Contains("Primary", reason);
            Assert.IsFalse(updated.TryGetDefinition("primary", out _));
            Assert.IsTrue(updated.TryGetDefinition("other", out _));
            Assert.IsFalse(controller.IsDisposed);
            original.Dispose();
            Assert.Throws<ObjectDisposedException>(() => original.TryGetDefinition("primary", out _));
            Assert.Throws<ObjectDisposedException>(() => original.TryGetEvent("lost", out _));
        }

        [UnityTest]
        public IEnumerator Generated_RenameDeleteRestore_KeepOldConsumerCompilable()
        {
            var bindings = _h.Bindings(); _h.Event(bindings); _h.Persist(bindings);
            Assert.IsTrue(InputAccessCodeGenerator.TryGenerate(bindings, out string status), status);
            string originalId = bindings.Bindings[0].EntryId;
            ClosureHarness.Set(bindings, "_bindings", p => p.GetArrayElementAtIndex(0).FindPropertyRelative("_codeName").stringValue = "Renamed");
            Assert.IsTrue(InputAccessCodeGenerator.TryGenerate(bindings, out status), status);
            string renamed = File.ReadAllText(bindings.GeneratedFilePath, Encoding.UTF8);
            StringAssert.Contains("InputDefinition Primary =>", renamed);
            StringAssert.Contains("InputDefinition Renamed =>", renamed);
            StringAssert.Contains("TryGetPrimary", renamed);
            var savedRows = bindings.Bindings.ToArray();
            ClosureHarness.Set(bindings, "_bindings", p => p.DeleteArrayElementAtIndex(0));
            ClosureHarness.Set(bindings, "_events", p => p.ClearArray());
            Assert.IsTrue(InputAccessCodeGenerator.TryGenerate(bindings, out status), status);
            string removed = File.ReadAllText(bindings.GeneratedFilePath, Encoding.UTF8);
            StringAssert.Contains("配置已移除", removed);
            StringAssert.Contains("InputDefinition Primary =>", removed);
            StringAssert.Contains("TryGetLost", removed);
            string consumer = "public static class OldConsumer { public static bool Run(ClosureGenerated.ClosureInputs input) { " +
                "var old = input.Primary; var evt = input.Lost; return input.TryGetPrimary(out var ignored); } }";
            string consumerPath = Path.GetFullPath("Temp/ActionSystemClosureT08/OldConsumer.cs");
            Directory.CreateDirectory(Path.GetDirectoryName(consumerPath));
            File.WriteAllText(consumerPath, consumer, new UTF8Encoding(false));
            string dll = Path.GetFullPath("Temp/ActionSystemClosureT08/GeneratedConsumer.dll");
            var builder = new AssemblyBuilder(dll, new[] { Path.GetFullPath(bindings.GeneratedFilePath), consumerPath })
            {
                flags = AssemblyBuilderFlags.EditorAssembly,
                additionalReferences = new[] { typeof(ActionInputRuntime).Assembly.Location }
            };
            // Test Runner 内 AssemblyBuilder 的完成回调可能被延后；直接加载实际编译产物确认成功。
            Assert.IsFalse(File.Exists(dll), "测试编译输出必须是新文件，不能复用旧 DLL。");
            Assert.IsTrue(builder.Build(), "无法启动生成代码编译。");
            double deadline = EditorApplication.timeSinceStartup + 15d;
            while (!File.Exists(dll) && EditorApplication.timeSinceStartup < deadline) yield return null;
            Assert.IsTrue(File.Exists(dll), "生成代码没有产生编译 DLL。");
            var assembly = System.Reflection.Assembly.Load(File.ReadAllBytes(dll));
            var generatedType = assembly.GetType("ClosureGenerated.ClosureInputs", true);
            Assert.NotNull(generatedType.GetProperty("Primary"));
            Assert.NotNull(generatedType.GetMethod("TryGetPrimary"));
            Assert.NotNull(generatedType.GetMethod("TryGetLost"));
            // 恢复同一条目的稳定身份，而不是用同名新条目冒充旧输入。
            ClosureHarness.Set(bindings, "_bindings", p =>
            {
                int i = p.arraySize++; var row = p.GetArrayElementAtIndex(i);
                row.FindPropertyRelative("_entryId").stringValue = originalId;
                row.FindPropertyRelative("_codeName").stringValue = "Renamed";
                row.FindPropertyRelative("_definition").objectReferenceValue = savedRows[0].Definition;
                row.FindPropertyRelative("_action").objectReferenceValue = savedRows[0].EditorAction;
                row.FindPropertyRelative("_holdAction").objectReferenceValue = null;
            });
            Assert.IsTrue(InputAccessCodeGenerator.TryGenerate(bindings, out status), status);
            string restored = File.ReadAllText(bindings.GeneratedFilePath, Encoding.UTF8);
            StringAssert.Contains("InputDefinition Primary =>", restored);
            StringAssert.Contains("已更名为 Renamed，旧成员作为兼容别名保留。", restored);
        }
    }

    public sealed class ActionSystemClosurePlayerLoopTests
    {
        [UnityTest]
        public IEnumerator Players_SharePreparation_IsolateCancellation_AndSwitchInputWithoutReplay()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            using (var h = new ClosureHarness())
            {
                var previous = NativeInput.settings;
                var settings = h.Own(Object.Instantiate(previous));
                settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                NativeInput.settings = settings;
                var keyboard = NativeInput.AddDevice<Keyboard>("T08Keyboard");
                try
                {
                    var backend = new ClosureDeferredLoader(); var bindings = h.Bindings();
                    var primary = bindings.Bindings[0].Definition;
                    var host = h.Host(bindings, backend); var root = h.Action(h.Timeline("shared"));
                    var a = h.Player(); var b = h.Player();
                    var options = new ActionPlayerInitializationOptions { UpdateMode = ActionSystemUpdateMode.External, InputEnabled = true };
                    var initA = a.InitializeAsync(root, options); var initB = b.InitializeAsync(root, options);
                    Assert.AreEqual(1, backend.Calls); Assert.IsFalse(initA.IsCompleted);
                    Object.DestroyImmediate(a.gameObject);
                    yield return ClosureHarness.Wait(initA); Assert.IsTrue(initA.IsCanceled);
                    var resource = h.Own(new GameObject("shared")); backend.Complete("shared", resource);
                    yield return ClosureHarness.Wait(initB); initB.GetAwaiter().GetResult();
                    Assert.IsTrue(b.IsInitialized); Assert.IsTrue(b.Controller.IsPlaying);
                    Assert.AreEqual(1, backend.Calls); Assert.IsTrue(a == null);
                    var c = h.Player(); var initC = c.InitializeAsync(root, options);
                    yield return ClosureHarness.Wait(initC); initC.GetAwaiter().GetResult();
                    Assert.AreNotSame(b.Controller, c.Controller);
                    Assert.AreNotSame(b.InputRuntime, c.InputRuntime); Assert.AreEqual(1, backend.Calls);
                    Assert.NotNull(b.GetComponent<ActionDirector>()); Assert.NotNull(c.GetComponent<ActionDirector>());
                    int bSignals = 0, cSignals = 0;
                    b.InputRuntime.Submitted += (_, _) => bSignals++;
                    c.InputRuntime.Submitted += (_, _) => cSignals++;
                    NativeInput.QueueStateEvent(keyboard, new KeyboardState(Key.A)); NativeInput.Update();
                    Assert.IsTrue(b.Controller.Inputs.IsPressed(primary)); Assert.IsTrue(c.Controller.Inputs.IsPressed(primary));
                    Assert.AreEqual(2, bSignals); Assert.AreEqual(2, cSignals); // Started + Performed，各 Player 一份。
                    b.InputEnabled = false;
                    Assert.IsFalse(b.Controller.Inputs.TryGet(primary, out _));
                    Assert.IsTrue(c.Controller.Inputs.IsPressed(primary)); Assert.IsTrue(b.Controller.IsPlaying);
                    b.InputEnabled = true;
                    Assert.IsTrue(b.Controller.Inputs.IsPressed(primary)); Assert.AreEqual(2, bSignals);
                    Assert.AreEqual(0, b.Controller.Inputs.GetTapCount(primary, double.NegativeInfinity, double.PositiveInfinity));
                    var old = b.InputRuntime; int changes = 0; b.InputRuntimeChanged += _ => changes++;
                    var replacement = h.Bindings("replacement", "Alternate");
                    host.SwitchInputBindings(replacement);
                    Assert.AreSame(replacement, host.ActiveInputBindings); Assert.AreEqual(2, changes);
                    Assert.IsTrue(old.IsDisposed); Assert.Throws<ObjectDisposedException>(() => old.GetDefinition("primary"));
                    Assert.IsFalse(b.Controller.Inputs.TryGet(primary, out _));
                    var newPrimary = replacement.Bindings[0].Definition;
                    Assert.IsTrue(b.Controller.Inputs.IsPressed(newPrimary));
                    Assert.AreEqual(0, b.Controller.Inputs.GetTapCount(newPrimary, double.NegativeInfinity, double.PositiveInfinity));
                    var invalid = h.Own(ScriptableObject.CreateInstance<InputBindingAsset>());
                    Assert.Throws<ArgumentException>(() => host.SwitchInputBindings(invalid));
                    Assert.AreSame(replacement, host.ActiveInputBindings); Assert.IsTrue(b.IsInitialized);
                    // 新预加载尚未完成时关闭总控；迟到结果不得复活 Player 或污染新会话。
                    var slowRoot = h.Action(h.Timeline("slow")); var waiting = h.Player();
                    var slowInit = waiting.InitializeAsync(slowRoot, options);
                    host.Shutdown();
                    yield return ClosureHarness.Wait(slowInit); Assert.IsTrue(slowInit.IsCanceled);
                    Assert.IsFalse(b.IsInitialized); Assert.IsFalse(c.IsInitialized); Assert.IsFalse(waiting.IsInitialized);
                    backend.Complete("slow", resource); yield return null;
                    Assert.IsNull(ActionSystemHost.Current); Assert.IsNull(waiting.GetComponent<ActionDirector>());
                    Assert.IsFalse(backend.Disposed);
                }
                finally
                {
                    NativeInput.RemoveDevice(keyboard);
                    NativeInput.settings = previous;
                }
            }
            yield return new ExitPlayMode();
        }
    }
}
