using System.Collections.Generic;
using System.Text;
using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class TerminalCombatTarget : MonoBehaviour
{
    private static readonly Dictionary<FixedString128Bytes, TerminalCombatTarget> Targets =
        new Dictionary<FixedString128Bytes, TerminalCombatTarget>();

    private Renderer[] visualRenderers;
    private Collider targetCollider;
    private Light[] lights;
    private float[] lightIntensities;
    private TerminalLightFlicker flicker;
    private Material[][] originalMaterials;
    private Material[][] fadeMaterials;
    private ParticleSystem smoke;
    private ParticleSystem sparks;
    private Material smokeMaterial;
    private Material sparkMaterial;
    private bool smokeMaterialMissing;
    private bool sparkMaterialMissing;
    private bool initialized;
    private string displayName;
    private float integrity = TerminalCombatManager.MaximumIntegrity;
    private double respawnTime;
    private float nextSparkTime;
    private TerminalCombatTarget linkedTarget;

    public FixedString128Bytes Id { get; private set; }
    internal FixedString128Bytes IntegrityId => IsLightCube && linkedTarget != null ? linkedTarget.Id : Id;
    public bool IsAvailable => initialized && integrity > 0f && gameObject.activeInHierarchy;
    public float Integrity => integrity;
    public string DisplayName => displayName;
    public bool IsLightCube { get; private set; }
    internal Vector3 ExplosionPosition => IsLightCube && linkedTarget != null
        ? linkedTarget.transform.position : transform.position;

    internal static TerminalCombatTarget Create(GameObject target, string name, GameObject lightCube,
        GameObject extraVisual = null)
    {
        TerminalCombatTarget component = target.AddComponent<TerminalCombatTarget>();
        component.Initialize(name, extraVisual, false);
        TerminalCombatTarget light = lightCube != null ? lightCube.GetComponent<TerminalCombatTarget>() : null;
        if (light == null || !light.initialized || !component.initialized)
        {
            Debug.LogError($"Cannot link the light cube to terminal '{name}'.", target);
            return component;
        }
        component.linkedTarget = light;
        light.linkedTarget = component;
        component.RefreshState();
        return component;
    }

    internal static TerminalCombatTarget CreateLight(GameObject target, string name)
    {
        TerminalCombatTarget component = target.AddComponent<TerminalCombatTarget>();
        component.Initialize(name, null, true);
        return component;
    }

    private void Initialize(string name, GameObject extraVisual, bool isLightCube)
    {
        string path = string.Empty;
        Transform current = transform;
        while (current != null)
        {
            path = "/" + current.name + path;
            current = current.parent;
        }
        path = gameObject.scene.name + path;
        if (Encoding.UTF8.GetByteCount(path) > 125)
        {
            Debug.LogError($"Terminal combat target ID is too long: {path}", this);
            return;
        }
        Id = new FixedString128Bytes(path);
        if (Targets.TryGetValue(Id, out TerminalCombatTarget existing) && existing != null)
        {
            Debug.LogError($"Duplicate terminal combat target ID: {path}", this);
            return;
        }

        displayName = name;
        IsLightCube = isLightCube;
        List<Renderer> renderers = new List<Renderer>(GetComponentsInChildren<Renderer>(true));
        if (extraVisual != null) renderers.AddRange(extraVisual.GetComponentsInChildren<Renderer>(true));
        visualRenderers = renderers.ToArray();
        targetCollider = GetComponent<Collider>();
        if (targetCollider == null)
        {
            Debug.LogError("Terminal combat target requires a collider.", this);
            return;
        }
        lights = GetComponentsInChildren<Light>(true);
        lightIntensities = new float[lights.Length];
        for (int i = 0; i < lights.Length; i++) lightIntensities[i] = lights[i].intensity;
        flicker = GetComponent<TerminalLightFlicker>();
        Targets.Add(Id, this);
        initialized = true;
        RefreshState();
    }

    internal static bool TryFind(FixedString128Bytes id, out TerminalCombatTarget target)
    {
        return Targets.TryGetValue(id, out target) && target != null;
    }

    internal void RefreshState()
    {
        TerminalCombatManager manager = TerminalCombatManager.Instance;
        if (!initialized || manager == null || !manager.IsSpawned) return;
        TerminalIntegrityState state = manager.GetState(IntegrityId);
        ApplyState(state);
        if (linkedTarget != null && linkedTarget.initialized) linkedTarget.ApplyState(state);
    }

    private void ApplyState(TerminalIntegrityState state)
    {
        integrity = state.Integrity;
        respawnTime = state.RespawnTime;
        ApplyVisualState();
    }

    private void Update()
    {
        if (initialized && integrity > 0f && respawnTime > 0)
            ApplyVisualState();
        if (!IsLightCube && IsAvailable && integrity < TerminalCombatManager.MaximumIntegrity
            && nextSparkTime > 0f && Time.time >= nextSparkTime)
        {
            sparks.Emit(Random.Range(3, 9));
            nextSparkTime = Time.time + Random.Range(1.5f, 4f);
        }
    }

    private void ApplyVisualState()
    {
        TerminalCombatManager manager = TerminalCombatManager.Instance;
        if (manager == null || !manager.IsSpawned) return;
        bool alive = integrity > 0f;
        float fade = alive && respawnTime > 0
            ? Mathf.Clamp01((float)((manager.NetworkManager.ServerTime.Time - respawnTime)
                / TerminalCombatManager.FadeSeconds)) : alive ? 1f : 0f;

        if (alive && fade < 1f) EnsureFadeMaterials();
        else RestoreMaterials();
        for (int i = 0; i < visualRenderers.Length; i++)
        {
            Renderer visual = visualRenderers[i];
            if (visual == null) continue;
            bool isText = visual.GetComponentInParent<TMP_Text>() != null;
            visual.enabled = alive && (!isText || fade >= 1f);
            if (fadeMaterials == null || isText) continue;
            foreach (Material material in fadeMaterials[i])
            {
                if (material == null || !material.HasProperty("_BaseColor")) continue;
                Color color = material.GetColor("_BaseColor");
                color.a = fade;
                material.SetColor("_BaseColor", color);
            }
        }
        if (targetCollider != null) targetCollider.enabled = alive;
        if (flicker != null) flicker.enabled = alive && fade >= 1f;
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i] == null) continue;
            lights[i].enabled = alive;
            if (fade < 1f || !alive || flicker == null)
                lights[i].intensity = lightIntensities[i] * fade;
        }
        UpdateSmoke(alive ? 1f - integrity / TerminalCombatManager.MaximumIntegrity : 0f);
        if (!IsLightCube) UpdateSparks(alive && integrity < TerminalCombatManager.MaximumIntegrity);
        if (alive && fade >= 1f) respawnTime = 0;
    }

    private void EnsureFadeMaterials()
    {
        if (fadeMaterials != null) return;
        originalMaterials = new Material[visualRenderers.Length][];
        fadeMaterials = new Material[visualRenderers.Length][];
        for (int i = 0; i < visualRenderers.Length; i++)
        {
            Renderer visual = visualRenderers[i];
            if (visual == null || visual.GetComponentInParent<TMP_Text>() != null) continue;
            originalMaterials[i] = visual.sharedMaterials;
            fadeMaterials[i] = new Material[originalMaterials[i].Length];
            for (int j = 0; j < originalMaterials[i].Length; j++)
            {
                Material original = originalMaterials[i][j];
                if (original == null) continue;
                Material material = new Material(original);
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.SetOverrideTag("RenderType", "Transparent");
                material.renderQueue = (int)RenderQueue.Transparent;
                fadeMaterials[i][j] = material;
            }
            visual.sharedMaterials = fadeMaterials[i];
        }
    }

    private void RestoreMaterials()
    {
        if (fadeMaterials == null) return;
        for (int i = 0; i < fadeMaterials.Length; i++)
        {
            if (fadeMaterials[i] == null) continue;
            if (visualRenderers[i] != null) visualRenderers[i].sharedMaterials = originalMaterials[i];
            foreach (Material material in fadeMaterials[i])
                if (material != null) Destroy(material);
        }
        originalMaterials = null;
        fadeMaterials = null;
    }

    private void UpdateSmoke(float damageFraction)
    {
        if (damageFraction <= 0f)
        {
            if (smoke != null) smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return;
        }
        if (smoke == null)
        {
            if (smokeMaterialMissing) return;
            Material template = Resources.Load<Material>("HoverDust");
            if (template == null)
            {
                smokeMaterialMissing = true;
                Debug.LogError("Could not load the particle material for terminal smoke.", this);
                return;
            }
            smokeMaterial = new Material(template) { color = Color.white };
            GameObject smokeObject = new GameObject("Terminal damage smoke");
            smokeObject.transform.SetParent(transform, false);
            smokeObject.transform.localPosition = Vector3.up * 0.5f;
            smoke = smokeObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = smoke.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            main.startColor = new Color(0.25f, 0.25f, 0.25f, 0.7f);
            ParticleSystem.ShapeModule shape = smoke.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.6f, 0.1f, 0.6f);
            ParticleSystem.VelocityOverLifetimeModule velocity = smoke.velocityOverLifetime;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.5f, 1.2f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.enabled = true;
            ParticleSystem.SizeOverLifetimeModule size = smoke.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.8f));
            Gradient fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.2f),
                    new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule color = smoke.colorOverLifetime;
            color.enabled = true;
            color.color = new ParticleSystem.MinMaxGradient(fade);
            ParticleSystemRenderer renderer = smoke.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = smokeMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        ParticleSystem.EmissionModule emission = smoke.emission;
        emission.rateOverTime = damageFraction * 35f;
        if (!smoke.isPlaying) smoke.Play();
    }

    private void UpdateSparks(bool damaged)
    {
        if (!damaged)
        {
            nextSparkTime = 0f;
            if (sparks != null) sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return;
        }
        if (sparks == null)
        {
            if (sparkMaterialMissing) return;
            Shader shader = Resources.Load<Shader>("WaypointEffect");
            if (shader == null)
            {
                sparkMaterialMissing = true;
                Debug.LogError("Could not load the particle shader for terminal sparks.", this);
                return;
            }
            sparkMaterial = new Material(shader);
            sparkMaterial.SetColor("_Color", new Color(3f, 3f, 3f, 1f));
            sparkMaterial.SetFloat("_SoftParticle", 1f);
            GameObject sparkObject = new GameObject("Terminal damage sparks");
            sparkObject.transform.SetParent(transform, false);
            sparks = sparkObject.AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = sparks.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.4f, 0.05f), Color.yellow);
            main.gravityModifier = 1.5f;
            ParticleSystem.EmissionModule emission = sparks.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = Vector3.one;
            shape.randomDirectionAmount = 1f;
            ParticleSystem.ColorOverLifetimeModule color = sparks.colorOverLifetime;
            color.enabled = true;
            Gradient fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = new ParticleSystem.MinMaxGradient(fade);
            ParticleSystemRenderer renderer = sparks.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = sparkMaterial;
            renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV
            });
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        if (!sparks.isPlaying) sparks.Play();
        if (nextSparkTime <= 0f) nextSparkTime = Time.time + Random.Range(1.5f, 4f);
    }

    internal static void PlayExplosion(Vector3 position)
    {
        GameObject effect = new GameObject("Terminal explosion");
        effect.transform.position = position;
        ParticleSystem particles = effect.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = particles.main;
        main.loop = false;
        main.duration = 0.5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 9f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 1.5f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.25f, 0.02f), Color.yellow);
        ParticleSystem.EmissionModule emission = particles.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 60) });
        ParticleSystem.ShapeModule shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        Material template = Resources.Load<Material>("HoverDust");
        if (template == null)
            Debug.LogError("Could not load the particle material for terminal explosions.");
        else
            particles.GetComponent<ParticleSystemRenderer>().sharedMaterial = template;
        particles.Play();
        Destroy(effect, 2f);
    }

    internal void ResetState()
    {
        if (!initialized) return;
        integrity = TerminalCombatManager.MaximumIntegrity;
        respawnTime = 0;
        RestoreMaterials();
        foreach (Renderer visual in visualRenderers)
            if (visual != null) visual.enabled = true;
        if (targetCollider != null) targetCollider.enabled = true;
        if (flicker != null) flicker.enabled = true;
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i] == null) continue;
            lights[i].enabled = true;
            lights[i].intensity = lightIntensities[i];
        }
        UpdateSmoke(0f);
        UpdateSparks(false);
    }

    private void OnGUI()
    {
        if (!IsAvailable || Camera.main == null) return;
        NetworkManager manager = NetworkManager.Singleton;
        NetworkObject player = manager != null ? manager.LocalClient?.PlayerObject : null;
        PlayerInteraction interaction = player != null ? player.GetComponent<PlayerInteraction>() : null;
        if (interaction == null || interaction.SelectedTarget != transform) return;
        Vector3 screen = Camera.main.WorldToScreenPoint(transform.position + Vector3.up);
        if (screen.z <= 0f) return;
        PlayerHAM.DrawPool(screen.x - 72f, Screen.height - screen.y - 14f,
            integrity, new Color(0.7f, 0.7f, 0.7f), $"Integrity {integrity:0} / 100");
    }

    private void OnDestroy()
    {
        if (initialized && Targets.TryGetValue(Id, out TerminalCombatTarget target) && target == this)
            Targets.Remove(Id);
        RestoreMaterials();
        if (smokeMaterial != null) Destroy(smokeMaterial);
        if (sparkMaterial != null) Destroy(sparkMaterial);
    }
}
