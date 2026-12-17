using System;
using Game.GamePlay.Online;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Game.UI
{
    /// <summary>联机场景的状态栏与角色档案入口。</summary>
    internal sealed class OnlineWorldHud : IDisposable
    {
        internal const string FontAddress = "NotoSansSC-Regular SDF";

        private readonly GameObject _root;
        private readonly Image _statusPanel;
        private readonly TMP_Text _status;
        private readonly TMP_Text _rosterLabel;
        private readonly OnlineEnemyGauge _enemy;
        private DamageNumberGraphic _damage;
        private readonly bool _hasParty;
        private (bool InWorld, bool Connecting, int OnlineCount, string Failure, float Hp, float MaxHp, float Damage) _lastStatus;

        public OnlineWorldHud(Transform parent, TMP_FontAsset font, Action toggleRoster, bool hasParty = false)
        {
            _root = new GameObject("Online World HUD", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            _root.SetActive(false);
            _root.transform.SetParent(parent, false);
            var canvas = _root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = (int)UILayer.Main;
            _hasParty = hasParty;
            // 世界浮标与屏幕 HUD 同级，避免继承 Overlay Canvas 的深度测试。
            if (hasParty) _enemy = OnlineEnemyGauge.Create(parent, font);

            _statusPanel = CreateBlock(_root.transform, "World Status", new Vector2(12, -12), new Vector2(420, 36));
            _statusPanel.raycastTarget = false;
            _statusPanel.gameObject.SetActive(false);
            _status = CreateLabel(_statusPanel.transform, font);

            var rosterPanel = CreateBlock(_root.transform, "Roster Button", new Vector2(12, -54), new Vector2(144, 30));
            if (hasParty)
            {
                // 左上留给既有队伍状态面板，右下留给技能栏。
                var statusRect = _statusPanel.rectTransform;
                statusRect.anchorMin = statusRect.anchorMax = statusRect.pivot = Vector2.zero;
                statusRect.anchoredPosition = new Vector2(12, 12);
                var rosterRect = rosterPanel.rectTransform;
                rosterRect.anchorMin = rosterRect.anchorMax = rosterRect.pivot = Vector2.one;
                rosterRect.anchoredPosition = new Vector2(-12, -12);
            }
            var rosterButton = rosterPanel.gameObject.AddComponent<Button>();
            rosterButton.targetGraphic = rosterPanel;
            rosterButton.navigation = new Navigation { mode = Navigation.Mode.None };
            rosterButton.onClick.AddListener(() => toggleRoster());
            _rosterLabel = CreateLabel(rosterPanel.transform, font);
            SetRosterVisible(false);
        }

        public void ShowEnemy(Camera camera, Vector3 feet, float halfHeight, float hp, float daze, bool stunned, bool locked,
            float ice, float electric, int active, cfg.ZZZ.ElementType lastElement) =>
            _enemy?.Present(camera, feet, halfHeight, hp, daze, stunned, locked, ice, electric, active, lastElement);

        public void HideEnemy() => _enemy?.Hide();

        private readonly BattleHudMask _cinematicMask = new();

        internal void SetCinematic(bool active) => _cinematicMask.Refresh(active, _root);

        public void SetVisible(bool visible)
        {
            if (!visible)
            {
                HideEnemy();
                _lastStatus = default;
                _statusPanel.gameObject.SetActive(false);
            }
            _root.SetActive(visible);
        }

        internal DamageNumberGraphic AttachDamageNumbers(Texture2D texture, TextAsset metrics)
        {
            _damage = DamageNumberGraphic.Create(_root.transform, texture, metrics);
            if (_damage && _enemy) _enemy.AttachBuildup(_damage.Atlas);
            return _damage;
        }

        public void SetRosterVisible(bool visible)
        {
            _rosterLabel.text = visible ? "关闭档案 (Tab)" : "角色档案 (Tab)";
            if (_damage) _damage.gameObject.SetActive(!visible);
        }

        public void Refresh(OnlineWorldSession world)
        {
            var target = world.CombatTarget;
            var status = (InWorld: world.IsInWorld, world.Connecting, OnlineCount: world.OnlinePlayerCount, world.Failure,
                Hp: target?.Hp ?? 0f, MaxHp: target?.MaxHp ?? 0f, Damage: target?.LastHit?.Damage ?? 0f);
            if (_lastStatus.Equals(status)) return;
            _lastStatus = status;

            var showFailure = !status.InWorld && !status.Connecting && status.Failure != null;
            _statusPanel.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, showFailure ? 520 : _hasParty ? 332 : status.MaxHp > 0 ? 620 : 420);
            _statusPanel.gameObject.SetActive(status.InWorld || status.Connecting || showFailure);
            if (status.InWorld && _hasParty)
            {
                if (status.Damage > 0)
                    _status.SetText("在线 {0}  |  敌人 {1}/{2}  |  命中 -{3}",
                        status.OnlineCount, status.Hp, status.MaxHp, status.Damage);
                else
                    _status.SetText("在线 {0}  |  WASD 移动  |  左键攻击", status.OnlineCount);
            }
            else if (status.InWorld && status.MaxHp > 0)
            {
                if (status.Damage > 0)
                    _status.SetText("在线 {0}  |  WASD 移动  |  左键攻击  |  靶标 {1}/{2}  |  命中 -{3}",
                        status.OnlineCount, status.Hp, status.MaxHp, status.Damage);
                else
                    _status.SetText("在线 {0}  |  WASD 移动  |  左键攻击  |  靶标 {1}/{2}",
                        status.OnlineCount, status.Hp, status.MaxHp);
            }
            else if (status.InWorld)
                _status.SetText("在线 {0}  |  WASD 移动", status.OnlineCount);
            else if (status.Connecting)
                _status.text = "正在进入世界…";
            else if (showFailure)
                _status.text = $"{status.Failure}  F5 重试";
        }

        public void Dispose()
        {
            if (_enemy != null)
            {
                _enemy.Hide();
                Object.Destroy(_enemy.gameObject);
            }
            SetCinematic(false);
            if (_root == null) return;
            _root.SetActive(false);
            Object.Destroy(_root);
        }

        private static Image CreateBlock(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var child = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)child.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var image = child.GetComponent<Image>();
            image.color = new Color(0.14f, 0.19f, 0.25f, 0.95f);
            return image;
        }

        private static TMP_Text CreateLabel(Transform parent, TMP_FontAsset font)
        {
            var child = new GameObject("Label", typeof(RectTransform));
            var rect = (RectTransform)child.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(8, 0);
            rect.offsetMax = new Vector2(-8, 0);
            var label = child.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = 16;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.richText = false;
            label.raycastTarget = false;
            return label;
        }
    }
}
