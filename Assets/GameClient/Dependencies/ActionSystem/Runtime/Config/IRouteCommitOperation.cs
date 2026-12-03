namespace ActionSystem
{
    /// <summary>
    /// 从旧 ISkillCostHandler 检查/扣除及条件 OnCommit 中分离的提交职责。
    /// CanCommit 必须只读，可多次调用；Commit 仅胜出后调用，需要播放时先准备成功。
    /// </summary>
    public interface IRouteCommitOperation
    {
        // targetAction 为实际路由目标；纯事件/扩展路由可以为 null，不等同于 RequestedAction。
        bool CanCommit(in RouteEvaluationContext context, ActionConfigAsset targetAction);
        void Commit(RouteExecutionContext context);
    }
}
