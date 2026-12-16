using CheckersBrawl.Battle;
using CheckersBrawl.Data;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    public sealed class ProjectilePropFlightVisualsTests
    {
        [Test]
        public void OnlyExplicitlyMappedOriginalArtworkReplacesStandardShell()
        {
            Assert.That(ProjectilePropFlightVisuals.IsMappedWeapon(WeaponId.Banana), Is.True);
            Assert.That(ProjectilePropFlightVisuals.IsMappedWeapon(WeaponId.Dynamite), Is.True);
            Assert.That(ProjectilePropFlightVisuals.IsMappedWeapon(WeaponId.CherryBomb), Is.True);
            Assert.That(ProjectilePropFlightVisuals.IsMappedWeapon(WeaponId.Boulder), Is.False);
            Assert.That(ProjectilePropFlightVisuals.IsMappedWeapon(WeaponId.Cannonball), Is.False);
            Assert.That(ProjectilePropFlightVisuals.IsMappedWeapon(WeaponId.PiecesOfEight), Is.False);
        }

        [Test]
        public void PoseCentersTheArtworkAndFitsItsTumblingEnvelopeWithoutStretch()
        {
            var pivot = new Vector3(0.22f, -0.3f, 0.16f);
            var model = new Vector3(1.1f, 0.51f, 0.24f);
            var collider = new Vector3(0.74f, 0.7f, 0.74f);
            Assert.That(ProjectilePropFlightVisuals.TryFit(pivot, model, collider, out var scale, out var offset));
            Assert.That((pivot * scale + offset).sqrMagnitude, Is.LessThan(0.000001f));
            Assert.That(model.magnitude * scale, Is.EqualTo(0.7f * 0.97f).Within(0.00001f));
        }

        [Test]
        public void EmptyBoundsAndInvalidCollidersCannotReplaceTheOriginalVisual()
        {
            Assert.That(ProjectilePropFlightVisuals.TryFit(Vector3.zero, Vector3.zero, Vector3.one, out _, out _), Is.False);
            Assert.That(ProjectilePropFlightVisuals.TryFit(Vector3.zero, Vector3.one, new Vector3(1f, 0f, 1f), out _, out _), Is.False);
            Assert.That(ProjectilePropFlightVisuals.TryFit(Vector3.zero,
                new Vector3(float.NaN, 1f, 1f), Vector3.one, out _, out _), Is.False);
        }
    }
}
