// The cards of the upgrade choice (REF05). This file only DESCRIBES upgrades for the panel: what a card does is in
// the rules. Since 2026-11-27 the choice is the rules' command ChooseUpgrade, the offers are rolled by the rules
// (GameState.UpgradeOffers) and which upgrades may be offered is decided there too (GameState.UpgradeEligible).
//   1-12   the GDD §08 upgrades. Names are the GDD's; the numbers come from GDD §08 where it gives them and from
//          the rules core's constants where it does not (both are C-level, not final).
//   13-26  the fourteen of 2026-11-27 (Docs/VERIFICATION_LOG.md 9.40): each changes one number or two. Their text
//          is written when the card is drawn, from the numbers the run plays now and the numbers it will play after
//          (GameState.ApplyUpgradeNumbers), so the card cannot promise what the rules do not do.
using System;
using System.Collections.Generic;
using BeyondSight.Core.Rules;

namespace BeyondSight.Battle
{
    public sealed class UpgradeCard
    {
        public int id;                 // GameState.UpgradeNames, index = id (1..12: the GDD's U-number)
        public string name;            // the rules' name for it
        public string school;          // the line above the name: the GDD §08 direction for 1-12, the tower or the thing the card is for for 13-26
        public string text;            // what it does, with numbers
        public string needs;           // eligibility in words; empty = always eligible
        /// <summary>13-26: the text with the run's numbers. Drawn from the rules each time; null for 1-12.</summary>
        public Func<GameState, string> live;
        public Func<GameState, ICollection<int>, bool> eligible;
    }

    public static class UpgradeCatalog
    {
        static int GuardType(RulesConfig cfg, string guardId) => cfg.GuardIndex(guardId);

        static bool Deployed(GameState s, string guardId)
        {
            int type = GuardType(s.Config, guardId);
            if (type < 0) return false;
            foreach (var g in s.Guards) if (g != null && g.alive && g.type == type) return true;
            return false;
        }

        static bool TwoGuardTypes(GameState s)
        {
            int first = -1;
            foreach (var g in s.Guards)
            {
                if (g == null || !g.alive) continue;
                if (first < 0) first = g.type;
                else if (g.type != first) return true;
            }
            return false;
        }

