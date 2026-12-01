// The markers of the spatial battlefield are made at run time from a shader found by name (2026-12-01, the first
// device test): a build has the pipeline's Unlit only when something keeps it, and on the device nothing did, so
// the view stopped before its markers and its interface were made. These say what the view does without the shader.
using BeyondSight.Spatial;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BeyondSight.Tests
{
    public class SpatialShaderTests
    {
        [TearDown]
        public void Restore() { SpatialBattlefieldView.FindShader = Shader.Find; }

        [Test]
        public void WithoutThePipelinesUnlitTheMarkersTakeTheSpriteShader_AndNothingThrows()
        {
            Shader sprite = Shader.Find("Sprites/Default");
            SpatialBattlefieldView.FindShader = name => name == "Universal Render Pipeline/Unlit" ? null : Shader.Find(name);
            Assert.That(SpatialBattlefieldView.ResolveShader(), Is.SameAs(sprite));
        }

        [Test]
        public void WithoutEitherThereIsNothingToDrawWith_ItIsSaid_AndNothingThrows()
        {
            SpatialBattlefieldView.FindShader = name => null;
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("is not in this build"));
            Assert.That(SpatialBattlefieldView.ResolveShader(), Is.Null);
        }

        [Test]
        public void WithThePipelinesUnlitNothingChanges()
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            Assert.That(unlit, Is.Not.Null);
            Assert.That(SpatialBattlefieldView.ResolveShader(), Is.SameAs(unlit));
        }
    }
}
