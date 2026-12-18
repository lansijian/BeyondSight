// Semantic commands. Input adapters translate device events into these; they never
// touch economy or combat state directly (GDD §10 command table / engineering ADR).
namespace BeyondSight.Core.Rules
{
    public enum CommandType
    {
        None,
        SelectGuardType,   // payloadA = guard type index 0..2
        PreviewPlacement,  // payloadA = slot index 0..5
        ConfirmPlacement,
        CancelSelection,
        SelectRiftEntry,   // payloadA = node index
        SelectRiftExit,    // payloadA = node index
        ActivateRift,
        BeginWave,
        Recenter,          // presentation-level; logged only
        MoveGuard,         // M6 U08: prep relocation, payloadA = from slot, payloadB = to slot
        UnlockSlot,        // V10 S26 加满放塔位置: payloadA = slot index to buy open
        ChooseUpgrade,     // 2026-11-27 波次强化: payloadA = upgrade id 1..12, one of those on offer in the prep
        SealRift
    }

    public struct GameCommand
    {
        public CommandType type;
        public string runId;      // idempotency key part 1
        public int phaseId;       // idempotency key part 2 (phase serial when issued)
        public string commandId;  // idempotency key part 3 (unique per logical action)
        public int payloadA;
        public int payloadB;      // M6: second operand (MoveGuard target slot); 0 otherwise
    }

    public static class CommandFactory
    {
        private static int _autoSerial;

        /// <summary>Creates a command with a fresh unique commandId (device-originated action).</summary>
        public static GameCommand Create(CommandType type, string runId, int phaseId, int payloadA = 0, int payloadB = 0)
        {
            _autoSerial++;
            return new GameCommand
            {
                type = type,
                runId = runId,
                phaseId = phaseId,
                commandId = "cmd-" + runId + "-" + phaseId + "-" + _autoSerial + "-" + System.Guid.NewGuid().ToString("N").Substring(0, 8),
                payloadA = payloadA,
                payloadB = payloadB
            };
        }
    }
}
