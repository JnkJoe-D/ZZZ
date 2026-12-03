using System;
using System.Collections.Generic;
using Game.Online.Motion;

namespace Game.GamePlay.Online
{
    /// <summary>重放尚未确认的输入，预测本机动作决策、相位和世界朝向输入。</summary>
    internal sealed class OnlineMovePrediction
    {
        private const int MaxLeadUs = 6 * WorldActionMotor.StepUs;
        private const double SnapshotLifetimeSeconds = 0.25;
        private const double MicrosecondsPerSecond = 1_000_000d;

        private readonly struct PendingInput
        {
            public readonly long TimeUs;
            public readonly WorldMoveIntent Move;
            public readonly uint EvadeSequence;
            public readonly bool Pressed;
            public readonly bool StartsAction;

            public PendingInput(long timeUs, WorldMoveIntent move)
            {
                TimeUs = timeUs;
                Move = move;
                EvadeSequence = 0;
                Pressed = false;
                StartsAction = false;
            }

            public PendingInput(long timeUs, uint evadeSequence, bool pressed, bool startsAction)
            {
                TimeUs = timeUs;
                Move = default;
                EvadeSequence = evadeSequence;
                Pressed = pressed;
                StartsAction = startsAction;
            }
        }

        private readonly OnlineMotionCatalog _catalog;
        private readonly List<PendingInput> _pending = new();
        private WorldActionMotor _motor;
        private WorldMotionCheckpoint _checkpoint;
        private long _checkpointUs;
        private double _checkpointAt;
        private uint _waitingStrike;

        private bool _hasClock;
        private long _clockUs;
        private double _clockAt;
        private bool _hasDisplayed;
        private OnlineActionFrame _displayed;
        private bool _needsReconciliation;

        public OnlineMovePrediction(OnlineMotionCatalog catalog) => _catalog = catalog;

        public void Accept(WorldMotionCheckpoint checkpoint, ulong tick, uint lastStrike, uint lastEvade,
            double now, float arenaHalfSize)
        {
            long timeUs = ((long)tick + 1) * WorldActionMotor.StepUs;
            if (lastStrike >= _waitingStrike) _waitingStrike = 0;
            if (WouldRewindPendingEvade(checkpoint.Action.Instance, timeUs, lastEvade)) return;

            _checkpoint = checkpoint;
            _checkpointUs = timeUs;
            _checkpointAt = now;
            _pending.RemoveAll(entry => entry.EvadeSequence != 0
                ? entry.EvadeSequence <= lastEvade
                : IsMoveConfirmed(entry.Move, checkpoint));
            _motor ??= new WorldActionMotor(_catalog.Definitions, _catalog.ShortMoveThresholdUs, arenaHalfSize, checkpoint,
                moveDecelerationSeconds: _catalog.MoveDecelerationSeconds, residualDurationSeconds: _catalog.ResidualDurationSeconds);
            _needsReconciliation = _hasDisplayed;
        }

        public void Record(WorldMoveIntent input, double now, uint rttMs) =>
            _pending.Add(new PendingInput(InputTime(now, rttMs), input));

        public void RecordEvade(uint sequence, bool pressed, bool startsAction, double now, uint rttMs) =>
            _pending.Add(new PendingInput(InputTime(now, rttMs), sequence, pressed, startsAction));

        public void WaitForStrike(uint sequence) => _waitingStrike = sequence;

        public bool TryGet(double now, uint rttMs, out OnlineActionFrame frame)
        {
            frame = default;
            if (_motor == null || _waitingStrike != 0 ||
                (_catalog.IsStrike(_checkpoint.Action.ActionId) &&
                 !_hasDisplayed && !_pending.Exists(input => input.StartsAction)))
            {
                ClearDisplay();
                return false;
            }

            // 快照超时后保留最后一个播放采样，直到收到新的基线。
            if (now - _checkpointAt > SnapshotLifetimeSeconds)
            {
                frame = _displayed;
                return _hasDisplayed;
            }

            Reconcile();
            long timeUs = AdvanceClock(now, rttMs);
            var sample = Replay(timeUs);
            if (_catalog.IsStrike(sample.Action.ActionId))
            {
                // 等待闪避切出已确认的攻击，攻击播放继续取权威帧。
                ClearDisplay();
                return false;
            }
            frame = new OnlineActionFrame(sample.Action, sample.ElapsedUs, timeUs, sample.MoveX, sample.MoveZ);
            _hasDisplayed = true;
            _displayed = frame;
            return true;
        }

