using System;
using System.Collections.Generic;
using UnityEngine;

internal static class ThrusterEffects
{
    internal const float AudioMaxDistance = 300f;

    internal static float GetWidth(Vector3Int dimensions)
    {
        return Mathf.Clamp(Mathf.Min(dimensions.x, dimensions.z) * 0.15f, 0.5f, 2f);
    }

    internal static Vector3 GetPosition(Vector3Int dimensions, int count, int index)
    {
        float width = GetWidth(dimensions);
        if (count == 1) return new Vector3(0f, -0.2f, 0f);
        int rows = (count + 1) / 2;
        float z = rows == 1 ? 0f : Mathf.Lerp(-(dimensions.z - width) * 0.5f,
            (dimensions.z - width) * 0.5f, (float)(index / 2) / (rows - 1));
        return new Vector3((index % 2 == 0 ? -1f : 1f) * (dimensions.x - width) * 0.5f,
            -0.2f, z);
    }

    internal static ParticleSystem CreateDust(
        Transform parent, bool heavy, bool thrustered, out AnimationCurve sizeCurve)
    {
        sizeCurve = null;
        Material dustMaterial = Resources.Load<Material>("HoverDust");
        if (dustMaterial == null)
        {
            Debug.LogError("Could not load the HoverDust material.", parent);
            return null;
        }

        GameObject dustObject = new GameObject("Hover Dust");
        dustObject.transform.SetParent(parent, false);
        ParticleSystem dust = dustObject.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = dust.main;
        main.playOnAwake = false;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
        main.startSize = heavy
            ? new ParticleSystem.MinMaxCurve(0.36f, 0.72f)
            : new ParticleSystem.MinMaxCurve(0.12f, 0.24f);
        main.startSpeed = 0f;
        main.maxParticles = thrustered ? 3072 : heavy ? 640 : 180;
        ParticleSystem.EmissionModule emission = dust.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = dust.shape;
        shape.enabled = false;
        ParticleSystem.SizeOverLifetimeModule size = dust.sizeOverLifetime;
        size.enabled = true;
        sizeCurve = AnimationCurve.Linear(0f, 1f, 1f, thrustered ? 10f : 2f);
        size.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);
        Gradient fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
        ParticleSystem.ColorOverLifetimeModule color = dust.colorOverLifetime;
        color.enabled = true;
        color.color = new ParticleSystem.MinMaxGradient(fade);

        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Mesh mesh = cube.GetComponent<MeshFilter>().sharedMesh;
        cube.SetActive(false);
        UnityEngine.Object.Destroy(cube);
        ParticleSystemRenderer renderer = dust.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.enableGPUInstancing = false;
        renderer.mesh = mesh;
        renderer.sharedMaterial = dustMaterial;
        renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
        {
            ParticleSystemVertexStream.Position,
            ParticleSystemVertexStream.Normal,
            ParticleSystemVertexStream.Color,
            ParticleSystemVertexStream.UV
        });
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        return dust;
    }

    internal static bool UpdateDust(
        ParticleSystem dust, Transform owner, Transform nozzleParent, Vector3[] positions,
        float width, float[] remainders, RaycastHit[] hits, bool powered, bool descending,
        bool landed, ref bool contactArmed, AnimationCurve sizeCurve, ref float sizeMultiplier,
        float deltaTime)
    {
        if (dust == null) return false;
        if (!powered && dust.isPlaying) dust.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        if (powered && !dust.isPlaying) dust.Play();

        const float dustRange = 12f;
        float closestProximity = -1f;
        bool enginesClear = true;
        bool engineTouching = false;
        for (int i = 0; i < positions.Length; i++)
        {
            Vector3 nozzle = nozzleParent.TransformPoint(positions[i]);
            if (!TryFindDustGround(nozzle, dustRange + 3f, hits, true, out RaycastHit ground))
            {
                remainders[i] = 0f;
                continue;
            }
            float groundDistance = nozzle.y - ground.point.y;
            float proximity = 1f - Mathf.Clamp01(groundDistance / dustRange);
            closestProximity = Mathf.Max(closestProximity, proximity);
            if (groundDistance <= 0.25f) enginesClear = false;
            if (groundDistance <= 0.05f) engineTouching = true;
            if (!powered)
            {
                remainders[i] = 0f;
                continue;
            }
            bool landing = descending || groundDistance < 0.5f;
            remainders[i] += (landing ? 140f : 70f) * proximity * deltaTime;
            int count = Mathf.FloorToInt(remainders[i]);
            remainders[i] -= count;
            EmitDust(dust, owner, width, ground.point, ground.normal, count, false);
        }

        bool touching = engineTouching || landed;
        bool touchdown = touching && contactArmed;
        if (enginesClear && !touching)
            contactArmed = true;
        else if (touchdown)
        {
            contactArmed = false;
            if (!dust.isPlaying) dust.Play();
            for (int i = 0; i < positions.Length; i++)
            {
                Vector3 nozzle = nozzleParent.TransformPoint(positions[i]);
                if (TryFindDustGround(nozzle, dustRange + 3f, hits, true, out RaycastHit ground))
                    EmitDust(dust, owner, width, ground.point, ground.normal, 96, true);
                else
                    EmitDust(dust, owner, width, nozzle, Vector3.up, 96, true);
            }
        }
        if (closestProximity >= 0f)
        {
            float multiplier = Mathf.Lerp(10f, 25f, closestProximity);
            if (!Mathf.Approximately(multiplier, sizeMultiplier))
            {
                sizeMultiplier = multiplier;
                float slope = multiplier - 1f;
                sizeCurve.MoveKey(0, new Keyframe(0f, 1f, slope, slope));
                sizeCurve.MoveKey(1, new Keyframe(1f, multiplier, slope, slope));
                ParticleSystem.SizeOverLifetimeModule size = dust.sizeOverLifetime;
                size.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);
            }
        }
        return touchdown;
    }

    private static void EmitDust(ParticleSystem dust, Transform owner, float width,
        Vector3 groundPoint, Vector3 groundNormal, int count, bool touchdown)
    {
        for (int i = 0; i < count; i++)
        {
            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            Vector3 outward = Vector3.ProjectOnPlane(
                owner.right * Mathf.Cos(angle) + owner.forward * Mathf.Sin(angle), groundNormal).normalized;
            ParticleSystem.EmitParams particle = new ParticleSystem.EmitParams
            {
                position = groundPoint + groundNormal * 0.12f
                    + outward * UnityEngine.Random.Range(0f, width * 0.4f),
                velocity = outward * (touchdown ? UnityEngine.Random.Range(8f, 14f)
                    : UnityEngine.Random.Range(2f, 4f)) + groundNormal * 0.15f,
                startSize = 0.2f,
                startLifetime = 1f
            };
            dust.Emit(particle, 1);
        }
    }

    internal static bool TryFindDustGround(Vector3 sample, float rayDistance, RaycastHit[] hits,
        bool thrustered, out RaycastHit ground)
    {
        int hitCount = Physics.RaycastNonAlloc(sample + Vector3.up * 3f, Vector3.down,
            hits, rayDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        ground = default;
        bool found = false;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = hits[i];
            if ((thrustered && hit.point.y > sample.y + 0.5f
                    && hit.collider.GetComponent<UnevenGround>() == null && !(hit.collider is TerrainCollider))
                || hit.collider.GetComponentInParent<Vehicle>() != null
                || hit.collider.GetComponentInParent<ScheduledShuttle>() != null
                || hit.collider.GetComponentInParent<PlayerInteraction>() != null
                || hit.collider.GetComponentInParent<WorldPickup>() != null)
                continue;
            if (!found || hit.distance < ground.distance)
            {
                ground = hit;
                found = true;
            }
        }
        return found;
    }

    internal static bool TryCreate(
        Transform parent,
        Vector3[] positions,
        float width,
        Mesh mesh,
        Material existingMaterial,
        out ParticleSystem[] exhaust,
        out ParticleSystem[] flames,
        out Light[] lights,
        out Material material)
    {
        exhaust = null;
        flames = null;
        lights = null;
        material = null;

        Shader glowShader = Resources.Load<Shader>("StarshipThrusterGlow");
        if (glowShader == null)
        {
            Debug.LogError("Could not load the starship thruster glow shader.", parent);
            return false;
        }

        if (mesh == null)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mesh = cube.GetComponent<MeshFilter>().sharedMesh;
            cube.SetActive(false);
            UnityEngine.Object.Destroy(cube);
        }

        material = existingMaterial;
        if (material == null)
        {
            material = new Material(glowShader);
            material.SetColor("_Color", new Color(4f, 4f, 4f, 1f));
        }
        exhaust = new ParticleSystem[positions.Length];
        flames = new ParticleSystem[positions.Length];
        lights = new Light[positions.Length];

        for (int i = 0; i < positions.Length; i++)
        {
            GameObject exhaustObject = new GameObject($"Thruster Exhaust {i + 1}");
            exhaustObject.transform.SetParent(parent, false);
            exhaustObject.transform.localPosition = positions[i];
            exhaustObject.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ParticleSystem jet = exhaustObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = jet.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(width * 0.2f, width * 0.4f);
            main.startColor = new Color(0.1f, 0.55f, 1f, 0.9f);
            main.maxParticles = 64;

            ParticleSystem.EmissionModule emission = jet.emission;
            emission.rateOverTime = 35f;
            ParticleSystem.ShapeModule shape = jet.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = width * 0.3f;
            ParticleSystem.ColorOverLifetimeModule color = jet.colorOverLifetime;
            color.enabled = true;
            Gradient fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = new ParticleSystem.MinMaxGradient(fade);

            ParticleSystemRenderer renderer = jet.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.enableGPUInstancing = false;
            renderer.mesh = mesh;
            renderer.sharedMaterial = material;
            renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV
            });
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            jet.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            exhaust[i] = jet;

            GameObject flameObject = UnityEngine.Object.Instantiate(exhaustObject, parent, false);
            flameObject.name = $"Thruster Flame {i + 1}";
            ParticleSystem flame = flameObject.GetComponent<ParticleSystem>();
            ParticleSystem.MainModule flameMain = flame.main;
            flameMain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.08f, 0.01f, 0.9f), new Color(1f, 0.9f, 0.02f, 0.9f));
            flameMain.startSpeed = new ParticleSystem.MinMaxCurve(5f, 9f);
            flameMain.startSize = new ParticleSystem.MinMaxCurve(width * 0.3f, width * 0.6f);
            flames[i] = flame;

            GameObject lightObject = new GameObject($"Thruster Light {i + 1}");
            lightObject.transform.SetParent(parent, false);
            lightObject.transform.localPosition = positions[i] + Vector3.up * 0.4f;
            lightObject.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Spot;
            light.range = 15f;
            light.spotAngle = 120f;
            light.shadows = LightShadows.None;
            light.enabled = false;
            lights[i] = light;
        }

        return true;
    }

    internal static void CreateSteamAudio(
        Transform parent, Vector3[] positions, float minDistance, float maxDistance,
        out AudioSource[] sources, out AudioClip clip, out float[] releaseTimes)
    {
        const int sampleRate = 44100;
        const int sampleCount = sampleRate * 3 / 4;
        float[] samples = new float[sampleCount];
        System.Random random = new System.Random(4817);
        float filteredNoise = 0f;
        for (int i = 0; i < sampleCount; i++)
        {
            float time = (float)i / sampleRate;
            float noise = (float)(random.NextDouble() * 2d - 1d);
            filteredNoise = filteredNoise * 0.75f + noise * 0.25f;
            float envelope = Mathf.Clamp01(time / 0.04f) * Mathf.Exp(-time * 4f)
                * Mathf.Clamp01((0.75f - time) / 0.08f);
            samples[i] = (noise - filteredNoise) * envelope * 0.65f;
        }
        clip = AudioClip.Create("Procedural Engine Steam Release", sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        sources = new AudioSource[positions.Length];
        releaseTimes = new float[positions.Length];
        for (int i = 0; i < sources.Length; i++)
        {
            GameObject vent = new GameObject($"Engine Steam Audio {i + 1}");
            vent.transform.SetParent(parent, false);
            vent.transform.localPosition = positions[i];
            AudioSource source = vent.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.dopplerLevel = 0f;
            source.volume = 0.7f;
            source.clip = clip;
            sources[i] = source;
            releaseTimes[i] = float.PositiveInfinity;
        }
    }

    internal static void ScheduleSteamReleases(float[] releaseTimes, float now)
    {
        for (int i = 0; i < releaseTimes.Length; i++)
            releaseTimes[i] = now + UnityEngine.Random.Range(2f, 5f);
    }

    internal static void UpdateSteamAudio(AudioSource[] sources, float[] releaseTimes, float now)
    {
        if (sources == null) return;
        for (int i = 0; i < sources.Length; i++)
        {
            if (now < releaseTimes[i]) continue;
            releaseTimes[i] = float.PositiveInfinity;
            sources[i].Play();
        }
    }

    internal static void DestroySteamAudio(
        ref AudioSource[] sources, ref AudioClip clip, ref float[] releaseTimes)
    {
        if (sources != null)
            foreach (AudioSource source in sources)
                if (source != null) UnityEngine.Object.Destroy(source.gameObject);
        if (clip != null) UnityEngine.Object.Destroy(clip);
        sources = null;
        clip = null;
        releaseTimes = null;
    }

    internal static AudioSource CreateTouchdownAudioSource(
        GameObject owner, Vector3 dimensions, bool starship, out AudioClip clip)
    {
        AudioSource source = owner.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = starship ? dimensions.magnitude * 0.5f + 5f : 2f;
        source.maxDistance = AudioMaxDistance;
        source.dopplerLevel = 0f;
        source.volume = 0.9f;
        source.pitch = Mathf.Clamp(1.2f - dimensions.magnitude * 0.01f, 0.55f, 1.2f);

        const int sampleRate = 44100;
        const int sampleCount = sampleRate * 3 / 4;
        float[] samples = new float[sampleCount];
        System.Random random = new System.Random(23456);
        float filteredNoise = 0f;
        for (int i = 0; i < sampleCount; i++)
        {
            float time = (float)i / sampleRate;
            filteredNoise = filteredNoise * 0.94f + (float)(random.NextDouble() * 2d - 1d) * 0.06f;
            float attack = Mathf.Clamp01(time / 0.005f);
            float lowThud = Mathf.Sin(2f * Mathf.PI * (85f * time - 30f * time * time))
                * Mathf.Exp(-time * 9f);
            float impact = filteredNoise * Mathf.Exp(-time * 18f);
            samples[i] = attack * (lowThud * 0.8f + impact * 0.6f);
        }
        clip = AudioClip.Create(starship ? "Procedural Starship Touchdown" : "Procedural Vehicle Touchdown",
            sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        source.clip = clip;
        return source;
    }

    internal static AudioClip CreateStarshipEngineClip(Vector3Int dimensions)
    {
        const int sampleRate = 44100;
        const int sampleCount = sampleRate * 2;
        float[] samples = new float[sampleCount];
        float baseFrequency = Mathf.Round(Mathf.Clamp(
            70f - dimensions.magnitude * 0.8f - dimensions.y * 1.2f
                - dimensions.x * 0.5f - dimensions.z * 0.15f,
            24f, 72f));

        for (int i = 0; i < sampleCount; i++)
        {
            float time = (float)i / sampleRate;
            float phase = Mathf.PI * 2f * baseFrequency * time;
            float turbine = Mathf.Sin(phase * 4f) * 0.12f
                + Mathf.Sin(phase * 6f) * 0.08f
                + Mathf.Sin(phase * 9f) * 0.04f;
            float pulse = 0.85f + 0.15f * Mathf.Sin(Mathf.PI * 2f * 4f * time);
            samples[i] = (Mathf.Sin(phase) * 0.2f + Mathf.Sin(phase * 2f) * 0.1f + turbine) * pulse;
        }

        AudioClip clip = AudioClip.Create("Procedural Starship Engine", sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    internal static AudioSource CreateAudioSource(
        GameObject owner,
        AudioRolloffMode rolloffMode,
        float minDistance,
        float maxDistance,
        int seed,
        out AudioClip clip)
    {
        AudioSource source = owner.AddComponent<AudioSource>();
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.rolloffMode = rolloffMode;
        source.minDistance = minDistance;
        source.maxDistance = maxDistance;
        source.dopplerLevel = 0f;
        source.volume = 0f;

        const int sampleRate = 44100;
        const int sampleCount = sampleRate * 2;
        float[] samples = new float[sampleCount];
        System.Random random = new System.Random(seed);
        for (int i = 0; i < sampleCount; i++)
            samples[i] = (float)(random.NextDouble() * 2d - 1d);

        // Warm the filter across the loop boundary to avoid a reset discontinuity.
        float filteredNoise = 0f;
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < sampleCount; i++)
            {
                filteredNoise = filteredNoise * 0.9f + samples[i] * 0.1f;
                if (pass == 1)
                {
                    float time = (float)i / sampleRate;
                    float pulse = 0.85f + 0.15f * Mathf.Sin(Mathf.PI * 2f * 3f * time);
                    samples[i] = (filteredNoise * 0.8f
                        + Mathf.Sin(Mathf.PI * 2f * 78f * time) * 0.15f) * pulse;
                }
            }
        }
        clip = AudioClip.Create("Procedural Starship Thruster", sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        source.clip = clip;
        return source;
    }

    internal static void Update(
        ParticleSystem[] exhaust,
        ParticleSystem[] flames,
        Light[] lights,
        bool powered,
        bool ascending,
        bool inOrbit,
        ref bool flamesInOrbit)
    {
        if (exhaust == null) return;

        bool flameColorChanged = inOrbit != flamesInOrbit;
        flamesInOrbit = inOrbit;
        for (int i = 0; i < exhaust.Length; i++)
        {
            ParticleSystem jet = exhaust[i];
            ParticleSystem flame = flames[i];
            Light light = lights[i];
            light.enabled = powered;
            light.color = ascending && !inOrbit
                ? new Color(1f, 0.35f, 0.05f)
                : new Color(0.1f, 0.55f, 1f);
            light.intensity = ascending ? 8f : 5f;
            if (flameColorChanged)
            {
                ParticleSystem.MainModule main = flame.main;
                main.startColor = inOrbit
                    ? new ParticleSystem.MinMaxGradient(new Color(0.05f, 0.35f, 1f, 0.9f),
                        new Color(0.25f, 0.8f, 1f, 0.9f))
                    : new ParticleSystem.MinMaxGradient(new Color(1f, 0.08f, 0.01f, 0.9f),
                        new Color(1f, 0.9f, 0.02f, 0.9f));
                flame.Clear();
            }
            if (powered)
            {
                if (!jet.isEmitting) jet.Play();
                if (ascending && !flame.isEmitting) flame.Play();
                else if (!ascending && flame.isEmitting)
                    flame.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            else
            {
                if (jet.isPlaying || jet.particleCount > 0)
                    jet.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (flame.isPlaying || flame.particleCount > 0)
                    flame.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }
    }

    internal static void UpdateAudio(AudioSource source, bool firing, float deltaTime)
    {
        if (source == null) return;
        if (firing && !source.isPlaying) source.Play();
        source.volume = Mathf.MoveTowards(source.volume, firing ? 0.7f : 0f,
            deltaTime * (firing ? 3.5f : 2.8f));
        if (!firing && source.volume <= 0f && source.isPlaying)
            source.Stop();
    }
}