        // Eligibility is an assumption of the prototype, not a rule. GDD §04 says only that upgrades are filtered
        // by the units the player already has; these conditions have not been confirmed by the user.
        public static readonly UpgradeCard[] All =
        {
            new UpgradeCard { id = 1,  name = "霜触导电", school = "冰雷流", needs = "需要掌霜仪和贯甲弩",
                text = "贯甲弩每次命中被减速的敌人，都连锁到附近最多 <color=#f2c860>3</color> 个目标，伤害为原伤害的 <color=#f2c860>80% / 55% / 35%</color>；每个目标 <color=#f2c860>4 秒</color>冷却。",
                eligible = (s, held) => Deployed(s, "frost") && Deployed(s, "piercer") },
            new UpgradeCard { id = 2,  name = "破甲回声", school = "穿透流", needs = "需要贯甲弩",
                text = "贯甲弩命中后留下 <color=#f2c860>3 秒</color>破甲标记，护甲降低 <color=#f2c860>15</color> 个百分点；同类标记不叠加。",
                eligible = (s, held) => Deployed(s, "piercer") },
            new UpgradeCard { id = 3,  name = "寒震", school = "配合", needs = "需要震弩和掌霜仪",
                text = "震弩打在被掌霜仪减速的敌人身上时，爆炸半径再大 <color=#f2c860>1.5</color>。",
                eligible = (s, held) => Deployed(s, "bolt") && Deployed(s, "frost") },
            new UpgradeCard { id = 4,  name = "门后伏击", school = "改道伏击", needs = "",
                text = "敌人离开裂隙后，承受的第一发攻击伤害 <color=#f2c860>×300%</color>，随后移除标记。",
                eligible = (s, held) => true },
            new UpgradeCard { id = 5,  name = "凝霜余径", school = "冰雷流", needs = "",
                text = "敌人离开裂隙时留下 <color=#f2c860>4 秒</color>霜径（前后各 2 格），减速后续经过者；与其它减速取强，不相加。",
                eligible = (s, held) => true },
            new UpgradeCard { id = 6,  name = "落雷余波", school = "冰雷流", needs = "需要已拥有霜触导电",
                text = "连锁命中第三个目标后产生小范围余波，伤害为武器基础伤害的 <color=#f2c860>30%</color>；不再次触发自身。",
                eligible = (s, held) => held.Contains(1) },
            new UpgradeCard { id = 7,  name = "蓄势炮", school = "伏击流", needs = "需要震弩",
                text = "震弩空闲 <color=#f2c860>≥1.2 秒</color>时积蓄一发重击（伤害 <color=#f2c860>×2.2</color>），目标进入射程后先释放；连续射击时不积蓄。",
                eligible = (s, held) => Deployed(s, "bolt") },
            new UpgradeCard { id = 8,  name = "守卫换防", school = "经济 / 调整", needs = "",
                text = "每次整备阶段的首次移位免费（原价 <color=#f2c860>10</color> 矿晶）；不增加格位。",
                eligible = (s, held) => true },
            new UpgradeCard { id = 9,  name = "紧急封门", school = "保命", needs = "",
                text = "连接剩余 <color=#f2c860>≥2 秒</color>时可以提前关闭，为界核提供 <color=#f2c860>5 秒</color>临时护盾；每潮一次。",
                eligible = (s, held) => true },
            new UpgradeCard { id = 10, name = "要冲", school = "裂隙", needs = "",
                text = "站在内圈门（联结出口）与界核之间的守卫——左路、右路内侧的塔位和界核前的塔位——伤害 <color=#f2c860>+20%</color>。把守卫摆在敌人被送出来的那段路上。",
                eligible = (s, held) => true },
            new UpgradeCard { id = 11, name = "破阵标记", school = "穿透流", needs = "需要贯甲弩",
                text = "同一甲卒连续承受 <color=#f2c860>3</color> 次贯甲攻击后停顿 <color=#f2c860>1.5 秒</color>；每名敌人一次。",
                eligible = (s, held) => Deployed(s, "piercer") },
            new UpgradeCard { id = 12, name = "共鸣接力", school = "混合流", needs = "需要两种不同的守卫",
                text = "同一条路上（身前或身后的塔位）站着另一种守卫时，两座守卫都装填更快：射速 <color=#f2c860>+18%</color>。",
                eligible = (s, held) => TwoGuardTypes(s) },

            // ---- 13-26: one number each (the rules: GameState.ApplyUpgradeNumbers; the same numbers, written from the run)
            new UpgradeCard { id = 13, name = "碎甲", school = "震弩", needs = "需要震弩",
                live = s => "震弩的箭忽略目标 <b>35%</b> 的护甲。对甲卒每发 " + N(BoltOnArmoured(s, 0)) + " → " + N(BoltOnArmoured(s, 0.35f)) + " 伤害。",
                eligible = (s, held) => Deployed(s, "bolt") },
            new UpgradeCard { id = 14, name = "连发", school = "震弩", needs = "需要震弩",
                live = s => "震弩装填更快：每 " + N(Guard(s, "bolt").attackIntervalS) + " 秒一发 → 每 " + N(Guard(s, "bolt").attackIntervalS * 0.82f) + " 秒一发。",
                eligible = (s, held) => Deployed(s, "bolt") },
            new UpgradeCard { id = 15, name = "扩震", school = "震弩", needs = "需要震弩",
                live = s => "震弩的爆炸范围更大：半径 " + N(Guard(s, "bolt").aoeRadius) + " → " + N(Guard(s, "bolt").aoeRadius + 0.6f) + "。成片的疾影一次炸到更多。",
                eligible = (s, held) => Deployed(s, "bolt") },
            new UpgradeCard { id = 16, name = "连穿", school = "贯甲弩", needs = "需要贯甲弩",
                live = s => "贯甲弩的一箭再穿过一名敌人：连穿 " + s.Config.piercerPierce + " → " + (s.Config.piercerPierce + 1) + " 人。",
                eligible = (s, held) => Deployed(s, "piercer") },
            new UpgradeCard { id = 17, name = "重箭", school = "贯甲弩", needs = "需要贯甲弩",
                live = s => "贯甲弩的箭更重：伤害 " + N(Guard(s, "piercer").damage) + " → " + N(Guard(s, "piercer").damage * 1.4f) + "。",
                eligible = (s, held) => Deployed(s, "piercer") },
            new UpgradeCard { id = 18, name = "远瞄", school = "贯甲弩", needs = "需要贯甲弩",
                live = s => "贯甲弩看得更远：射程 " + N(Guard(s, "piercer").range) + " → " + N(Guard(s, "piercer").range + 1.5f) + "。罩得住更长的路，也更早出手。",
                eligible = (s, held) => Deployed(s, "piercer") },
            new UpgradeCard { id = 19, name = "霜刃", school = "掌霜仪", needs = "需要掌霜仪",
                live = s => "掌霜仪的寒气也会伤人：每次命中 " + N(Guard(s, "frost").damage) + " → " + N(Guard(s, "frost").damage * 1.8f) + " 伤害，被寒气波及的敌人同样受创。",
                eligible = (s, held) => Deployed(s, "frost") },
            new UpgradeCard { id = 20, name = "霜野", school = "掌霜仪", needs = "需要掌霜仪",
                live = s => "寒气扩散得更远：命中处的减速半径 " + N(s.Config.frostSplash) + " → " + N(s.Config.frostSplash + 1.6f) + "。",
                eligible = (s, held) => Deployed(s, "frost") },
            new UpgradeCard { id = 21, name = "冻伤", school = "掌霜仪", needs = "需要掌霜仪",
                live = s => "被减速的敌人多受 <b>30%</b> 伤害，无论来自哪座守卫还是界核。",
                eligible = (s, held) => Deployed(s, "frost") },
            new UpgradeCard { id = 22, name = "长联", school = "裂隙", needs = "",
                live = s => "联结开启的那一刻，正在走向入口门的敌人（4 格以内）一并被送走；联结还多开 2 秒：" + N(s.Config.riftDurationS) + " → " + N(s.Config.riftDurationS + 2f) + " 秒。",
                eligible = (s, held) => true },
            new UpgradeCard { id = 23, name = "余波", school = "裂隙", needs = "",
                live = s => "从联结走出来的敌人，<b>5 秒</b>内受到的伤害 <b>+50%</b>，无论来自哪座守卫还是界核。",
                eligible = (s, held) => true },
            new UpgradeCard { id = 24, name = "怒击", school = "界核", needs = "",
                live = s => "界核的玉矢更重更快：伤害 " + N(s.Config.coreDamage) + " → " + N(s.Config.coreDamage + 8f) + "，每 " + N(s.Config.coreAttackIntervalS) + " 秒一发 → " + N(s.Config.coreAttackIntervalS * 0.8f) + " 秒一发。",
                eligible = (s, held) => true },
            new UpgradeCard { id = 25, name = "护罩", school = "界核", needs = "",
                live = s => "每一潮，界核不承受第一次被击中。",
                eligible = (s, held) => true },
            new UpgradeCard { id = 26, name = "固基", school = "守卫", needs = "",
                live = s => "所有守卫的生命 " + s.Config.guardMaxHp + " → " + (int)System.Math.Round(s.Config.guardMaxHp * 1.5f) + "，场上的守卫立刻补回一半。",
                eligible = (s, held) => true },
        };

