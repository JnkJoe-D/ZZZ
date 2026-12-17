using Game.Framework;
using Game.GamePlay;
using Game.UI;
using UnityEngine;

namespace Game.UI
{
    [UIPanel(ViewAddress = "StatusPanel", Layer = UILayer.Window)]
    public class StatusPanelModule : UIModule<StatusPanelView, StatusPanelModel>
    {
        // 存放对应槽位生成的 Mechanic UI View
        private System.Collections.Generic.Dictionary<int, BaseMechanicView> _mechanicViews = new();

        // 暂停菜单由宿主决定如何响应。联机界面不能直接冻结本地时钟。
        public event System.Action PauseRequested;
        private void RequestPause() => PauseRequested?.Invoke();

        protected override void OnCreate()
        {
            base.OnCreate();

            // 将 Model 注入到 View 中，实现完全的 MVC 数据驱动
            View.Model = Model;
            View.PauseButton.onClick.AddListener(RequestPause);

            // 订阅底层属性数值变化事件 (HP/MP)
            EventCenter.Subscribe<PlayerStatChangedEvent>(OnPlayerStatChanged);
            EventCenter.Subscribe<DecibelFeedbackEvent>(OnDecibelFeedback);
            // 订阅核心机制变化事件
            EventCenter.Subscribe<MechanicStatChangedEvent>(OnMechanicStatChanged);
            // 订阅主控角色切换事件
            EventCenter.Subscribe<ActiveRoleChangedEvent>(OnActiveCharacterChanged);
            // 订阅小队创建与销毁事件
            EventCenter.Subscribe<PartyCreatedEvent>(OnPartyCreated);
            EventCenter.Subscribe<PartyDestroyedEvent>(OnPartyDestroyed);

            // 界面刚创建时主动拉取一次当前状态并初始化机制UI
            RefreshAllStatus();
        }

        protected override void OnRemove()
        {
            View.PauseButton.onClick.RemoveListener(RequestPause);
            PauseRequested = null;
            base.OnRemove();
            EventCenter.Unsubscribe<PlayerStatChangedEvent>(OnPlayerStatChanged);
            EventCenter.Unsubscribe<DecibelFeedbackEvent>(OnDecibelFeedback);
            EventCenter.Unsubscribe<MechanicStatChangedEvent>(OnMechanicStatChanged);
            EventCenter.Unsubscribe<ActiveRoleChangedEvent>(OnActiveCharacterChanged);
            EventCenter.Unsubscribe<PartyCreatedEvent>(OnPartyCreated);
            EventCenter.Unsubscribe<PartyDestroyedEvent>(OnPartyDestroyed);
            
            ClearMechanics();
        }

        private void ClearMechanics()
        {
            foreach (var view in _mechanicViews.Values)
            {
                if (view != null) GameObject.Destroy(view.gameObject);
            }
            _mechanicViews.Clear();
        }

        private void OnPartyCreated(PartyCreatedEvent evt)
        {
            RefreshAllStatus();
        }

        private void OnPartyDestroyed(PartyDestroyedEvent evt)
        {
            ClearMechanics();
            Model.VisibleMemberCount = 0;
            View.UpdateSlotsVisibility(0);
        }

        private void OnActiveCharacterChanged(ActiveRoleChangedEvent evt)
        {
            // 角色切换时，全局刷新一次映射
            RefreshAllStatus();
        }

        private int GetViewSlotIndex(int memberSlotIndex)
        {
            if (TeamManager.Instance == null) return 0;
            int activeSlot = TeamManager.Instance.ActiveSlotIndex;
            if (activeSlot < 0) activeSlot = 0;
            int count = TeamManager.Instance.PartyMembers != null ? TeamManager.Instance.PartyMembers.Count : 0;
            if (count <= 0) return 0;
            
            // 0 -> Active, 1 -> Next, 2 -> Next.Next
            return (memberSlotIndex - activeSlot + count) % count;
        }



