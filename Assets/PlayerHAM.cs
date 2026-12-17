using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using System.IO;

public sealed class PlayerHAM : NetworkBehaviour
{
    private const float MaximumPool = 100f;
    private const double CombatVisibilitySeconds = 10d;
    private const float WoundPerDamage = 0.1f;
    private const float FatiguePerDamage = 0.5f;
    private const float MaximumWounds = MaximumPool - 1f;
    private const float FatigueRecoveryPerSecond = 1f;
    private const float MedicalWoundTreatmentPerSecond = 1f;
    private const float BarWidth = 144f;
    private const float BarHeight = 14f;
    private const float BarSpacing = 2f;
    private const float BarStatusHeight = 14f;
    private const float BarGroupHeight = BarHeight * 3f + BarSpacing * 2f + BarStatusHeight;
    internal const float CompactBarWidth = 120f;
    private const float CompactBarHeight = 12f;
    private const float CompactBarSpacing = 2f;
    private const float CompactBarGroupHeight = CompactBarHeight * 3f + CompactBarSpacing * 2f + BarStatusHeight;

    private static GUIStyle barValueStyle;
    private PlayerChat chat;
    private PlayerMovement movement;
    private bool overheadBarsVisible;
    private bool wasInCombat;
    private PlayerInventory inventory;
    private bool profileHamLoaded;

