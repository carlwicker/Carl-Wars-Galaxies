using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerHAM), typeof(PlayerInteraction))]
public sealed class PlayerCombat : NetworkBehaviour
{
    private const float SlotWidth = 100f;
    private const float BarHeight = 78f;

    private struct CombatAction
    {
        public string Name;
        public float HealthDamage, ActionDamage, MindDamage, ActionCost, MindCost, Cooldown;

        public CombatAction(string name, float healthDamage, float actionDamage, float mindDamage,
            float actionCost, float mindCost, float cooldown)
        {
            Name = name;
            HealthDamage = healthDamage;
            ActionDamage = actionDamage;
            MindDamage = mindDamage;
            ActionCost = actionCost;
            MindCost = mindCost;
            Cooldown = cooldown;
        }
    }

    private static readonly CombatAction[] Actions =
    {
        new CombatAction("Quick Shot", 12f, 0f, 0f, 0f, 0f, 1f),
        new CombatAction("Power Shot", 25f, 0f, 0f, 14f, 4f, 2f),
        new CombatAction("Crippling Shot", 0f, 24f, 0f, 12f, 5f, 2f),
        new CombatAction("Disrupting Shot", 0f, 0f, 24f, 8f, 10f, 2f),
        new CombatAction("Burst Fire", 15f, 10f, 10f, 18f, 8f, 3f)
    };

    private readonly NetworkVariable<double> nextActionTime = new NetworkVariable<double>(
        0, NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);
    private PlayerHAM ham;
    private PlayerInteraction interaction;
    private PlayerChat chat;
    private VehicleInteraction vehicle;
    private string status = "Click an NPC, training dummy, vehicle or terminal to target it.";
    private float statusUntil;

    private static Rect ActionBar => UIDragManager.GetRect("combat-action-bar",
        new Rect((Screen.width - SlotWidth * 5f) * 0.5f,
            Screen.height - BarHeight - 12f, SlotWidth * 5f, BarHeight),
        new Rect(0f, -48f, SlotWidth * 5f, 42f));

    internal bool IsQuickActionsVisible => (vehicle == null || !vehicle.IsRidingVehicle)
        && (transform.parent == null || transform.parent.GetComponent<ScheduledShuttle>() == null);

    internal bool IsPointerOverActionBar(Vector2 position) => IsQuickActionsVisible && ActionBar.Contains(position);

    private void Awake()
    {
        ham = GetComponent<PlayerHAM>();
        interaction = GetComponent<PlayerInteraction>();
        chat = GetComponent<PlayerChat>();
        vehicle = GetComponent<VehicleInteraction>();
    }

    private void Update()
    {
        if (!IsSpawned || !IsOwner || interaction.IsCombatInputBlocked
            || (chat != null && (chat.IsChatActive || chat.IsExitMenuOpen))) return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (keyboard.digit1Key.wasPressedThisFrame) RequestAction(0);
        else if (keyboard.digit2Key.wasPressedThisFrame) RequestAction(1);
        else if (keyboard.digit3Key.wasPressedThisFrame) RequestAction(2);
        else if (keyboard.digit4Key.wasPressedThisFrame) RequestAction(3);
        else if (keyboard.digit5Key.wasPressedThisFrame) RequestAction(4);
    }

    private void RequestAction(int index)
    {
        Transform target = interaction.SelectedTarget;
        CombatDummy dummy = target != null ? target.GetComponent<CombatDummy>() : null;
        Vehicle targetVehicle = target != null ? target.GetComponent<Vehicle>() : null;
        NpcCombatant npc = target != null ? target.GetComponent<NpcCombatant>() : null;
        TerminalCombatTarget terminal = target != null ? target.GetComponent<TerminalCombatTarget>() : null;
        if (terminal != null && terminal.IsAvailable)
        {
            UseTerminalActionServerRpc(index, terminal.Id);
            return;
        }
        if (npc != null && npc.IsAvailable)
        {
            UseNpcActionServerRpc(index, npc.NetworkObject, npc.Index);
            return;
        }
        if (dummy != null && dummy.IsSpawned && !dummy.IsDefeated)
        {
            UseActionServerRpc(index, dummy.NetworkObject);
            return;
        }
        if (targetVehicle != null && targetVehicle.IsSpawned && targetVehicle.IsReady)
        {
            UseActionServerRpc(index, targetVehicle.NetworkObject);
            return;
        }
        ShowStatus("Click a living NPC, training dummy, vehicle or terminal to target it.");
    }

