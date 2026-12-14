using System;
using NUnit.Framework;
using UnityEngine;

namespace Ben10.PhaseZero.Tests
{
    public sealed class OmnitrixStateTests
    {
        private static OmnitrixState Create()
        {
            return new OmnitrixState(new OmnitrixTuning(), 1.5f);
        }

        [Test]
        public void StartsAsBenWithConfiguredCharge()
        {
            OmnitrixState state = Create();
            Assert.AreEqual(AlienForm.Ben, state.Form);
            Assert.AreEqual(100f, state.Charge, 0.001f);
            Assert.IsFalse(state.AbilitiesUnlocked);
        }

        [Test]
        public void TransformationConsumesCostAndLocksAbilitiesBriefly()
        {
            OmnitrixState state = Create();
            bool changed = state.TryTransform(AlienForm.Chromastone, out string reason);
            Assert.IsTrue(changed, reason);
            Assert.AreEqual(92f, state.Charge, 0.001f);
            Assert.IsFalse(state.AbilitiesUnlocked);
            state.Tick(0.4f);
            Assert.IsTrue(state.AbilitiesUnlocked);
        }

        [Test]
        public void CooldownRejectsImmediateFormSpam()
        {
            OmnitrixState state = Create();
            Assert.IsTrue(state.TryTransform(AlienForm.Chromastone, out _));
            state.Tick(0.4f);
            Assert.IsTrue(state.TryTransform(AlienForm.Ben, out _));
            state.Tick(0.4f);
            Assert.IsFalse(state.TryTransform(AlienForm.Chromastone, out string reason));
            StringAssert.Contains("cooldown", reason.ToLowerInvariant());
        }

        [Test]
        public void BenRechargesAndFlightDrainsFasterThanGroundedAlien()
        {
            OmnitrixState grounded = Create();
            OmnitrixState flying = Create();
            grounded.TryTransform(AlienForm.Chromastone, out _);
            flying.TryTransform(AlienForm.Chromastone, out _);
            grounded.Tick(5f, false);
            flying.Tick(5f, true);
            Assert.Less(flying.Charge, grounded.Charge);
            Assert.AreEqual(100f, new OmnitrixState(new OmnitrixTuning()).Charge);
            grounded.TryTransform(AlienForm.Ben, out _);
            float before = grounded.Charge;
            grounded.Tick(2f);
            Assert.Greater(grounded.Charge, before);
        }

        [Test]
        public void DepletionReturnsToBenAndUsesLongerCooldown()
        {
            OmnitrixState state = Create();
            state.TryTransform(AlienForm.Chromastone, out _);
            bool depletedEvent = false;
            state.FormChanged += (_, depleted) => depletedEvent |= depleted;
            state.Tick(200f);
            Assert.AreEqual(AlienForm.Ben, state.Form);
            Assert.AreEqual(0f, state.Charge);
            Assert.AreEqual(3f, state.CooldownRemaining, 0.001f);
            Assert.IsTrue(depletedEvent);
        }

        [Test]
        public void ConsumptionNeverDrivesChargeNegative()
        {
            OmnitrixState state = Create();
            state.TryTransform(AlienForm.Chromastone, out _);
            state.Tick(0.4f);
            Assert.IsFalse(state.TryConsume(500f));
            Assert.GreaterOrEqual(state.Charge, 0f);
            Assert.IsTrue(state.TryConsume(91f));
        }
    }

    public sealed class CombatRulesTests
    {
        [Test]
        public void EnergyShieldReducesDamageAndRestoresCharge()
        {
            ChromastoneTuning tuning = new ChromastoneTuning();
            float final = CombatRules.FilterIncomingDamage(10f, true, true, tuning, out float restored);
            Assert.AreEqual(1.5f, final, 0.001f);
            Assert.AreEqual(5.525f, restored, 0.001f);
        }

        [Test]
        public void PhysicalShieldDoesNotCreateEnergy()
        {
            float final = CombatRules.FilterIncomingDamage(10f, true, false, new ChromastoneTuning(), out float restored);
            Assert.AreEqual(4.5f, final, 0.001f);
            Assert.AreEqual(0f, restored);
        }

        [Test]
        public void UnguardedHitPassesDamageThrough()
        {
            float final = CombatRules.FilterIncomingDamage(8f, false, true, new ChromastoneTuning(), out float restored);
            Assert.AreEqual(8f, final);
            Assert.AreEqual(0f, restored);
        }
    }

    public sealed class MissionStateTests
    {
        [Test]
        public void BeaconUnlocksOnlyAfterEveryEnemyIsDefeated()
        {
            MissionState mission = new MissionState();
            mission.Start(3, 1.6f);
            mission.RegisterEnemyDefeated();
            mission.RegisterEnemyDefeated();
            Assert.AreEqual(MissionPhase.EliminateSquad, mission.Phase);
            mission.RegisterEnemyDefeated();
            Assert.AreEqual(MissionPhase.AbsorbBeacon, mission.Phase);
            mission.RegisterEnemyDefeated();
            Assert.AreEqual(0, mission.RemainingEnemies);
        }

