using System;
using System.Collections.Generic;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using ActionSystem.Editor;
using ActionSystem.InputSystem;
using ATEditor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEditor.SceneManagement;
using NativeInputSystem = UnityEngine.InputSystem.InputSystem;
using Object = UnityEngine.Object;

namespace ActionSystem.Tests.Editor
{
    /// <summary>IN-08 定向验证；真实 Unity/Input System，虚拟键盘与临时资产，不改正式配置。</summary>
    public sealed class ActionSystemInputAcceptanceTests
    {
        private readonly List<Object> _owned = new();
        private readonly List<IDisposable> _connections = new();
        private Keyboard _keyboard;
        private InputSettings _previousSettings;
        private InputSettings _settings;
        private InputActionAsset _source;
        private InputBindingAsset _bindings;
        private InputDefinition _primary;
        private InputDefinition _charge;
        private string _root;

        [SetUp]
        public void SetUp()
        {
            EditorApplication.LockReloadAssemblies();
            _previousSettings = NativeInputSystem.settings;
            _settings = Own(Object.Instantiate(_previousSettings));
            _settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            _settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            NativeInputSystem.settings = _settings;
            _keyboard = NativeInputSystem.AddDevice<Keyboard>("IN08Keyboard");
            NativeInputSystem.Update();
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                for (int i = _connections.Count - 1; i >= 0; i--) _connections[i].Dispose();
                _connections.Clear();
                if (_keyboard != null && _keyboard.added) NativeInputSystem.RemoveDevice(_keyboard);
                NativeInputSystem.settings = _previousSettings;
                if (_root != null && AssetDatabase.IsValidFolder(_root)) AssetDatabase.DeleteAsset(_root);
                for (int i = _owned.Count - 1; i >= 0; i--)
                    if (_owned[i] != null && !AssetDatabase.Contains(_owned[i])) Object.DestroyImmediate(_owned[i]);
                _owned.Clear();
            }
            finally { EditorApplication.UnlockReloadAssemblies(); }
        }

