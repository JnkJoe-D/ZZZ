using System.Collections.Generic;
using UnityEngine;

namespace Game.UI
{
    internal sealed class BattleHudMask
    {
        // 连携选人独立管理 Canvas.enabled。演出只遮住表现，保留面板更新和跳字计时。
        private readonly Dictionary<GameObject, (CanvasGroup Group, float Alpha, bool Hits, bool Input)> _masked = new();

        internal void Refresh(bool active, GameObject overlay = null)
        {
            if (active)
            {
                Mask(overlay);
                // 面板可能在演出开始后才完成异步加载。
                MaskPanel(UIManager.Instance.Get<StatusPanelModule>());
                MaskPanel(UIManager.Instance.Get<SkillBtnModule>());
                return;
            }

            if (_masked.Count == 0) return;
            foreach (var state in _masked.Values)
            {
                if (!state.Group) continue;
                state.Group.alpha = state.Alpha;
                state.Group.blocksRaycasts = state.Hits;
                state.Group.interactable = state.Input;
            }
            _masked.Clear();
        }

        internal void MaskPanel(UIModuleBase panel)
        {
            if (panel?.View) Mask(panel.View.gameObject);
        }

        private void Mask(GameObject root)
        {
            if (!root || _masked.ContainsKey(root)) return;
            if (!root.TryGetComponent<CanvasGroup>(out var group)) group = root.AddComponent<CanvasGroup>();
            _masked.Add(root, (group, group.alpha, group.blocksRaycasts, group.interactable));
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;
        }
    }
}
