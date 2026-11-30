// Number sets, shared by the balance simulator (Tools\sim) and the Player (2026-11-26).
//
// This file decides no number of the game: RulesConfig's defaults are the official baseline and stay where they
// are. It only builds a configuration for a *candidate*: a named set with optional overrides, written as one word,
// so that a set the simulator ran can be played in the Player with -bsCandidate "<spec>" (BattleController).
// Until 2026-11-26 this lived in Tools\sim\Strategies.cs and only the simulator could use it; a candidate could be
// read about but not played, which left decision 22 waiting on tables alone.
using System;
using System.Globalization;
using System.Reflection;

namespace BeyondSight.Core.Rules
{
    public static class NumberSets
    {
        /// <summary>
        /// runtime  : RulesConfig defaults x Standard scaling  - what the game plays today
        /// defaults : RulesConfig defaults, no scaling         - never played in a build
        /// gdd      : the GDD v0.1 tables                      - set A, never played in a build
        /// q104     : the numbers of build Q104 (2026-11-27), the control of the tower study (VERIFICATION_LOG 9.39)
        /// q102     : the numbers of build Q102, the baseline the day's work started from: the control of 9.38.
        ///            Both play on the battlefield as it is when they are played, not on the one of their build.
        ///
        /// A set may carry overrides for sensitivity runs, written after '+': "runtime+count=0.85+damage=1.0".
        ///   count, speed, damage, reward : the Standard scaling factors      start, guardHp : Standard scaling values
        ///   melee=on|off : minion melee      bounty=N : crystals per kill      coreHp=N : core life
        ///   spearRange=N : how far the spearman can throw at a guard
        ///   riftDuration=S riftCooldown=S riftRegen=S riftCost=N riftMax=N : the rift's own numbers
        ///   chart=fixed|permutation|cycle|crosslane|anylane : the links a wave allows (RiftChartMode, 2026-11-27)
        ///   core=on|off coreRange=N coreDamage=N coreInterval=S coreCharge=S coreArmorPierce=N : the core's attack
        ///   upgrades=on|off : whether upgrades are offered between waves (on by default since 2026-11-27)
        ///   boss=on|off : whether the 断界将 comes after the fourth wave (on by default since 2026-11-27)
        ///   buildInWave=on|off : whether a guard may be placed while a wave runs (on by default since 2026-11-27)
        ///   bossHp=N bossSpeed=N bossArmour=N bossP2=N bossP3=N escorts=N escortDelay=S escortShield=N bossSlam=S
        ///   slamGuard=N slamCore=N reinforce=S : the Boss fight's numbers (RulesConfig above BossDef)
        ///   meleeRunner=on|off meleeArmoured=on|off : whether runners / armoured soldiers stop to fight a guard
        ///   pierce=N frostSplash=N meleeRange=N : a piercer bolt passes through N units; a frost hit chills a radius
        ///   pierceWidth=N ignore=N boltInterval=S piercerInterval=S frostInterval=S : how the three guards shoot
        ///   armourSpeed=N spearSpeed=N spearCharge=S coreHitRunner=N coreHitArmour=N coreHitSpear=N spawnWindow=N
        ///   spawnGap=S meleeArmourDmg=N meleeRunnerDmg=N meleeSpearDmg=N : how the enemies walk and what they take
        ///   wave<n>=r.a.s dur<n>=S pay<n>=N : one wave's sizes, length and reward, before the difficulty scales them
        ///   armour=N armourHp=N runnerHp=N runnerSpeed=N spearHp=N spearDamage=N spearInterval=S : the enemies' numbers
        ///   slowFrac=N slowDur=S boltAoe=N dmgBolt=N dmgPiercer=N dmgFrost=N costBolt=N costPiercer=N costFrost=N : the
        ///   towers' numbers, as they stand in RulesConfig (before the difficulty scales damage)
        ///   rangeBolt=N rangePiercer=N rangeFrost=N : guard ranges (after the difficulty scaling)
        /// An override is a what-if for a proposal. It is never a change to the game.
        /// </summary>
        public static RulesConfig Build(string spec)
        {
            int plus = spec.IndexOf('+');
            string set = plus < 0 ? spec : spec.Substring(0, plus);
            RulesConfig c;
            switch (set)
            {
                case "runtime":
                    c = new RulesConfig();
                    break;
                case "defaults":
                    c = new RulesConfig { difficultyApplied = true };       // skip GameState.ApplyDifficulty
                    break;
                case "gdd":
                    c = Gdd();
                    break;
                case "q102":
                    c = Q102Numbers();
                    break;
                case "q104":
                    c = Q104Numbers();
                    break;
                default:
                    throw new ArgumentException("unknown number set '" + set + "'");
            }
            if (plus >= 0) Override(c, spec.Substring(plus + 1));
            return c;
        }

