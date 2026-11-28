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
