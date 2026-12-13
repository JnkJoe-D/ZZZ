using System;

namespace Game.GamePlay
{
    public class EvadeRuntimeData : EntityRuntimeDataBase
    {
        private Func<long> _worldTimeMs;
        private double _localTime;
        private double _resetTime;
        private int _count;
        private double Now => _worldTimeMs == null ? _localTime : _worldTimeMs() / 1000d;
        public int EvadeCount => Now < _resetTime ? _count : 0;
        public float EvadeTimer => (float)Math.Max(0d, _resetTime - Now);

        // 联机用世界时间，后台角色也能恢复。离线仍由实体逻辑步长驱动。
        internal void BindWorldClock(Func<long> worldTimeMs)
        {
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
        /// 是否处于极限闪避触发的子弹时间反击判定窗口期内（数据驱动单一真理源）
        /// </summary>
        public bool IsInBulletTimeWindow => BulletTimeWindowTimer > 0f;

        /// <summary>
        /// 子弹时间反击窗口剩余倒计时
        /// </summary>
        public float BulletTimeWindowTimer { get; set; }

        public void Update(float deltaTime)
        {
            if (_worldTimeMs == null) _localTime += deltaTime;

            if (BulletTimeWindowTimer > 0f)
            {
                BulletTimeWindowTimer -= deltaTime;
                if (BulletTimeWindowTimer <= 0f)
                {
                    BulletTimeWindowTimer = 0f;
                }
            }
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
            var settings = (config as RoleConfigAsset)?.EvadeConfig;
            if (settings == null || settings.LimitedTimes <= 0 || settings.CoolDown <= 0f) return;
            double now = Now;
            _count = now >= _resetTime ? 1 : _count + 1;
            _resetTime = now + settings.CoolDown;
        }

        public override void Reset()
        {
            base.Reset();
            _localTime = _resetTime = 0;
            _count = 0;
            BulletTimeWindowTimer = 0f;
        }
    }
}
