// What the spatial interface (BeyondSight.Ar) may ask of the battle and make it do (AR03, 2026-11-30).
//
// The interface never touches the rules: every order goes through Send, like the PC interface's, so the
// rules decide what is legal and what it costs; what is refused comes back as the reason the PC shows.
// This file adds no rule and changes no number.
using System.Collections.Generic;
using BeyondSight.Core.Rules;
using UnityEngine;

namespace BeyondSight.Battle
{
    public sealed class ArGuardInfo
    {
        public int Index;
        public string Name;
        public int Cost;
        public string Text;
        public bool Affordable;
    }

    public sealed class ArSlotInfo
    {
        public bool Unlocked;
        public bool Occupied;
        public int GuardType;
        public float Hp01;
        public int UnlockCost;
    }

    public sealed class ArRiftInfo
    {
        public int Cost, Incoming;
        public string Action;
        public int Entry;
        public int Exit;
        public string EntryName;
        public string ExitName;
        public bool Permitted;
        public bool Ready;
        public string Why;
    }

    public sealed class ArUpgradeInfo
    {
        public int Id;
        public string Name;
        public string School;
        public string Text;
    }

    /// <summary>What the battle is, for the interface: a copy, safe to keep for a frame.</summary>
    public sealed class ArSnapshot
    {
        public RunPhase Phase;
        public int Wave, WaveCount;
        public int CoreHp, CoreMaxHp;
        public int Crystals, RiftEnergy, RiftEnergyMax;
        public bool Paused, BossPending, BossActive;
        public float Time;   // the rules' clock
        public int EnemiesAlive;
        public float BossHp01;
        public RunResult Result;
        public string ResultText;
        public int SelectedGuard, PendingSlot;
        public int RiftEntry, RiftExit;
        public bool LinkActive, CanSeal;
        public float LinkLeft, LinkCooldownLeft;
        public int RiftCost;
        /// <summary>The entry of the link the game's own scripted player would open now (the one enemies are at), -1 when none is due.</summary>
        public int SuggestedRift = -1;
        public float RiftDuration, RiftCooldown;
        public ArGuardInfo[] Guards;
        public ArSlotInfo[] Slots;
        public ArRiftInfo[] Rifts;
        public List<ArUpgradeInfo> Upgrades;
        public bool UpgradeOpen;
        public int Kills, Redirects, GuardsLost;
        public string Toast;

        public bool Running => Result == RunResult.Running && Phase != RunPhase.Finished;
        public bool Finished => Result != RunResult.Running || Phase == RunPhase.Finished;
    }

    public sealed partial class BattleController
    {
        static BattleController _live;
        static bool _liveSought;

        /// <summary>The battle of the game that is running; null when none is.</summary>
        public static BattleController Live
        {
            get
            {
                if (_live == null)
                {
                    _live = FindObjectOfType<BattleController>();
                    _liveSought = _live != null;
                }
                return _live;
            }
        }

