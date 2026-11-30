// The light a carried unit's comet adds to the link ribbon (RiftLinkView.CometGlow) must never make the Player's
// C runtime handle an underflow. The first unit carried in a run was the first to run that code, and in the first
// run of a build the main thread stood still there for about 22 ms while the page was brought in
// (Docs/VERIFICATION_LOG.md 9.36). The argument of the exponential is held at -87; these tests fix that, and that
// the held value changes neither an alpha, nor a width, nor a colour of the ribbon.
// 2026-11-28 (Q144): the tail and what the ribbon makes of the glow were changed (RiftLinkView: TailLen 0.34,
// TailGlow 0.85, CometGain 2.2, CometPale 0.9, cometWidth 1.30); the numbers these tests mirror were changed with them. The other tests here read the
// sources; these call the runtime assembly, which this test assembly references for them.
using NUnit.Framework;
using UnityEngine;
using BeyondSight.Battle;

namespace BeyondSight.Tests
{
    public class RiftLinkCometTests
    {
        const float Held = -87f;

        [Test]
        public void GlowFarAheadOfTheHeadIsTheHeldValueAndChangesNothing()
        {
            float held = RiftLinkView.CometGlow(1f);
            Assert.AreEqual(Mathf.Exp(Held), held, "ahead of the head the argument must be the held one");
            Assert.Greater(held, 0f, "zero would mean the exponential underflowed all the same");
            Assert.Less(held, 1e-37f);
            // What the ribbon does with the value: alpha += 2.2 * c; w += 1.30 * Clamp01 (c); Lerp (Jade, Pale, 0.9 * Clamp01 (c)).
            Assert.AreEqual(0.42f, 0.42f + 2.2f * held, "the held value must not change an alpha");
            Assert.AreEqual(0.26f, 0.26f + 1.30f * Mathf.Clamp01(held), "the held value must not change a width");
            Color jade = new Color(0.15f, 0.90f, 0.95f), pale = new Color(0.80f, 0.98f, 1f);
            Assert.AreEqual(jade, Color.Lerp(jade, pale, 0.9f * Mathf.Clamp01(held)), "the held value must not change a colour");
        }

        [Test]
        public void GlowIsBrightAtTheHeadAndNeverNotANumber()
        {
            Assert.Greater(RiftLinkView.CometGlow(0f), 0.99f, "at the head");
            // Just behind the head the exponential is still 0.66 and the tail adds most of its 0.85: well over 1 together.
            Assert.Greater(RiftLinkView.CometGlow(-0.02f), 1f, "behind the head the tail is added to the glow");
            Assert.Greater(RiftLinkView.CometGlow(-0.02f), RiftLinkView.CometGlow(0.02f), "the tail is behind the head only");
            float held = RiftLinkView.CometGlow(1f);
            for (int i = 0; i <= 2000; i++)
            {
                float d = -1f + i * 0.001f;
                float c = RiftLinkView.CometGlow(d);
                Assert.IsFalse(float.IsNaN(c) || float.IsInfinity(c), "d=" + d);
                Assert.GreaterOrEqual(c, 0f, "d=" + d);
                if (d >= 0.3f) Assert.AreEqual(held, c, "d=" + d + ": ahead of the head the value must be the held one");
            }
        }

        // What the ribbon writes for each vertex: the colour, the alpha and the width. With the exponential left to
        // underflow (the first line of the loop) and with its argument held (CometGlow) these have to be the same
        // bytes for every place on the ribbon, so that holding the argument changes no frame.
        [Test]
        public void RibbonBytesAreTheSameAsWithTheUnheldExponential()
        {
            var random = new System.Random(1);
            Color jade = new Color(0.15f, 0.90f, 0.95f), pale = new Color(0.80f, 0.98f, 1f);
            for (int i = 0; i <= 4000; i++)
            {
                float d = -1f + i * 0.0005f;
                float unheld = Mathf.Exp(-d * d / (2f * 0.022f * 0.022f));
                if (d < 0f) unheld += 0.85f * Mathf.Clamp01(1f + d / 0.34f);
                float held = RiftLinkView.CometGlow(d);
                for (int k = 0; k < 4; k++)
                {
                    float alpha = k == 0 ? 0f : (float)random.NextDouble();     // the alpha is 0 at both ends of the ribbon
                    float w = 0.26f + (float)random.NextDouble();
                    Color rgb0 = Color.Lerp(jade, pale, 0.9f * Mathf.Clamp01(unheld)), rgb1 = Color.Lerp(jade, pale, 0.9f * Mathf.Clamp01(held));
                    var before = new Color32((byte)(rgb0.r * 255f), (byte)(rgb0.g * 255f), (byte)(rgb0.b * 255f), (byte)(Mathf.Clamp01(alpha + 2.2f * unheld) * 255f));
                    var after = new Color32((byte)(rgb1.r * 255f), (byte)(rgb1.g * 255f), (byte)(rgb1.b * 255f), (byte)(Mathf.Clamp01(alpha + 2.2f * held) * 255f));
                    Assert.AreEqual(before, after, "the vertex colour, d=" + d + ", alpha before " + alpha);
                    Assert.AreEqual(w + 1.30f * Mathf.Clamp01(unheld), w + 1.30f * Mathf.Clamp01(held), "the width, d=" + d + ", w " + w);
                }
            }
        }
    }
}
