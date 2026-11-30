// M6-T2 (GDD §13): save DTO + pure snapshot/validation ops. Pure C#: no UnityEngine,
// no IO — disk persistence lives in Battle.SaveBridge; the rules core never touches disk.
//
// GDD §13 contract implemented here:
//  - the save carries schema_version, content_version, run_id, seed, wave_index,
//    economy, unit configuration (guard slots/types) and the upgrade set
//  - first version saves ONLY at prep safe points — no in-flight projectiles, no live
//    enemies (those are never captured and never restored)
//  - load validates versions; old data must never silently overwrite new rules
//    (SaveBridge keeps a mismatched/corrupt file as save.json.bak-<ticks> and refuses)
//  - no engine object references, no identity data of any kind
//
// Determinism: nothing here draws randomness or mutates GameState. savedUtcTicks is
// wall-clock METADATA only — it is never fed back into the simulation.
using System;
using System.Collections.Generic;

namespace BeyondSight.Core.Rules
{
    /// <summary>Prep-safe-point save payload. Plain public fields so JsonUtility can
    /// serialize it; the version consts are the authoritative format identity.</summary>
    [Serializable]
    public sealed class SaveData
    {
        // Bump SchemaVersion on ANY field-layout change; bump ContentVersion when a
        // rules/content update invalidates old runs. Validate() compares against these.
        public const int SchemaVersion = 4;   // v4 = all 26 upgrade flags (bool[27], 2026-11-27); v3 = +upgradeTaken and twelve flags; v2 = +slotUnlockMask
        public const string ContentVersion = "v11-27";

        public int schemaVersion = SchemaVersion;
        public string contentVersion = ContentVersion;
        public string runId;
        public int seed;
        public int waveIndex;        // waves fully cleared (0 = fresh prep before wave 1)
        public int phaseSerial;      // Prep<->Wave transition counter at save time
        public int coreHp;
        public int crystals;
        public int riftEnergy;
        public int[] guardSlots;     // occupied slot indices, parallel to guardTypes
        public int[] guardTypes;     // indices into RulesConfig.guards
        public bool[] upgrades = new bool[GameState.UpgradeCount + 1]; // index = upgrade id 1..26 (GameState.UpgradeNames); [0] unused
        public int slotUnlockMask = (1 << Battlefield.Slots.Length) - 1;  // V10 S26: bit i = placement slot i unlocked
        public bool upgradeTaken;    // 2026-11-27: the upgrade on offer in this prep was already taken
        public long savedUtcTicks;   // DateTime.UtcNow.Ticks when the snapshot was taken
    }

    /// <summary>Pure snapshot + validation. No IO, no randomness, no state mutation.</summary>
    public static class SaveOps
    {
        /// <summary>Capture the current state as a prep-safe-point DTO. The caller
        /// (SaveBridge.WritePrepSave) gates Phase==Prep &amp;&amp; Result==Running; this
        /// method itself is an unconditional read so tests can snapshot any state.</summary>
        public static SaveData Snapshot(GameState gs)
        {
            if (gs == null) throw new ArgumentNullException(nameof(gs));
            var slots = new List<int>();
            var types = new List<int>();
            for (int s = 0; s < gs.Guards.Length; s++)
            {
                var g = gs.Guards[s];
                if (g == null) continue;   // empty slot; dead guards stay saved (prep rebuilds them)
                slots.Add(s);
                types.Add(g.type);
            }
            var up = new bool[GameState.UpgradeCount + 1];
            // all twelve since 2026-11-27 (uids 3, 5, 6 and 12 stayed false before: their flags were not written), and
            // the fourteen of the same evening: those are in the numbers, which the ids bring back
            for (int id = 1; id < GameState.UpgradeNames.Length; id++) up[id] = gs.HasUpgrade(id);
            int mask = 0;
            for (int s = 0; s < gs.SlotUnlocked.Length; s++) if (gs.SlotUnlocked[s]) mask |= 1 << s;
            return new SaveData
            {
                runId = gs.RunId,
                seed = gs.Seed,
                waveIndex = gs.WaveIndex,
                phaseSerial = gs.PhaseSerial,
                coreHp = gs.CoreHp,
                crystals = gs.Crystals,
                riftEnergy = gs.RiftEnergy,
                guardSlots = slots.ToArray(),
                guardTypes = types.ToArray(),
                upgrades = up,
                slotUnlockMask = mask,
                upgradeTaken = !gs.UpgradeChoiceOpen,
                savedUtcTicks = DateTime.UtcNow.Ticks,
            };
        }

        /// <summary>null = ok; otherwise a short machine-greppable refusal reason.
        /// Config-independent checks only (schema/content identity + structural sanity);
        /// GameState.ApplyPrepSnapshot adds the Config-range gates on top.</summary>
        public static string Validate(SaveData d)
        {
            if (d == null) return "null save";
            if (d.schemaVersion != SaveData.SchemaVersion)
                return "schema mismatch: save=" + d.schemaVersion + " expected=" + SaveData.SchemaVersion;
            if (d.contentVersion != SaveData.ContentVersion)
                return "content mismatch: save=" + (d.contentVersion ?? "<null>") + " expected=" + SaveData.ContentVersion;
            if (string.IsNullOrEmpty(d.runId)) return "missing runId";
            if (d.waveIndex < 0) return "negative waveIndex";
            if (d.phaseSerial < 0) return "negative phaseSerial";
            if (d.coreHp < 0) return "negative coreHp";
            if (d.crystals < 0) return "negative crystals";
            if (d.riftEnergy < 0) return "negative riftEnergy";
            if (d.guardSlots == null || d.guardTypes == null) return "missing guard arrays";
            if (d.guardSlots.Length != d.guardTypes.Length) return "guard array length mismatch";
            if (d.guardSlots.Length > Battlefield.Slots.Length) return "too many guard slots: " + d.guardSlots.Length;
            // one entry per slot of the battlefield (the count is Battlefield's since 2026-11-27, not a written 6)
            var seen = new bool[Battlefield.Slots.Length];
            for (int i = 0; i < d.guardSlots.Length; i++)
            {
                int s = d.guardSlots[i];
                if (s < 0 || s >= Battlefield.Slots.Length) return "guard slot out of range: " + s;
                if (seen[s]) return "duplicate guard slot: " + s;
                seen[s] = true;
                if (d.guardTypes[i] < 0) return "negative guard type: " + d.guardTypes[i];
            }
            if (d.upgrades == null || d.upgrades.Length != GameState.UpgradeCount + 1)
                return "upgrades must be bool[" + (GameState.UpgradeCount + 1) + "]";
            int maskMax = Battlefield.Slots.Length >= 31 ? int.MaxValue : (1 << Battlefield.Slots.Length) - 1;
            if (d.slotUnlockMask < 0 || d.slotUnlockMask > maskMax) return "slotUnlockMask out of range: " + d.slotUnlockMask;
            if (d.savedUtcTicks <= 0) return "missing savedUtcTicks";
            return null;
        }
    }
}
