using UnityEngine;
using UnityEngine.UI;
using Game.UI;

namespace Game.UI
{
    public class StatusPanelView : UIView
    {
        public StatusPanelModel Model { get; set; }
        public Button PauseButton { get; private set; }
        public DecibelReadout Decibel { get; private set; }

        [SerializeField] private Sprite[] _healthGlyphs;
        private RectTransform _healthReadout;
        private Image[] _healthCells;
        private readonly int[] _symbols = new int[21]; // 两个非负整数及分隔符
        private Image _decibel02, _decibel03;
        private int _lastHp = -1, _lastMaxHp = -1;

        // 槽位根节点（用于按角色数量整体显隐 1、2、3 号位 UI）
        public GameObject RoleSlot01 { get; private set; }
        public GameObject RoleSlot02 { get; private set; }
        public GameObject RoleSlot03 { get; private set; }

        // 自动生成的UI组件字段
        public Image Content {get;private set;}
        public Image Role01 {get;private set;}
        public Image HpBg01 {get;private set;}
        public Image HpFill01 {get;private set;}
        public Image SPBg01 {get;private set;}
        public Image SPFill01 {get;private set;}
        public Image SPPointGray01 {get;private set;}
        public Image SPPoint01 {get;private set;}
        public Image Role02 {get;private set;}
        public Image HpBg02 {get;private set;}
        public Image HpFill02 {get;private set;}
        public Image SPBg02 {get;private set;}
        public Image SPFill02 {get;private set;}
        public Image SPPointGray02 {get;private set;}
        public Image SPPoint02 {get;private set;}
        public Image Role03 {get;private set;}
        public Image HpBg03 {get;private set;}
        public Image HpFill03 {get;private set;}
        public Image SPBg03 {get;private set;}
        public Image SPFill03 {get;private set;}
        public Image SPPointGray03 {get;private set;}
        public Image SPPoint03 {get;private set;}

        private void BindUIComponents()
        {
            // 绑定槽位根节点
            Transform slot01 = transform.Find("View/Content/Role01");
            RoleSlot01 = slot01 != null ? slot01.gameObject : null;
            Transform slot02 = transform.Find("View/Content/Role02");
            RoleSlot02 = slot02 != null ? slot02.gameObject : null;
            Transform slot03 = transform.Find("View/Content/Role03");
            RoleSlot03 = slot03 != null ? slot03.gameObject : null;

            // 自动绑定UI组件
            Content = transform.Find("View/Content").GetComponent<Image>();
            PauseButton = Content.transform.Find("Pause").GetComponent<Button>();
            Decibel = Content.transform.Find("DecibelReadout").GetComponent<DecibelReadout>();
            Decibel.OnInit();
            _healthReadout = (RectTransform)slot01.Find("HealthReadout");
            _healthCells = _healthReadout.GetComponentsInChildren<Image>(true);
            _decibel02 = slot02.Find("DecibelFill02").GetComponent<Image>();
            _decibel03 = slot03.Find("DecibelFill03").GetComponent<Image>();
            Role01 = transform.Find("View/Content/Role01/Role01").GetComponent<Image>();
            HpBg01 = transform.Find("View/Content/Role01/HpBg01").GetComponent<Image>();
            HpFill01 = transform.Find("View/Content/Role01/HpFill01").GetComponent<Image>();
            SPBg01 = transform.Find("View/Content/Role01/SPBg01").GetComponent<Image>();
            SPFill01 = transform.Find("View/Content/Role01/SPFill01").GetComponent<Image>();
            SPPointGray01 = transform.Find("View/Content/Role01/SPFill01/SPPointGray01").GetComponent<Image>();
            SPPoint01 = transform.Find("View/Content/Role01/SPFill01/SPPoint01").GetComponent<Image>();
            Role02 = transform.Find("View/Content/Role02/Role02").GetComponent<Image>();
            HpBg02 = transform.Find("View/Content/Role02/HpBg02").GetComponent<Image>();
            HpFill02 = transform.Find("View/Content/Role02/HpFill02").GetComponent<Image>();
            SPBg02 = transform.Find("View/Content/Role02/SPBg02").GetComponent<Image>();
            SPFill02 = transform.Find("View/Content/Role02/SPFill02").GetComponent<Image>();
            SPPointGray02 = transform.Find("View/Content/Role02/SPFill02/SPPointGray02").GetComponent<Image>();
            SPPoint02 = transform.Find("View/Content/Role02/SPFill02/SPPoint02").GetComponent<Image>();
            Role03 = transform.Find("View/Content/Role03/Role03").GetComponent<Image>();
            HpBg03 = transform.Find("View/Content/Role03/HpBg03").GetComponent<Image>();
            HpFill03 = transform.Find("View/Content/Role03/HpFill03").GetComponent<Image>();
            SPBg03 = transform.Find("View/Content/Role03/SPBg03").GetComponent<Image>();
            SPFill03 = transform.Find("View/Content/Role03/SPFill03").GetComponent<Image>();
            SPPointGray03 = transform.Find("View/Content/Role03/SPFill03/SPPointGray03").GetComponent<Image>();
            SPPoint03 = transform.Find("View/Content/Role03/SPFill03/SPPoint03").GetComponent<Image>();
        }

