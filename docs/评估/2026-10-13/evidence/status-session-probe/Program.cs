using Game.GamePlay;
using System.Text.Json;

var stat = new AttributeInstance(AttributeId.ATK, 100);
stat.AddModifier(new AttributeModifier(ModifierOp.Percent, 0.2f));
if (Math.Abs(stat.FinalValue - 120) > 0.001f || stat.CurrentValue != 100) throw new Exception("Attribute observation changed");
var attackerA = new CharacterEntity();
var attackerB = new CharacterEntity();
var victim = new CharacterEntity();
var retained = AttackThreatSession.Allocate(attackerA, new AttackWarningMarker());
retained.MarkResolved(victim);
retained.Close();
bool resolvedAfterClose = retained.HasResolvedFor(victim);
if (!retained.IsClosed || resolvedAfterClose) throw new Exception("Close observation changed");
AttackThreatSession.Release(retained);
var replacement = AttackThreatSession.Allocate(attackerB, new AttackWarningMarker());
if (!ReferenceEquals(retained, replacement) || !ReferenceEquals(retained.Attacker, attackerB)) throw new Exception("Pool observation changed");
Console.WriteLine(JsonSerializer.Serialize(new {
    attribute = new { stat.CurrentValue, stat.FinalValue },
    close = new { resolvedAfterClose },
    pool = new { sameReference = ReferenceEquals(retained, replacement), retainedNowReferencesNewAttacker = ReferenceEquals(retained.Attacker, attackerB) }
}, new JsonSerializerOptions { WriteIndented = true }));