        [Test]
        public void AbsorptionRequiresChromastoneProximityAndHeldInput()
        {
            MissionState mission = new MissionState();
            mission.Start(1, 1f);
            mission.RegisterEnemyDefeated();
            mission.Tick(0.5f, true, AlienForm.Ben, 2f, 6f);
            mission.Tick(0.5f, true, AlienForm.Chromastone, 9f, 6f);
            mission.Tick(0.5f, false, AlienForm.Chromastone, 2f, 6f);
            Assert.AreEqual(0f, mission.Absorption01);
            mission.Tick(0.5f, true, AlienForm.Chromastone, 2f, 6f);
            Assert.AreEqual(0.5f, mission.Absorption01, 0.001f);
            mission.Tick(0.5f, true, AlienForm.Chromastone, 2f, 6f);
            Assert.AreEqual(MissionPhase.Completed, mission.Phase);
        }

        [Test]
        public void InterruptedAbsorptionDecaysInsteadOfStoringFreeProgress()
        {
            MissionState mission = new MissionState();
            mission.Start(1, 1f);
            mission.RegisterEnemyDefeated();
            mission.Tick(0.5f, true, AlienForm.Chromastone, 1f, 6f);
            mission.Tick(0.25f, false, AlienForm.Chromastone, 1f, 6f);
            Assert.AreEqual(0.3f, mission.Absorption01, 0.001f);
        }

        [Test]
        public void FailedMissionStopsTimerAndCannotComplete()
        {
            MissionState mission = new MissionState();
            mission.Start(1, 1f);
            mission.Tick(1f, false, AlienForm.Ben, 0f, 6f);
            mission.Fail();
            mission.RegisterEnemyDefeated();
            mission.Tick(2f, true, AlienForm.Chromastone, 0f, 6f);
            Assert.AreEqual(MissionPhase.Failed, mission.Phase);
            Assert.AreEqual(1f, mission.ElapsedSeconds);
        }
    }

    public sealed class CityArtifactTests
    {
        [Test]
        public void CheckedInJsonLoadsAndMatchesGameplayTuning()
        {
            CityLayoutData city = CityLayoutData.Load();
            PhaseZeroTuning tuning = PhaseZeroTuning.Load();
            Assert.AreEqual(500f, city.playableSize);
            Assert.AreEqual(tuning.mission.enemyCount, city.enemySpawns.Length);
            Assert.GreaterOrEqual(city.buildings.Length, 45);
            Assert.Less(city.signs.Length, 25);
        }

        [Test]
        public void GameplaySpawnsAreNotInsideBuildingColliders()
        {
            CityLayoutData city = CityLayoutData.Load();
            foreach (EnemySpawnData spawn in city.enemySpawns)
            {
                foreach (BuildingData building in city.buildings)
                {
                    bool insideX = Mathf.Abs(spawn.x - building.x) < building.width * 0.5f + 0.5f;
                    bool insideZ = Mathf.Abs(spawn.z - building.z) < building.depth * 0.5f + 0.5f;
                    Assert.IsFalse(insideX && insideZ, $"Enemy overlaps {building.id}");
                }
            }
        }

        [Test]
        public void MeshBoxHasExpectedTopologyAndBounds()
        {
            MeshBuilder builder = new MeshBuilder();
            builder.AddBox(new Vector3(2f,3f,4f), new Vector3(2f,4f,6f));
            Assert.AreEqual(24, builder.VertexCount);
            Assert.AreEqual(12, builder.TriangleCount);
            Mesh mesh = builder.ToMesh("TestBox");
            try
            {
                Assert.AreEqual(24, mesh.vertexCount);
                Assert.That(mesh.bounds.center.x, Is.EqualTo(2f).Within(0.001f));
                Assert.That(mesh.bounds.center.y, Is.EqualTo(3f).Within(0.001f));
                Assert.That(mesh.bounds.center.z, Is.EqualTo(4f).Within(0.001f));
                Assert.That(mesh.bounds.size.y, Is.EqualTo(4f).Within(0.001f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void CylinderSideAndTopNormalsPointOutward()
        {
            MeshBuilder builder = new MeshBuilder();
            builder.AddCylinder(Vector3.zero, 1f, 2f, 8);
            Mesh mesh = builder.ToMesh("TestCylinder");
            try
            {
                Vector3[] vertices = mesh.vertices;
                Vector3[] normals = mesh.normals;
                Vector3 sideNormal = normals[0];
                Vector3 radial = new Vector3(vertices[0].x, 0f, vertices[0].z).normalized;
                Assert.Greater(Vector3.Dot(sideNormal, radial), 0.85f);
                bool foundUpwardCap = false;
                foreach (Vector3 normal in normals)
                    if (normal.y > 0.95f) foundUpwardCap = true;
                Assert.IsTrue(foundUpwardCap, "Cylinder cap winding is inverted.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }
    }
}