        private bool WouldRewindPendingEvade(ulong snapshotInstance, long snapshotUs, uint lastEvade)
        {
            if (!_hasDisplayed || _waitingStrike != 0) return false;
            var action = _displayed.Action;
            long startedUs = (long)action.StartedTick * WorldActionMotor.StepUs + action.StartOffsetUs;
            if (snapshotUs <= startedUs || snapshotInstance >= action.Instance) return false;

            // 旧快照越过了预测起手时间。等输入确认后再替换回放基线，保留已显示的起手。
            foreach (var input in _pending)
                if (input.TimeUs == startedUs && input.StartsAction && input.EvadeSequence > lastEvade)
                    return true;
            return false;
        }

        private long InputTime(double now, uint rttMs)
        {
            // 同帧的方向、按键及松键保持原接收顺序。
            Reconcile();
            long timeUs = _motor == null ? 0 : AdvanceClock(now, rttMs);
            return _pending.Count == 0 ? timeUs : Math.Max(timeUs, _pending[_pending.Count - 1].TimeUs);
        }

        private long AdvanceClock(double now, uint rttMs)
        {
            long reference = _checkpointUs + Math.Min(MaxLeadUs - WorldActionMotor.StepUs, rttMs * 1000L) +
                (long)Math.Clamp((now - _checkpointAt) * MicrosecondsPerSecond, 0, WorldActionMotor.StepUs);
            if (!_hasClock)
            {
                _hasClock = true;
                _clockUs = reference;
            }
            else
            {
                long deltaUs = (long)((now - _clockAt) * MicrosecondsPerSecond);
                long adjustment = deltaUs / 5;
                _clockUs += deltaUs + Math.Clamp(reference - (_clockUs + deltaUs), -adjustment, adjustment);
            }
            _clockAt = now;
            _clockUs = Math.Clamp(_clockUs, _checkpointUs, _checkpointUs + MaxLeadUs);
            return _clockUs;
        }

        private void Reconcile()
        {
            if (!_needsReconciliation) return;
            _needsReconciliation = false;

            var confirmed = _checkpoint.Action;
            var shown = _displayed.Action;
            if (confirmed.Instance == shown.Instance && confirmed.ActionId == shown.ActionId)
            {
                // 同一动作的确认时间可能与预测略有偏差。保持已显示的相位，再渐进对齐时钟。
                long phaseShift = ((long)confirmed.StartedTick - (long)shown.StartedTick) * WorldActionMotor.StepUs +
                    confirmed.StartOffsetUs - shown.StartOffsetUs;
                _clockUs += phaseShift;
            }
        }

        private WorldMotionCheckpoint Replay(long timeUs)
        {
            _motor.Restore(_checkpoint);
            long cursor = _checkpointUs;
            foreach (var input in _pending)
            {
                if (input.TimeUs > timeUs) break;
                cursor = Advance(cursor, Math.Max(cursor, input.TimeUs));
                ulong tick = (ulong)(cursor / WorldActionMotor.StepUs);
                int offsetUs = (int)(cursor % WorldActionMotor.StepUs);
                if (input.EvadeSequence != 0)
                    _motor.ApplyEvade(input.Pressed, input.StartsAction, tick, offsetUs);
                else
                    _motor.ApplyMove(input.Move, tick, offsetUs);
            }
            Advance(cursor, timeUs);
            return _motor.Capture();
        }

        private long Advance(long cursor, long endUs)
        {
            while (cursor < endUs)
            {
                ulong tick = (ulong)(cursor / WorldActionMotor.StepUs);
                int offsetUs = (int)(cursor % WorldActionMotor.StepUs);
                int advanceUs = (int)Math.Min(endUs - cursor, WorldActionMotor.StepUs - offsetUs);
                _motor.Advance(tick, offsetUs, offsetUs + advanceUs);
                cursor += advanceUs;
            }
            return cursor;
        }

        // 已越过的移动代次失效，当前代次只丢弃服务端已消费的样本。
        private static bool IsMoveConfirmed(WorldMoveIntent input, WorldMotionCheckpoint checkpoint) =>
            input.Generation < checkpoint.Generation || input.Generation == checkpoint.Generation &&
                (input.Kind != WorldMoveIntentKind.Direction || input.SampleSequence <= checkpoint.SampleSequence || !checkpoint.Pressed);

        private void ClearDisplay()
        {
            _hasClock = false;
            _hasDisplayed = false;
            _needsReconciliation = false;
        }

        public void Clear()
        {
            _motor = null;
            _pending.Clear();
            _checkpoint = default;
            _checkpointUs = 0;
            _checkpointAt = 0;
            _waitingStrike = 0;
            ClearDisplay();
        }
    }
}
