using Game.Framework;
using Game.GamePlay;
using NUnit.Framework;

namespace GameClient.Tests.Editor
{
    public sealed class ActionTimeDomainTests
    {
        private TimeManager _manager;
        [TearDown] public void Cleanup() { _manager?.Shutdown(); _manager = null; }
        [TestCase(1f)] [TestCase(0.5f)] [TestCase(0.1f)] [TestCase(0f)]
        public void OneRealSecondAppliesGameplayAndRoleAndLeafScalesOnce(float gameplayScale)
        {
            _manager = new TimeManager(); _manager.GameplayTimeScale = gameplayScale; _manager.RoleTimeScale = 0.5f;
            var leaf = new TimeClock("entity", _manager.RoleClock) { LocalScale = 0.5f };
            float advanced = 0f;
            _manager.OnGameplayLogicTick += dt => advanced += leaf.AdvanceFrom(dt, _manager.GameplayClock);
            for (int i = 0; i < 120; i++) _manager.TickFrame(1f / 120f);
            Assert.That(advanced, Is.EqualTo(gameplayScale * 0.25f).Within(0.005f));
            Assert.AreEqual(advanced, leaf.Time);
        }
        [TestCase(30, 0.5f)]
        [TestCase(60, 1f)]
        [TestCase(120, 0.1f)]
        [TestCase(120, 0f)]
        public void EntityClockAndStatusUseTheSameGameplayStep(int fps, float scale)
        {
            _manager = new TimeManager { GameplayTimeScale = scale, RoleTimeScale = 0.5f };
            var go = new UnityEngine.GameObject("EntityStep");
            try
            {
                var entity = go.AddComponent<RoleEntity>();
                if (entity.Clock == null)
                    typeof(CharacterEntity).GetProperty(nameof(CharacterEntity.Clock)).SetValue(entity, new TimeClock(go.name));
                _manager.RegisterRoleClock(entity.Clock);
                entity.Clock.LocalScale = 0.5f;
                var status = new StatusModule();
                status.Init(entity, null);
                status.Attributes.Register(new AttributeInstance(AttributeId.Energy, 0, 0, 120, 1));
                typeof(CharacterEntity).GetProperty(nameof(CharacterEntity.StatusModule)).SetValue(entity, status);
                float expected = 0;
                _manager.OnGameplayLogicTick += dt =>
                {
                    expected += dt * 0.25f;
                    entity.OnLogicTick(dt);
                };
                for (int i = 0; i < fps; ++i) _manager.TickFrame(1f / fps);
                _manager.TickFrame(0.3f);
                Assert.That(entity.Clock.Time, Is.EqualTo(expected).Within(0.00001f));
                Assert.That(status.Attributes.GetCurrent(AttributeId.Energy), Is.EqualTo(expected).Within(0.00001f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void RealTimeOriginIncludesAllAncestorsAndRejectsUnrelatedOrigin()
        {
            var parent = new TimeClock("parent") { LocalScale = 0.1f };
            var leaf = new TimeClock("leaf", parent) { LocalScale = 0.5f };
            Assert.That(leaf.AdvanceFrom(1f, null), Is.EqualTo(0.05f).Within(0.0001f));
            Assert.Throws<System.ArgumentException>(() => leaf.AdvanceFrom(1f, new TimeClock("other")));
            Assert.That(leaf.Time, Is.EqualTo(0.05f).Within(0.0001f));
        }
        [Test]
        public void OverlappingHitStopsKeepStrongestScaleAndRestoreOriginalUnderSlowParent()
        {
            _manager = new TimeManager(); _manager.RoleTimeScale = 0.1f;
            var leaf = new TimeClock("entity", _manager.RoleClock) { LocalScale = 0.5f };
            _manager.RegisterHitStop(leaf, 0.1f, 0f);
            _manager.RegisterHitStop(leaf, 0.3f, 0.2f);
            Assert.AreEqual(0f, leaf.LocalScale);
            _manager.ManualTick(0.11f); Assert.AreEqual(0.2f, leaf.LocalScale);
            _manager.ManualTick(0.21f); Assert.AreEqual(0.5f, leaf.LocalScale);
            Assert.That(leaf.EffectiveScale, Is.EqualTo(0.05f).Within(0.0001f));
        }
        [TestCase(0.025f, 0f)]
        [TestCase(0.05f, 0.25f)]
        [TestCase(0.5f, 0.4f)]
        [TestCase(0.5f, 1f)]
        public void NetworkHitStopPreservesFractionalStepsAndOnlySlowsTheSelectedRole(float duration, float scale)
        {
            _manager = new TimeManager { RoleTimeScale = 0.5f };
            var role = new TimeClock("role", _manager.RoleClock);
            var other = new TimeClock("other", _manager.RoleClock);
            _manager.OnGameplayLogicTick += dt =>
            {
                role.AdvanceFrom(dt, _manager.GameplayClock);
                other.AdvanceFrom(dt, _manager.GameplayClock);
            };
            _manager.RegisterNetworkHitStop(role, duration, scale);
            for (int i = 0; i < 30; i++) _manager.TickFrame(1f / 30f);
            Assert.That(other.Time - role.Time, Is.EqualTo(duration * (1f - scale) * 0.5f).Within(0.0001f));
            Assert.AreEqual(1f, role.LocalScale);
        }

        [Test]
        public void HitStopExpiresDuringGameplayPauseAndClearRestoresBase()
        {
            _manager = new TimeManager(); _manager.GameplayTimeScale = 0f;
            var leaf = new TimeClock("entity", _manager.RoleClock) { LocalScale = 0.7f };
            _manager.RegisterHitStop(leaf, 0.1f); _manager.TickFrame(0.2f);
            Assert.AreEqual(0.7f, leaf.LocalScale); Assert.AreEqual(0f, leaf.EffectiveScale);
            _manager.RegisterHitStop(leaf, 1f); _manager.ClearAllHitStops();
            Assert.AreEqual(0.7f, leaf.LocalScale);
        }
    }
}
