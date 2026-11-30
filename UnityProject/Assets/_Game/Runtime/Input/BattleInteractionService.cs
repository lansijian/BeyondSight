// The semantic actions of the battle, and the one place that says which key gives which of them.
//
// The battle adapter used to read the keys itself, one Input.GetKeyDown after another. It now reads a
// frame of actions: BattleInteractionService.Capture() asks the source in use which actions are given
// this frame, and the adapter only acts on them. A device source can give the same actions by other
// means (a pinch for a click, a gesture for "confirm") without the adapter knowing: that is the seam
// between the game and any input device.
//
// The mapping is the one the game has had: nothing was moved.
using UnityEngine;

namespace BeyondSight
{
    public enum BattleAction
    {
        SelectGuard0,     // key 1: the bolt guard
        SelectGuard1,     // key 2: the piercer
        SelectGuard2,     // key 3: the frost guard
        Cancel,           // Esc: let go of a drag, or cancel the selection
        Confirm,          // Enter: confirm a placement (the upgrade panel reads Enter and the digits itself)
        BeginWave,        // Space: begin the next wave
        ActivateRift,     // R: open the chosen rift link
        Pause,            // P
        Mute              // M
    }

    /// <summary>The actions given in one frame.</summary>
    public readonly struct BattleActionFrame
    {
        public readonly bool SelectGuard0, SelectGuard1, SelectGuard2, Cancel, Confirm, BeginWave, ActivateRift, Pause, Mute;

        internal BattleActionFrame(bool g0, bool g1, bool g2, bool cancel, bool confirm, bool beginWave, bool activateRift, bool pause, bool mute)
        {
            SelectGuard0 = g0; SelectGuard1 = g1; SelectGuard2 = g2; Cancel = cancel; Confirm = confirm;
            BeginWave = beginWave; ActivateRift = activateRift; Pause = pause; Mute = mute;
        }

        public bool Holds(BattleAction action)
        {
            switch (action)
            {
                case BattleAction.SelectGuard0: return SelectGuard0;
                case BattleAction.SelectGuard1: return SelectGuard1;
                case BattleAction.SelectGuard2: return SelectGuard2;
                case BattleAction.Cancel: return Cancel;
                case BattleAction.Confirm: return Confirm;
                case BattleAction.BeginWave: return BeginWave;
                case BattleAction.ActivateRift: return ActivateRift;
                case BattleAction.Pause: return Pause;
                case BattleAction.Mute: return Mute;
                default: return false;
            }
        }
    }

    public static class BattleInteractionService
    {
        /// <summary>The actions of this frame, read from the source in use (InputRouter.Source).</summary>
        public static BattleActionFrame Capture() => Capture(InputRouter.Source);

        /// <summary>The actions a source gives right now. A source only has to answer the questions it is asked here.</summary>
        public static BattleActionFrame Capture(IBattleInputSource source)
        {
            bool cancel = source.GetKeyDown(KeyCode.Escape);
            bool confirm = source.GetKeyDown(KeyCode.Return) || source.GetKeyDown(KeyCode.KeypadEnter);
            return new BattleActionFrame(
                source.GetKeyDown(KeyCode.Alpha1),
                source.GetKeyDown(KeyCode.Alpha2),
                source.GetKeyDown(KeyCode.Alpha3),
                cancel, confirm,
                source.GetKeyDown(KeyCode.Space),
                source.GetKeyDown(KeyCode.R),
                source.GetKeyDown(KeyCode.P),
                source.GetKeyDown(KeyCode.M));
        }

        /// <summary>The key that gives an action on a keyboard. What a simulated or device source presses to give it.</summary>
        public static KeyCode KeyFor(BattleAction action)
        {
            switch (action)
            {
                case BattleAction.SelectGuard0: return KeyCode.Alpha1;
                case BattleAction.SelectGuard1: return KeyCode.Alpha2;
                case BattleAction.SelectGuard2: return KeyCode.Alpha3;
                case BattleAction.Cancel: return KeyCode.Escape;
                case BattleAction.Confirm: return KeyCode.Return;
                case BattleAction.BeginWave: return KeyCode.Space;
                case BattleAction.ActivateRift: return KeyCode.R;
                case BattleAction.Pause: return KeyCode.P;
                case BattleAction.Mute: return KeyCode.M;
                default: return KeyCode.None;
            }
        }
    }
}
