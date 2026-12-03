// 提炼来源：Assets/GameClient/0_Framework/Attributes/ShowIfAttribute.cs。保留原交互/配置语义，项目依赖通过通用契约替换。
using System;
using UnityEngine;
namespace ActionSystem
{
    /// <summary>
    /// 根据字段值决定是否在 Inspector 中显示的属性。
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class RouteShowIfAttribute : PropertyAttribute
    {
        public string ComparisonField { get; }
        public object ComparisonValue { get; }
        public object[] ComparisonValues { get; }

        public RouteShowIfAttribute(string comparisonField, object comparisonValue)
        {
            ComparisonField = comparisonField;
            ComparisonValue = comparisonValue;
            ComparisonValues = null;
        }

        public RouteShowIfAttribute(string comparisonField, params object[] comparisonValues)
        {
            ComparisonField = comparisonField;
            ComparisonValue = null;
            ComparisonValues = comparisonValues;
        }
    }
}