        private T Own<T>(T value) where T : Object { _owned.Add(value); return value; }
        private T Connect<T>(T value) where T : IDisposable { _connections.Add(value); return value; }
        private static void Set(Object target, string field, Action<SerializedProperty> assign)
        {
            using (var serialized = new SerializedObject(target))
            {
                assign(serialized.FindProperty(field));
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private void CreateBindings(string interaction = "")
        {
            _source = Own(ScriptableObject.CreateInstance<InputActionAsset>());
            var map = _source.AddActionMap("Test");
            var action = map.AddAction("Primary", InputActionType.Button, "<Keyboard>/a",
                interactions: interaction, expectedControlLayout: "Button");
            var hold = map.AddAction("PrimaryHeld", InputActionType.Button, "<Keyboard>/a",
                interactions: "Hold(duration=0.08)", expectedControlLayout: "Button");
            var charge = map.AddAction("ChargeHeld", InputActionType.Button, "<Keyboard>/b",
                interactions: "Hold(duration=0.08)", expectedControlLayout: "Button");
            _source.devices = new InputDevice[] { _keyboard };
            _primary = Own(ScriptableObject.CreateInstance<InputDefinition>());
            _charge = Own(ScriptableObject.CreateInstance<InputDefinition>());
            _primary.name = "Primary"; _charge.name = "Charge";
            _bindings = Own(ScriptableObject.CreateInstance<InputBindingAsset>());
            Set(_bindings, "_sourceAsset", p => p.objectReferenceValue = _source);
            using (var serialized = new SerializedObject(_bindings))
            {
                var rows = serialized.FindProperty("_bindings");
                rows.arraySize = 2;
                void Bind(int index, InputDefinition definition, InputAction normal, InputAction held)
                {
                    var row = rows.GetArrayElementAtIndex(index);
                    row.FindPropertyRelative("_entryId").stringValue = Guid.NewGuid().ToString("N");
                    row.FindPropertyRelative("_codeName").stringValue = definition.name;
                    row.FindPropertyRelative("_definition").objectReferenceValue = definition;
                    row.FindPropertyRelative("_action").objectReferenceValue = normal != null ? Own(InputActionReference.Create(normal)) : null;
                    row.FindPropertyRelative("_holdAction").objectReferenceValue = Own(InputActionReference.Create(held));
                }
                Bind(0, _primary, action, hold);
                Bind(1, _charge, null, charge);
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private void Keys(params Key[] keys)
        {
            NativeInputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));
            NativeInputSystem.Update();
        }

        private IActionInputSource Observe(InputState state, List<InputSignal> signals)
        {
            var source = Connect(ActionInputRuntime.CreateSource(_bindings));
            source.StateChanged += state.Record;
            source.Signal += signal => { state.Record(signal); signals.Add(signal); };
            source.SynchronizeState();
            NativeInputSystem.Update();
            return source;
        }

        public void ShortPress_DoesNotGenerateHeld()
        {
            CreateBindings();
            var state = new InputState(); var signals = new List<InputSignal>();
            Observe(state, signals);
            Keys(Key.A); Keys();
            Thread.Sleep(120); NativeInputSystem.Update();
            Assert.IsTrue(signals.Any(s => s.Phase == InputPhase.Started));
            Assert.IsFalse(signals.Any(s => s.Phase == InputPhase.Held));
            Assert.IsFalse(state.IsPressed(_primary));
            Assert.AreEqual(1, state.GetTapCount(_primary, double.NegativeInfinity, double.PositiveInfinity));
        }

        public void HeldOnly_UpdatesPhysicalState_AndEmitsOnlyOneHeld()
        {
            CreateBindings();
            var state = new InputState(); var signals = new List<InputSignal>();
            Observe(state, signals);
            Keys(Key.B);
            Assert.IsTrue(state.IsPressed(_charge));
            Assert.IsFalse(signals.Any(s => s.Definition == _charge));
            Thread.Sleep(120); NativeInputSystem.Update();
            Thread.Sleep(120); NativeInputSystem.Update();
            Assert.AreEqual(1, signals.Count(s => s.Definition == _charge && s.Phase == InputPhase.Held));
            Assert.IsFalse(signals.Any(s => s.Definition == _charge && s.Phase != InputPhase.Held));
            Keys();
            Assert.IsFalse(state.IsPressed(_charge));
            Assert.AreEqual(1, state.GetTapCount(_charge, double.NegativeInfinity, double.PositiveInfinity));
        }

        public void TapCancellation_WhileStillPressed_DoesNotClearPhysicalState()
        {
            CreateBindings("Tap(duration=0.05)");
            var state = new InputState(); var signals = new List<InputSignal>();
            Observe(state, signals);
            Keys(Key.A);
            Thread.Sleep(100); NativeInputSystem.Update();
            var canceled = signals.Where(s => s.Definition == _primary && s.Phase == InputPhase.Canceled).ToArray();
            Assert.AreEqual(1, canceled.Length);
            Assert.IsTrue(canceled[0].IsPressed, "Tap 超时取消时物理键仍按下。");
            Assert.IsTrue(state.IsPressed(_primary));
            Keys();
            Assert.IsFalse(state.IsPressed(_primary));
            Assert.AreEqual(1, state.GetTapCount(_primary, double.NegativeInfinity, double.PositiveInfinity));
        }

        public void SourceDisableRestart_DoesNotReplayClicksOrDisableOriginalAsset()
        {
            CreateBindings();
            var original = _source.FindAction("Test/Primary"); original.Enable();
            var state = new InputState(); var signals = new List<InputSignal>();
            var source = Observe(state, signals);
            Keys(Key.A); int before = signals.Count;
            source.SetEnabled(false);
            Assert.IsTrue(original.enabled);
            Assert.IsFalse(state.IsPressed(_primary));
            Assert.AreEqual(before, signals.Count, "禁用不伪造路由 Canceled。");
            source.SetEnabled(true); NativeInputSystem.Update();
            Assert.IsTrue(state.IsPressed(_primary));
            Assert.AreEqual(1, state.GetTapCount(_primary, double.NegativeInfinity, double.PositiveInfinity), "已有按住基线不算新点击。");
            Keys(); signals.Clear(); Keys(Key.A);
            Assert.AreEqual(1, signals.Count(s => s.Phase == InputPhase.Started));
            source.Dispose();
            Assert.IsTrue(original.enabled);
            original.Disable();
        }

        private ActionConfigAsset CreateAction(string name)
        {
            var timeline = Own(ScriptableObject.CreateInstance<ActionTimeline>());
            timeline.isLoop = true;
            var track = new RouteWindowTrack { isEnabled = true };
            track.clips.Add(new RouteWindowClip { StartTime = 0f, Duration = 10f, isEnabled = true,
                routewindow = new ExecuteRouteWindow { Tag = "IN08" } });
            timeline.Groups.Add(new Group("IN08") { isEnabled = true, tracks = new List<TrackBase> { track } });
            timeline.RecalculateDuration();
            var action = Own(ScriptableObject.CreateInstance<ActionConfigAsset>());
            action.name = name; action.Name = name; action.actionTimelineSO = timeline;
            return action;
        }

        public void RuntimeFilterAndDisable_PreserveOtherRequestsStateAndBorrowedController()
        {
            CreateBindings();
            var root = CreateAction("Root"); var target = CreateAction("Target");
            root.Routes.Add(new ActionRoute { TriggerStrategy = new IntentCommandTrigger { RequiredInput = _primary, RequiredWindow = new ExecuteRouteWindow { Tag = "IN08" } },
                Targets = new List<RouteExecutionTarget> { new ActionRouteTarget { Action = target } } });
            root.Routes.Add(new ActionRoute { TriggerStrategy = new DirectAssetTrigger(),
                Targets = new List<RouteExecutionTarget> { new ActionRouteTarget { Action = target } } });
            var owner = Own(new GameObject("IN08Controller") { hideFlags = HideFlags.HideAndDontSave });
            var controller = Connect(new ActionController(new ATEditorPlaybackAdapter(owner.AddComponent<ActionDirector>())));
            Assert.AreEqual(ActionSessionState.Playing, controller.ForcePlay(root).State);
            controller.Tick(0f); // 使用真实片段生命周期打开 Execute 窗口。
            var runtime = Connect(new ActionInputRuntime(controller, _bindings));
            runtime.SubmissionFilter = _ => false;
            var submissions = new List<ActionSubmission>();
            runtime.Submitted += (_, result) => submissions.Add(result);
            Keys(Key.A);
            Assert.IsTrue(controller.Inputs.IsPressed(_primary));
            Assert.AreEqual(0, submissions.Count);
            Keys(); runtime.SubmissionFilter = null;
            var results = new List<ActionExecutionResult>(); controller.RequestExecuted += results.Add;
            Keys(Key.A);
            Assert.IsTrue(submissions.Any(s => s.Accepted), string.Join("; ", submissions.Select(s => s.Reason)));
            long inputId = submissions.Single(s => s.Accepted).RequestId;
            var direct = controller.RequestAction(target); Assert.IsTrue(direct.Accepted);
            var unrelated = Own(ScriptableObject.CreateInstance<InputDefinition>());
            controller.Inputs.Record(new InputPhysicalState(unrelated, Vector2.right, true, 1d));
            runtime.SetEnabled(false);
            Assert.IsTrue(controller.IsPlaying); Assert.IsFalse(controller.IsDisposed);
            Assert.IsFalse(controller.Inputs.TryGet(_primary, out _));
            Assert.IsTrue(controller.Inputs.IsPressed(unrelated));
            Assert.IsTrue(results.Any(r => r.Request.RequestId == inputId && r.Status == ActionExecutionStatus.Canceled));
            Assert.IsFalse(results.Any(r => r.Request.RequestId == direct.RequestId));
            controller.Tick(0f);
            Assert.AreSame(target, controller.CurrentSession.Action);
            Assert.IsTrue(results.Any(r => r.Request.RequestId == direct.RequestId && r.Status == ActionExecutionStatus.Started));
            runtime.SetEnabled(true);
            Assert.IsTrue(controller.Inputs.IsPressed(_primary));
            Assert.AreEqual(0, controller.Inputs.GetTapCount(_primary, double.NegativeInfinity, double.PositiveInfinity));
            runtime.Dispose(); Assert.IsFalse(controller.IsDisposed);
        }

        private void PersistProfile()
        {
            _root = "Assets/ActionSystemIN08Scratch_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", _root.Substring("Assets/".Length));
            string sourcePath = _root + "/Input.inputactions";
            File.WriteAllText(sourcePath, _source.ToJson(), new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
            _source = AssetDatabase.LoadAssetAtPath<InputActionAsset>(sourcePath);
            var references = AssetDatabase.LoadAllAssetsAtPath(sourcePath).OfType<InputActionReference>()
                .Where(r => (r.hideFlags & HideFlags.HideInHierarchy) == 0).ToDictionary(r => r.action.id);
            Set(_bindings, "_sourceAsset", p => p.objectReferenceValue = _source);
            using (var serialized = new SerializedObject(_bindings))
            {
                var rows = serialized.FindProperty("_bindings");
                for (int i = 0; i < rows.arraySize; i++)
                    foreach (string field in new[] { "_action", "_holdAction" })
                    {
                        var property = rows.GetArrayElementAtIndex(i).FindPropertyRelative(field);
                        if (property.objectReferenceValue is InputActionReference old)
                            property.objectReferenceValue = references[old.action.id];
                    }
                serialized.FindProperty("_generateAccessClass").boolValue = true;
                serialized.FindProperty("_generatedClassName").stringValue = "IN08Inputs";
                serialized.FindProperty("_generatedNamespace").stringValue = "IN08Generated";
                serialized.FindProperty("_generatedFilePath").stringValue = _root + "/IN08Inputs.cs";
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.CreateAsset(_primary, _root + "/Primary.asset");
            AssetDatabase.CreateAsset(_charge, _root + "/Charge.asset");
            AssetDatabase.CreateAsset(_bindings, _root + "/Bindings.asset");
        }

        [Test]
        public void GeneratedAccess_TwoRenamesAndReorder_KeepIdentityAndStableOutput()
        {
            CreateBindings(); PersistProfile();
            string id = _bindings.Bindings[0].EntryId;
            foreach (string codeName in new[] { "AlphaAttack", "BetaAttack", "GammaAttack" })
            {
                Set(_bindings, "_bindings", p => p.GetArrayElementAtIndex(0).FindPropertyRelative("_codeName").stringValue = codeName);
                Assert.IsTrue(InputAccessCodeGenerator.TryBuild(_bindings, out var code, out var error), error);
                StringAssert.Contains("InputDefinition " + codeName + " =>", code);
                StringAssert.Contains("GetDefinition(\"" + id + "\")", code);
                if (codeName != "AlphaAttack") StringAssert.DoesNotContain("InputDefinition AlphaAttack", code);
            }
            Assert.IsTrue(InputAccessCodeGenerator.TryGenerate(_bindings, out var status), status);
            byte[] before = File.ReadAllBytes(_bindings.GeneratedFilePath);
            var time = File.GetLastWriteTimeUtc(_bindings.GeneratedFilePath);
            Set(_bindings, "_bindings", p => p.MoveArrayElement(0, 1));
            Assert.IsTrue(InputAccessCodeGenerator.TryGenerate(_bindings, out status), status);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(_bindings.GeneratedFilePath));
            Assert.AreEqual(time, File.GetLastWriteTimeUtc(_bindings.GeneratedFilePath));
            Assert.AreEqual(id, _bindings.Bindings[1].EntryId);
        }

        [Test]
        public void GeneratedAccess_NoChangeAndPathMove_PreserveTimestampAndMetaGuid()
        {
            CreateBindings(); PersistProfile();
            Assert.IsTrue(InputAccessCodeGenerator.TryGenerate(_bindings, out var status), status);
            string oldPath = _bindings.GeneratedFilePath; string guid = _bindings.GeneratedScriptGuid;
            var time = File.GetLastWriteTimeUtc(oldPath);
            Assert.IsTrue(InputAccessCodeGenerator.TryGenerate(_bindings, out status), status);
            Assert.AreEqual(time, File.GetLastWriteTimeUtc(oldPath));
            Set(_bindings, "_generatedFilePath", p => p.stringValue = _root + "/Moved/IN08Inputs.cs");
            Assert.IsTrue(InputAccessCodeGenerator.TryGenerate(_bindings, out status), status);
            Assert.IsFalse(File.Exists(oldPath)); Assert.IsFalse(File.Exists(oldPath + ".meta"));
            Assert.AreEqual(guid, AssetDatabase.AssetPathToGUID(_bindings.GeneratedFilePath));
        }

        [Test]
        public void GeneratedAccess_InvalidNameAndCollision_DoNotOverwriteExistingCode()
        {
            CreateBindings(); PersistProfile();
            Assert.IsTrue(InputAccessCodeGenerator.TryGenerate(_bindings, out var status), status);
            string path = _bindings.GeneratedFilePath; byte[] before = File.ReadAllBytes(path);
            Set(_bindings, "_bindings", p => p.GetArrayElementAtIndex(0).FindPropertyRelative("_codeName").stringValue = "class");
            Assert.IsFalse(InputAccessCodeGenerator.TryGenerate(_bindings, out _));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
            Set(_bindings, "_bindings", p => p.GetArrayElementAtIndex(0).FindPropertyRelative("_codeName").stringValue = "Primary");
            string collision = _root + "/Occupied.cs"; const string manual = "// 手写代码，请保留\n";
            File.WriteAllText(collision, manual, new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(collision, ImportAssetOptions.ForceSynchronousImport);
            Set(_bindings, "_generatedFilePath", p => p.stringValue = collision);
            Assert.IsFalse(InputAccessCodeGenerator.TryGenerate(_bindings, out _));
            Assert.AreEqual(manual, File.ReadAllText(collision));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
        }

        [Test]
        public void CapabilityAnalysis_TracksActualOrdinaryAndHoldMappings()
        {
            CreateBindings();
            var ordinary = InputBindingCapabilities.Analyze(_bindings, _bindings.Bindings[0]);
            Assert.IsTrue(ordinary.Supports(InputPhase.Started)); Assert.IsTrue(ordinary.Supports(InputPhase.Held));
            var heldOnly = InputBindingCapabilities.Analyze(_bindings, _bindings.Bindings[1]);
            Assert.IsTrue(heldOnly.Supports(InputPhase.Held)); Assert.IsFalse(heldOnly.Supports(InputPhase.Started));
            Set(_bindings, "_bindings", p => p.GetArrayElementAtIndex(0).FindPropertyRelative("_holdAction").objectReferenceValue = null);
            var noHold = InputBindingCapabilities.Analyze(_bindings, _bindings.Bindings[0]);
            Assert.IsTrue(noHold.Supports(InputPhase.Performed)); Assert.IsFalse(noHold.Supports(InputPhase.Held));
        }
    }

    /// <summary>只切换一次 Play Mode，执行五项原生输入检查，避免 EditMode 的 Editor 输入域误判。</summary>
    public sealed class ActionSystemInputPlayerLoopAcceptanceTests
    {
        [UnityTest]
        public IEnumerator NativeInput_InOnePlayModeSession()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            Assert.IsTrue(Application.isPlaying);
            var cases = new (string Name, Action<ActionSystemInputAcceptanceTests> Run)[]
            {
                ("短按不触发Held", h => h.ShortPress_DoesNotGenerateHeld()),
                ("仅Held的物理状态与一次事件", h => h.HeldOnly_UpdatesPhysicalState_AndEmitsOnlyOneHeld()),
                ("Tap取消仍保持真实按住", h => h.TapCancellation_WhileStillPressed_DoesNotClearPhysicalState()),
                ("来源禁用重启与原资产隔离", h => h.SourceDisableRestart_DoesNotReplayClicksOrDisableOriginalAsset()),
                ("业务门控与待执行请求归属", h => h.RuntimeFilterAndDisable_PreserveOtherRequestsStateAndBorrowedController())
            };
            var failures = new List<string>();
            var results = new List<string>();
            foreach (var check in cases)
            {
                var harness = new ActionSystemInputAcceptanceTests();
                try { harness.SetUp(); check.Run(harness); results.Add("PASS " + check.Name); }
                catch (Exception error) { failures.Add(check.Name + ": " + error); results.Add("FAIL " + check.Name + ": " + error); }
                finally { harness.TearDown(); }
            }
            string evidence = Path.Combine(Path.GetDirectoryName(Application.dataPath), "docs/实施证据/ActionSystemIN08");
            Directory.CreateDirectory(evidence);
            File.WriteAllLines(Path.Combine(evidence, "native-checks.txt"), results, new System.Text.UTF8Encoding(false));
            yield return null;
            yield return new ExitPlayMode();
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }
    }

}
