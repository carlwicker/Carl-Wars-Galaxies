using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class VehicleHoverDustTests
{
    private GameObject vehicleObject;
    private GameObject ground;
    private Component vehicle;
    private Type vehicleType;
    private object power;
    private ParticleSystem dust;
    private readonly Vector3 origin = new Vector3(12000f, 0f, 12000f);

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        vehicleType = Type.GetType("Vehicle, Assembly-CSharp");
        Assert.That(vehicleType, Is.Not.Null);
        vehicleObject = new GameObject("Test Vehicle");
        vehicleObject.transform.position = origin;
        vehicle = vehicleObject.AddComponent(vehicleType);
        power = vehicleType.GetField("poweredOn", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        Invoke("CreateHoverDust");
        dust = vehicleObject.GetComponentInChildren<ParticleSystem>();
        yield return null;
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        UnityEngine.Object.Destroy(ground);
        UnityEngine.Object.Destroy(vehicleObject);
        yield return null;
    }

    [UnityTest]
    public IEnumerator DustFollowsPowerAndUsesGround()
    {
        ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = origin + Vector3.down * 0.5f;
        ground.transform.localScale = new Vector3(20f, 1f, 20f);
        Physics.SyncTransforms();
        SetPower(true);
        EmitDust();

        Assert.That(dust.particleCount, Is.GreaterThan(0));
        ParticleSystem.Particle[] particles = new ParticleSystem.Particle[dust.particleCount];
        int count = dust.GetParticles(particles);
        for (int i = 0; i < count; i++)
        {
            Assert.That(particles[i].position.y, Is.InRange(0.05f, 0.3f));
            Assert.That(particles[i].position.x - origin.x, Is.InRange(-1.1f, 1.1f));
            Assert.That(particles[i].position.z - origin.z, Is.InRange(-2.6f, 2.6f));
        }

        SetPower(false);
        Invoke("UpdateHoverDust", false);
        Assert.That(dust.particleCount, Is.Zero);
        Assert.That(dust.isPlaying, Is.False);
        yield return null;
    }

    [UnityTest]
    public IEnumerator DustDoesNotAppearWithoutGround()
    {
        SetPower(true);
        EmitDust();
        Assert.That(dust.particleCount, Is.Zero);
        yield return null;
    }

    [UnityTest]
    public IEnumerator DustGrowsAndFadesOverItsLifetime()
    {
        ParticleSystemRenderer renderer = dust.GetComponent<ParticleSystemRenderer>();
        Assert.That(renderer.enableGPUInstancing, Is.False);
        Assert.That(renderer.sharedMaterial.GetFloat("_Surface"), Is.EqualTo(1f));
        Assert.That(renderer.sharedMaterial.GetFloat("_ZWrite"), Is.Zero);

        dust.Play();
        dust.Emit(new ParticleSystem.EmitParams { startLifetime = 1f, startSize = 0.2f }, 1);
        ParticleSystem.Particle[] particles = new ParticleSystem.Particle[1];
        dust.Simulate(0.1f, true, false, false);
        Assert.That(dust.GetParticles(particles), Is.EqualTo(1));
        float initialSize = particles[0].GetCurrentSize(dust);
        byte initialAlpha = particles[0].GetCurrentColor(dust).a;

        dust.Simulate(0.65f, true, false, false);
        Assert.That(dust.GetParticles(particles), Is.EqualTo(1));
        Assert.That(particles[0].GetCurrentSize(dust), Is.GreaterThan(initialSize));
        Assert.That(particles[0].GetCurrentColor(dust).a, Is.LessThan(initialAlpha));
        yield return null;
    }

    [UnityTest]
    public IEnumerator HeavyVehiclesHaveLargerAndDenserDust()
    {
        ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = origin + Vector3.down * 0.5f;
        ground.transform.localScale = new Vector3(40f, 1f, 40f);
        Physics.SyncTransforms();
        yield return null;

        float baseline = 0f;
        foreach (string id in new[] { "m68", "big_droid", "hm77" })
        {
            GameObject testObject = new GameObject(id);
            try
            {
                testObject.transform.position = origin;
                Component testVehicle = testObject.AddComponent(vehicleType);
                Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
                loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
                    .Invoke(null, new object[] { testVehicle, id });
                vehicleType.GetMethod("CreateHoverDust", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(testVehicle, null);
                ParticleSystem testDust = testObject.GetComponentInChildren<ParticleSystem>();
                vehicleType.GetMethod("UpdateHoverDust", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(testVehicle, new object[] { true });
                float emitted = testDust.particleCount + (float)vehicleType
                    .GetField("dustEmissionRemainder", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(testVehicle);
                if (id == "m68")
                {
                    baseline = emitted;
                    Assert.That(baseline, Is.GreaterThan(0f));
                }
                else
                {
                    Assert.That(emitted, Is.GreaterThan(baseline * 3f), $"{id} should emit much more dust.");
                    Assert.That(testDust.main.startSize.constantMin, Is.GreaterThan(dust.main.startSize.constantMax));
                    Assert.That(testDust.main.maxParticles, Is.GreaterThan(dust.main.maxParticles));
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(testObject);
            }
        }
    }

    [UnityTest]
    public IEnumerator BargeHoverEffectsUseTheSharedHoverState()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
            .Invoke(null, new object[] { vehicle, "hm77" });
        Invoke("CreateHoverLights");
        Light[] lights = vehicleObject.GetComponentsInChildren<Light>();
        Assert.That(lights.Length, Is.EqualTo(3));
        ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = origin + Vector3.down * 0.5f;
        ground.transform.localScale = new Vector3(40f, 1f, 40f);
        Physics.SyncTransforms();
        SetPower(false);
        vehicleType.GetField("hoverEffectAmount", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(vehicle, 1f);
        vehicleType.GetField("dustEmissionRemainder", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(vehicle, 1f);
        Invoke("UpdateHoverEffects", true);
        Assert.That(dust.particleCount, Is.GreaterThan(0));
        foreach (Light light in lights) Assert.That(light.enabled, Is.True);

        vehicleType.GetField("hoverEffectAmount", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(vehicle, 0f);
        Invoke("UpdateHoverEffects", false);
        Assert.That(dust.particleCount, Is.Zero);
        foreach (Light light in lights) Assert.That(light.enabled, Is.False);
        yield return null;
    }

    [UnityTest]
    public IEnumerator StarshipExhaustFollowsPowerAndFlamesFollowAscent()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        string[] ships = { "starship_scout", "starship_freighter", "starship_interceptor", "starship_destroyer" };
        int[] counts = { 2, 4, 2, 8 };
        for (int shipIndex = 0; shipIndex < ships.Length; shipIndex++)
        {
            string id = ships[shipIndex];
            loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
                .Invoke(null, new object[] { vehicle, id });
            yield return null;
            Transform visuals = vehicleObject.transform.Find("Vehicle Geometry/Vehicle Visuals");
            BoxCollider hull = vehicleObject.GetComponentInChildren<BoxCollider>();
            int rows = counts[shipIndex] / 2;
            for (int i = 0; i < counts[shipIndex]; i++)
            {
                Transform thruster = visuals.Find($"Downward Thruster {i + 1}");
                Assert.That(thruster, Is.Not.Null, id);
                Assert.That(thruster.localPosition.x, Is.EqualTo((i % 2 == 0 ? -1f : 1f)
                    * (hull.size.x - thruster.localScale.x) * 0.5f).Within(0.001f));
                float halfLength = (hull.size.z - thruster.localScale.z) * 0.5f;
                float z = rows == 1 ? 0f : Mathf.Lerp(-halfLength, halfLength, (float)(i / 2) / (rows - 1));
                Assert.That(thruster.localPosition.z, Is.EqualTo(z).Within(0.001f));
                Assert.That(thruster.localPosition.y - thruster.localScale.y * 0.5f, Is.LessThan(0f));
            }
            Assert.That(visuals.Find($"Downward Thruster {counts[shipIndex] + 1}"), Is.Null);
        }

        Invoke("CreateStarshipExhaust");
        ParticleSystem[] exhaust = (ParticleSystem[])vehicleType
            .GetField("starshipExhaust", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        ParticleSystem[] flames = (ParticleSystem[])vehicleType
            .GetField("starshipFlames", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        Light[] thrusterLights = (Light[])vehicleType
            .GetField("starshipThrusterLights", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        Assert.That(exhaust.Length, Is.EqualTo(8));
        Assert.That(flames.Length, Is.EqualTo(8));
        Assert.That(thrusterLights.Length, Is.EqualTo(8));
        Invoke("UpdateStarshipExhaust", true);
        foreach (ParticleSystem jet in exhaust) Assert.That(jet.isEmitting, Is.True);
        foreach (ParticleSystem flame in flames) Assert.That(flame.isEmitting, Is.False);
        foreach (Light light in thrusterLights)
        {
            Assert.That(light.enabled, Is.True);
            Assert.That(light.type, Is.EqualTo(LightType.Spot));
            Assert.That(light.range, Is.GreaterThan(0f));
            Assert.That(Vector3.Dot(light.transform.forward, Vector3.down), Is.GreaterThan(0.99f));
            Assert.That(light.color.b, Is.GreaterThan(light.color.r));
        }
        vehicleObject.transform.position += Vector3.up;
        Invoke("UpdateStarshipExhaust", true);
        foreach (ParticleSystem jet in exhaust)
        {
            Assert.That(jet.isEmitting, Is.True);
            Assert.That(Vector3.Dot(jet.transform.forward, Vector3.down), Is.GreaterThan(0.99f));
            Color color = jet.main.startColor.color;
            Assert.That(color.b, Is.GreaterThan(color.r).And.GreaterThan(color.g));
            Material glow = jet.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            Assert.That(glow.shader.name, Is.EqualTo("Carl Wars Galaxies/Starship Thruster Glow"));
            Assert.That(glow.GetColor("_Color").r, Is.GreaterThan(1f));
        }
        foreach (ParticleSystem flame in flames)
        {
            Assert.That(flame.isEmitting, Is.True);
            Assert.That(flame.main.startColor.colorMin.r, Is.GreaterThan(flame.main.startColor.colorMin.g));
            Assert.That(flame.main.startColor.colorMax.g, Is.GreaterThan(flame.main.startColor.colorMax.b));
        }
        foreach (Light light in thrusterLights)
        {
            Assert.That(light.color.r, Is.GreaterThan(light.color.b));
            Assert.That(light.intensity, Is.GreaterThan(5f));
        }
        yield return new WaitForSeconds(0.1f);
        foreach (ParticleSystem jet in exhaust) Assert.That(jet.particleCount, Is.GreaterThan(0));
        foreach (ParticleSystem flame in flames) Assert.That(flame.particleCount, Is.GreaterThan(0));
        yield return new WaitForSeconds(0.1f);
        Invoke("UpdateStarshipExhaust", true);
        foreach (ParticleSystem jet in exhaust) Assert.That(jet.isEmitting, Is.True);
        foreach (ParticleSystem flame in flames) Assert.That(flame.isEmitting, Is.False);
        vehicleObject.transform.position -= Vector3.up;
        Invoke("UpdateStarshipExhaust", true);
        foreach (ParticleSystem jet in exhaust) Assert.That(jet.isEmitting, Is.True);
        foreach (ParticleSystem flame in flames) Assert.That(flame.isEmitting, Is.False);
        Invoke("UpdateStarshipExhaust", false);
        foreach (ParticleSystem jet in exhaust)
        {
            Assert.That(jet.isEmitting, Is.False);
            Assert.That(jet.particleCount, Is.Zero);
        }
        foreach (ParticleSystem flame in flames) Assert.That(flame.particleCount, Is.Zero);
        foreach (Light light in thrusterLights) Assert.That(light.enabled, Is.False);
        Invoke("UpdateStarshipExhaust", true);
        foreach (ParticleSystem jet in exhaust) Assert.That(jet.isEmitting, Is.True);
        foreach (ParticleSystem flame in flames) Assert.That(flame.isEmitting, Is.False);
        foreach (Light light in thrusterLights)
        {
            Assert.That(light.enabled, Is.True);
            Assert.That(light.color.b, Is.GreaterThan(light.color.r));
        }
    }

    [UnityTest]
    public IEnumerator StarshipAscentFlamesTurnBlueInOrbitAndRestoreBelowIt()
    {
        ground = new GameObject("Elevated terrain");
        ground.SetActive(false);
        ground.transform.position = origin + Vector3.up * 20f;
        ground.transform.localScale = new Vector3(10f, 1f, 10f);
        Component terrain = ground.AddComponent(Type.GetType("UnevenGround, Assembly-CSharp"));
        terrain.GetType().GetField("heightAmplitude", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(terrain, 0f);
        ground.SetActive(true);
        Physics.SyncTransforms();

        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        foreach (string id in new[] { "starship_scout", "starship_freighter", "starship_interceptor", "starship_destroyer" })
        {
            loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
                .Invoke(null, new object[] { vehicle, id });
            vehicleObject.transform.position = origin + Vector3.up * 69f;
            yield return null;
            Invoke("CreateStarshipExhaust");
            ParticleSystem[] flames = (ParticleSystem[])vehicleType
                .GetField("starshipFlames", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
            Light[] thrusterLights = (Light[])vehicleType
                .GetField("starshipThrusterLights", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
            Invoke("UpdateStarshipExhaust", true);
            vehicleObject.transform.position = origin + Vector3.up * 70f;
            Invoke("UpdateStarshipExhaust", true);
            foreach (ParticleSystem flame in flames)
            {
                Assert.That(flame.isEmitting, Is.True, id);
                Assert.That(flame.main.startColor.colorMin.r, Is.GreaterThan(flame.main.startColor.colorMin.b), id);
                flame.Emit(1);
                Assert.That(flame.particleCount, Is.GreaterThan(0), id);
            }
            foreach (Light light in thrusterLights)
                Assert.That(light.color.r, Is.GreaterThan(light.color.b), id);

            vehicleObject.transform.position = origin + Vector3.up * 70.5f;
            Invoke("UpdateStarshipExhaust", true);
            foreach (ParticleSystem flame in flames)
            {
                Assert.That(flame.isEmitting, Is.True, id);
                Assert.That(flame.particleCount, Is.Zero, id);
                Assert.That(flame.main.startColor.colorMin.b, Is.GreaterThan(flame.main.startColor.colorMin.r), id);
                Assert.That(flame.main.startColor.colorMax.b, Is.GreaterThan(flame.main.startColor.colorMax.r), id);
                flame.Emit(1);
                ParticleSystem.Particle[] particles = new ParticleSystem.Particle[1];
                Assert.That(flame.GetParticles(particles), Is.EqualTo(1), id);
                Assert.That(particles[0].startColor.b, Is.GreaterThan(particles[0].startColor.r), id);
            }
            foreach (Light light in thrusterLights)
            {
                Assert.That(light.enabled, Is.True, id);
                Assert.That(light.color.b, Is.GreaterThan(light.color.r), id);
            }

            vehicleObject.transform.position = origin + Vector3.up * 69.5f;
            Invoke("UpdateStarshipExhaust", true);
            foreach (ParticleSystem flame in flames)
            {
                Assert.That(flame.isEmitting, Is.False, id);
                Assert.That(flame.particleCount, Is.Zero, id);
                Assert.That(flame.main.startColor.colorMin.r, Is.GreaterThan(flame.main.startColor.colorMin.b), id);
            }
        }
    }

    [UnityTest]
    public IEnumerator StarshipDustGrowsAndFadesWithSizeIncreasingNearGround()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
            .Invoke(null, new object[] { vehicle, "starship_destroyer" });
        UnityEngine.Object.DestroyImmediate(dust.gameObject);
        Invoke("CreateHoverDust");
        dust = vehicleObject.GetComponentInChildren<ParticleSystem>();
        Assert.That(0.2f * dust.sizeOverLifetime.size.Evaluate(0f), Is.EqualTo(0.2f).Within(0.001f));
        Assert.That(0.2f * dust.sizeOverLifetime.size.Evaluate(1f), Is.EqualTo(2f).Within(0.001f));
        Assert.That(dust.main.maxParticles, Is.GreaterThanOrEqualTo(8 * 140));
        ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = origin + Vector3.down * 0.5f;
        ground.transform.localScale = new Vector3(100f, 1f, 100f);
        yield return null;

        float[] remainders = (float[])vehicleType
            .GetField("thrusterDustRemainders", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        float nearFinalSize = 0f;
        foreach (float height in new[] { 0.2f, 1f, 7f, 15f })
        {
            dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            vehicleObject.transform.position = origin + Vector3.up * height;
            Physics.SyncTransforms();
            for (int i = 0; i < remainders.Length; i++) remainders[i] = 1f;
            Invoke("UpdateHoverDust", true);
            if (height > 12f)
            {
                Assert.That(dust.particleCount, Is.Zero);
                continue;
            }
            Assert.That(dust.particleCount, Is.GreaterThanOrEqualTo(8));
            ParticleSystem.Particle[] particles = new ParticleSystem.Particle[dust.particleCount];
            dust.GetParticles(particles);
            bool[] corners = new bool[4];
            foreach (ParticleSystem.Particle particle in particles)
            {
                Assert.That(particle.position.y, Is.EqualTo(0.12f).Within(0.01f));
                Vector3 offset = particle.position - origin;
                int corner = (offset.z < 0f ? 0 : 2) + (offset.x < 0f ? 0 : 1);
                corners[corner] = true;
            }
            foreach (bool found in corners) Assert.That(found, Is.True);
            foreach (ParticleSystem.Particle particle in particles)
            {
                Assert.That(particle.startLifetime, Is.EqualTo(1f).Within(0.001f));
                Assert.That(particle.startSize, Is.EqualTo(0.2f).Within(0.001f));
            }
            float proximity = 1f - Mathf.Clamp01((height - 0.2f) / 12f);
            float finalSize = 0.2f * dust.sizeOverLifetime.size.Evaluate(1f);
            Assert.That(0.2f * dust.sizeOverLifetime.size.Evaluate(0f), Is.EqualTo(0.2f).Within(0.001f));
            Assert.That(finalSize, Is.EqualTo(Mathf.Lerp(2f, 5f, proximity)).Within(0.001f));
            if (height == 0.2f) nearFinalSize = finalSize;
            else Assert.That(finalSize, Is.LessThan(nearFinalSize));
        }
        vehicleObject.transform.position = origin + Vector3.up * 0.2f;
        Physics.SyncTransforms();
        for (int i = 0; i < remainders.Length; i++) remainders[i] = 1f;
        Invoke("UpdateHoverDust", true);
        Invoke("UpdateHoverDust", false);
        Assert.That(dust.particleCount, Is.GreaterThan(0));
        ParticleSystem.Particle[] fading = new ParticleSystem.Particle[dust.particleCount];
        dust.Simulate(0.5f, true, false, false);
        Assert.That(dust.GetParticles(fading), Is.GreaterThan(0));
        Assert.That(fading[0].GetCurrentSize(dust), Is.EqualTo(2.6f).Within(0.03f));
        Assert.That(fading[0].GetCurrentColor(dust).a, Is.InRange(100, 115));
        dust.Simulate(0.49f, true, false, false);
        Assert.That(dust.GetParticles(fading), Is.GreaterThan(0));
        Assert.That(fading[0].GetCurrentSize(dust), Is.EqualTo(4.952f).Within(0.03f));
        Assert.That(fading[0].GetCurrentColor(dust).a, Is.LessThan(5));
        dust.Simulate(0.02f, true, false, false);
        Assert.That(dust.particleCount, Is.Zero);
    }

    [UnityTest]
    public IEnumerator DescendingStarshipRaisesMoreGroundDustThanHovering()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
            .Invoke(null, new object[] { vehicle, "starship_destroyer" });
        UnityEngine.Object.DestroyImmediate(dust.gameObject);
        Invoke("CreateHoverDust");
        dust = vehicleObject.GetComponentInChildren<ParticleSystem>();
        ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = origin + Vector3.down * 0.5f;
        ground.transform.localScale = new Vector3(100f, 1f, 100f);
        yield return null;
        Invoke("CreateStarshipExhaust");
        vehicleObject.transform.position = origin + Vector3.up * 6f;
        Physics.SyncTransforms();
        Invoke("UpdateStarshipExhaust", true);
        float[] remainders = (float[])vehicleType
            .GetField("thrusterDustRemainders", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        Array.Clear(remainders, 0, remainders.Length);
        Invoke("UpdateHoverDust", true);
        float hovering = dust.particleCount;
        foreach (float remainder in remainders) hovering += remainder;
        Assert.That(hovering, Is.GreaterThan(0f));
        Assert.That(hovering, Is.EqualTo(8f * 70f * (1f - 5.8f / 12f) * Time.deltaTime).Within(0.01f));

        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        Array.Clear(remainders, 0, remainders.Length);
        vehicleObject.transform.position = origin + Vector3.up * 7f;
        Invoke("UpdateStarshipExhaust", true);
        vehicleObject.transform.position = origin + Vector3.up * 6f;
        Physics.SyncTransforms();
        Invoke("UpdateStarshipExhaust", true);
        Invoke("UpdateHoverDust", true);
        float descending = dust.particleCount;
        foreach (float remainder in remainders) descending += remainder;
        Assert.That(descending, Is.EqualTo(hovering * 2f).Within(0.001f));
    }

    [UnityTest]
    public IEnumerator UnpoweredStarshipTouchdownBurstsOutwardAndFadesOnlyOnce()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
            .Invoke(null, new object[] { vehicle, "starship_scout" });
        UnityEngine.Object.DestroyImmediate(dust.gameObject);
        Invoke("CreateHoverDust");
        dust = vehicleObject.GetComponentInChildren<ParticleSystem>();
        ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = origin + Vector3.down * 0.5f;
        ground.transform.localScale = new Vector3(100f, 1f, 100f);
        yield return null;

        vehicleObject.transform.position = origin + Vector3.up * 4f;
        Physics.SyncTransforms();
        Invoke("UpdateHoverDust", false);
        Assert.That(dust.particleCount, Is.Zero);

        vehicleObject.transform.position = origin + Vector3.up * 0.2f;
        Physics.SyncTransforms();
        Invoke("UpdateHoverDust", false);
        Assert.That(dust.particleCount, Is.EqualTo(192));
        ParticleSystem.Particle[] particles = new ParticleSystem.Particle[192];
        dust.GetParticles(particles);
        Transform visuals = vehicleObject.transform.Find("Vehicle Geometry/Vehicle Visuals");
        Vector3[] nozzles =
        {
            visuals.Find("Downward Thruster 1").position,
            visuals.Find("Downward Thruster 2").position
        };
        foreach (ParticleSystem.Particle particle in particles)
        {
            Vector3 nozzle = (particle.position - nozzles[0]).sqrMagnitude
                < (particle.position - nozzles[1]).sqrMagnitude ? nozzles[0] : nozzles[1];
            Vector3 offset = Vector3.ProjectOnPlane(particle.position - nozzle, Vector3.up);
            Vector3 velocity = Vector3.ProjectOnPlane(particle.velocity, Vector3.up);
            Assert.That(particle.position.y, Is.EqualTo(0.12f).Within(0.01f));
            Assert.That(offset.magnitude, Is.LessThanOrEqualTo(0.81f));
            Assert.That(velocity.magnitude, Is.InRange(7.99f, 14.01f));
            Assert.That(Vector3.Dot(offset, velocity), Is.GreaterThanOrEqualTo(-0.001f));
        }
        Vector3 initialPosition = particles[0].position;
        dust.Simulate(0.5f, true, false, false);
        dust.GetParticles(particles);
        Assert.That(Vector3.Distance(initialPosition, particles[0].position), Is.GreaterThan(3.9f));
        Assert.That(particles[0].GetCurrentSize(dust), Is.GreaterThan(2f));
        Assert.That(particles[0].GetCurrentColor(dust).a, Is.InRange(100, 115));

        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        Invoke("UpdateHoverDust", false);
        Assert.That(dust.particleCount, Is.Zero);
        vehicleObject.transform.position = origin + Vector3.up * 4f;
        Physics.SyncTransforms();
        Invoke("UpdateHoverDust", false);
        vehicleObject.transform.position = origin + Vector3.up * 0.2f;
        Physics.SyncTransforms();
        Invoke("UpdateHoverDust", false);
        Assert.That(dust.particleCount, Is.EqualTo(192));
    }

    [UnityTest]
    public IEnumerator StarshipTouchdownThudsOnceForEachLanding()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
            .Invoke(null, new object[] { vehicle, "starship_scout" });
        UnityEngine.Object.DestroyImmediate(dust.gameObject);
        Invoke("CreateHoverDust");
        dust = vehicleObject.GetComponentInChildren<ParticleSystem>();
        Invoke("CreateTouchdownAudio");
        AudioSource audio = (AudioSource)vehicleType
            .GetField("touchdownAudio", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        AudioClip clip = audio.clip;
        ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = origin + Vector3.down * 0.5f;
        ground.transform.localScale = new Vector3(100f, 1f, 100f);
        yield return null;
        try
        {
            Assert.That(audio.spatialBlend, Is.EqualTo(1f));
            Assert.That(audio.rolloffMode, Is.EqualTo(AudioRolloffMode.Linear));
            Assert.That(audio.maxDistance, Is.EqualTo(500f));
            vehicleObject.transform.position = origin + Vector3.up * 0.2f;
            Physics.SyncTransforms();
            Invoke("UpdateHoverDust", false);
            Assert.That(audio.isPlaying, Is.False, "Spawning on the ground is not a landing.");

            foreach (bool powered in new[] { false, true })
            {
                vehicleObject.transform.position = origin + Vector3.up * 4f;
                Physics.SyncTransforms();
                Invoke("UpdateHoverDust", powered);
                Assert.That(audio.isPlaying, Is.False);
                vehicleObject.transform.position = origin + Vector3.up * 0.2f;
                Physics.SyncTransforms();
                Invoke("UpdateHoverDust", powered);
                Assert.That(audio.isPlaying, Is.True, "Touchdown should play the thud.");
                audio.Stop();
                Invoke("UpdateHoverDust", powered);
                Assert.That(audio.isPlaying, Is.False, "Remaining on the ground must not replay it.");
            }
        }
        finally
        {
            audio.Stop();
            audio.clip = null;
            UnityEngine.Object.Destroy(clip);
        }
    }

    [UnityTest]
    public IEnumerator TouchdownCloudIncludesUnsupportedEnginesAndDoesNotTriggerOnSpawn()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
            .Invoke(null, new object[] { vehicle, "starship_scout" });
        UnityEngine.Object.DestroyImmediate(dust.gameObject);
        Invoke("CreateHoverDust");
        dust = vehicleObject.GetComponentInChildren<ParticleSystem>();
        Transform thruster = vehicleObject.transform.Find("Vehicle Geometry/Vehicle Visuals/Downward Thruster 1");
        ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = new Vector3(thruster.position.x, -0.5f, thruster.position.z);
        ground.transform.localScale = new Vector3(1f, 1f, 1f);
        yield return null;

        vehicleObject.transform.position = origin + Vector3.up * 0.2f;
        Physics.SyncTransforms();
        Invoke("UpdateHoverDust", false);
        Assert.That(dust.particleCount, Is.Zero);
        vehicleObject.transform.position = origin + Vector3.up * 4f;
        Physics.SyncTransforms();
        Invoke("UpdateHoverDust", false);
        vehicleObject.transform.position = origin + Vector3.up * 0.2f;
        Physics.SyncTransforms();
        Invoke("UpdateHoverDust", false);
        Assert.That(dust.particleCount, Is.EqualTo(192));
        ParticleSystem.Particle[] particles = new ParticleSystem.Particle[192];
        dust.GetParticles(particles);
        Transform otherThruster = vehicleObject.transform.Find("Vehicle Geometry/Vehicle Visuals/Downward Thruster 2");
        int nearOtherThruster = 0;
        foreach (ParticleSystem.Particle particle in particles)
            if (Mathf.Abs(particle.position.x - otherThruster.position.x) < 1f) nearOtherThruster++;
        Assert.That(nearOtherThruster, Is.EqualTo(96));
    }

    [UnityTest]
    public IEnumerator TouchdownBurstsFromEveryEngineOnUnevenGround()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = origin + Vector3.down * 0.5f;
        ground.transform.localScale = new Vector3(100f, 1f, 100f);
        GameObject raisedGround = GameObject.CreatePrimitive(PrimitiveType.Cube);
        raisedGround.transform.SetParent(ground.transform, true);

        foreach (var ship in new[]
        {
            new { Id = "starship_scout", Engines = 2 },
            new { Id = "starship_freighter", Engines = 4 },
            new { Id = "starship_destroyer", Engines = 8 }
        })
        {
            vehicleObject.transform.position = origin;
            loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
                .Invoke(null, new object[] { vehicle, ship.Id });
            UnityEngine.Object.DestroyImmediate(dust.gameObject);
            Invoke("CreateHoverDust");
            dust = vehicleObject.GetComponentInChildren<ParticleSystem>();
            yield return null;

            Transform visuals = vehicleObject.transform.Find("Vehicle Geometry/Vehicle Visuals");
            Transform firstThruster = visuals.Find("Downward Thruster 1");
            raisedGround.transform.position = new Vector3(firstThruster.position.x, 0.3f, firstThruster.position.z);
            raisedGround.transform.localScale = new Vector3(0.01f, 0.6f, 0.01f);
            vehicleObject.transform.position = origin + Vector3.up * 4f;
            Physics.SyncTransforms();
            Invoke("UpdateHoverDust", false);
            int existingParticles = ship.Engines == 8 ? 1100 : 0;
            if (existingParticles > 0)
            {
                dust.Play();
                dust.Emit(existingParticles);
            }
            vehicleObject.transform.position = origin + Vector3.up * 0.8f;
            Physics.SyncTransforms();
            Invoke("UpdateHoverDust", false);
            Assert.That(dust.particleCount, Is.EqualTo(existingParticles + ship.Engines * 96), ship.Id);
            ParticleSystem.Particle[] particles = new ParticleSystem.Particle[dust.particleCount];
            dust.GetParticles(particles);
            for (int i = 0; i < ship.Engines; i++)
            {
                Transform thruster = visuals.Find($"Downward Thruster {i + 1}");
                int count = 0;
                foreach (ParticleSystem.Particle particle in particles)
                {
                    if (Mathf.Abs(particle.startSize - 0.2f) > 0.001f) continue;
                    Vector3 offset = particle.position - thruster.position;
                    if (Mathf.Abs(offset.x) < 1f && Mathf.Abs(offset.z) < 1f) count++;
                }
                Assert.That(count, Is.EqualTo(96), $"{ship.Id} engine {i + 1}");
            }
            dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            Invoke("UpdateHoverDust", false);
            Assert.That(dust.particleCount, Is.Zero, "A stationary ship must not burst repeatedly.");
        }
    }

    [UnityTest]
    public IEnumerator HullTouchdownTriggersAllEnginesWhenNoNozzleIsOverTerrain()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
            .Invoke(null, new object[] { vehicle, "starship_scout" });
        UnityEngine.Object.DestroyImmediate(dust.gameObject);
        Invoke("CreateHoverDust");
        dust = vehicleObject.GetComponentInChildren<ParticleSystem>();
        ground = new GameObject("Narrow terrain");
        ground.SetActive(false);
        ground.transform.position = origin;
        ground.transform.localScale = new Vector3(0.1f, 1f, 0.1f);
        Component terrain = ground.AddComponent(Type.GetType("UnevenGround, Assembly-CSharp"));
        terrain.GetType().GetField("heightAmplitude", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(terrain, 0f);
        ground.SetActive(true);
        yield return null;

        vehicleObject.transform.position = origin + Vector3.up * 4f;
        Physics.SyncTransforms();
        Invoke("UpdateHoverDust", false);
        vehicleObject.transform.position = origin + Vector3.up * 0.2f;
        Physics.SyncTransforms();
        Invoke("UpdateHoverDust", false);
        Assert.That(dust.particleCount, Is.EqualTo(192));
        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        Invoke("UpdateHoverDust", false);
        Assert.That(dust.particleCount, Is.Zero);
    }

    [UnityTest]
    public IEnumerator StarshipEngineSpoolsWithPowerAndReversesSmoothly()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
            .Invoke(null, new object[] { vehicle, "starship_scout" });
        Invoke("CreateEngineAudio");
        AudioSource audio = vehicleObject.GetComponent<AudioSource>();
        AudioClip clip = audio.clip;
        try
        {
            Assert.That(clip.name, Is.EqualTo("Procedural Starship Engine"));
            Assert.That(audio.spatialBlend, Is.EqualTo(1f));
            Assert.That(audio.rolloffMode, Is.EqualTo(AudioRolloffMode.Linear));
            Assert.That(audio.maxDistance, Is.EqualTo(500f));
            Invoke("ApplyEngineAudioState", true);
            Invoke("UpdateStarshipEngineAudio", true, 1.5f);
            Assert.That(audio.volume, Is.EqualTo(0.275f).Within(0.001f));
            Assert.That(audio.pitch, Is.EqualTo(0.7f).Within(0.001f));

            Invoke("UpdateStarshipEngineAudio", false, 0.5f);
            Assert.That(audio.volume, Is.EqualTo(0.165f).Within(0.001f));
            Assert.That(audio.pitch, Is.EqualTo(0.58f).Within(0.001f));
            Invoke("ApplyEngineAudioState", true);
            Assert.That(audio.pitch, Is.EqualTo(0.58f).Within(0.001f));
            Invoke("UpdateStarshipEngineAudio", true, 3f);
            Assert.That(audio.volume, Is.EqualTo(0.55f).Within(0.001f));
            Assert.That(audio.pitch, Is.EqualTo(1f).Within(0.001f));

            Invoke("UpdateStarshipEngineAudio", false, 2.5f);
            Assert.That(audio.volume, Is.Zero);
            Assert.That(audio.pitch, Is.EqualTo(0.4f).Within(0.001f));
        }
        finally
        {
            audio.Stop();
            audio.clip = null;
            UnityEngine.Object.Destroy(clip);
            AudioSource thruster = (AudioSource)vehicleType
                .GetField("thrusterAudio", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
            UnityEngine.Object.Destroy(thruster.clip);
            thruster.clip = null;
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator StarshipThrusterSoundFollowsFlamesAndPower()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
            .Invoke(null, new object[] { vehicle, "starship_scout" });
        Invoke("CreateEngineAudio");
        Invoke("CreateStarshipExhaust");
        AudioSource engine = (AudioSource)vehicleType
            .GetField("engineAudio", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        AudioSource thruster = (AudioSource)vehicleType
            .GetField("thrusterAudio", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        AudioClip engineClip = engine.clip;
        AudioClip thrusterClip = thruster.clip;
        try
        {
            Assert.That(thrusterClip.name, Is.EqualTo("Procedural Starship Thruster"));
            Assert.That(thruster.spatialBlend, Is.EqualTo(1f));
            Assert.That(thruster.rolloffMode, Is.EqualTo(AudioRolloffMode.Linear));
            Assert.That(thruster.maxDistance, Is.EqualTo(500f));
            Invoke("UpdateStarshipExhaust", true);
            Assert.That(thruster.volume, Is.Zero);
            vehicleObject.transform.position += Vector3.up;
            Invoke("UpdateStarshipExhaust", true);
            Assert.That(thruster.volume, Is.GreaterThan(0f));
            Invoke("UpdateThrusterAudio", true, 1f);
            Assert.That(thruster.volume, Is.EqualTo(0.7f).Within(0.001f));

            Invoke("UpdateStarshipExhaust", false);
            Assert.That(thruster.volume, Is.LessThan(0.7f));
            Invoke("UpdateThrusterAudio", false, 1f);
            Assert.That(thruster.volume, Is.Zero);
            Invoke("UpdateStarshipExhaust", true);
            Assert.That(thruster.volume, Is.Zero);
        }
        finally
        {
            engine.Stop();
            thruster.Stop();
            engine.clip = null;
            thruster.clip = null;
            UnityEngine.Object.Destroy(engineClip);
            UnityEngine.Object.Destroy(thrusterClip);
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator GroundVehicleEngineReversesSpoolWithoutJumping()
    {
        Invoke("CreateEngineAudio");
        AudioSource audio = vehicleObject.GetComponent<AudioSource>();
        AudioClip clip = audio.clip;
        try
        {
            Invoke("ApplyEngineAudioState", true);
            Invoke("UpdateVehicleEngineAudio", true, 0.5f);
            Assert.That(audio.volume, Is.EqualTo(0.25f).Within(0.001f));
            float pitch = audio.pitch;
            Invoke("UpdateVehicleEngineAudio", false, 0.1f);
            Assert.That(audio.pitch, Is.LessThan(pitch));
            pitch = audio.pitch;
            Invoke("ApplyEngineAudioState", true);
            Assert.That(audio.pitch, Is.EqualTo(pitch).Within(0.001f));
            Invoke("UpdateVehicleEngineAudio", true, 2f);
            Assert.That(audio.volume, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(audio.pitch, Is.EqualTo(1f).Within(0.001f));
            Invoke("UpdateVehicleEngineAudio", false, 2f);
            Assert.That(audio.volume, Is.Zero);
            Assert.That(audio.isPlaying, Is.False);
        }
        finally
        {
            audio.Stop();
            audio.clip = null;
            UnityEngine.Object.Destroy(clip);
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator GroundVehicleThudsOnceWhenHoverEnds()
    {
        vehicleType.BaseType.GetProperty("IsClient").SetValue(vehicle, true);
        Invoke("CreateEngineAudio");
        AudioSource engine = (AudioSource)vehicleType
            .GetField("engineAudio", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        Invoke("UpdateVehicleTouchdown", 0f);
        Assert.That(vehicleType.GetField("touchdownAudio", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(vehicle), Is.Null);
        Assert.That(vehicleType.GetField("steamAudio", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(vehicle), Is.Null);
        Invoke("UpdateVehicleTouchdown", 1.5f);
        Invoke("UpdateVehicleTouchdown", 0.05f);
        Assert.That(vehicleType.GetField("touchdownAudio", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(vehicle), Is.Null);
        Invoke("UpdateVehicleTouchdown", 0f);
        AudioSource audio = (AudioSource)vehicleType
            .GetField("touchdownAudio", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        AudioSource[] vents = (AudioSource[])vehicleType
            .GetField("steamAudio", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        float[] times = (float[])vehicleType
            .GetField("steamReleaseTimes", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        AudioClip clip = audio.clip;
        try
        {
            Assert.That(audio.spatialBlend, Is.EqualTo(1f));
            Assert.That(audio.maxDistance, Is.EqualTo(35f));
            Assert.That(audio.isPlaying, Is.True);
            Assert.That(vents.Length, Is.EqualTo(1));
            Assert.That(times[0] - Time.time, Is.InRange(2f, 5f));
            audio.Stop();
            float scheduled = times[0];
            Invoke("UpdateVehicleTouchdown", 0f);
            Assert.That(audio.isPlaying, Is.False);
            Assert.That(times[0], Is.EqualTo(scheduled));
            Invoke("UpdateVehicleTouchdown", 1.5f);
            Invoke("UpdateVehicleTouchdown", 0f);
            Assert.That(audio.isPlaying, Is.True);
            Assert.That(times[0] - Time.time, Is.InRange(2f, 5f));
        }
        finally
        {
            audio.Stop();
            audio.clip = null;
            UnityEngine.Object.Destroy(clip);
            UnityEngine.Object.Destroy(engine.clip);
            engine.clip = null;
            UnityEngine.Object.Destroy(vents[0].clip);
            vents[0].clip = null;
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator BargeLandingDoesNotReleaseEngineSteam()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
            .Invoke(null, new object[] { vehicle, "hm77" });
        vehicleType.BaseType.GetProperty("IsClient").SetValue(vehicle, true);
        Invoke("UpdateVehicleTouchdown", 1.5f);
        Invoke("UpdateVehicleTouchdown", 0f);
        AudioSource touchdown = (AudioSource)vehicleType
            .GetField("touchdownAudio", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        try
        {
            Assert.That(touchdown.isPlaying, Is.True);
            Assert.That(vehicleType.GetField("steamAudio", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(vehicle), Is.Null);
        }
        finally
        {
            UnityEngine.Object.Destroy(touchdown.clip);
            touchdown.clip = null;
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator StarshipLandingSchedulesSteamRegardlessOfPowerChanges()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
            .Invoke(null, new object[] { vehicle, "starship_freighter" });
        UnityEngine.Object.DestroyImmediate(dust.gameObject);
        Invoke("CreateHoverDust");
        dust = vehicleObject.GetComponentInChildren<ParticleSystem>();
        ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = origin + Vector3.down * 0.5f;
        ground.transform.localScale = new Vector3(100f, 1f, 100f);
        vehicleType.BaseType.GetProperty("IsClient").SetValue(vehicle, true);
        Invoke("CreateEngineAudio");
        AudioSource engine = (AudioSource)vehicleType
            .GetField("engineAudio", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        AudioSource thruster = (AudioSource)vehicleType
            .GetField("thrusterAudio", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        AudioSource[] vents = null;
        AudioSource touchdown = null;
        try
        {
            Invoke("OnPoweredChanged", true, false);
            Assert.That(vehicleType.GetField("steamAudio", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(vehicle), Is.Null, "Shutdown must not schedule a release.");
            vehicleObject.transform.position = origin + Vector3.up * 4f;
            Physics.SyncTransforms();
            Invoke("UpdateHoverDust", false);
            vehicleObject.transform.position = origin + Vector3.up * 0.2f;
            Physics.SyncTransforms();
            Invoke("UpdateHoverDust", false);
            vents = (AudioSource[])vehicleType
                .GetField("steamAudio", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
            float[] times = (float[])vehicleType
                .GetField("steamReleaseTimes", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
            touchdown = (AudioSource)vehicleType
                .GetField("touchdownAudio", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
            Assert.That(vents.Length, Is.EqualTo(4));
            for (int i = 0; i < vents.Length; i++)
            {
                Assert.That(times[i] - Time.time, Is.InRange(2f, 5f));
                Assert.That(vents[i].spatialBlend, Is.EqualTo(1f));
                Assert.That(vents[i].maxDistance, Is.EqualTo(500f));
                Assert.That(vents[i].transform.localPosition,
                    Is.Not.EqualTo(vents[(i + 1) % vents.Length].transform.localPosition));
                times[i] = 12f + i;
            }
            Invoke("OnPoweredChanged", false, true);
            Invoke("OnPoweredChanged", true, false);
            Assert.That(times[0], Is.EqualTo(12f), "Power changes must not cancel or reschedule releases.");
            Invoke("UpdateHoverDust", false);
            Assert.That(times[0], Is.EqualTo(12f), "Remaining landed must not reschedule releases.");
            Invoke("UpdateSteamAudio", 11.99f);
            Assert.That(vents[0].isPlaying, Is.False);
            Invoke("UpdateSteamAudio", 12f);
            Assert.That(vents[0].isPlaying, Is.True);
            Assert.That(vents[1].isPlaying, Is.False);
            vents[0].Stop();
            Invoke("UpdateSteamAudio", 12.5f);
            Assert.That(vents[0].isPlaying, Is.False);
            Invoke("UpdateSteamAudio", 20f);
            Assert.That(vents[0].isPlaying, Is.False);
            for (int i = 1; i < vents.Length; i++) Assert.That(vents[i].isPlaying, Is.True);

            vehicleObject.transform.position = origin + Vector3.up * 4f;
            Physics.SyncTransforms();
            Invoke("UpdateHoverDust", true);
            vehicleObject.transform.position = origin + Vector3.up * 0.2f;
            Physics.SyncTransforms();
            Invoke("UpdateHoverDust", true);
            foreach (float time in times) Assert.That(time - Time.time, Is.InRange(2f, 5f));
        }
        finally
        {
            if (vents != null)
            {
                UnityEngine.Object.Destroy(vents[0].clip);
                foreach (AudioSource vent in vents) vent.clip = null;
            }
            if (touchdown != null)
            {
                UnityEngine.Object.Destroy(touchdown.clip);
                touchdown.clip = null;
            }
            UnityEngine.Object.Destroy(engine.clip);
            UnityEngine.Object.Destroy(thruster.clip);
            engine.clip = null;
            thruster.clip = null;
        }
        yield return null;
    }

    private void EmitDust()
    {
        vehicleType.GetField("dustEmissionRemainder", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(vehicle, 1f);
        Invoke("UpdateHoverDust", true);
    }

    private void SetPower(bool value)
    {
        power.GetType().GetProperty("Value").SetValue(power, value);
    }

    private void Invoke(string method, params object[] arguments)
    {
        vehicleType.GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(vehicle, arguments);
    }
}
