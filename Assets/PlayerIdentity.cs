using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using System;
using System.Collections.Generic;
using System.IO;

public sealed class PlayerIdentity : NetworkBehaviour
{
    public const int MaximumSkillPoints = 250;
    public const int SkillBoxCost = 10;
    public static readonly string[] AvailableSkillBoxes =
    {
        "Novice Artisan", "Novice Brawler", "Novice Marksman",
        "Novice Medic", "Novice Scout", "Novice Entertainer"
    };

    [SerializeField] private TMP_Text nameplateText;

    private UnifiedNameplate nameplate;
    private PlayerInventory inventory;
    private bool profileRequested;

    public NetworkVariable<FixedString32Bytes> PlayerName = new NetworkVariable<FixedString32Bytes>(
        "Player",
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);
    public NetworkVariable<FixedString32Bytes> PlayerRace = new NetworkVariable<FixedString32Bytes>(
        "Human",
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);
    public NetworkVariable<int> SkillPoints = new NetworkVariable<int>(
        MaximumSkillPoints,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);
    public readonly NetworkList<FixedString64Bytes> SkillBoxes = new NetworkList<FixedString64Bytes>(
        null, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public int OwnedVehicleCount { get; private set; }

    public override void OnNetworkSpawn()
    {
        inventory = GetComponent<PlayerInventory>();
        PlayerName.OnValueChanged += OnPlayerNameChanged;
        UpdateNameplate(PlayerName.Value.ToString());
    }

    private void Update()
    {
        if (!IsOwner || profileRequested || inventory == null || !inventory.IsReady
            || string.IsNullOrWhiteSpace(inventory.AuthenticatedPlayerId)) return;

        profileRequested = true;
        RegisterProfileServerRpc(
            new FixedString64Bytes(inventory.AuthenticatedPlayerId),
            new FixedString32Bytes(CharacterLoginManager.NormalizeName(CharacterLoginManager.LocalCharacterName)),
            new FixedString32Bytes(CharacterLoginManager.LocalCharacterRace));
    }

    public override void OnNetworkDespawn()
    {
        PlayerName.OnValueChanged -= OnPlayerNameChanged;
    }

    public override void OnDestroy()
    {
        SkillBoxes.Dispose();
        base.OnDestroy();
    }

    [ServerRpc]
    private void RegisterProfileServerRpc(
        FixedString64Bytes authenticatedPlayerId,
        FixedString32Bytes requestedName,
        FixedString32Bytes requestedRace,
        ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || inventory == null
            || inventory.AuthenticatedPlayerId != authenticatedPlayerId.ToString()) return;

        string name = CharacterLoginManager.NormalizeName(requestedName.ToString());
        string race = requestedRace.ToString();
        if (Array.IndexOf(CharacterLoginManager.Races, race) < 0)
        {
            Debug.LogError($"Rejected invalid character race '{race}'.", this);
            return;
        }

        try
        {
            HostInventoryStore.SavedCharacterProfile profile =
                HostInventoryStore.LoadCharacterProfile(authenticatedPlayerId.ToString());
            HostInventoryStore.SaveCharacterProfile(
                authenticatedPlayerId.ToString(), name, race,
                profile.skillPoints, profile.skillBoxes);

            PlayerName.Value = name;
            PlayerRace.Value = race;
            SkillPoints.Value = profile.skillPoints;
            SkillBoxes.Clear();
            for (int i = 0; i < profile.skillBoxes.Count; i++)
                SkillBoxes.Add(new FixedString64Bytes(profile.skillBoxes[i]));
            OwnedVehicleCount = profile.ownedVehicles.Count;
        }
        catch (IOException exception) { Debug.LogError($"Could not load character profile: {exception.Message}", this); }
        catch (UnauthorizedAccessException exception) { Debug.LogError($"Could not load character profile: {exception.Message}", this); }
        catch (InvalidDataException exception) { Debug.LogError($"Could not load character profile: {exception.Message}", this); }
        catch (ArgumentException exception) { Debug.LogError($"Could not load character profile: {exception.Message}", this); }
    }

    public void RequestSkillBox(string skillBox)
    {
        if (IsOwner && IsSpawned && !string.IsNullOrWhiteSpace(skillBox))
            PurchaseSkillBoxServerRpc(new FixedString64Bytes(skillBox));
    }

    public bool HasSkillBox(string skillBox)
    {
        for (int i = 0; i < SkillBoxes.Count; i++)
        {
            if (SkillBoxes[i].ToString() == skillBox) return true;
        }
        return false;
    }

    [ServerRpc]
    private void PurchaseSkillBoxServerRpc(
        FixedString64Bytes requestedSkillBox, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || inventory == null
            || !inventory.IsReady) return;

        string skillBox = requestedSkillBox.ToString();
        if (Array.IndexOf(AvailableSkillBoxes, skillBox) < 0
            || HasSkillBox(skillBox) || SkillPoints.Value < SkillBoxCost) return;

        SkillPoints.Value -= SkillBoxCost;
        SkillBoxes.Add(requestedSkillBox);
        try
        {
            HostInventoryStore.SaveCharacterProfile(
                inventory.AuthenticatedPlayerId, PlayerName.Value.ToString(), PlayerRace.Value.ToString(),
                SkillPoints.Value, ToSkillBoxStrings());
        }
        catch (IOException exception) { Debug.LogError($"Could not save skill box: {exception.Message}", this); }
        catch (UnauthorizedAccessException exception) { Debug.LogError($"Could not save skill box: {exception.Message}", this); }
        catch (InvalidDataException exception) { Debug.LogError($"Could not save skill box: {exception.Message}", this); }
        catch (ArgumentException exception) { Debug.LogError($"Could not save skill box: {exception.Message}", this); }
    }

    private List<string> ToSkillBoxStrings()
    {
        List<string> result = new List<string>(SkillBoxes.Count);
        for (int i = 0; i < SkillBoxes.Count; i++) result.Add(SkillBoxes[i].ToString());
        return result;
    }

    private void OnPlayerNameChanged(FixedString32Bytes oldName, FixedString32Bytes newName)
    {
        UpdateNameplate(newName.ToString());
    }

    private void UpdateNameplate(string newName)
    {
        if (nameplateText != null)
        {
            nameplateText.text = newName;
            nameplateText.fontSize = 32;

            if (nameplate == null)
            {
                nameplate = nameplateText.GetComponent<UnifiedNameplate>();
                if (nameplate == null)
                {
                    nameplate = nameplateText.gameObject.AddComponent<UnifiedNameplate>();
                }
            }

            nameplate.Refresh();
        }
    }

}