        private void RefreshAllStatus()
        {
            var partyMembers = TeamManager.Instance?.PartyMembers;
            int memberCount = partyMembers != null ? partyMembers.Count : 0;

            Model.VisibleMemberCount = memberCount;
            // 按实际获取到的角色数量决定是否显示对应槽位（如队伍只有1个角色则只显示1号位，隐藏2、3号位）
            View.UpdateSlotsVisibility(memberCount);

            if (partyMembers == null || memberCount == 0) return;
            // 若新前台尚未建立属性实例，先收起上一人的读数。
            View.Decibel.ResetBinding();

            // 获取数据，直接分发给 View 进行表现刷新
            foreach (var member in partyMembers)
            {
                if (member == null) continue;
                int viewSlotIndex = GetViewSlotIndex(member.SlotIndex);
                if (viewSlotIndex < 0 || viewSlotIndex >= StatusPanelModel.MaxSlots) continue;

                if (member.Config is RoleConfigAsset roleConfig && roleConfig.UIConfig?.RoleIconGeneral != null)
                {
                    Model.RoleData[viewSlotIndex].RoleIcon = roleConfig.UIConfig.RoleIconGeneral;
                    View.UpdateRoleIcon(viewSlotIndex);
                }

                if (member.Entity?.StatusModule != null)
                {
                    var stats = member.Entity.StatusModule.Attributes;
                    var slot = Model.RoleData[viewSlotIndex];
                    slot.CurrentHp = stats.GetCurrent(AttributeId.HP);
                    slot.MaxHp = stats.GetFinal(AttributeId.MaxHp);
                    ReadDecibel(slot, stats);
                    
                    float currentEnergy = member.Entity.StatusModule.Attributes.GetCurrent(AttributeId.Energy);
                    float maxEnergy = member.Entity.StatusModule.Attributes.GetFinal(AttributeId.MaxEnergy);
                    float energyPercent = maxEnergy > 0 ? currentEnergy / maxEnergy : 0f;
                    
                    // 获取强化特殊技的消耗阈值
                    float thresholdPercent = 0f;
                    if (member.Config is RoleConfigAsset rc && rc.UIConfig != null && rc.UIConfig.EXSpecialAttackID > 0)
                    {
                        float cost = member.Entity.StatusModule.GetEXSpecialAttackCost(rc.UIConfig.EXSpecialAttackID);
                        thresholdPercent = maxEnergy > 0 ? cost / maxEnergy : 0f;
                    }

                    Model.RoleData[viewSlotIndex].EnergyPercent = energyPercent;
                    Model.RoleData[viewSlotIndex].EnergyThresholdPercent = thresholdPercent;

                    View.UpdateHp(viewSlotIndex);
                    View.UpdateDecibel(viewSlotIndex, snapshot: true);
                    View.UpdateEnergy(viewSlotIndex);
                }

                // 动态生成或重新挂载角色专属机制UI
                if (member.Config is RoleConfigAsset roleCfg && roleCfg.UIConfig?.MechanicUIPrefab != null)
                {
                    // 获取用于挂载的父节点
                    Transform anchor = View.GetRoleAnchor(viewSlotIndex);
                    if (anchor != null)
                    {
                        if (!_mechanicViews.TryGetValue(member.SlotIndex, out var mechanicView))
                        {
                            GameObject mechanicInst = GameObject.Instantiate(roleCfg.UIConfig.MechanicUIPrefab, anchor);
                            mechanicView = mechanicInst.GetComponent<BaseMechanicView>();
                            if (mechanicView != null)
                            {
                                mechanicView.OnInit();
                                _mechanicViews[member.SlotIndex] = mechanicView;
                            }
                        }
                        else
                        {
                            // 角色切换导致该角色的UI槽位发生变化，重新挂载到新的视图槽位下
                            mechanicView.transform.SetParent(anchor, false);
                        }

                        var attributes = member.Entity?.StatusModule?.Attributes;
                        if (mechanicView != null)
                        {
                            MechanicData? snapshot = attributes != null && attributes.TryGetMechanic(out var data)
                                ? data : null;
                            mechanicView.BindSlot(viewSlotIndex, snapshot);
                        }
                    }
                }
            }
        }

