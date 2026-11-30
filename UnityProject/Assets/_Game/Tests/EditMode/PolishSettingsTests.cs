// The player's settings and the tactical camera (2026-11-29, the Polish Phase). These call the runtime assembly.
//
// What is fixed here: the choices survive the file and come back into range whatever it holds; the volumes reach the
// buses the way the panel says; the home of the camera rig is the game camera as it was locked on 2026-11-27 (so
// that nothing of the framing changes for a player who never touches the camera); the field of view keeps the width
// of the field on a narrower screen; and the rig's bounds hold.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using BeyondSight.Boot;
using BeyondSight.Battle;

namespace BeyondSight.Tests
{
    public class PolishSettingsTests
    {
        [Test]
        public void ChoicesSurviveTheFileAndTheDefaultsAreTheOnesAFirstLaunchOpensWith()
        {
            var d = new SettingsData { mode = (int)DisplaySetup.Mode.Window, width = 2048, height = 1280, quality = 3, battle = 0.5f, reduceMotion = true };
            var back = GameSettings.Parse(GameSettings.ToJson(d));
            Assert.IsNotNull(back);
            Assert.IsTrue(d.SameDisplay(back));
            Assert.IsTrue(d.SameSound(back));
            Assert.AreEqual(true, back.reduceMotion);

            var first = new SettingsData();
            Assert.AreEqual((int)DisplaySetup.Mode.Borderless, first.mode, "a first launch opens borderless full screen");
            Assert.AreEqual(0, first.width, "and at the desktop's size, not a chosen one");
            Assert.AreEqual(-1, first.quality, "at the quality the project names for the platform");
            Assert.AreEqual(1f, first.battle); Assert.AreEqual(1f, first.ui); Assert.AreEqual(1f, first.ambient); Assert.AreEqual(1f, first.master);
        }

        [Test]
        public void AFileThatHoldsNothingUsable_GivesTheDefaultsNotAnError()
        {
            Assert.IsNull(GameSettings.Parse(null));
            Assert.IsNull(GameSettings.Parse(""));
            Assert.IsNull(GameSettings.Parse("{ this is not json"));
            Assert.IsNotNull(GameSettings.Parse("{}"), "an empty object is a file with every choice missing: the defaults");
            var d = GameSettings.Parse("{}");
            Assert.AreEqual((int)DisplaySetup.Mode.Borderless, d.mode);
        }

        [Test]
        public void WhateverTheFileHolds_ComesBackIntoRange()
        {
            var d = GameSettings.Parse("{\"mode\": 77, \"width\": 12, \"height\": 99999, \"quality\": 400, \"master\": 7, \"battle\": -3, \"ui\": 0.5, \"ambient\": 0.25, \"music\": 0.1}");
            Assert.IsNotNull(d);
            Assert.AreEqual(0, d.mode, "no such mode: the first one");
            Assert.AreEqual(0, d.width); Assert.AreEqual(0, d.height, "a size that is no window: not chosen");
            Assert.AreEqual(-1, d.quality);
            Assert.AreEqual(1f, d.master); Assert.AreEqual(0f, d.battle);
            Assert.AreEqual(0.5f, d.ui); Assert.AreEqual(0.25f, d.ambient);
            d.width = 4000; d.height = 1000; d.quality = 5; d.Clamp();
            Assert.AreEqual(4000, d.width); Assert.AreEqual(5, d.quality, "what is in range is left alone");
        }

        [Test]
        public void AChoiceMadeOfNotANumber_DoesNotReachAGain()
        {
            var d = new SettingsData { master = float.NaN, battle = float.PositiveInfinity };
            d.Clamp();
            Assert.AreEqual(1f, d.master, "not a number: the default");
            Assert.AreEqual(1f, d.battle, "infinite: the default");
            Assert.IsFalse(float.IsNaN(d.master) || float.IsInfinity(d.battle));
        }

        [Test]
        public void Volumes_ReachTheBusesAsThePanelSays()
        {
            try
            {
                var all = new SettingsData();
                BattleSound.ApplyVolumes(all);
                CollectionAssert.AreEqual(BattleSound.BusGainBase, BattleSound.BusGain, "all at one is the mix as designed");

                var half = new SettingsData { master = 0.7071f, battle = 1f, ui = 1f, ambient = 1f };
                BattleSound.ApplyVolumes(half);
                for (int b = 0; b < BattleSound.BusGain.Length; b++)
                    Assert.AreEqual(BattleSound.BusGainBase[b] * 0.5f, BattleSound.BusGain[b], 1e-4f, "the master moves every bus (bus " + b + ")");

                var quiet = new SettingsData { battle = 0.5f, ui = 0.25f, ambient = 0f, music = 0f };
                BattleSound.ApplyVolumes(quiet);
                Assert.AreEqual(BattleSound.BusGainBase[(int)BattleSound.Bus.Sfx] * 0.25f, BattleSound.BusGain[(int)BattleSound.Bus.Sfx], 1e-5f, "battle: the weapons");
                Assert.AreEqual(BattleSound.BusGainBase[(int)BattleSound.Bus.Stinger] * 0.25f, BattleSound.BusGain[(int)BattleSound.Bus.Stinger], 1e-5f, "battle: the gongs and horns");
                Assert.AreEqual(BattleSound.BusGainBase[(int)BattleSound.Bus.Rift] * 0.25f, BattleSound.BusGain[(int)BattleSound.Bus.Rift], 1e-5f, "battle: the rift");
                Assert.AreEqual(BattleSound.BusGainBase[(int)BattleSound.Bus.Ui] * 0.0625f, BattleSound.BusGain[(int)BattleSound.Bus.Ui], 1e-6f, "ui: the interface, squared");
                Assert.AreEqual(0f, BattleSound.BusGain[(int)BattleSound.Bus.Ambience], "ambient off: the wind is silent");
            }
            finally { BattleSound.ApplyVolumes(new SettingsData()); }
        }