        static void Override(RulesConfig c, string spec)
        {
            DifficultyScale s = c.difficultyScale[1];                    // the Standard row
            foreach (var token in spec.Split('+'))
            {
                string[] kv = token.Split('=');
                if (kv.Length != 2) throw new ArgumentException("bad override '" + token + "', expected key=value");
                string k = kv[0], v = kv[1];
                if (k == "melee") { c.minionMeleeEnabled = v == "on"; continue; }
                if (k == "meleeRunner") { c.minionMeleeRunner = v == "on"; continue; }
                if (k == "meleeArmoured") { c.minionMeleeArmoured = v == "on"; continue; }
                if (k == "chart") { c.riftChartMode = (RiftChartMode)Enum.Parse(typeof(RiftChartMode), v, true); continue; }
                if (k == "core") { c.coreAttackEnabled = v == "on"; continue; }
                if (k == "upgrades") { c.upgradesEnabled = v == "on"; continue; }
                if (k == "boss") { c.bossBattleEnabled = v == "on"; continue; }
                if (k == "buildInWave") { c.buildInWave = v == "on"; continue; }
                // wave<n>=runner.armoured.spearman : one wave's unscaled sizes (a comma would cut the list of sets
                // in the simulator; the Player's -bsCandidate takes either);  dur<n>=seconds, pay<n>=crystals : its
                // length and reward (n from 1; the difficulty's count and reward factors still apply)
                int wi;
                if (k.Length >= 5 && k.StartsWith("wave", StringComparison.Ordinal) && int.TryParse(k.Substring(4), out wi) && wi >= 1 && wi <= c.waves.Length)
                {
                    string[] n = v.Split(new[] { '.', ',' }, StringSplitOptions.None);
                    if (n.Length != 3) throw new ArgumentException("bad override '" + token + "', expected wave<n>=runner.armoured.spearman");
                    var w = c.waves[wi - 1];
                    w.runner = int.Parse(n[0], NumberFormatInfo.InvariantInfo);
                    w.armored = int.Parse(n[1], NumberFormatInfo.InvariantInfo);
                    w.spearman = int.Parse(n[2], NumberFormatInfo.InvariantInfo);
                    continue;
                }
                if (k.Length >= 4 && k.StartsWith("dur", StringComparison.Ordinal) && int.TryParse(k.Substring(3), out wi) && wi >= 1 && wi <= c.waves.Length)
                {
                    c.waves[wi - 1].durationS = int.Parse(v, NumberFormatInfo.InvariantInfo); continue;
                }
                if (k.Length >= 4 && k.StartsWith("pay", StringComparison.Ordinal) && int.TryParse(k.Substring(3), out wi) && wi >= 1 && wi <= c.waves.Length)
                {
                    c.waves[wi - 1].rewardCrystal = (int)float.Parse(v, NumberFormatInfo.InvariantInfo); continue;
                }
                float f = float.Parse(v, NumberFormatInfo.InvariantInfo);
                if (k == "coreRange") c.coreRange = f;
                else if (k == "coreDamage") c.coreDamage = f;
                else if (k == "coreInterval") c.coreAttackIntervalS = f;
                else if (k == "coreCharge") c.coreChargeS = f;
                else if (k == "coreArmorPierce") c.coreArmorIgnoredFraction = f;
                // the tower study of 2026-11-27 (Docs/VERIFICATION_LOG.md 9.39); guard and enemy values as they stand in
                // RulesConfig, before the difficulty scales them (a bolt's damage is 22 there, 26.4 in a Standard run)
                else if (k == "pierce") c.piercerPierce = (int)f;
                else if (k == "frostSplash") c.frostSplash = f;
                // the tower study of 2026-11-27, second part (Docs/VERIFICATION_LOG.md 9.39)
                else if (k == "pierceWidth") c.piercerPierceWidth = f;
                else if (k == "ignore") c.guards[c.GuardIndex("piercer")].armorIgnoredFraction = f;
                else if (k == "boltInterval") c.guards[c.GuardIndex("bolt")].attackIntervalS = f;
                else if (k == "piercerInterval") c.guards[c.GuardIndex("piercer")].attackIntervalS = f;
                else if (k == "frostInterval") c.guards[c.GuardIndex("frost")].attackIntervalS = f;
                else if (k == "armourSpeed") c.enemies[c.EnemyIndex("armored")].speed = f;
                else if (k == "spearSpeed") c.enemies[c.EnemyIndex("spearman")].speed = f;
                else if (k == "spearCharge") c.enemies[c.EnemyIndex("spearman")].spearChargeS = f;
                else if (k == "coreHitRunner") c.enemies[c.EnemyIndex("runner")].coreDamage = (int)f;
                else if (k == "coreHitArmour") c.enemies[c.EnemyIndex("armored")].coreDamage = (int)f;
                else if (k == "coreHitSpear") c.enemies[c.EnemyIndex("spearman")].coreDamage = (int)f;
                else if (k == "spawnWindow") c.spawnWindowFraction = f;
                else if (k == "spawnGap") c.spawnMinIntervalS = f;
                else if (k == "meleeArmourDmg" || k == "meleeRunnerDmg" || k == "meleeSpearDmg")
                {
                    string who = k == "meleeArmourDmg" ? "armored" : k == "meleeRunnerDmg" ? "runner" : "spearman";
                    if (c.minionMelee == null) throw new ArgumentException("override '" + token + "': this set has no minion melee table");
                    foreach (var m in c.minionMelee) if (m != null && m.enemy == who) m.damage = f;
                }
                else if (k == "meleeRange") c.minionMeleeRange = f;
                else if (k == "armour") c.enemies[c.EnemyIndex("armored")].armor = f;
                else if (k == "armourHp") c.enemies[c.EnemyIndex("armored")].hp = f;
                else if (k == "runnerHp") c.enemies[c.EnemyIndex("runner")].hp = f;
                else if (k == "runnerSpeed") c.enemies[c.EnemyIndex("runner")].speed = f;
                else if (k == "spearHp") c.enemies[c.EnemyIndex("spearman")].hp = f;
                else if (k == "spearDamage") c.enemies[c.EnemyIndex("spearman")].spearDamage = f;
                else if (k == "spearInterval") c.enemies[c.EnemyIndex("spearman")].spearIntervalS = f;
                else if (k == "slowFrac") c.guards[c.GuardIndex("frost")].slowFraction = f;
                else if (k == "slowDur") c.guards[c.GuardIndex("frost")].slowDurationS = f;
                else if (k == "boltAoe") c.guards[c.GuardIndex("bolt")].aoeRadius = f;
                else if (k == "dmgBolt") c.guards[c.GuardIndex("bolt")].damage = f;
                else if (k == "dmgPiercer") c.guards[c.GuardIndex("piercer")].damage = f;
                else if (k == "dmgFrost") c.guards[c.GuardIndex("frost")].damage = f;
                else if (k == "costBolt") c.guards[c.GuardIndex("bolt")].cost = (int)f;
                else if (k == "costPiercer") c.guards[c.GuardIndex("piercer")].cost = (int)f;
                else if (k == "costFrost") c.guards[c.GuardIndex("frost")].cost = (int)f;
                else if (k == "count") s.countFactor = f;
                else if (k == "speed") s.speedFactor = f;
                else if (k == "damage") s.damageFactor = f;
                else if (k == "reward") s.rewardFactor = f;
                else if (k == "start") s.startCrystals = (int)f;
                else if (k == "guardHp") s.guardHp = (int)f;
                else if (k == "bounty") c.killBounty = (int)f;
                else if (k == "spearRange") c.enemies[c.EnemyIndex("spearman")].spearRange = f;
                else if (k == "coreHp") c.coreHp = (int)f;
                else if (k == "riftDuration") c.riftDurationS = f;
                else if (k == "riftCooldown") c.riftCooldownS = f;
                else if (k == "riftRegen") c.riftRegenIntervalS = f;
                else if (k == "riftCost") c.riftCost = (int)f;
                else if (k == "riftMax") { c.riftEnergyMax = (int)f; c.riftEnergyPerWaveMin = Math.Min(c.riftEnergyPerWaveMin, (int)f); }
                // the Boss fight of 2026-11-27 (Docs/VERIFICATION_LOG.md 9.41)
                else if (k == "bossHp") c.boss.hp = f;
                else if (k == "bossSpeed") c.enemies[c.EnemyIndex(c.boss.id)].speed = f;
                else if (k == "bossArmour") c.enemies[c.EnemyIndex(c.boss.id)].armor = f;
                else if (k == "bossP2") c.boss.phase2HpFraction = f;
                else if (k == "bossP3") c.boss.phase3HpFraction = f;
                else if (k == "escorts") c.boss.escorts = (int)f;
                else if (k == "escortDelay") c.boss.escortDelayS = f;
                else if (k == "escortShield") c.boss.escortShield = f;
                else if (k == "bossSlam") c.boss.slamIntervalS = f;
                else if (k == "slamGuard") c.boss.slamGuardDamage = f;
                else if (k == "slamCore") c.boss.slamCoreDamage = (int)f;
                else if (k == "reinforce") c.boss.reinforceIntervalS = f;
                else if (k.StartsWith("range", StringComparison.Ordinal) && c.GuardIndex(k.Substring(5).ToLowerInvariant()) >= 0)
                    c.guards[c.GuardIndex(k.Substring(5).ToLowerInvariant())].range = f;
                else throw new ArgumentException("unknown override key '" + k + "'");
            }
        }