        /// <summary>
        /// 获取指定视图槽位的根节点 GameObject（0 -> 1号位, 1 -> 2号位, 2 -> 3号位）。
        /// </summary>
        public GameObject GetRoleSlot(int slotIndex)
        {
            switch (slotIndex)
            {
                case 0: return RoleSlot01;
                case 1: return RoleSlot02;
                case 2: return RoleSlot03;
                default: return null;
            }
        }

        /// <summary>
        /// 设置指定视图槽位的显隐状态。
        /// </summary>
        public void SetSlotVisible(int slotIndex, bool isVisible)
        {
            GameObject slot = GetRoleSlot(slotIndex);
            if (slot != null && slot.activeSelf != isVisible)
            {
                slot.SetActive(isVisible);
            }
        }

        /// <summary>
        /// 按照当前小队实际角色数量批量更新卡槽显隐。
        /// 例如 visibleCount = 1: 显示 1 号位，隐藏 2、3 号位；
        /// 例如 visibleCount = 2: 显示 1、2 号位，隐藏 3 号位；
        /// 例如 visibleCount = 3: 显示全部卡槽；
        /// 例如 visibleCount = 0: 隐藏全部卡槽。
        /// </summary>
        public void UpdateSlotsVisibility(int visibleCount)
        {
            float width = 0;
            for (int i = 0; i < StatusPanelModel.MaxSlots; i++)
            {
                SetSlotVisible(i, i < visibleCount);
                if (i < visibleCount) width += ((RectTransform)GetRoleSlot(i).transform).sizeDelta.x;
            }
            // 九切保留暂停键斜边、血量数字下沿和右端斜角。
            if (visibleCount == 0) Decibel.ResetBinding();
            Content.gameObject.SetActive(visibleCount > 0);
            if (width > 0) Content.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        }

        public override void OnInit()
        {
            base.OnInit();
            BindUIComponents();
            InitializeMaterials();
        }

        private void InitializeMaterials()
        {
            // 实例化独立的材质，防止修改 _FillAmount 污染整个资源库，也避免多角色同屏时干扰
            CloneMaterial(HpFill01);
            CloneMaterial(HpFill02);
            CloneMaterial(HpFill03);
            
            CloneMaterial(SPFill01);
            CloneMaterial(SPFill02);
            CloneMaterial(SPFill03);
            CloneMaterial(_decibel02);
            CloneMaterial(_decibel03);
        }

        private void CloneMaterial(Image img)
        {
            if (img != null && img.material != null)
                img.material = new Material(img.material);
        }

        public override void OnRemove()
        {
            foreach (var bar in new[] { HpFill01, HpFill02, HpFill03, SPFill01, SPFill02, SPFill03, _decibel02, _decibel03 })
            {
                if (bar == null) continue;
                var instance = bar.material;
                bar.material = null;
                if (instance != null && instance != bar.defaultMaterial) Destroy(instance);
            }
            Decibel.OnRecycle();
            base.OnRemove();
        }

        public void UpdateDecibel(int slotIndex, bool snapshot = true)
        {
            if (Model == null) return;
            if (slotIndex == 0)
            {
                var slot = Model.RoleData[0];
                Decibel.SetValue(slot.CurrentDecibel, slot.MaxDecibel, snapshot);
                return;
            }
            var fill = slotIndex == 1 ? _decibel02 : _decibel03;
            fill.material.SetFloat("_FillAmount", Model.RoleData[slotIndex].DecibelPercent);
        }

        public void UpdateHp(int slotIndex)
        {
            if (Model == null) return;
            var data = Model.RoleData[slotIndex];
            float percent = data.HpPercent;
            if (slotIndex == 0)
                ShowHealth(Mathf.CeilToInt(Mathf.Max(0, data.CurrentHp)), Mathf.CeilToInt(Mathf.Max(0, data.MaxHp)));

            Image hpFill = GetHpFill(slotIndex);
            if (hpFill == null || hpFill.material == null) return;

            // 主血条瞬间到位
            hpFill.material.SetFloat("_FillAmount", percent);
        }

