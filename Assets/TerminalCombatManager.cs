using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public struct TerminalIntegrityState : INetworkSerializable, IEquatable<TerminalIntegrityState>
{
    public FixedString128Bytes Id;
    public float Integrity;
    public double RespawnTime;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Id);
        serializer.SerializeValue(ref Integrity);
        serializer.SerializeValue(ref RespawnTime);
    }

    public bool Equals(TerminalIntegrityState other)
    {
        return Id.Equals(other.Id) && Integrity.Equals(other.Integrity) && RespawnTime.Equals(other.RespawnTime);
    }
}

[RequireComponent(typeof(NetworkObject))]
public sealed class TerminalCombatManager : NetworkBehaviour
{
    internal const float MaximumIntegrity = 100f;
    internal const float ExplosionRadius = 10f;
    internal const float ExplosionDamage = 25f;
    internal const double RespawnSeconds = 60.0;
    internal const double FadeSeconds = 3.0;
    private readonly NetworkList<TerminalIntegrityState> states = new NetworkList<TerminalIntegrityState>();
    private readonly Queue<Vector3> pendingExplosions = new Queue<Vector3>();
    private bool processingExplosions;

    public static TerminalCombatManager Instance { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError("Multiple terminal combat managers are active.", this);
            enabled = false;
            return;
        }
        Instance = this;
    }

    public override void OnNetworkSpawn()
    {
        states.OnListChanged += OnStatesChanged;
        if (IsServer) states.Clear();
        RefreshTargets();
    }

    public override void OnNetworkDespawn()
    {
        states.OnListChanged -= OnStatesChanged;
        foreach (TerminalCombatTarget target in FindObjectsByType<TerminalCombatTarget>())
            target.ResetState();
    }

    public override void OnDestroy()
    {
        states.OnListChanged -= OnStatesChanged;
        if (Instance == this) Instance = null;
        base.OnDestroy();
    }

    internal TerminalIntegrityState GetState(FixedString128Bytes id)
    {
        for (int i = 0; i < states.Count; i++)
            if (states[i].Id.Equals(id)) return states[i];
        return new TerminalIntegrityState { Id = id, Integrity = MaximumIntegrity };
    }

    internal void ApplyDamage(TerminalCombatTarget target, float damage)
    {
        if (!IsServer || !IsSpawned || target == null || !target.IsAvailable || damage <= 0f
            || float.IsNaN(damage) || float.IsInfinity(damage))
        {
            Debug.LogError("Cannot apply invalid or unauthorized terminal damage.", this);
            return;
        }

        TerminalIntegrityState state = GetState(target.IntegrityId);
        state.Integrity = Mathf.Max(0f, state.Integrity - damage);
        if (state.Integrity == 0f)
            state.RespawnTime = NetworkManager.ServerTime.Time + RespawnSeconds;
        SetState(state);
        if (state.Integrity == 0f)
        {
            pendingExplosions.Enqueue(target.ExplosionPosition);
            if (!processingExplosions) ProcessExplosions();
        }
    }

    private void ProcessExplosions()
    {
        processingExplosions = true;
        try
        {
            while (pendingExplosions.Count > 0)
            {
                Vector3 position = pendingExplosions.Dequeue();
                PlayExplosionClientRpc(position);
                Physics.SyncTransforms();
                Collider[] hits = Physics.OverlapSphere(position, ExplosionRadius,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
                HashSet<UnityEngine.Object> damaged = new HashSet<UnityEngine.Object>();
                HashSet<FixedString128Bytes> damagedTerminals = new HashSet<FixedString128Bytes>();
                foreach (Collider hit in hits)
                {
                    if (hit == null) continue;
                    PlayerHAM player = hit.GetComponentInParent<PlayerHAM>();
                    if (player != null)
                    {
                        if (player.IsSpawned && damaged.Add(player))
                            player.ApplyDamage(ExplosionDamage, 0f, 0f);
                        continue;
                    }
                    NpcCombatant npc = hit.GetComponentInParent<NpcCombatant>();
                    if (npc != null)
                    {
                        if (npc.IsAvailable && damaged.Add(npc))
                            npc.ApplyDamage(ExplosionDamage, 0f, 0f);
                        continue;
                    }
                    CombatDummy dummy = hit.GetComponentInParent<CombatDummy>();
                    if (dummy != null)
                    {
                        if (dummy.IsSpawned && !dummy.IsDefeated && damaged.Add(dummy))
                            dummy.ApplyDamageFrom(ExplosionDamage, 0f, 0f, position);
                        continue;
                    }
                    Vehicle vehicle = hit.GetComponentInParent<Vehicle>();
                    if (vehicle != null)
                    {
                        if (vehicle.IsSpawned && vehicle.IsReady && damaged.Add(vehicle)
                            && !vehicle.ApplyDamage(ExplosionDamage))
                            Debug.LogError("Terminal explosion could not damage a vehicle; check the host log.", vehicle);
                        continue;
                    }
                    TerminalCombatTarget terminal = hit.GetComponentInParent<TerminalCombatTarget>();
                    if (terminal != null && terminal.IsAvailable && damagedTerminals.Add(terminal.IntegrityId))
                        ApplyDamage(terminal, ExplosionDamage);
                }
            }
        }
        finally
        {
            processingExplosions = false;
        }
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer) return;
        double now = NetworkManager.ServerTime.Time;
        for (int i = 0; i < states.Count; i++)
        {
            TerminalIntegrityState state = states[i];
            if (state.Integrity > 0f || now < state.RespawnTime) continue;
            state.Integrity = MaximumIntegrity;
            states[i] = state;
        }
    }

    private void SetState(TerminalIntegrityState state)
    {
        for (int i = 0; i < states.Count; i++)
        {
            if (!states[i].Id.Equals(state.Id)) continue;
            states[i] = state;
            return;
        }
        states.Add(state);
    }

    private void OnStatesChanged(NetworkListEvent<TerminalIntegrityState> change)
    {
        if (TerminalCombatTarget.TryFind(change.Value.Id, out TerminalCombatTarget target))
            target.RefreshState();
    }

    private static void RefreshTargets()
    {
        foreach (TerminalCombatTarget target in FindObjectsByType<TerminalCombatTarget>())
            target.RefreshState();
    }

    [ClientRpc]
    private void PlayExplosionClientRpc(Vector3 position)
    {
        TerminalCombatTarget.PlayExplosion(position);
    }
}