        private void OnMechanicStatChanged(MechanicStatChangedEvent evt)
        {
            var partyMembers = TeamManager.Instance?.PartyMembers;
            if (partyMembers == null) return;

            PartyMember targetMember = null;
            foreach (var member in partyMembers)
            {
                if (member?.Entity != null && member.Entity.GetInstanceID() == evt.PlayerId)
                {
                    targetMember = member;
                    break;
                }
            }

            if (targetMember != null && _mechanicViews.TryGetValue(targetMember.SlotIndex, out var mechanicView))
            {
                if (mechanicView != null)
                {
                    mechanicView.UpdateView(evt.Data);
                }
            }
        }

        // 喧响上限存在成员自身的属性实例上，没有独立 Max 属性，事件中的 MaxValue 可能是 0。
        private static void ReadDecibel(RoleStatusData slot, AttributeSet stats)
        {
            var value = stats?.Get(AttributeId.Decibel);
            slot.MaxDecibel = value?.MaxValue ?? 0f;
            slot.CurrentDecibel = value?.CurrentValue ?? 0f;
        }

        private void OnDecibelFeedback(DecibelFeedbackEvent evt)
        {
            var active = TeamManager.Instance?.LocalCharacter;
            if (active != null && active.GetInstanceID() == evt.PlayerId)
                View.Decibel.ShowFeedback(evt.Kind, evt.Count);
        }

        private void OnPlayerStatChanged(PlayerStatChangedEvent evt)
        {
            var partyMembers = TeamManager.Instance?.PartyMembers;
            if (partyMembers == null) return;

            PartyMember targetMember = null;
            foreach (var member in partyMembers)
            {
                if (member?.Entity != null && member.Entity.GetInstanceID() == evt.PlayerId)
                {
                    targetMember = member;
                    break;
                }
            }

            if (targetMember == null) return;
            int viewSlotIndex = GetViewSlotIndex(targetMember.SlotIndex);
            if (viewSlotIndex < 0 || viewSlotIndex >= StatusPanelModel.MaxSlots) return;

            // StatType.HP 对应 AttributeId.HP
            if (evt.StatType == StatType.HP)
            {
                Model.RoleData[viewSlotIndex].CurrentHp = evt.NewValue;
                Model.RoleData[viewSlotIndex].MaxHp = evt.MaxValue;
                View.UpdateHp(viewSlotIndex);
            }
            else if (evt.StatType == StatType.Stamina)
            {
                ReadDecibel(Model.RoleData[viewSlotIndex], targetMember.Entity.StatusModule?.Attributes);
                View.UpdateDecibel(viewSlotIndex, evt.IsCorrection);
            }
            // StatType.MP 对应 AttributeId.Energy (框架底层的默认映射)
            else if (evt.StatType == StatType.MP)
            {
                float percent = evt.MaxValue > 0 ? evt.NewValue / evt.MaxValue : 0;
                
                float thresholdPercent = 0f;
                if (targetMember.Config is RoleConfigAsset rCfg && rCfg.UIConfig != null && rCfg.UIConfig.EXSpecialAttackID > 0 && targetMember.Entity?.StatusModule != null)
                {
                    float cost = targetMember.Entity.StatusModule.GetEXSpecialAttackCost(rCfg.UIConfig.EXSpecialAttackID);
                    thresholdPercent = evt.MaxValue > 0 ? cost / evt.MaxValue : 0f;
                }
                
                Model.RoleData[viewSlotIndex].EnergyPercent = percent;
                Model.RoleData[viewSlotIndex].EnergyThresholdPercent = thresholdPercent;
                View.UpdateEnergy(viewSlotIndex);
            }
        }
    }
}
