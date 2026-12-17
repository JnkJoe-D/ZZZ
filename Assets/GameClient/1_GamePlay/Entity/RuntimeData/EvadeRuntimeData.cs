using System;

namespace Game.GamePlay
{
    public class EvadeRuntimeData : EntityRuntimeDataBase
    {
        private Func<long> _worldTimeMs;
        private double _localTime;
        private double _resetTime;
        private int _count;
        private double _perfectAt = double.NegativeInfinity;

        internal void ConfirmPerfectEvade(double? worldSeconds = null) => _perfectAt = worldSeconds ?? Now;

        // 成功通知可早于下一包快照，已确认时将短暂的负差值视为窗口起点。
        internal int CounterAgeMs => double.IsNegativeInfinity(_perfectAt) ? -1 :
            (int)Math.Min(int.MaxValue, Math.Max(0, Math.Floor((Now - _perfectAt) * 1000d + .000001)));

        private double _attackTimestamp = double.NaN;
        private int _attackAgeMs;

        internal int SampleCounterAge(double timestamp)
        {
            _attackTimestamp = timestamp;
            return _attackAgeMs = CounterAgeMs;
        }

        public bool CanCounter(float seconds, double timestamp)
        {
            int age = _worldTimeMs != null && timestamp == _attackTimestamp ? _attackAgeMs : CounterAgeMs;
            return age >= 0 && age < seconds * 1000d;
        }
        private double Now => _worldTimeMs == null ? _localTime : _worldTimeMs() / 1000d;
        public int EvadeCount => Now < _resetTime ? _count : 0;
        public float EvadeTimer => (float)Math.Max(0d, _resetTime - Now);

        // 联机用世界时间，后台角色也能恢复。离线仍由实体逻辑步长驱动。
        internal void BindWorldClock(Func<long> worldTimeMs)
        {
            _attackTimestamp = double.NaN;
            _perfectAt = double.NegativeInfinity;
            _worldTimeMs = worldTimeMs;
            _localTime = _resetTime = 0;
            _count = 0;
        }

        internal void ApplyAuthority(int count, long resetWorldMs)
        {
            _count = count;
            _resetTime = resetWorldMs / 1000d;
        }

        /// <summary>
        /// 是否处于回避支援的极限视界内
        /// </summary>
        public bool IsInBulletTimeWindow { get; internal set; }

        public void Update(float deltaTime)
        {
            if (_worldTimeMs == null) _localTime += deltaTime;
        }

        public void Tick(float deltaTime) => Update(deltaTime);

        public bool CanEvade(CharacterConfigAsset config)
        {
            var settings = (config as RoleConfigAsset)?.EvadeConfig;
            return settings == null || settings.LimitedTimes <= 0 || settings.CoolDown <= 0f ||
                EvadeCount < settings.LimitedTimes;
        }

        public void RecordEvade(CharacterConfigAsset config)
        {
            _attackTimestamp = double.NaN;
            _perfectAt = double.NegativeInfinity;
            var settings = (config as RoleConfigAsset)?.EvadeConfig;
            if (settings == null || settings.LimitedTimes <= 0 || settings.CoolDown <= 0f) return;
            double now = Now;
            _count = now >= _resetTime ? 1 : _count + 1;
            _resetTime = now + settings.CoolDown;
        }

        public override void Reset()
        {
            base.Reset();
            _attackTimestamp = double.NaN;
            _perfectAt = double.NegativeInfinity;
            _localTime = _resetTime = 0;
            _count = 0;
            IsInBulletTimeWindow = false;
        }
    }
}