    [ServerRpc]
    private void UseActionServerRpc(int index, NetworkObjectReference targetReference)
    {
        PerformAction(index, targetReference, -1, false);
    }

    [ServerRpc]
    private void UseNpcActionServerRpc(int index, NetworkObjectReference targetReference, int npcIndex)
    {
        PerformAction(index, targetReference, npcIndex, true);
    }

    [ServerRpc]
    private void UseTerminalActionServerRpc(int index, FixedString128Bytes targetId)
    {
        TerminalCombatManager manager = TerminalCombatManager.Instance;
        if (manager == null || !manager.IsSpawned || !TerminalCombatTarget.TryFind(targetId, out TerminalCombatTarget target))
        {
            ReportFailure("Terminal combat is unavailable.");
            return;
        }
        PerformAction(index, default, -1, false, target);
    }

    private void PerformAction(int index, NetworkObjectReference targetReference, int npcIndex, bool npcTarget,
        TerminalCombatTarget terminal = null)
    {
        NetworkObject targetObject = null;
        if (index < 0 || index >= Actions.Length
            || (terminal == null && !targetReference.TryGet(out targetObject)))
        {
            ReportFailure("Invalid or defeated target.");
            return;
        }
        CombatDummy dummy = npcTarget || targetObject == null ? null : targetObject.GetComponent<CombatDummy>();
        Vehicle targetVehicle = npcTarget || targetObject == null ? null : targetObject.GetComponent<Vehicle>();
        StarportNpcManager npcManager = npcTarget && npcIndex >= 0
            ? targetObject.GetComponent<StarportNpcManager>() : null;
        NpcCombatant npc = npcTarget
            ? (npcIndex == -1 ? targetObject.GetComponent<NpcCombatant>() : npcManager?.GetNpc(npcIndex))
            : null;
        if ((dummy == null || dummy.IsDefeated) && (targetVehicle == null || !targetVehicle.IsReady)
            && (npc == null || !npc.IsAvailable) && (terminal == null || !terminal.IsAvailable))
        {
            ReportFailure("Invalid or defeated target.");
            return;
        }
        if (vehicle != null && vehicle.IsRidingVehicle)
        {
            ReportFailure("Dismount before attacking.");
            return;
        }
        Vector3 origin = transform.position + Vector3.up;
        Vector3 destination = targetVehicle != null
            ? targetVehicle.ClosestCombatPoint(origin)
            : terminal != null ? terminal.GetComponent<Collider>().bounds.center
            : (npc != null ? npc.transform.position : dummy.transform.position) + Vector3.up;
        Vector3 offset = destination - origin;
        offset.y = 0f;
        if (offset.sqrMagnitude > PlayerInteraction.PistolRange * PlayerInteraction.PistolRange)
        {
            ReportFailure("Target is outside pistol range (10m).");
            return;
        }
        RaycastHit[] hits = Physics.RaycastAll(origin, destination - origin,
            Vector3.Distance(origin, destination), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        Transform targetTransform = terminal != null ? terminal.transform
            : npc != null ? npc.transform : targetObject.transform;
        foreach (RaycastHit hit in hits)
        {
            if (hit.transform.IsChildOf(transform) || hit.transform == transform
                || hit.transform.IsChildOf(targetTransform) || hit.transform == targetTransform) continue;
            ReportFailure("Line of sight is blocked.");
            return;
        }
        if (NetworkManager.ServerTime.Time < nextActionTime.Value)
        {
            ReportFailure("Action is still on cooldown.");
            return;
        }
        CombatAction action = Actions[index];
        if (!ham.TrySpendCombatResources(action.ActionCost, action.MindCost))
        {
            ReportFailure("Not enough Action or Mind, or incapacitated.");
            return;
        }
        nextActionTime.Value = NetworkManager.ServerTime.Time + action.Cooldown;
        ham.MarkCombatActivity();
        PlayMuzzleFlashClientRpc(destination);
        if (targetVehicle != null)
        {
            if (!targetVehicle.ApplyDamage(action.HealthDamage + action.ActionDamage + action.MindDamage))
                ReportFailure("Vehicle damage could not be applied; check the host log.");
        }
        else if (npc != null)
            npc.ApplyDamage(action.HealthDamage, action.ActionDamage, action.MindDamage);
        else if (terminal != null)
            TerminalCombatManager.Instance.ApplyDamage(terminal,
                action.HealthDamage + action.ActionDamage + action.MindDamage);
        else
            dummy.ApplyDamageFrom(action.HealthDamage, action.ActionDamage, action.MindDamage, transform.position);
    }

    private sealed class LaserBolt : MonoBehaviour
    {
        private const float Travel = 0.09f;
        private const float TrailLength = 2.5f;
        private LineRenderer line;
        private Vector3 start, end;
        private float age;

        public static void Spawn(Vector3 from, Vector3 to)
        {
            GameObject go = new GameObject("Laser Bolt");
            LaserBolt bolt = go.AddComponent<LaserBolt>();
            bolt.start = from;
            bolt.end = to;
            bolt.line = go.AddComponent<LineRenderer>();
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null) bolt.line.material = new Material(shader);
            bolt.line.positionCount = 2;
            bolt.line.useWorldSpace = true;
            bolt.line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            bolt.line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.02f), new Keyframe(1f, 0.1f));
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.2f, 0.2f), 0f), new GradientColorKey(new Color(1f, 0.85f, 0.85f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 1f) });
            bolt.line.colorGradient = gradient;
            bolt.line.widthMultiplier = 1f;

            Light glow = go.AddComponent<Light>();
            glow.color = new Color(1f, 0.25f, 0.2f);
            glow.intensity = 6f;
            glow.range = 4f;
            glow.shadows = LightShadows.None;
            bolt.Apply();
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age > Travel + 0.06f) { Destroy(gameObject); return; }
            Apply();
        }

        private void Apply()
        {
            float total = Vector3.Distance(start, end);
            Vector3 direction = total > 0.001f ? (end - start) / total : Vector3.forward;
            float head = Mathf.Min(total, total * Mathf.Clamp01(age / Travel));
            float tail = Mathf.Max(0f, head - TrailLength);
            line.SetPosition(0, start + direction * tail);
            line.SetPosition(1, start + direction * head);
            transform.position = start + direction * head;
        }
    }

    private static AudioClip laserClip;

    // Procedural "pew": a fast downward frequency sweep with a sharp decay.
    private static AudioClip LaserClip
    {
        get
        {
            if (laserClip != null) return laserClip;
            const int sampleRate = 44100;
            const float length = 0.28f;
            float[] samples = new float[(int)(sampleRate * length)];
            float phase = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)samples.Length;
                float frequency = Mathf.Lerp(1800f, 260f, Mathf.Sqrt(t));
                phase += 2f * Mathf.PI * frequency / sampleRate;
                float envelope = Mathf.Pow(1f - t, 2f) * Mathf.Min(1f, i / 40f);
                float tone = Mathf.Sin(phase) + 0.35f * Mathf.Sign(Mathf.Sin(phase * 2f));
                samples[i] = Mathf.Clamp(tone * envelope * 0.8f, -1f, 1f);
            }
            laserClip = AudioClip.Create("Laser Pistol", samples.Length, 1, sampleRate, false);
            laserClip.SetData(samples, 0);
            return laserClip;
        }
    }

    [ClientRpc]
    private void PlayMuzzleFlashClientRpc(Vector3 targetPosition)
    {
        Vector3 direction = Vector3.ProjectOnPlane(targetPosition - transform.position, Vector3.up).normalized;
        if (direction.sqrMagnitude < 0.001f)
            direction = transform.forward;
        Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;
        Vector3 muzzlePosition = transform.position + Vector3.up * 1.1f + direction * 0.45f + right * 0.2f;

        GameObject flashObject = new GameObject("Pistol Muzzle Flash");
        flashObject.transform.SetPositionAndRotation(muzzlePosition, Quaternion.LookRotation(direction));
        ParticleSystem flash = flashObject.AddComponent<ParticleSystem>();
        flash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = flash.main;
        main.duration = 0.2f;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.24f);
        main.startColor = new Color(5f, 4f, 1.5f);
        main.maxParticles = 8;

        ParticleSystem.EmissionModule emission = flash.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 6) });

        ParticleSystem.ShapeModule shape = flash.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 24f;
        shape.radius = 0.015f;

        ParticleSystemRenderer flashRenderer = flash.GetComponent<ParticleSystemRenderer>();
        flashRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        flashRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        flashRenderer.receiveShadows = false;

        GameObject lightObject = new GameObject("Pistol Muzzle Flash Light");
        lightObject.transform.position = muzzlePosition;
        Light muzzleLight = lightObject.AddComponent<Light>();
        muzzleLight.color = new Color(1f, 0.9f, 0.62f);
        muzzleLight.intensity = 15f;
        muzzleLight.range = 2.5f;
        muzzleLight.shadows = LightShadows.None;

        AudioSource.PlayClipAtPoint(LaserClip, muzzlePosition, 1f);
        LaserBolt.Spawn(muzzlePosition, targetPosition + Vector3.up * 0f);

        flash.Play();
        Destroy(flashObject, 0.25f);
        Destroy(lightObject, 0.1f);
    }

    private void ReportFailure(string message)
    {
        ReportFailureClientRpc(message, new ClientRpcParams
        {
            Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } }
        });
    }

    [ClientRpc]
    private void ReportFailureClientRpc(string message, ClientRpcParams clientRpcParams = default)
    {
        if (IsOwner) ShowStatus(message);
    }

    private void ShowStatus(string message)
    {
        status = message;
        statusUntil = Time.unscaledTime + 3f;
    }

    private void OnGUI()
    {
        if (!IsSpawned || !IsOwner || !IsQuickActionsVisible) return;
        Rect panel = ActionBar;
        GUI.Box(panel, GUIContent.none);
        bool inputAllowed = !interaction.IsCombatInputBlocked && (chat == null || !chat.IsChatActive);
        for (int i = 0; i < Actions.Length; i++)
        {
            CombatAction action = Actions[i];
            string label = $"{i + 1}: {action.Name}\nA {action.ActionCost:0}  M {action.MindCost:0}\n{action.Cooldown:0.#}s";
            GUI.enabled = inputAllowed;
            if (GUI.Button(new Rect(panel.x + i * SlotWidth + 2f, panel.y + 3f, SlotWidth - 4f, 70f), label))
                RequestAction(i);
        }
        GUI.enabled = true;

        Transform selected = interaction.SelectedTarget;
        CombatDummy dummy = selected != null ? selected.GetComponent<CombatDummy>() : null;
        Vehicle targetVehicle = selected != null ? selected.GetComponent<Vehicle>() : null;
        NpcCombatant npc = selected != null ? selected.GetComponent<NpcCombatant>() : null;
        TerminalCombatTarget terminal = selected != null ? selected.GetComponent<TerminalCombatTarget>() : null;
        NpcHam npcHam = npc != null ? npc.Ham : default;
        string targetText = terminal != null && terminal.IsAvailable
            ? $"{terminal.DisplayName}   Integrity {terminal.Integrity:0} / 100"
            : targetVehicle != null && targetVehicle.IsReady
            ? $"{targetVehicle.VehicleName}   Chassis {targetVehicle.ChassisIntegrity:0} / {targetVehicle.MaximumChassisIntegrity:0}"
            : npc != null ? npcHam.IsDefeated ? $"{npc.DisplayName}: respawning"
            : npc.IsEnemy ? $"{npc.DisplayName}   H {npcHam.Health:0}   A {npcHam.Action:0}   M {npcHam.Mind:0}"
            : npc.DisplayName
            : dummy == null ? "Target: none" : dummy.IsDefeated ? "Training dummy: respawning"
            : $"Training dummy   H {dummy.Health:0}   A {dummy.Action:0}   M {dummy.Mind:0}";
        double cooldown = System.Math.Max(0, nextActionTime.Value - NetworkManager.ServerTime.Time);
        GUI.Label(new Rect(panel.x, panel.y - 48f, panel.width, 22f), targetText);
        GUI.Label(new Rect(panel.x, panel.y - 25f, panel.width, 22f),
            Time.unscaledTime < statusUntil ? status : cooldown > 0 ? $"Cooldown: {cooldown:0.0}s" : "Ready");
    }
}
