using UnityEngine;

namespace ActionSystem.Samples
{
    /// <summary>只观察内置 Player 的状态；不创建 Controller、不转发输入、不推进时间轴。</summary>
    [RequireComponent(typeof(ActionSystemPlayer))]
    public sealed class BuiltinInputSampleHUD : MonoBehaviour
    {
        [SerializeField] private InputDefinition _next;
        [SerializeField] private InputDefinition _charge;
        private ActionSystemPlayer _player;
        private void Awake() => _player = GetComponent<ActionSystemPlayer>();

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(20f, 20f, 560f, 240f), GUI.skin.box);
            GUILayout.Label("ActionSystem 内置输入 / 默认 Player");
            GUILayout.Label("首次：Tools/ActionSystem/示例/准备包内输入样例");
            GUILayout.Label("场景放一份 BuiltinInputHost，角色样例可放多份共享采集。");
            GUILayout.Label("空格：普通输入 + 长按；Enter：仅长按。反馈动作完成后回 Ready。");
            var controller = _player.Controller;
            if (!_player.IsInitialized) GUILayout.Label("正在等待总控／资源准备，请检查 Host 配置和 Console。");
            else
            {
                GUILayout.Label($"动作：{controller.CurrentSession?.Action.Name ?? "无"}，时间：{controller.CurrentTime:F2}");
                DrawInput(controller.Inputs, _next);
                DrawInput(controller.Inputs, _charge);
                if (GUILayout.Button(_player.InputEnabled ? "关闭本 Player 输入" : "恢复本 Player 输入"))
                    _player.InputEnabled = !_player.InputEnabled;
            }
            GUILayout.EndArea();
        }

        private static void DrawInput(InputState inputs, InputDefinition definition)
        {
            if (definition == null) return;
            string phase = inputs.TryGetSignal(definition, out var signal) ? signal.Phase.ToString() : "无交互事件";
            GUILayout.Label($"{definition.SemanticName}：IsPressed={inputs.IsPressed(definition)}，最近阶段={phase}");
        }
    }
}
