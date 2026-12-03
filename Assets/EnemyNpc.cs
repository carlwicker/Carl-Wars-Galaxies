using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(NetworkObject), typeof(CharacterController))]
public sealed class EnemyNpc : NetworkBehaviour
{
    private const float AggroRange = 50f;
    private const float FollowSpeed = 1.5f;
    private const float StoppingDistance = 1.5f;

    private readonly NetworkVariable<bool> aggroed = new NetworkVariable<bool>();
    private readonly NetworkVariable<Vector3> networkPosition = new NetworkVariable<Vector3>();
    private readonly NetworkVariable<NpcHam> ham = new NetworkVariable<NpcHam>(NpcHam.Full);
    private CharacterController controller;
    private NetworkObject target;
    private Material bodyMaterial;
    private Light aggroLight;
    private float respawnAt;

    public NpcHam Ham => ham.Value;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        controller.height = 2f;
        controller.radius = 0.4f;
        controller.center = Vector3.up;
        controller.minMoveDistance = 0f;

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Enemy Body";
        body.transform.SetParent(transform, false);
        body.transform.localPosition = Vector3.up;
        body.transform.localScale = new Vector3(0.8f, 2f, 0.8f);
        Destroy(body.GetComponent<Collider>());
        bodyMaterial = RuntimeGlowMaterial.Create(new Color(0.65f, 0.02f, 0.02f), Color.black);
        if (bodyMaterial != null) body.GetComponent<Renderer>().sharedMaterial = bodyMaterial;

        aggroLight = body.AddComponent<Light>();
        aggroLight.type = LightType.Point;
        aggroLight.color = Color.red;
        aggroLight.intensity = 4f;
        aggroLight.range = 4f;
        aggroLight.shadows = LightShadows.None;
        SetAggroVisual(false);
        gameObject.AddComponent<NpcCombatant>().Initialize(this, body, controller, "Enemy NPC");
    }

    public override void OnNetworkSpawn()
    {
        aggroed.OnValueChanged += OnAggroChanged;
        SetAggroVisual(aggroed.Value);
        if (IsServer)
        {
            ham.Value = NpcHam.Full;
            aggroed.Value = false;
            target = null;
            respawnAt = 0f;
            UnevenGround ground = FindAnyObjectByType<UnevenGround>();
            Collider groundCollider = ground != null ? ground.GetComponent<Collider>() : null;
            if (groundCollider != null && groundCollider.Raycast(
                new Ray(transform.position + Vector3.up * 100f, Vector3.down), out RaycastHit hit, 200f))
                transform.position = hit.point + Vector3.up * controller.skinWidth;
            else
                Debug.LogError("Could not place the enemy NPC on the ground.", this);
            networkPosition.Value = transform.position;
        }
        else
            transform.position = networkPosition.Value;
    }

    public override void OnNetworkDespawn()
    {
        aggroed.OnValueChanged -= OnAggroChanged;
        target = null;
        SetAggroVisual(false);
    }

    public override void OnDestroy()
    {
        if (bodyMaterial != null) Destroy(bodyMaterial);
        base.OnDestroy();
    }

    private void Update()
    {
        if (!IsSpawned) return;
        if (ham.Value.IsDefeated)
        {
            if (IsServer && Time.time >= respawnAt)
                ham.Value = NpcHam.Full;
            return;
        }
        if (!IsServer)
        {
            transform.position = Vector3.MoveTowards(transform.position, networkPosition.Value,
                FollowSpeed * 2f * Time.deltaTime);
            return;
        }

        if (!controller.enabled) controller.enabled = true;
        if (target == null || !target.IsSpawned
            || (target.transform.position - transform.position).sqrMagnitude > AggroRange * AggroRange)
            target = FindNearestPlayer();
        aggroed.Value = target != null;

        Vector3 movement = Vector3.down * (2f * Time.deltaTime);
        if (target != null)
        {
            Vector3 offset = target.transform.position - transform.position;
            offset.y = 0f;
            float distance = offset.magnitude;
            if (distance > StoppingDistance)
            {
                Vector3 direction = offset / distance;
                movement += direction * Mathf.Min(FollowSpeed * Time.deltaTime, distance - StoppingDistance);
            }
        }

        controller.Move(movement);
        if (Time.time >= nextPositionSync
            && (transform.position - networkPosition.Value).sqrMagnitude > 0.0025f)
        {
            nextPositionSync = Time.time + 0.1f;
            networkPosition.Value = transform.position;
        }
    }

    private float nextPositionSync;

    internal void ApplyDamage(float health, float action, float mind)
    {
        if (!IsServer || !IsSpawned)
        {
            Debug.LogError("NPC damage can only be applied by the server.", this);
            return;
        }
        if (ham.Value.IsDefeated) return;
        ham.Value = ham.Value.Damaged(health, action, mind);
        if (ham.Value.IsDefeated)
        {
            target = null;
            aggroed.Value = false;
            respawnAt = Time.time + StarportNpcManager.RespawnSeconds;
        }
    }

    private NetworkObject FindNearestPlayer()
    {
        NetworkObject nearest = null;
        float nearestDistanceSquared = AggroRange * AggroRange;
        foreach (NetworkObject player in NetworkManager.SpawnManager.SpawnedObjectsList)
        {
            if (!player.IsPlayerObject || !player.IsSpawned) continue;
            float distanceSquared = (player.transform.position - transform.position).sqrMagnitude;
            if (distanceSquared > nearestDistanceSquared) continue;
            nearestDistanceSquared = distanceSquared;
            nearest = player;
        }
        return nearest;
    }

    private void OnAggroChanged(bool previous, bool current)
    {
        SetAggroVisual(current);
    }

    private void SetAggroVisual(bool active)
    {
        if (bodyMaterial != null)
        {
            if (active) bodyMaterial.EnableKeyword("_EMISSION");
            else bodyMaterial.DisableKeyword("_EMISSION");
            bodyMaterial.SetColor("_EmissionColor", active ? new Color(5f, 0f, 0f) : Color.black);
        }
        if (aggroLight != null) aggroLight.enabled = active;
    }
}
