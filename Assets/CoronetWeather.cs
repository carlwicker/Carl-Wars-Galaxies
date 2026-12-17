using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public sealed class CoronetWeather : MonoBehaviour
{
    private const float RainHeight = 22f;
    private const float FallSpeed = 24f;
    private const double WeatherCycleSeconds = 180d;
    private const double RainSeconds = 75d;
    private CameraFollow cameraRig;
    private Camera sceneCamera;
    private ParticleSystem rain;
    private Material rainMaterial;
    private double sceneStartTime;
    private bool sheltered;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneLoadHandler()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "Coronet") return;
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponent<CoronetWeather>() != null) return;

        GameObject weather = new GameObject("Coronet Weather");
        SceneManager.MoveGameObjectToScene(weather, scene);
        weather.AddComponent<CoronetWeather>();
    }

    private void Awake()
    {
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        {
            cameraRig = root.GetComponentInChildren<CameraFollow>();
            if (cameraRig != null) break;
        }
        sceneCamera = cameraRig != null ? cameraRig.GetComponentInChildren<Camera>() : null;
        if (sceneCamera == null)
        {
            Debug.LogError("Cannot create Coronet rain: the scene camera rig is missing.", this);
            enabled = false;
            return;
        }

        Material template = Resources.Load<Material>("HoverDust");
        if (template == null)
        {
            Debug.LogError("Cannot create Coronet rain: the HoverDust particle material is missing.", this);
            enabled = false;
            return;
        }
        rainMaterial = new Material(template) { color = Color.white };
        sceneStartTime = Time.realtimeSinceStartupAsDouble;

        GameObject rainObject = new GameObject("Rain");
        rainObject.transform.SetParent(transform, false);
        rain = rainObject.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = rain.main;
        main.playOnAwake = false;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = 1.5f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.14f);
        main.startColor = new Color(0.7f, 0.8f, 1f, 0.7f);
        main.maxParticles = 4000;
        ParticleSystem.ShapeModule shape = rain.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        ParticleSystem.VelocityOverLifetimeModule velocity = rain.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        ParticleSystem.CollisionModule collision = rain.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.quality = ParticleSystemCollisionQuality.Medium;
        collision.lifetimeLoss = 1f;
        collision.bounce = 0f;
        collision.collidesWith = Physics.DefaultRaycastLayers;

        ParticleSystemRenderer renderer = rain.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.07f;
        renderer.lengthScale = 1.5f;
        renderer.sharedMaterial = rainMaterial;
        renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
        {
            ParticleSystemVertexStream.Position,
            ParticleSystemVertexStream.Normal,
            ParticleSystemVertexStream.Color,
            ParticleSystemVertexStream.UV
        });
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        UpdateWeather(0d);
        rain.Play();
    }

    private void LateUpdate()
    {
        NetworkManager manager = NetworkManager.Singleton;
        bool networkActive = manager != null && manager.IsListening
            && (manager.IsServer || manager.IsConnectedClient);
        double time = networkActive ? manager.ServerTime.Time : Time.realtimeSinceStartupAsDouble - sceneStartTime;
        UpdateWeather(time);
    }

    private void UpdateWeather(double time)
    {
        Transform target = cameraRig.Target;
        Vector3 position = target != null ? target.position : cameraRig.transform.position;
        rain.transform.position = position + Vector3.up * RainHeight;

        bool inside = target != null && HousingStructure.ContainsPlayerInAnyStructure(target.position);
        if (inside && !sheltered) rain.Clear();
        sheltered = inside;

        float width = sceneCamera.orthographic
            ? Mathf.Clamp(sceneCamera.orthographicSize * 2.5f, 30f, 160f) : 30f;
        ParticleSystem.ShapeModule shape = rain.shape;
        shape.scale = new Vector3(width, 0.01f, width);
        ParticleSystem.EmissionModule emission = rain.emission;
        emission.enabled = IsRainingAtTime(time) && !inside;
        emission.rateOverTime = Mathf.Clamp(350f * width * width / 900f, 350f, 2400f);

        Vector3 wind = WindAtTime(time);
        ParticleSystem.VelocityOverLifetimeModule velocity = rain.velocityOverLifetime;
        velocity.x = wind.x;
        velocity.y = -FallSpeed;
        velocity.z = wind.z;
    }

    private static bool IsRainingAtTime(double time)
    {
        double phase = ((time % WeatherCycleSeconds) + WeatherCycleSeconds) % WeatherCycleSeconds;
        return phase < RainSeconds;
    }

    private static Vector3 WindAtTime(double time)
    {
        float speed = 6f * Mathf.Max(0f, (float)Math.Sin(time * 0.05d));
        double direction = time * 0.025d;
        return new Vector3((float)Math.Cos(direction) * speed, 0f, (float)Math.Sin(direction) * speed);
    }

    private void OnDestroy()
    {
        if (rainMaterial != null) Destroy(rainMaterial);
    }
}