        // 从图集读取 0–9 和斜杠。字位在预制体中复用，宽度不足时字形和间距一起等比缩小。
        private void ShowHealth(int hp, int max)
        {
            if (_lastHp == hp && _lastMaxHp == max) return;
            _lastHp = hp;
            _lastMaxHp = max;
            int start = _symbols.Length;
            WriteNumber(max, ref start);
            _symbols[--start] = 10;
            WriteNumber(hp, ref start);
            float advance = 0;
            for (int i = start; i < _symbols.Length; i++) advance += Advance(_symbols[i]);
            float width = _healthReadout.rect.width;
            float scale = Mathf.Min(1f, (width - 5f) / advance);
            float x = (width - advance * scale) * 0.5f;
            for (int i = 0; i < _healthCells.Length; i++)
            {
                var cell = _healthCells[i];
                bool visible = i + start < _symbols.Length && max > 0;
                cell.enabled = visible;
                if (!visible) continue;
                int symbol = _symbols[start + i];
                float step = Advance(symbol) * scale;
                cell.sprite = _healthGlyphs[symbol];
                cell.rectTransform.anchoredPosition = new Vector2(x + step * 0.5f, 0);
                cell.rectTransform.localScale = new Vector3(scale, scale, 1f);
                x += step;
            }
        }

        private static float Advance(int symbol) => symbol == 1 ? 8.5f : symbol == 10 ? 10f : 12.6f;

        private void WriteNumber(int value, ref int start)
        {
            do
            {
                _symbols[--start] = value % 10;
                value /= 10;
            } while (value > 0);
        }

        public void UpdateEnergy(int slotIndex)
        {
            if (Model == null) return;
            float percent = Model.RoleData[slotIndex].EnergyPercent;
            float thresholdPercent = Model.RoleData[slotIndex].EnergyThresholdPercent;

            Image spFill = GetSPFill(slotIndex);
            Image spPoint = GetSPPoint(slotIndex);
            Image spPointGray = GetSPPointGray(slotIndex);

            if (spFill == null || spFill.material == null) return;

            spFill.material.SetFloat("_FillAmount", percent);
            
            // 根据能量是否满足消耗，控制 Shader 的闪烁和变灰状态
            if (thresholdPercent > 0)
            {
                spFill.material.SetFloat("_FlashActive", percent >= thresholdPercent ? 1f : 0f);
            }
            else
            {
                spFill.material.SetFloat("_FlashActive", percent >= 1f ? 1f : 0f);
            }

            // 更新能量条锚点 (SPPoint/SPPointGray) 的位置与显示状态
            if (thresholdPercent > 0)
            {
                float width = spFill.rectTransform.rect.width;
                float targetX = width * thresholdPercent;

                if (spPoint != null)
                {
                    Vector2 pos = spPoint.rectTransform.anchoredPosition;
                    pos.x = targetX;
                    spPoint.rectTransform.anchoredPosition = pos;
                    spPoint.gameObject.SetActive(percent >= thresholdPercent);
                }

                if (spPointGray != null)
                {
                    Vector2 pos = spPointGray.rectTransform.anchoredPosition;
                    pos.x = targetX;
                    spPointGray.rectTransform.anchoredPosition = pos;
                    spPointGray.gameObject.SetActive(percent < thresholdPercent);
                }
            }
            else
            {
                // 如果没有配置消耗量，则隐藏阈值标记
                if (spPoint != null) spPoint.gameObject.SetActive(false);
                if (spPointGray != null) spPointGray.gameObject.SetActive(false);
            }
        }

        private Image GetHpFill(int slotIndex)
        {
            switch (slotIndex)
            {
                case 0: return HpFill01;
                case 1: return HpFill02;
                case 2: return HpFill03;
                default: return null;
            }
        }

        private Image GetSPFill(int slotIndex)
        {
            switch (slotIndex)
            {
                case 0: return SPFill01;
                case 1: return SPFill02;
                case 2: return SPFill03;
                default: return null;
            }
        }

        private Image GetSPPoint(int slotIndex)
        {
            switch (slotIndex)
            {
                case 0: return SPPoint01;
                case 1: return SPPoint02;
                case 2: return SPPoint03;
                default: return null;
            }
        }

        private Image GetSPPointGray(int slotIndex)
        {
            switch (slotIndex)
            {
                case 0: return SPPointGray01;
                case 1: return SPPointGray02;
                case 2: return SPPointGray03;
                default: return null;
            }
        }

        public Transform GetRoleAnchor(int slotIndex)
        {
            // 主副位的机制条共用一份预制体，位置与缩放由头像下的 UGUI 挂点控制。
            var portrait = GetRoleImage(slotIndex);
            return portrait != null ? portrait.transform.Find("MechanicAnchor") : null;
        }

        public void UpdateRoleIcon(int viewSlotIndex)
        {
            if (Model == null) return;
            Sprite icon = Model.RoleData[viewSlotIndex].RoleIcon;

            Image roleImg = GetRoleImage(viewSlotIndex);
            if (roleImg != null && icon != null)
            {
                roleImg.sprite = icon;
            }
        }

        private Image GetRoleImage(int viewSlotIndex)
        {
            switch (viewSlotIndex)
            {
                case 0: return Role01;
                case 1: return Role02;
                case 2: return Role03;
                default: return null;
            }
        }
    }
}
