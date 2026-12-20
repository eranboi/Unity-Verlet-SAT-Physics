using NUnit.Framework;
using UnityEngine;

namespace eranboi.Verlet.Tests
{
    public class VerletWorldTests
    {
        private const float Dt = 1f / 50f;

        private static VerletWorld NewWorld(int iterations = 10)
        {
            return new VerletWorld { Gravity = new Vector2(0f, -9.81f), Iterations = iterations };
        }

        private static BoxCollisionWorld Floor(float halfHeight = 0.02f)
        {
            var boxes = new BoxCollisionWorld();
            boxes.Add(new VerletBox { Center = Vector2.zero, HalfSize = new Vector2(5f, halfHeight) });
            return boxes;
        }

        [Test]
        public void Gravity_MovesFreeParticleDown()
        {
            var world = NewWorld();
            var p = world.AddParticle(new Vector2(0f, 10f), 0.1f);

            for (var i = 0; i < 10; i++) world.Step(Dt);

            Assert.Less(world.GetPosition(p).y, 10f);
        }

        [Test]
        public void PinnedParticle_DoesNotMove()
        {
            var world = NewWorld();
            var p = world.AddParticle(new Vector2(1f, 2f), 0.1f);
            world.SetPinned(p, true);

            for (var i = 0; i < 50; i++) world.Step(Dt);

            Assert.AreEqual(1f, world.GetPosition(p).x, 1e-5f);
            Assert.AreEqual(2f, world.GetPosition(p).y, 1e-5f);
        }

        [Test]
        public void Distance_KeepsRestLength()
        {
            var world = NewWorld();
            var top = world.AddParticle(Vector2.zero, 0.1f, 0f); // mass 0 = pinned
            var bottom = world.AddParticle(new Vector2(1f, 0f), 0.1f);
            world.AddDistance(top, bottom);

            for (var i = 0; i < 200; i++) world.Step(Dt);

            var length = (world.GetPosition(bottom) - world.GetPosition(top)).magnitude;
            Assert.AreEqual(1f, length, 0.02f);
        }

        [Test]
        public void FastParticle_DoesNotTunnelThroughThinFloor()
        {
            var world = NewWorld();
            world.AddCollisionWorld(Floor());
            var p = world.AddParticle(new Vector2(0f, 3f), 0.1f);
            world.AddVelocity(p, new Vector2(0f, -200f), Dt); // 4 units per step, floor is 0.04 thick

            for (var i = 0; i < 20; i++) world.Step(Dt);

            Assert.Greater(world.GetPosition(p).y, 0f);
        }

        [Test]
        public void RestingParticle_SitsOnTopOfFloor()
        {
            var world = NewWorld();
            world.AddCollisionWorld(Floor());
            var p = world.AddParticle(new Vector2(0f, 1f), 0.1f);

            for (var i = 0; i < 200; i++) world.Step(Dt);

            Assert.AreEqual(0.12f, world.GetPosition(p).y, 0.01f);
            Assert.IsNotEmpty(world.Contacts);
        }

        [Test]
        public void FallingChain_StaysAboveFloor()
        {
            var world = NewWorld();
            world.AddCollisionWorld(Floor());
            var previous = default(ParticleId);
            var chain = new ParticleId[9];
            for (var i = 0; i < chain.Length; i++)
            {
                chain[i] = world.AddParticle(new Vector2(-1f + i * 0.25f, 3f), 0.1f);
                world.AddVelocity(chain[i], new Vector2(0f, -60f), Dt);
                if (previous.IsValid) world.AddDistance(previous, chain[i]);
                previous = chain[i];
            }

            for (var i = 0; i < 200; i++) world.Step(Dt);

            foreach (var p in chain) Assert.Greater(world.GetPosition(p).y, 0f);
        }

        [Test]
        public void Tear_BreaksConstraintAndRaisesEvent()
        {
            var world = NewWorld();
            var a = world.AddParticle(Vector2.zero, 0.1f, 0f);
            var b = world.AddParticle(new Vector2(1f, 0f), 0.1f);
            var link = world.AddDistance(a, b, stiffness: 0.01f, tearRatio: 1.5f);
            var broken = false;
            world.ConstraintBroken += id => broken = id == link;

            world.SetPosition(b, new Vector2(5f, 0f));
            world.Step(Dt);

            Assert.IsTrue(broken);
            Assert.IsFalse(world.IsAlive(link));
        }

        [Test]
        public void Angle_LimitsBend()
        {
            var world = NewWorld();
            world.Gravity = Vector2.zero;
            var a = world.AddParticle(new Vector2(-1f, 0f), 0.1f, 0f);
            var center = world.AddParticle(Vector2.zero, 0.1f, 0f);
            var c = world.AddParticle(new Vector2(0f, 1f), 0.1f); // bent 90 degrees
            world.AddDistance(center, c);
            world.AddAngle(a, center, c, -30f, 30f);

            world.Step(Dt);

            var dir = world.GetPosition(c) - world.GetPosition(center);
            var turn = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            Assert.AreEqual(30f, turn, 0.5f);
        }

        [Test]
        public void RemovedParticle_RemovesItsConstraints()
        {
            var world = NewWorld();
            var a = world.AddParticle(Vector2.zero, 0.1f);
            var b = world.AddParticle(Vector2.right, 0.1f);
            var link = world.AddDistance(a, b);

            world.RemoveParticle(b);

            Assert.IsFalse(world.IsAlive(b));
            Assert.IsFalse(world.IsAlive(link));
            Assert.AreEqual(1, world.ParticleCount);
        }

        [Test]
        public void OldHandle_IsNotAliveAfterSlotReuse()
        {
            var world = NewWorld();
            var first = world.AddParticle(Vector2.zero, 0.1f);
            world.RemoveParticle(first);
            var second = world.AddParticle(Vector2.one, 0.1f);

            Assert.IsFalse(world.IsAlive(first));
            Assert.IsTrue(world.IsAlive(second));
        }

        [Test]
        public void RenderPosition_InterpolatesBetweenSteps()
        {
            var world = NewWorld();
            world.Gravity = Vector2.zero;
            var p = world.AddParticle(Vector2.zero, 0.1f);
            world.AddVelocity(p, new Vector2(10f, 0f), Dt);

            world.Step(Dt);

            var halfway = world.GetRenderPosition(p, 0.5f).x;
            var latest = world.GetPosition(p).x;
            Assert.AreEqual(latest * 0.5f, halfway, 1e-4f);
        }
    }
}