        public ArSnapshot ArSnapshot()
        {
            GameState s = _state;
            var config = s.Config;
            var snapshot = new ArSnapshot
            {
                Phase = s.Phase,
                Wave = s.WaveIndex,
                WaveCount = config.waves.Length,
                CoreHp = s.CoreHp,
                CoreMaxHp = config.coreHp,
                Crystals = s.Crystals,
                RiftEnergy = s.RiftEnergy,
                RiftEnergyMax = config.riftEnergyMax,
                Paused = _paused,
                Time = s.Time,
                EnemiesAlive = s.Enemies.Count,
                BossPending = s.BossPending,
                BossActive = s.BossActive,
                BossHp01 = s.BossMaxHp > 0f ? Mathf.Clamp01(s.BossHp / s.BossMaxHp) : 0f,
                Result = s.Result,
                ResultText = s.Result == RunResult.Running ? "" : Localize(s.ResultReason),
                SelectedGuard = s.SelectedGuardType,
                PendingSlot = s.PendingSlot,
                RiftEntry = s.RiftEntryPreview,
                RiftExit = s.RiftExitPreview,
                LinkActive = s.LinkActive, CanSeal = s.SealRiftBlockReason() == null,
                LinkLeft = s.LinkActive ? Mathf.Max(0f, s.LinkActiveUntil - s.Time) : 0f,
                LinkCooldownLeft = Mathf.Max(0f, s.LinkReadyAt - s.Time),
                RiftCost = config.riftCost,
                SuggestedRift = SuggestedLink(s),
                RiftDuration = config.riftDurationS,
                RiftCooldown = config.riftCooldownS,
                UpgradeOpen = _upgrade.IsOpen,
                Toast = Time.time < _toastUntil && !string.IsNullOrEmpty(_toast) ? _toast : null,
            };
            snapshot.Guards = new ArGuardInfo[config.guards.Length];
            for (int i = 0; i < config.guards.Length; i++)
            {
                var g = config.guards[i];
                snapshot.Guards[i] = new ArGuardInfo
                {
                    Index = i, Name = g.name, Cost = g.cost, Affordable = s.Crystals >= g.cost,
                    Text = g.aoeRadius > 0f ? "群攻 射程" + g.range.ToString("0.0")
                        : g.armorIgnoredFraction > 0f ? "破甲 射程" + g.range.ToString("0.0")
                        : "减速" + Mathf.RoundToInt(g.slowFraction * 100f) + "% 射程" + g.range.ToString("0.0"),
                };
            }
            snapshot.Slots = new ArSlotInfo[s.SlotUnlocked.Length];
            for (int i = 0; i < snapshot.Slots.Length; i++)
            {
                var guard = s.Guards[i];
                float max = config.guardMaxHp;
                snapshot.Slots[i] = new ArSlotInfo
                {
                    Unlocked = s.SlotUnlocked[i],
                    Occupied = guard != null,
                    GuardType = guard != null ? guard.type : -1,
                    Hp01 = guard != null && max > 0f ? Mathf.Clamp01(guard.hp / max) : 0f,
                    UnlockCost = config.SlotUnlockCost(i),
                };
            }
            snapshot.Rifts = new ArRiftInfo[s.LinkCount];
            for (int i = 0; i < snapshot.Rifts.Length; i++)
            {
                s.GetLink(i, out int entry, out int exit);
                // Whether a link may be opened is the rules' own verdict for this wave's chart (the fixed table of pairs is one chart mode only).
                bool permitted = exit >= 0 && s.IsLinkAllowed(entry, exit);
                string why = "";
                if (s.Phase != RunPhase.Wave) why = "潮汐中开启";
                else if (s.LinkActive) why = "联结进行中";
                else if (Mathf.Max(0f, s.LinkReadyAt - s.Time) > 0f) why = "冷却中 " + Mathf.CeilToInt(Mathf.Max(0f, s.LinkReadyAt - s.Time)) + " 秒";
                else if (!permitted) why = "这两座门不相连";
                else if (s.RiftEnergy < s.LinkCost(entry)) why = "裂隙能量不足";
                snapshot.Rifts[i] = new ArRiftInfo
                {
                    Entry = entry, Exit = exit,
                    Cost = s.LinkCost(entry), Action = LinkAction(entry, exit), Incoming = Approaching(entry),
                    EntryName = GateTitle(entry), ExitName = GateTitle(exit),
                    Permitted = permitted, Ready = why == "", Why = why,
                };
            }
            snapshot.Upgrades = new List<ArUpgradeInfo>();
            if (_upgrade.IsOpen)
                foreach (var card in _upgrade.Offers)
                    if (card != null)
                        snapshot.Upgrades.Add(new ArUpgradeInfo { Id = card.id, Name = card.name, School = card.school, Text = card.text });
            snapshot.Kills = CountLog(BeyondSight.Core.Rules.EventType.EnemyKilled);
            snapshot.Redirects = CountLog(BeyondSight.Core.Rules.EventType.RiftRedirected);
            snapshot.GuardsLost = CountLog(BeyondSight.Core.Rules.EventType.GuardDestroyed);
            return snapshot;
        }

        // What the scripted player of the PC game does about rifts (BattleController.AutoPlay), read for a player of
        // the spatial interface: the link it would open now, as an entry node; -1 when it would open none.
        int SuggestedLink(GameState s)
        {
            if (s.Phase != RunPhase.Wave || s.LinkActive || s.Time < s.LinkReadyAt || s.RiftEnergy < s.Config.riftCost) return -1;
            int pick = PickAutoLink();
            if (pick < 0) return -1;
            s.GetLink(pick, out int entry, out int exit);
            return entry;
        }

        int CountLog(BeyondSight.Core.Rules.EventType type)
        {
            int n = 0;
            foreach (var e in _state.Log.Events) if (e.type == type) n++;
            return n;
        }

        // ---- orders: all through Send ----

        public bool ArSelectGuard(int type) => Send(CommandType.SelectGuardType, type);

        /// <summary>Sets a guard of a type on a slot: the three commands the PC sends, one after the other.</summary>
        public bool ArDeploy(int type, int slot)
        {
            if (!Send(CommandType.SelectGuardType, type)) return false;
            if (!Send(CommandType.PreviewPlacement, slot)) { Send(CommandType.CancelSelection); return false; }
            return Send(CommandType.ConfirmPlacement);
        }

        public bool ArUnlockSlot(int slot) => Send(CommandType.UnlockSlot, slot);

        public void ArCancel()
        {
            if (_state.PendingSlot >= 0 || _state.RiftEntryPreview >= 0 || _state.RiftExitPreview >= 0)
                Send(CommandType.CancelSelection);
        }

        public void ArSeal() => Send(CommandType.SealRift);

        public bool ArOpenRift(int entry, int exit)
        {
            if (!Send(CommandType.SelectRiftEntry, entry)) return false;
            if (!Send(CommandType.SelectRiftExit, exit)) { Send(CommandType.CancelSelection); return false; }
            return Send(CommandType.ActivateRift);
        }

        public bool ArBeginWave() => Send(CommandType.BeginWave);

        public bool ArSetPaused(bool on)
        {
            if (_state.Result != RunResult.Running || _upgrade.IsOpen || _settings.IsOpen) return false;
            _paused = on;
            return true;
        }

        public void ArRestart() => NewRun();

        /// <summary>Takes a card on offer through the panel's own way (it closes, and what follows a card follows).</summary>
        public bool ArChooseUpgrade(int id)
        {
            if (!_upgrade.IsOpen || _upgrade.Offers == null) return false;
            for (int i = 0; i < _upgrade.Offers.Count; i++) if (_upgrade.Offers[i] != null && _upgrade.Offers[i].id == id) return _upgrade.Take(i);
            return false;
        }

        public void ArSkipUpgrade()
        {
            if (_upgrade.IsOpen) _upgrade.TakeNothing();
        }
    }
}
