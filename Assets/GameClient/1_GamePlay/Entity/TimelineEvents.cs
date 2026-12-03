using System.Collections.Generic;
using Game.Framework;
using ATEditor;

namespace Game.GamePlay
{
    public struct ATGlobalEvent : IGameEvent
    {
        public string EventName;
        public IReadOnlyList<ATEventParam> Parameters;
    }
}