    private readonly NetworkVariable<float> health = new NetworkVariable<float>(
        MaximumPool, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<float> action = new NetworkVariable<float>(
        MaximumPool, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<float> mind = new NetworkVariable<float>(
        MaximumPool, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<float> healthWounds = new NetworkVariable<float>(
        0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<float> actionWounds = new NetworkVariable<float>(
        0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<float> mindWounds = new NetworkVariable<float>(
        0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<float> battleFatigue = new NetworkVariable<float>(
        0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<double> combatUntil = new NetworkVariable<double>(
        0d, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public float Health => health.Value;
    public float Action => action.Value;
    public float Mind => mind.Value;
    public float HealthWounds => healthWounds.Value;
    public float ActionWounds => actionWounds.Value;
    public float MindWounds => mindWounds.Value;
    public float BattleFatigue => battleFatigue.Value;
    public float MaximumHealth => MaximumPool - healthWounds.Value;
    public float MaximumAction => MaximumPool - actionWounds.Value;
    public float MaximumMind => MaximumPool - mindWounds.Value;
    internal static Rect RespawnButton => new Rect(UIDragManager.LockButton.x,
        UIDragManager.LockButton.y - 26f, UIDragManager.LockButton.width, 22f);
    private static Rect CompactPanel => UIDragManager.GetRect("player-ham",
        new Rect(12f, 12f, CompactBarWidth, CompactBarGroupHeight), CompactBarGroupHeight);
    internal bool IsInCombat => IsSpawned && NetworkManager != null && NetworkManager.IsListening
        && NetworkManager.ServerTime.Time < combatUntil.Value;

    internal static GUIStyle BarValueStyle
    {
        get
        {
            if (barValueStyle == null)
            {
                barValueStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 10,
                    fontStyle = FontStyle.Bold
                };
                barValueStyle.normal.textColor = Color.white;
            }
            return barValueStyle;
        }
    }

    private void Awake()
    {
        chat = GetComponent<PlayerChat>();
        movement = GetComponent<PlayerMovement>();
        inventory = GetComponent<PlayerInventory>();
    }

    private void Update()
    {
        if (IsSpawned && IsOwner)
        {
            bool inCombat = IsInCombat;
            if (wasInCombat && !inCombat)
                overheadBarsVisible = false;
            wasInCombat = inCombat;

            if (chat == null || (!chat.IsChatActive && !chat.IsExitMenuOpen))
            {
                Keyboard keyboard = Keyboard.current;
                if (keyboard != null && keyboard.hKey.wasPressedThisFrame)
                    overheadBarsVisible = !overheadBarsVisible;
            }
        }

        if (!IsSpawned || !IsServer) return;
        if (!profileHamLoaded && inventory != null && inventory.IsReady
            && !string.IsNullOrWhiteSpace(inventory.AuthenticatedPlayerId))
        {
            LoadProfileHam();
        }
        // Regeneration is applied in half-second batches so the pools don't replicate every frame.
        regenTimer += Time.deltaTime;
        if (regenTimer < RegenApplyInterval) return;
        float regenElapsed = regenTimer;
        regenTimer = 0f;
        if (!IsInCombat && battleFatigue.Value > 0f)
            battleFatigue.Value = Mathf.Max(0f, battleFatigue.Value - FatigueRecoveryPerSecond * regenElapsed);
        bool atMedicalTerminal = profileHamLoaded
            && HousingStructure.IsMedicalTerminalInRange(transform.position);
        if (atMedicalTerminal)
            TreatWounds(MedicalWoundTreatmentPerSecond * regenElapsed);
        if (health.Value > 0f && action.Value > 0f && mind.Value > 0f
            && (action.Value < MaximumAction || mind.Value < MaximumMind))
            Restore(0f, 4f * regenElapsed, 4f * regenElapsed);
        if (atMedicalTerminal && health.Value > 0f && action.Value > 0f && mind.Value > 0f
            && (health.Value < MaximumHealth || action.Value < MaximumAction))
            Restore(4f * regenElapsed, 4f * regenElapsed, 0f);
    }

    private const float RegenApplyInterval = 0.5f;
    private float regenTimer;

    public override void OnNetworkDespawn()
    {
        if (IsServer && profileHamLoaded && inventory != null
            && !string.IsNullOrWhiteSpace(inventory.AuthenticatedPlayerId))
        {
            try
            {
                HostInventoryStore.SaveCharacterHam(
                    inventory.AuthenticatedPlayerId, health.Value, action.Value, mind.Value,
                    healthWounds.Value, actionWounds.Value, mindWounds.Value, battleFatigue.Value);
            }
            catch (IOException exception) { Debug.LogError($"Could not save HAM profile: {exception.Message}", this); }
            catch (UnauthorizedAccessException exception) { Debug.LogError($"Could not save HAM profile: {exception.Message}", this); }
            catch (InvalidDataException exception) { Debug.LogError($"Could not save HAM profile: {exception.Message}", this); }
            catch (ArgumentException exception) { Debug.LogError($"Could not save HAM profile: {exception.Message}", this); }
        }
    }

    private void LoadProfileHam()
    {
        try
        {
            HostInventoryStore.SavedCharacterProfile profile =
                HostInventoryStore.LoadCharacterProfile(inventory.AuthenticatedPlayerId);
            health.Value = profile.health <= 0f ? MaximumPool : profile.health;
            action.Value = profile.action <= 0f ? MaximumPool : profile.action;
            mind.Value = profile.mind <= 0f ? MaximumPool : profile.mind;
            healthWounds.Value = Mathf.Clamp(profile.healthWounds, 0f, MaximumWounds);
            actionWounds.Value = Mathf.Clamp(profile.actionWounds, 0f, MaximumWounds);
            mindWounds.Value = Mathf.Clamp(profile.mindWounds, 0f, MaximumWounds);
            battleFatigue.Value = Mathf.Clamp(profile.battleFatigue, 0f, MaximumPool);
            health.Value = Mathf.Min(health.Value, MaximumHealth);
            action.Value = Mathf.Min(action.Value, MaximumAction);
            mind.Value = Mathf.Min(mind.Value, MaximumMind);
            profileHamLoaded = true;
        }
        catch (IOException exception) { Debug.LogError($"Could not load HAM profile: {exception.Message}", this); }
        catch (UnauthorizedAccessException exception) { Debug.LogError($"Could not load HAM profile: {exception.Message}", this); }
        catch (InvalidDataException exception) { Debug.LogError($"Could not load HAM profile: {exception.Message}", this); }
        catch (ArgumentException exception) { Debug.LogError($"Could not load HAM profile: {exception.Message}", this); }
    }

    public bool TrySpendCombatResources(float actionCost, float mindCost)
    {
        ValidateAmount(actionCost, nameof(actionCost));
        ValidateAmount(mindCost, nameof(mindCost));
        if (!IsServer)
        {
            Debug.LogError("HAM costs can only be spent by the server.", this);
            return false;
        }

        if (health.Value <= 0f || action.Value <= actionCost || mind.Value <= mindCost)
            return false;

        action.Value -= actionCost;
        mind.Value -= mindCost;
        return true;
    }

    public bool ApplyDamage(float healthDamage, float actionDamage, float mindDamage)
    {
        ValidateAmount(healthDamage, nameof(healthDamage));
        ValidateAmount(actionDamage, nameof(actionDamage));
        ValidateAmount(mindDamage, nameof(mindDamage));

        if (!IsServer)
        {
            Debug.LogError("HAM damage can only be applied by the server.", this);
            return false;
        }

        healthWounds.Value = AddWounds(healthWounds.Value, healthDamage);
        actionWounds.Value = AddWounds(actionWounds.Value, actionDamage);
        mindWounds.Value = AddWounds(mindWounds.Value, mindDamage);
        health.Value = Mathf.Min(MaximumHealth, Mathf.Max(0f, health.Value - healthDamage));
        action.Value = Mathf.Min(MaximumAction, Mathf.Max(0f, action.Value - actionDamage));
        mind.Value = Mathf.Min(MaximumMind, Mathf.Max(0f, mind.Value - mindDamage));
        battleFatigue.Value = Mathf.Min(MaximumPool,
            battleFatigue.Value + (healthDamage + actionDamage + mindDamage) * FatiguePerDamage);
        if (healthDamage > 0f || actionDamage > 0f || mindDamage > 0f)
            MarkCombatActivity();
        return true;
    }

    internal void MarkCombatActivity()
    {
        if (!IsServer || !IsSpawned)
        {
            Debug.LogError("Combat activity can only be recorded by the server.", this);
            return;
        }

        combatUntil.Value = System.Math.Max(combatUntil.Value,
            NetworkManager.ServerTime.Time + CombatVisibilitySeconds);
    }

    public bool Restore(float healthAmount, float actionAmount, float mindAmount)
    {
        ValidateAmount(healthAmount, nameof(healthAmount));
        ValidateAmount(actionAmount, nameof(actionAmount));
        ValidateAmount(mindAmount, nameof(mindAmount));

        if (!IsServer)
        {
            Debug.LogError("HAM pools can only be restored by the server.", this);
            return false;
        }

        float healingMultiplier = 1f - battleFatigue.Value / (MaximumPool * 2f);
        health.Value = Mathf.Min(MaximumHealth, health.Value + healthAmount * healingMultiplier);
        action.Value = Mathf.Min(MaximumAction, action.Value + actionAmount * healingMultiplier);
        mind.Value = Mathf.Min(MaximumMind, mind.Value + mindAmount * healingMultiplier);
        return true;
    }

    private static float AddWounds(float current, float damage)
    {
        return Mathf.Min(MaximumWounds, current + damage * WoundPerDamage);
    }

    private void TreatWounds(float amount)
    {
        healthWounds.Value = Mathf.Max(0f, healthWounds.Value - amount);
        actionWounds.Value = Mathf.Max(0f, actionWounds.Value - amount);
        mindWounds.Value = Mathf.Max(0f, mindWounds.Value - amount);
    }

    private void OnGUI()
    {
        if (!IsSpawned) return;
        if (IsOwner)
        {
            Rect panel = CompactPanel;
            float left = panel.x;
            float top = panel.y;
            DrawPool(left, top, health.Value, new Color(0.82f, 0.16f, 0.14f),
                $"H {health.Value:0} / {MaximumHealth:0}", maximum: MaximumHealth,
                width: CompactBarWidth, height: CompactBarHeight);
            DrawPool(left, top + CompactBarHeight + CompactBarSpacing, action.Value, new Color(0.24f, 0.72f, 0.27f),
                $"A {action.Value:0} / {MaximumAction:0}", maximum: MaximumAction,
                width: CompactBarWidth, height: CompactBarHeight);
            DrawPool(left, top + 2f * (CompactBarHeight + CompactBarSpacing), mind.Value, new Color(0.2f, 0.48f, 0.9f),
                $"M {mind.Value:0} / {MaximumMind:0}", maximum: MaximumMind,
                width: CompactBarWidth, height: CompactBarHeight);
            GUI.Label(new Rect(left, top + CompactBarGroupHeight - BarStatusHeight, CompactBarWidth, BarStatusHeight),
                $"W {healthWounds.Value + actionWounds.Value + mindWounds.Value:0}   BF {battleFatigue.Value:0}",
                BarValueStyle);
            if (GUI.Button(RespawnButton, "Respawn"))
                RequestRespawnServerRpc();
        }
        if (!IsInCombat && !(IsOwner && overheadBarsVisible)) return;
        VehicleInteraction vehicle = GetComponent<VehicleInteraction>();
        if (vehicle != null && vehicle.IsRidingVehicle) return;

        Camera hudCamera = Camera.main;
        if (hudCamera == null) return;

        Vector3 screenPosition = GetBarAnchorScreenPosition(hudCamera);
        if (screenPosition.z <= 0f) return;

        DrawHamBars(screenPosition, health.Value, action.Value, mind.Value,
            MaximumHealth, MaximumAction, MaximumMind,
            $"W {healthWounds.Value + actionWounds.Value + mindWounds.Value:0}   BF {battleFatigue.Value:0}");
    }

    internal bool IsPointerOverHud(Vector2 position)
    {
        return IsOwner && (CompactPanel.Contains(position) || RespawnButton.Contains(position));
    }

    [ServerRpc]
    private void RequestRespawnServerRpc(ServerRpcParams rpcParams = default)
    {
        if (!IsServer || !IsSpawned || rpcParams.Receive.SenderClientId != OwnerClientId) return;

        VehicleInteraction vehicleInteraction = GetComponent<VehicleInteraction>();
        if (vehicleInteraction != null && !vehicleInteraction.PrepareForRespawn()) return;

        ScheduledShuttle shuttle = transform.parent != null
            ? transform.parent.GetComponent<ScheduledShuttle>() : null;
        if (shuttle != null) shuttle.RemovePassenger(NetworkObject);
        if (transform.parent != null)
        {
            Debug.LogError("Cannot respawn player while attached to an unsupported network parent.", this);
            return;
        }

        health.Value = MaximumHealth;
        action.Value = MaximumAction;
        mind.Value = MaximumMind;
        RespawnClientRpc(new ClientRpcParams
        {
            Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } }
        });
    }

    [ClientRpc]
    private void RespawnClientRpc(ClientRpcParams clientRpcParams = default)
    {
        if (!IsOwner) return;
        if (movement == null)
        {
            Debug.LogError("Cannot respawn player: PlayerMovement component is missing.", this);
            return;
        }
        movement.RespawnAtSpawn();
    }

    internal Vector3 GetBarAnchorScreenPosition(Camera hudCamera)
    {
        return hudCamera.WorldToScreenPoint(transform.position + Vector3.up * 2.7f);
    }

    internal static float GetBarTopScreenY(Vector3 screenPosition)
    {
        return screenPosition.y + BarGroupHeight;
    }

    internal static void DrawHamBars(Vector3 screenPosition, float healthValue, float actionValue, float mindValue,
        float healthMaximum = MaximumPool, float actionMaximum = MaximumPool, float mindMaximum = MaximumPool,
        string status = null)
    {
        float left = screenPosition.x - BarWidth * 0.5f;
        float top = Screen.height - screenPosition.y - BarGroupHeight;
        DrawPool(left, top, healthValue, new Color(0.82f, 0.16f, 0.14f),
            $"{healthValue:0}/{healthMaximum:0}", healthMaximum);
        DrawPool(left, top + BarHeight + BarSpacing, actionValue, new Color(0.24f, 0.72f, 0.27f),
            $"{actionValue:0}/{actionMaximum:0}", actionMaximum);
        DrawPool(left, top + (BarHeight + BarSpacing) * 2f, mindValue, new Color(0.2f, 0.48f, 0.9f),
            $"{mindValue:0}/{mindMaximum:0}", mindMaximum);
        if (!string.IsNullOrEmpty(status))
            GUI.Label(new Rect(left, top + BarGroupHeight - BarStatusHeight, BarWidth, BarStatusHeight),
                status, BarValueStyle);
    }

    internal static void DrawPool(float left, float top, float value, Color fillColor, string label = null,
        float maximum = MaximumPool, float width = BarWidth, float height = BarHeight)
    {
        Rect bar = new Rect(left, top, width, height);
        DrawRectangle(bar, new Color(0.12f, 0.14f, 0.17f, 1f));
        bar.width *= Mathf.Clamp01(value / maximum);
        DrawRectangle(bar, fillColor);

        GUI.Label(
            new Rect(left, top - 1f, width, height + 2f),
            label ?? Mathf.RoundToInt(value).ToString(),
            BarValueStyle);
    }

    private static void DrawRectangle(Rect rectangle, Color color)
    {
        Color previousColor = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rectangle, Texture2D.whiteTexture);
        GUI.color = previousColor;
    }

    private static void ValidateAmount(float amount, string parameterName)
    {
        if (float.IsNaN(amount) || float.IsInfinity(amount) || amount < 0f)
        {
            throw new ArgumentOutOfRangeException(parameterName, "HAM amounts must be finite and non-negative.");
        }
    }
}
