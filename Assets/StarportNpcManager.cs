using System;
using Unity.Netcode;
using UnityEngine;

public struct NpcHam : INetworkSerializable, IEquatable<NpcHam>
{
    public const float Maximum = 100f;
    public float Health;
    public float Action;
    public float Mind;
    public float HealthWounds;
    public float ActionWounds;
    public float MindWounds;
    public float BattleFatigue;

    public static NpcHam Full => new NpcHam { Health = Maximum, Action = Maximum, Mind = Maximum };
    public float MaximumHealth => Maximum - HealthWounds;
    public float MaximumAction => Maximum - ActionWounds;
    public float MaximumMind => Maximum - MindWounds;
    public bool IsDefeated => Health <= 0f || Action <= 0f || Mind <= 0f;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Health);
        serializer.SerializeValue(ref Action);
        serializer.SerializeValue(ref Mind);
        serializer.SerializeValue(ref HealthWounds);
        serializer.SerializeValue(ref ActionWounds);
        serializer.SerializeValue(ref MindWounds);
        serializer.SerializeValue(ref BattleFatigue);
    }

    public bool Equals(NpcHam other) => Health == other.Health && Action == other.Action && Mind == other.Mind
        && HealthWounds == other.HealthWounds && ActionWounds == other.ActionWounds
        && MindWounds == other.MindWounds && BattleFatigue == other.BattleFatigue;
    public override bool Equals(object obj) => obj is NpcHam other && Equals(other);
    public override int GetHashCode() => (((Health.GetHashCode() * 397 ^ Action.GetHashCode()) * 397
        ^ Mind.GetHashCode()) * 397 ^ HealthWounds.GetHashCode()) * 397 ^ ActionWounds.GetHashCode()
        ^ MindWounds.GetHashCode() ^ BattleFatigue.GetHashCode();

    public NpcHam Damaged(float health, float action, float mind)
    {
        float newHealthWounds = Mathf.Min(Maximum - 1f, HealthWounds + health * 0.1f);
        float newActionWounds = Mathf.Min(Maximum - 1f, ActionWounds + action * 0.1f);
        float newMindWounds = Mathf.Min(Maximum - 1f, MindWounds + mind * 0.1f);
        return new NpcHam
        {
            Health = Mathf.Min(Maximum - newHealthWounds, Mathf.Max(0f, Health - health)),
            Action = Mathf.Min(Maximum - newActionWounds, Mathf.Max(0f, Action - action)),
            Mind = Mathf.Min(Maximum - newMindWounds, Mathf.Max(0f, Mind - mind)),
            HealthWounds = newHealthWounds,
            ActionWounds = newActionWounds,
            MindWounds = newMindWounds,
            BattleFatigue = Mathf.Min(Maximum, BattleFatigue + (health + action + mind) * 0.5f)
        };
    }
}

[RequireComponent(typeof(NetworkObject))]
public sealed class StarportNpcManager : NetworkBehaviour
{
    internal const int NpcCount = 4;
    internal const float RespawnSeconds = 8f;
    private readonly NetworkList<NpcHam> pools = new NetworkList<NpcHam>();
    private readonly float[] respawnAt = new float[NpcCount];
    private readonly NpcCombatant[] npcs = new NpcCombatant[NpcCount];

    public override void OnNetworkSpawn()
    {
        if (!IsServer) return;
        pools.Clear();
        for (int i = 0; i < NpcCount; i++) pools.Add(NpcHam.Full);
    }

    internal void Register(int index, NpcCombatant npc) => npcs[index] = npc;
    internal NpcCombatant GetNpc(int index) => index >= 0 && index < npcs.Length ? npcs[index] : null;
    public NpcHam GetHam(int index)
    {
        if (index < 0 || index >= NpcCount) throw new ArgumentOutOfRangeException(nameof(index));
        return index < pools.Count ? pools[index] : default;
    }

    internal void ApplyDamage(int index, float health, float action, float mind)
    {
        if (!IsServer || !IsSpawned)
        {
            Debug.LogError("NPC damage can only be applied by the server.", this);
            return;
        }
        if (index < 0 || index >= pools.Count)
        {
            Debug.LogError($"Cannot damage starport NPC with invalid index {index}.", this);
            return;
        }
        if (pools[index].IsDefeated) return;
        NpcHam ham = pools[index].Damaged(health, action, mind);
        pools[index] = ham;
        if (ham.IsDefeated) respawnAt[index] = Time.time + RespawnSeconds;
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer) return;
        for (int i = 0; i < pools.Count; i++)
            if (pools[i].IsDefeated && Time.time >= respawnAt[i])
                pools[i] = NpcHam.Full;
    }
}
