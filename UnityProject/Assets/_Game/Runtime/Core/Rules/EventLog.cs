// Append-only battle event log. Presentation may NEVER grant economy from animations;
// everything authoritative flows through here (GDD §13 / engineering ADR).
using System;
using System.Collections.Generic;
using System.Text;

namespace BeyondSight.Core.Rules
{
    public enum EventType
    {
        CommandAccepted, CommandRejected, CommandDuplicate,
        GuardTypeSelected, PlacementPreview, GuardPlaced, SelectionCanceled,
        RiftEntrySelected, RiftExitSelected, RiftActivated, RiftClosed, RiftRedirected,
        WaveStarted, EnemySpawned, GuardHit, EnemySlowed, EnemyKilled, CoreHit,
        WaveCleared, WaveRewardPaid, Victory, Defeat, GuardDestroyed,
        SpearTelegraph, SpearHitGuard, Recenter,
        RiftSalvage,        // written by nothing since 2026-11-27 (the card 裂隙回收 became 要冲); kept so that the ordinals after it do not move
        BossSpawned, BossSlamTelegraph, BossPhase2,
        // M6-T1a upgrades (appended: existing ordinals unchanged)
        FrostChain,          // U01 霜触导电: piercer hit on a slowed target chains (depth=1)
        ChargeShotReady,     // U07 蓄势炮: bolt idle >=1.2s -> one heavy shot armed
        ChargeShotFired,     // U07 蓄势炮: heavy shot (x2.2) released
        GuardMoved,          // U08 守卫换防: prep relocation (cost 10, first per prep free)
        RiftSealed,          // U09 紧急封门: link closed early, core shield gained
        CoreShieldAbsorbed,  // U09 紧急封门: core damage absorbed by the temp shield
        StunMark,            // U11 破阵标记: 3rd piercer hit on an armored -> 1.5s stun
        // M6-T3 upgrades (appended: existing ordinals unchanged)
        FrostTrail,          // U05 凝霜余径: rift exit leaves a slowing trail zone
        ChainAftermath,      // U06 落雷余波: third chain target emits a small AoE (depth=2)
        SynergyStrike,       // U12 共鸣接力: adjacent different guards hit same target -> bonus
        ProjectileReturn,    // a guided shot settles at the exit of a link (written whether or not any card is held)
        // V10 S26 placement-slot economy (appended: existing ordinals unchanged)
        SlotUnlocked,        // 加满放塔位置: a locked pad was bought open during prep
        // 2026-11-27, core play (appended: existing ordinals unchanged; not written while the chart mode is Fixed
        // and the core attack is off, so that the logs of the Q102 rules can still be compared)
        RiftChart,           // the links a wave allows were rolled: "wave <n> L1>M2 M1>L2 R1>M2"
        CoreCharge,          // the core locked an enemy and began to charge: "enemy=<id> release=<s>s"
        CoreShot,            // the core's bolt landed: "enemy=<id> dmg=<n>" (its GuardHit line carries the damage)
        // 2026-11-27, upgrades between waves (appended; not written while RulesConfig.upgradesEnabled is false)
        UpgradeOffers,       // the three upgrades on offer in the prep after a wave: "wave <n> offers=<id,id,id>"
        UpgradeChosen,       // the player took one: "upgrade=<id> after wave <n>"
        // 2026-11-27, the Boss fight (appended; not written while RulesConfig.bossBattleEnabled is false)
        BossIncoming,        // the fourth wave is cleared: the prep before the Boss has begun
        BossShield,          // "up" / "down": an escort of the Boss is near it, or none is
        BossBreakTelegraph,  // 断界 announced: "exit=<gate> lane=<l> cover=<a,b,c> until=<s>"
        BossBroke,           // it came out of that gate: "from=<lane> to=<gate>"
        BossPhase3,          // 狂暴
        BossReinforce,       // its reinforcements came out of an outer gate: "lane=<l> runner=… armoured=… spearman=…"
        BossSlamHit,         // the slam landed: "slot=<s> guard -<dmg> hp=<left>" or "slot=<s> core -<dmg>"
        BossAtCore,          // it reached the forecourt
        BossStrike           // at the forecourt it struck the core: "core -<dmg>"
    }

    public sealed class GameEvent
    {
        public float time;
        public EventType type;
        public string payload;
        public int chainDepth;        // derived event depth (0 for direct events)
        public int originEventId;     // -1 = none; used by future chain upgrades
        public int eventId;

        public override string ToString()
        {
            return string.Format("#{0} t={1:0.00} {2} depth={3} origin={4} {5}",
                eventId, time, type, chainDepth, originEventId, payload ?? "");
        }
    }

    public sealed class EventLog
    {
        private readonly List<GameEvent> _events = new List<GameEvent>();
        public IReadOnlyList<GameEvent> Events => _events;
        public int Count => _events.Count;
        private int _nextId;

        public GameEvent Add(float time, EventType type, string payload, int chainDepth = 0, int originEventId = -1)
        {
            var e = new GameEvent
            {
                eventId = _nextId++,
                time = time,
                type = type,
                payload = payload,
                chainDepth = chainDepth,
                originEventId = originEventId
            };
            _events.Add(e);
            return e;
        }

        public int CountType(EventType t)
        {
            int n = 0;
            for (int i = 0; i < _events.Count; i++) if (_events[i].type == t) n++;
            return n;
        }

        public string ToText()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _events.Count; i++) sb.AppendLine(_events[i].ToString());
            return sb.ToString();
        }
    }
}
