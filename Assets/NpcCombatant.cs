using TMPro;
using Unity.Netcode;
using UnityEngine;

public sealed class NpcCombatant : MonoBehaviour
{
    private EnemyNpc enemy;
    private StarportNpcManager starport;
    private int index;
    private GameObject body;
    private Collider targetCollider;
    private GameObject nameplate;

    public string DisplayName { get; private set; }
    public NetworkObject NetworkObject => enemy != null ? enemy.NetworkObject : starport.NetworkObject;
    public int Index => enemy != null ? -1 : index;
    public bool IsAvailable => NetworkObject != null && NetworkObject.IsSpawned
        && gameObject.activeInHierarchy && targetCollider.enabled && !Ham.IsDefeated;
    public NpcHam Ham => enemy != null ? enemy.Ham : starport.GetHam(index);
    internal bool IsEnemy => enemy != null;
    internal bool ShouldShowHam => IsEnemy && IsAvailable && IsSelectedByLocalPlayer();

    public void Initialize(EnemyNpc owner, GameObject visual, Collider collider, string displayName)
    {
        enemy = owner;
        InitializeVisuals(visual, collider, displayName);
    }

    public void Initialize(StarportNpcManager owner, int npcIndex, GameObject visual, Collider collider, string displayName)
    {
        starport = owner;
        index = npcIndex;
        InitializeVisuals(visual, collider, displayName);
    }

    private void InitializeVisuals(GameObject visual, Collider collider, string displayName)
    {
        body = visual;
        targetCollider = collider;
        DisplayName = displayName;

        nameplate = new GameObject("NPC nameplate");
        nameplate.transform.SetParent(transform, false);
        nameplate.transform.localPosition = Vector3.up * 2.85f;
        nameplate.transform.localScale = Vector3.one * 0.08f;
        TextMeshPro text = nameplate.AddComponent<TextMeshPro>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = 32;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = new Vector2(30f, 3f);
        text.text = displayName;
        nameplate.AddComponent<UnifiedNameplate>();
        nameplate.AddComponent<LookAtCamera>();
    }

    private void LateUpdate()
    {
        bool alive = NetworkObject != null && (!NetworkObject.IsSpawned || !Ham.IsDefeated);
        body.SetActive(alive);
        nameplate.SetActive(alive);
        targetCollider.enabled = alive;
    }

    private bool IsSelectedByLocalPlayer()
    {
        NetworkManager manager = NetworkManager.Singleton;
        NetworkObject player = manager != null ? manager.LocalClient?.PlayerObject : null;
        PlayerInteraction interaction = player != null ? player.GetComponent<PlayerInteraction>() : null;
        return interaction != null && interaction.SelectedTarget == transform;
    }

    private void OnGUI()
    {
        if (!ShouldShowHam || Camera.main == null) return;
        Vector3 screenPosition = Camera.main.WorldToScreenPoint(transform.position + Vector3.up * 3.7f);
        if (screenPosition.z <= 0f) return;
        NpcHam ham = Ham;
        PlayerHAM.DrawHamBars(screenPosition, ham.Health, ham.Action, ham.Mind,
            ham.MaximumHealth, ham.MaximumAction, ham.MaximumMind,
            $"W {ham.HealthWounds + ham.ActionWounds + ham.MindWounds:0}   BF {ham.BattleFatigue:0}");
    }

    internal void ApplyDamage(float health, float action, float mind)
    {
        if (enemy != null) enemy.ApplyDamage(health, action, mind);
        else starport.ApplyDamage(index, health, action, mind);
    }
}
