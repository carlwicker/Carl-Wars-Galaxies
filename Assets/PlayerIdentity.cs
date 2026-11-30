using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public sealed class PlayerIdentity : NetworkBehaviour
{
    [SerializeField] private TMP_Text nameplateText;

    private UnifiedNameplate nameplate;

    public NetworkVariable<FixedString32Bytes> PlayerName = new NetworkVariable<FixedString32Bytes>(
        "Player",
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Owner);
    public NetworkVariable<FixedString32Bytes> PlayerRace = new NetworkVariable<FixedString32Bytes>(
        "Human",
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Owner);

    public override void OnNetworkSpawn()
    {
        PlayerName.OnValueChanged += OnPlayerNameChanged;
        UpdateNameplate(PlayerName.Value.ToString());

        if (IsOwner)
        {
            string characterName = string.IsNullOrWhiteSpace(CharacterLoginManager.LocalCharacterName)
                ? $"Player {OwnerClientId}"
                : CharacterLoginManager.LocalCharacterName.Trim();
            PlayerName.Value = CharacterLoginManager.NormalizeName(characterName);
            PlayerRace.Value = CharacterLoginManager.LocalCharacterRace;
        }
    }

    public override void OnNetworkDespawn()
    {
        PlayerName.OnValueChanged -= OnPlayerNameChanged;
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