        // GDD v0.1: §06 guards and enemies, §07 waves, §04 economy. Whatever the GDD does not give keeps the
        // game's current value (spawn pacing, sticky targeting, rift numbers match the GDD already).
        static RulesConfig Gdd()
        {
            var c = new RulesConfig { difficultyApplied = true };   // the GDD has no difficulty scaling
            c.crystalsStart = 90;      // §04 矿晶 开局90
            c.guardMaxHp = 100;        // §06 守卫耐久可先统一100
            c.killBounty = 0;          // §04 击杀不额外叠加奖励
            c.minionMeleeEnabled = false;   // §06: only the spearman attacks guards
            c.guards[c.GuardIndex("bolt")].damage = 14f;
            c.guards[c.GuardIndex("piercer")].damage = 32f;
            c.guards[c.GuardIndex("frost")].damage = 6f;
            c.guards[c.GuardIndex("bolt")].range = 4.5f;
            c.guards[c.GuardIndex("piercer")].range = 6.0f;
            c.guards[c.GuardIndex("frost")].range = 4.0f;
            c.waves[0] = new WaveDef { durationS = 30, rewardCrystal = 40, runner = 8, armored = 0, spearman = 0 };
            c.waves[1] = new WaveDef { durationS = 45, rewardCrystal = 42, runner = 8, armored = 3, spearman = 0 };
            c.waves[2] = new WaveDef { durationS = 55, rewardCrystal = 46, runner = 7, armored = 4, spearman = 3 };
            c.waves[3] = new WaveDef { durationS = 65, rewardCrystal = 50, runner = 10, armored = 4, spearman = 4 };
            return c;
        }

