// What the player chose, and wants to find again at the next start (2026-11-29, the Polish Phase).
//
// Until now nothing a player set was kept, and the only two things that could be set were set by launch
// arguments: the window (-screen-width/-height/-fullscreen) and the quality level (-bsQuality). The game opened as
// a 1920x1080 window that could not be resized (ProjectSettings: fullscreenMode 3, resizableWindow 0), on a
// 2560x1600 screen, with the interface at 1.2 times its design size. The player asked for the game to open
// full screen, and for what a player chooses (display mode, resolution, quality, volumes) to be saved and not to
// be overwritten at every start by an evidence switch or a default.
//
// The choices live in one small JSON file next to the Player's other data (Application.persistentDataPath), so
// that every build of the game reads the same choices. The file is read only in a player's launch: a launch that
// asks for evidence (-bsShotDir) neither reads it nor writes it, so no capture can depend on what the player
// chose, and no evidence switch can change what the player will see next time (DisplaySetup).
//
// This part is pure data: no engine object, so that the tests can make one, change it and read it back
// (Tests/EditMode/GameSettingsTests.cs).
using System;

namespace BeyondSight.Boot
{
    [Serializable]
    public sealed class SettingsData
    {
        public int version = 1;

        // Display. mode: 0 borderless full screen, 1 window. (2 "maximized" and 3 "exclusive" were asked for on
        // 2026-11-29 for the check of the modes; on this Player both came out as the borderless full screen - the
        // flip-model swap chain of the project - so they are not offered, and a file that holds one of them opens
        // borderless: Evidence/Q166_full_maximized, Q166_full_exclusive.)
        // width/height: the window's size in pixels for the window mode (0: the player has not chosen one).
        public int mode = 0;
        public int width = 0, height = 0;
        // The quality level by its number in QualitySettings.names (0 Very Low .. 5 Ultra in this project); -1: not chosen,
        // and the game uses the level the project names for the platform.
        public int quality = -1;

        // Sound, 0..1, all at 1 = the mix as designed (BattleSound.BusGainBase). What each one moves is said at
        // BattleSound.ApplyVolumes.
        public float master = 1f, music = 1f, battle = 1f, ui = 1f, ambient = 1f;

        // The camera: "reduced motion" keeps the damped moves of the tactical camera shorter and turns the shakes off.
        public bool reduceMotion = false;

        /// <summary>
        /// Brings every value into the range it is read in. A file written by an earlier version, or edited by hand,
        /// can hold anything; a number outside its range would be a division by zero or an index into nothing.
        /// </summary>
        public void Clamp()
        {
            if (mode < 0 || mode > 3) mode = 0;
            if (mode == 2 || mode == 3) mode = 0;      // maximized and exclusive are the borderless full screen on this Player
            if (width < 320 || width > 16384 || height < 200 || height > 16384) { width = 0; height = 0; }
            if (quality < -1 || quality > 63) quality = -1;
            master = Clamp01(master); music = Clamp01(music); battle = Clamp01(battle); ui = Clamp01(ui); ambient = Clamp01(ambient);
            // A NaN or an infinity would pass every comparison above and then poison every gain it is multiplied into.
            if (float.IsNaN(master) || float.IsInfinity(master)) master = 1f;
            if (float.IsNaN(music) || float.IsInfinity(music)) music = 1f;
            if (float.IsNaN(battle) || float.IsInfinity(battle)) battle = 1f;
            if (float.IsNaN(ui) || float.IsInfinity(ui)) ui = 1f;
            if (float.IsNaN(ambient) || float.IsInfinity(ambient)) ambient = 1f;
        }

        static float Clamp01(float f) => f < 0f ? 0f : f > 1f ? 1f : f;

        public SettingsData Copy() => (SettingsData)MemberwiseClone();

        public bool SameDisplay(SettingsData o) => o != null && mode == o.mode && width == o.width && height == o.height && quality == o.quality;

        public bool SameSound(SettingsData o) => o != null && master == o.master && music == o.music && battle == o.battle && ui == o.ui && ambient == o.ambient;

        /// <summary>One line for the log and for a capture's metadata.</summary>
        public string Describe() =>
            "mode=" + mode + " window=" + width + "x" + height + " quality=" + quality +
            " volumes master=" + master.ToString("0.##") + " music=" + music.ToString("0.##") + " battle=" + battle.ToString("0.##") +
            " ui=" + ui.ToString("0.##") + " ambient=" + ambient.ToString("0.##") + " reducedMotion=" + reduceMotion;
    }

    public static class GameSettings
    {
        public const string FileName = "settings.json";

        public static string Path => System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, FileName);

        /// <summary>
        /// The text of the file, or null when there is none, it cannot be read, or it is not what this game writes.
        /// Nothing here throws at the player: a damaged file means the defaults, and the next save replaces it.
        /// </summary>
        public static string ReadText()
        {
            try
            {
                string p = Path;
                return System.IO.File.Exists(p) ? System.IO.File.ReadAllText(p) : null;
            }
            catch (Exception e) { UnityEngine.Debug.Log("[SETTINGS] could not read " + Path + ": " + e.Message); return null; }
        }

        /// <summary>The choices in a text, or null when the text holds none that can be used.</summary>
        public static SettingsData Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            SettingsData d;
            try { d = UnityEngine.JsonUtility.FromJson<SettingsData>(json); }
            catch (Exception e) { UnityEngine.Debug.Log("[SETTINGS] the settings file is not understood (" + e.Message + "); starting from the defaults"); return null; }
            if (d == null) return null;
            d.Clamp();
            return d;
        }

        public static string ToJson(SettingsData d) => UnityEngine.JsonUtility.ToJson(d, true);

        /// <summary>
        /// Writes the choices. The file is written whole: the new text goes to a second file first and takes the
        /// first one's place, so that a write cut short (the power, a killed Player) leaves the old choices and not
        /// half of the new ones. Returns false, and nothing is thrown, when it could not be written.
        /// </summary>
        public static bool Save(SettingsData d)
        {
            try
            {
                d.Clamp();
                string p = Path, temp = p + ".new";
                System.IO.File.WriteAllText(temp, ToJson(d));
                if (System.IO.File.Exists(p)) System.IO.File.Replace(temp, p, null);
                else System.IO.File.Move(temp, p);
                return true;
            }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[SETTINGS] could not save " + Path + ": " + e.Message); return false; }
        }
    }
}