        [Test]
        public void Sizes_AreEachOnce_AtTheirHighestRate_LargestFirst()
        {
            var all = new List<DisplaySetup.Size>
            {
                new DisplaySetup.Size { width = 1920, height = 1080, hz = 60 }, new DisplaySetup.Size { width = 2560, height = 1600, hz = 60 },
                new DisplaySetup.Size { width = 1920, height = 1080, hz = 165 }, new DisplaySetup.Size { width = 2560, height = 1600, hz = 165 },
                new DisplaySetup.Size { width = 2560, height = 1440, hz = 59 }, new DisplaySetup.Size { width = 320, height = 200, hz = 60 },
                new DisplaySetup.Size { width = 1280, height = 720, hz = 60 },
            };
            var list = DisplaySetup.Distinct(all);
            Assert.AreEqual(4, list.Count, "each size once, and the 320x200 left out");
            Assert.AreEqual("2560×1600", list[0].ToString()); Assert.AreEqual(165, list[0].hz);
            Assert.AreEqual("2560×1440", list[1].ToString(), "of one width, the taller first");
            Assert.AreEqual(165, list[2].hz, "the 1920x1080 at its highest rate");
            Assert.AreEqual("1280×720", list[3].ToString());
        }

        // ---------------------------------------------------------------- the tactical camera

        [Test]
        public void TheHomeOfTheRig_IsTheCameraOf20261127()
        {
            float p = TacticalCamera.HomePitch * Mathf.Deg2Rad;
            Vector3 where = TacticalCamera.HomeFocus + new Vector3(0f, Mathf.Sin(p), -Mathf.Cos(p)) * TacticalCamera.HomeDistance;
            Vector3 old = new Vector3(0f, 30f, -50f);
            Assert.Less((where - old).magnitude, 0.01f, "the camera's place: " + where.ToString("0.####"));

            Vector3 forward = (TacticalCamera.HomeFocus - where).normalized;
            Vector3 oldForward = new Vector3(0f, -40.9f, 91.9f).normalized;
            Assert.Greater(Vector3.Dot(forward, oldForward), 0.99999f, "the way it looks");
            Assert.AreEqual(41.4f, TacticalCamera.FovFor(16f / 9f), "on 16:9 the old field of view, exactly");
        }

        [Test]
        public void OnANarrowerScreen_TheFieldKeepsItsWidth_AndOnAWideOne_NothingChanges()
        {
            float wide = TacticalCamera.FovFor(21f / 9f), nine = TacticalCamera.FovFor(16f / 9f), ten = TacticalCamera.FovFor(16f / 10f);
            Assert.AreEqual(TacticalCamera.HomeFov, wide);
            Assert.AreEqual(TacticalCamera.HomeFov, nine);
            Assert.Greater(ten, nine, "16:10 is narrower than the framing: a little more is seen above and below");
            Assert.Less(ten, nine + 1.5f, "and only a little");

            // Below the narrowest framed aspect, the width that 16:9 sees at 41.4 stays in frame: tan(half the vertical angle) times the aspect is fixed.
            float want = Mathf.Tan(TacticalCamera.HomeFov * 0.5f * Mathf.Deg2Rad) * 1.635f;
            foreach (float aspect in new[] { 16f / 10f, 3f / 2f, 4f / 3f, 5f / 4f })
            {
                float half = Mathf.Tan(TacticalCamera.FovFor(aspect) * 0.5f * Mathf.Deg2Rad) * aspect;
                Assert.AreEqual(want, half, 1e-4f, "aspect " + aspect);
            }
            Assert.AreEqual(TacticalCamera.HomeFov, TacticalCamera.FovFor(0f), "no screen at all: the default");
            Assert.AreEqual(TacticalCamera.HomeFov, TacticalCamera.FovFor(float.NaN));
        }

        [Test]
        public void TheFocus_StaysOverTheField_AndOnTheGround()
        {
            Vector3 home = TacticalCamera.HomeFocus;
            Vector3 near = home + new Vector3(3f, 0f, -4f);
            Assert.IsTrue(Same(near, TacticalCamera.ClampFocus(near)), "inside: left where it is");
            Vector3 far = TacticalCamera.ClampFocus(home + new Vector3(40f, 7f, 0f));
            Assert.AreEqual(TacticalCamera.FocusRange, Vector2.Distance(new Vector2(far.x, far.z), new Vector2(home.x, home.z)), 1e-4f, "outside: on the edge");
            Assert.AreEqual(0f, far.y, "on the ground");
            Assert.AreEqual(home.x + TacticalCamera.FocusRange, far.x, 1e-4f);
        }

        [Test]
        public void ZoomingTowardsAPoint_LeavesThatPointWhereItIs()
        {
            Vector3 focus = TacticalCamera.HomeFocus, under = new Vector3(0f, 0f, -16f);
            Assert.IsTrue(Same(focus, TacticalCamera.Anchored(focus, under, 1f)), "no change of distance: no move");
            Assert.IsTrue(Same(under, TacticalCamera.Anchored(focus, under, 0f)), "all the way in: the point under the cursor");
            Assert.IsTrue(Same((focus + under) * 0.5f, TacticalCamera.Anchored(focus, under, 0.5f)), "half way: half the way there");
            Assert.IsTrue(TacticalCamera.Anchored(focus, under, 1.3f).z > focus.z, "further out: the focus moves away from the point, which then stays put on screen");
        }

        // Vector3s equal to within a hundredth of a millimetre: a point put back together by arithmetic is not the same floats.
        static bool Same(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 1e-8f;
    }
}