        // The numbers two builds of 2026-11-27 played, as number sets: the control each study of that day measured
        // against. Every value the rules changed since is put back; the battlefield is not, so these are a build's
        // numbers on the field as it is when the set is played.
        //   q104 : after the layout, the chart, the pad before the core and the core's attack (9.38); before the
        //          three roles (9.39): one kind of shot at three rates, every minion stopping to fight a guard.
        //   q102 : the build the day started from (12:19): q104's guards and enemies, and in addition the fixed
        //          pairs of GDD §03, 6-second rifts, no attack of the core, 3 crystals a kill.
        static RulesConfig Q104Numbers()
        {
            var c = new RulesConfig();
            c.guards[c.GuardIndex("bolt")].aoeRadius = 1.2f;
            c.guards[c.GuardIndex("piercer")].damage = 40f;
            c.guards[c.GuardIndex("piercer")].attackIntervalS = 1.8f;
            c.guards[c.GuardIndex("frost")].damage = 8f;
            c.enemies[c.EnemyIndex("runner")].coreDamage = 1;
            c.enemies[c.EnemyIndex("armored")].hp = 160f;
            c.enemies[c.EnemyIndex("armored")].armor = 0.45f;
            c.enemies[c.EnemyIndex("spearman")].spearRange = 3f;
            c.minionMeleeRunner = true;                 // every type stopped to fight a guard
            c.minionMeleeArmoured = true;
            c.piercerPierce = 1;
            c.frostSplash = 0f;
            c.upgradesEnabled = false;                  // no upgrade was offered before 2026-11-27 (9.40)
            c.bossBattleEnabled = false;                // no Boss came before 2026-11-27 (9.41)
            c.buildInWave = false;                      // and no guard could be placed during a wave
            c.difficultyScale[0].countFactor = 0.5f;  c.difficultyScale[0].startCrystals = 120; c.difficultyScale[0].rewardFactor = 1.1f;
            c.difficultyScale[1].countFactor = 0.65f; c.difficultyScale[1].startCrystals = 90;  c.difficultyScale[1].rewardFactor = 1.1f;
            c.difficultyScale[2].countFactor = 0.7f;  c.difficultyScale[2].startCrystals = 70;  c.difficultyScale[2].rewardFactor = 1.1f;
            return c;
        }

        static RulesConfig Q102Numbers()
        {
            var c = Q104Numbers();
            c.riftChartMode = RiftChartMode.Fixed;      // the four directed pairs of GDD §03
            c.riftDurationS = 6f;
            c.coreAttackEnabled = false;
            c.killBounty = 3;
            c.difficultyScale[0].startCrystals = 160;
            c.difficultyScale[1].startCrystals = 150;
            c.difficultyScale[2].startCrystals = 130;
            return c;
        }
    }
}