        static GuardDef Guard(GameState s, string id) => s.Config.guards[s.Config.GuardIndex(id)];
        static string N(float v) => v.ToString("0.##");
        /// <summary>What one bolt of the run does to an armoured soldier, with a share of its armour ignored.</summary>
        static float BoltOnArmoured(GameState s, float ignored)
        {
            int armoured = s.Config.EnemyIndex("armored");
            return Guard(s, "bolt").damage * (1f - s.Config.enemies[armoured].armor * (1f - ignored));
        }

        /// <summary>
        /// Upgrades the player does not hold yet and is eligible for after wave `waveIndex`, shuffled with a
        /// seed fixed by the run seed and the wave (the same run shows the same cards), cut to three.
        /// </summary>
        public static List<UpgradeCard> Offers(GameState s, int waveIndex, ICollection<int> held)
        {
            var pool = new List<UpgradeCard>();
            foreach (var c in All)
                if (!held.Contains(c.id) && c.eligible(s, held)) pool.Add(c);
            var rng = new System.Random(unchecked(s.Seed * 397 + waveIndex * 65537));
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                var t = pool[i]; pool[i] = pool[j]; pool[j] = t;
            }
            if (pool.Count > 3) pool.RemoveRange(3, pool.Count - 3);
            return pool;
        }
    }
}
