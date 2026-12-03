using System;
using Game.Framework;
using Game.GamePlay.ActionSystemIntegration.Samples.EllenPilot.Combat;

// 脱机行为检查：引用由当前 Unity 响应文件编译出的真实程序集，不替换时钟实现。
public static class PilotTimeChecks
{
    private static int passed, failed;
    private static void Near(float actual, float expected)
    {
        if (Math.Abs(actual - expected) > 0.0001f)
            throw new Exception("expected=" + expected + ", actual=" + actual);
    }
    private static void Check(bool value, string message)
    { if (!value) throw new Exception(message); }
    private static void Run(string name, Action body)
    {
        try { body(); passed++; Console.WriteLine("PASS " + name); }
        catch (Exception error) { failed++; Console.WriteLine("FAIL " + name + " : " + error); }
    }
    public static int Main()
    {
        Run("enemy_slowdown_player_full_speed", () =>
        {
            var player = new TimeClock("player");
            var bullet = new EllenPilotBulletTime();
            var enemy = new TimeClock("enemy", bullet.MonsterClock);
            bullet.TriggerBulletTime(0.1f, 5f);
            for (int i = 0; i < 60; i++)
            { player.Advance(1f/60); bullet.MonsterClock.Advance(1f/60); }
            Near(player.Time, 1f); Near(enemy.Time, 0.1f);
            Near(enemy.EffectiveScale, 0.1f);
        });
        Run("smooth_recover_last_35_percent_and_expire", () =>
        {
            var bullet = new EllenPilotBulletTime();
            bullet.TriggerBulletTime(0.1f, 5f);
            bullet.TickBulletTime(3.25f); Near(bullet.CurrentBulletTimeScale, 0.1f);
            bullet.TickBulletTime(0.875f); Near(bullet.CurrentBulletTimeScale, 0.55f);
            bullet.TickBulletTime(0.875f); Near(bullet.CurrentBulletTimeScale, 1f);
            Check(!bullet.IsBulletTimeActive, "session did not expire");
        });
        Run("hitstop_restores_leaf_without_overwriting_parent_slowdown", () =>
        {
            var bullet = new EllenPilotBulletTime();
            var enemy = new TimeClock("enemy", bullet.MonsterClock) { LocalScale = 0.75f };
            bullet.TriggerBulletTime(0.1f, 5f);
            var stops = new EllenPilotHitStops();
            stops.RegisterHitStop(enemy, 0.2f, 0f);
            bullet.TickBulletTime(4.125f);
            Near(enemy.EffectiveScale, 0f);
            stops.TickHitStops(0.2f);
            Near(enemy.LocalScale, 0.75f); Near(enemy.EffectiveScale, 0.4125f);
        });
        Run("overlapping_hitstops_min_scale_then_restore_original", () =>
        {
            var clock = new TimeClock("actor") { LocalScale = 0.8f };
            var stops = new EllenPilotHitStops();
            stops.RegisterHitStop(clock, 0.3f, 0.2f);
            stops.RegisterHitStop(clock, 0.1f, 0f);
            Near(clock.EffectiveScale, 0f);
            stops.TickHitStops(0.11f); Near(clock.EffectiveScale, 0.2f);
            stops.TickHitStops(0.2f); Near(clock.EffectiveScale, 0.8f);
        });
        Run("real_time_expiry_while_logic_clock_frozen", () =>
        {
            var clock = new TimeClock("actor"); var stops = new EllenPilotHitStops();
            stops.RegisterHitStop(clock, 0.05f, 0f);
            clock.Advance(1f); Near(clock.Time, 0f);
            stops.TickHitStops(0.05f);
            clock.Advance(1f); Near(clock.Time, 1f);
        });
        Run("clear_sessions_restores_owned_scales", () =>
        {
            var bullet = new EllenPilotBulletTime();
            var clock = new TimeClock("enemy", bullet.MonsterClock) { LocalScale = 0.7f };
            var stops = new EllenPilotHitStops();
            bullet.TriggerBulletTime(0.1f, 5f); stops.RegisterHitStop(clock, 5f, 0f);
            stops.ClearAllHitStops(); Near(clock.EffectiveScale, 0.07f);
            bullet.ClearBulletTime(); Near(clock.EffectiveScale, 0.7f);
            stops.TickHitStops(10f); bullet.TickBulletTime(10f);
            Near(clock.EffectiveScale, 0.7f);
        });
        Run("repeat_trigger_replaces_session_duration_and_scale", () =>
        {
            var bullet = new EllenPilotBulletTime();
            bullet.TriggerBulletTime(0.1f, 5f);
            bullet.TickBulletTime(4f);
            bullet.TriggerBulletTime(0.3f, 2f, smoothRecover: false);
            bullet.TickBulletTime(1.5f); Near(bullet.CurrentBulletTimeScale, 0.3f);
            Check(bullet.IsBulletTimeActive, "replacement expired too soon");
            bullet.TickBulletTime(0.5f); Near(bullet.CurrentBulletTimeScale, 1f);
            Check(!bullet.IsBulletTimeActive, "replacement did not expire");
        });
        Console.WriteLine("RESULT passed=" + passed + " failed=" + failed);
        return failed == 0 ? 0 : 1;
    }
}
