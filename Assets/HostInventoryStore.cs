using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public static class HostInventoryStore
{
    public const int StartingCredits = 100000;

    [Serializable]
    public sealed class SavedItem
    {
        public string itemId;
        public string itemName;
        public int count;
        public int quality;
        public int conductivity;
        public int speed;
        public int experimentPoints;
        public float energyUsed;
        public int potentialEnergy;
        public int coldResistance;
        public int decayResistance;
        public int entangleResistance;
    }

    [Serializable]
    public sealed class SavedWaypoint
    {
        public string name;
        public string scene;
        public float x;
        public float y;
        public float z;
        public float radius;
    }

    [Serializable]
    public sealed class SavedPickup
    {
        public string pickupId;
        public string itemId;
        public string itemName;
        public int count;
        public int quality;
        public int conductivity;
        public int speed;
        public int experimentPoints;
        public float energyUsed;
        public int potentialEnergy;
        public int coldResistance;
        public int decayResistance;
        public int entangleResistance;
        public float x;
        public float y;
        public float z;
    }

    [Serializable]
    public struct SavedPowerSlot
    {
        public bool installed;
        public bool rechargeable;
        public int quality;
        public float energyUsed;
    }

    [Serializable]
    public struct SavedEngineSlot
    {
        public bool installed;
        public int quality;
        public int speed;
        public int experimentPoints;
    }

    [Serializable]
    public sealed class SavedVehicle
    {
        public string vehicleId;
        public string assetId;
        public string ownerPlayerId;
        public bool stored;
        public float x;
        public float y;
        public float z;
        public float yaw;
        public bool engineInstalled;
        public int engineQuality;
        public int engineSpeed;
        public int engineExperimentPoints;
        public bool powerInstalled;
        public bool powerRechargeable;
        public int powerQuality;
        public float powerEnergyUsed;
        public float chassisDamage;
        public bool destroyed;
        public bool starterCubesGranted;
        public List<SavedEngineSlot> extraEngineSlots;
        public List<SavedPowerSlot> extraPowerSlots;
        public bool isOn;
        public List<SavedItem> cargo = new List<SavedItem>();
    }

    [Serializable]
    public sealed class SavedHousingStorage
    {
        public int tileIndex;
        public List<SavedItem> items = new List<SavedItem>();
    }

    [Serializable]
    public sealed class SavedHousingStructure
    {
        public string structureId;
        public string ownerPlayerId;
        public string ownerName;
        public string houseName;
        public bool isPublic;
        public int size;
        public int rotationQuarterTurns;
        public float x;
        public float y;
        public float z;
        public int credits;
        public float damagePercent;
        public long lastMaintenanceUnixSeconds;
        public ulong medicalTerminalTiles;
        public ulong storageTerminalTiles;
        public List<SavedHousingStorage> storageTerminals = new List<SavedHousingStorage>();
        public bool floorTilesLocked;
        public int[] wallLightBrightness;
    }

    [Serializable]
    public sealed class SavedPlayerLocation
    {
        public float x;
        public float y;
        public float z;
        public float yaw;
        public string transport;
        public string vehicleId;
    }

    [Serializable]
    public sealed class SavedCharacterProfile
    {
        public string characterName;
        public string characterRace;
        public int credits;
        public SavedPlayerLocation location;
        public List<SavedItem> inventory = new List<SavedItem>();
        public List<SavedVehicle> ownedVehicles = new List<SavedVehicle>();
        public float health;
        public float action;
        public float mind;
        public float healthWounds;
        public float actionWounds;
        public float mindWounds;
        public float battleFatigue;
        public int skillPoints;
        public List<string> skillBoxes = new List<string>();
    }

    [Serializable]
    private sealed class PlayerSave
    {
        public string playerId;
        public string characterName;
        public string characterRace;
        public List<SavedItem> items = new List<SavedItem>();
        public List<SavedWaypoint> waypoints = new List<SavedWaypoint>();
        public int credits;
        public int skillPoints = 250;
        public List<string> skillBoxes = new List<string>();
        public float health = 100f;
        public float action = 100f;
        public float mind = 100f;
        public float healthWounds;
        public float actionWounds;
        public float mindWounds;
        public float battleFatigue;
        // Distinguishes legacy saves from a valid position at the origin.
        public bool hasLocation;
        public SavedPlayerLocation location;
    }

    [Serializable]
    private sealed class SaveData
    {
        public List<PlayerSave> players = new List<PlayerSave>();
        public List<string> collectedPickups = new List<string>();
        public List<SavedPickup> droppedPickups = new List<SavedPickup>();
        public List<SavedVehicle> vehicles = new List<SavedVehicle>();
        public List<SavedHousingStructure> housingStructures = new List<SavedHousingStructure>();
    }

    private static string SavePath => Path.Combine(Application.persistentDataPath, "host-inventory.json");

    public static List<SavedItem> LoadInventory(string playerId)
    {
        SaveData data = ReadSaveData();
        for (int i = 0; i < data.players.Count; i++)
        {
            if (data.players[i] == null)
            {
                throw new InvalidDataException("The host inventory save file contains an invalid player entry.");
            }

            if (data.players[i].playerId == playerId)
            {
                return CloneItems(data.players[i].items);
            }
        }

        return new List<SavedItem>();
    }

    public static List<SavedWaypoint> LoadWaypoints(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            throw new InvalidDataException("Cannot load waypoints without a player ID.");

        SaveData data = ReadSaveData();
        foreach (PlayerSave player in data.players)
        {
            if (player == null) throw new InvalidDataException("The host save contains an invalid player.");
            if (player.playerId != playerId) continue;

            List<SavedWaypoint> savedWaypoints = player.waypoints ?? new List<SavedWaypoint>();
            foreach (SavedWaypoint waypoint in savedWaypoints)
                ValidateWaypoint(waypoint);
            return CloneWaypoints(savedWaypoints);
        }

        return new List<SavedWaypoint>();
    }

    public static void SaveWaypoints(string playerId, List<SavedWaypoint> waypoints)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            throw new InvalidDataException("Cannot save waypoints without a player ID.");
        if (waypoints == null)
            throw new InvalidDataException("Cannot save a null waypoint list.");

        foreach (SavedWaypoint waypoint in waypoints)
            ValidateWaypoint(waypoint);

        SaveData data = ReadSaveData();
        PlayerSave player = GetOrCreatePlayer(data, playerId);
        player.waypoints = CloneWaypoints(waypoints);
        WriteSaveData(data);
    }

    public static int LoadCredits(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            throw new InvalidDataException("Cannot load credits without a player ID.");

        SaveData data = ReadSaveData();
        foreach (PlayerSave player in data.players)
        {
            if (player == null) throw new InvalidDataException("The host save contains an invalid player.");
            if (player.playerId == playerId)
            {
                return player.credits;
            }
        }

        PlayerSave newPlayer = GetOrCreatePlayer(data, playerId);
        WriteSaveData(data);
        return newPlayer.credits;
    }

    public static SavedCharacterProfile LoadCharacterProfile(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            throw new InvalidDataException("Cannot load a profile without a player ID.");

        SaveData data = ReadSaveData();
        PlayerSave player = null;
        foreach (PlayerSave entry in data.players)
        {
            if (entry == null) throw new InvalidDataException("The host save contains an invalid player.");
            if (entry.playerId == playerId) { player = entry; break; }
        }

        bool isLegacyProfile = player != null
            && string.IsNullOrEmpty(player.characterName)
            && string.IsNullOrEmpty(player.characterRace)
            && (player.skillBoxes == null || player.skillBoxes.Count == 0)
            && player.skillPoints == 0;
        SavedCharacterProfile profile = new SavedCharacterProfile
        {
            characterName = player != null ? player.characterName : string.Empty,
            characterRace = player != null ? player.characterRace : string.Empty,
            credits = player != null ? player.credits : 0,
            location = GetPlayerLocation(data, playerId),
            inventory = player != null ? CloneItems(player.items) : new List<SavedItem>(),
            health = player != null ? player.health : 100f,
            action = player != null ? player.action : 100f,
            mind = player != null ? player.mind : 100f,
            healthWounds = player != null ? player.healthWounds : 0f,
            actionWounds = player != null ? player.actionWounds : 0f,
            mindWounds = player != null ? player.mindWounds : 0f,
            battleFatigue = player != null ? player.battleFatigue : 0f,
            skillPoints = player == null || isLegacyProfile ? 250 : Mathf.Clamp(player.skillPoints, 0, 250),
            skillBoxes = player != null && player.skillBoxes != null
                ? new List<string>(player.skillBoxes) : new List<string>()
        };

        foreach (SavedVehicle vehicle in data.vehicles)
        {
            if (vehicle == null) throw new InvalidDataException("The host save contains an invalid vehicle.");
            if (vehicle.ownerPlayerId == playerId && !vehicle.destroyed)
                profile.ownedVehicles.Add(vehicle);
        }

        return profile;
    }

    public static void SaveCharacterProfile(
        string playerId, string characterName, string characterRace,
        int skillPoints, List<string> skillBoxes)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            throw new InvalidDataException("Cannot save a profile without a player ID.");
        if (string.IsNullOrWhiteSpace(characterName)
            || System.Text.Encoding.UTF8.GetByteCount(characterName) > 29)
            throw new InvalidDataException("The character name is invalid.");
        if (Array.IndexOf(CharacterLoginManager.Races, characterRace) < 0)
            throw new InvalidDataException("The character race is invalid.");
        if (skillPoints < 0 || skillPoints > 250)
            throw new InvalidDataException("The skill point total is invalid.");

        SaveData data = ReadSaveData();
        PlayerSave player = GetOrCreatePlayer(data, playerId);
        player.characterName = characterName;
        player.characterRace = characterRace;
        player.skillPoints = skillPoints;
        player.skillBoxes = skillBoxes != null ? new List<string>(skillBoxes) : new List<string>();
        WriteSaveData(data);
    }

    public static void SaveCharacterHam(
        string playerId, float health, float action, float mind,
        float healthWounds, float actionWounds, float mindWounds, float battleFatigue)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            throw new InvalidDataException("Cannot save HAM without a player ID.");
        ValidateHamValue(health, nameof(health));
        ValidateHamValue(action, nameof(action));
        ValidateHamValue(mind, nameof(mind));
        ValidateHamValue(healthWounds, nameof(healthWounds));
        ValidateHamValue(actionWounds, nameof(actionWounds));
        ValidateHamValue(mindWounds, nameof(mindWounds));
        ValidateHamValue(battleFatigue, nameof(battleFatigue));

        SaveData data = ReadSaveData();
        PlayerSave player = GetOrCreatePlayer(data, playerId);
        player.health = health;
        player.action = action;
        player.mind = mind;
        player.healthWounds = healthWounds;
        player.actionWounds = actionWounds;
        player.mindWounds = mindWounds;
        player.battleFatigue = battleFatigue;
        WriteSaveData(data);
    }

    private static PlayerSave GetOrCreatePlayer(SaveData data, string playerId)
    {
        foreach (PlayerSave entry in data.players)
        {
            if (entry == null) throw new InvalidDataException("The host save contains an invalid player.");
            if (entry.playerId == playerId) return entry;
        }

        PlayerSave player = new PlayerSave { playerId = playerId, credits = StartingCredits };
        data.players.Add(player);
        return player;
    }

    private static void ValidateHamValue(float value, string name)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f || value > 100f)
            throw new InvalidDataException($"The player's {name} value is invalid.");
    }

    private static void ValidateWaypoint(SavedWaypoint waypoint)
    {
        if (waypoint == null || string.IsNullOrWhiteSpace(waypoint.name)
            || System.Text.Encoding.UTF8.GetByteCount(waypoint.name) > 61
            || (waypoint.scene != null && System.Text.Encoding.UTF8.GetByteCount(waypoint.scene) > 125)
            || float.IsNaN(waypoint.x) || float.IsInfinity(waypoint.x)
            || float.IsNaN(waypoint.y) || float.IsInfinity(waypoint.y)
            || float.IsNaN(waypoint.z) || float.IsInfinity(waypoint.z)
            || float.IsNaN(waypoint.radius) || float.IsInfinity(waypoint.radius) || waypoint.radius < 0f)
            throw new InvalidDataException("The host save contains an invalid waypoint.");
    }

    public static SavedPlayerLocation LoadPlayerLocation(string playerId)
    {
        return GetPlayerLocation(ReadSaveData(), playerId);
    }

    private static SavedPlayerLocation GetPlayerLocation(SaveData data, string playerId)
    {
        foreach (PlayerSave player in data.players)
        {
            if (player == null) throw new InvalidDataException("The host save contains an invalid player.");
            if (player.playerId != playerId || !player.hasLocation) continue;
            ValidatePlayerLocation(player.location);
            return player.location;
        }
        return null;
    }

    public static void SavePlayerLocation(string playerId, SavedPlayerLocation location)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            throw new InvalidDataException("Cannot save a location without a player ID.");
        ValidatePlayerLocation(location);
        SaveData data = ReadSaveData();
        SetPlayerLocation(data, playerId, location);
        WriteSaveData(data);
    }

    private static void SetPlayerLocation(SaveData data, string playerId, SavedPlayerLocation location)
    {
        PlayerSave player = null;
        foreach (PlayerSave entry in data.players)
        {
            if (entry == null) throw new InvalidDataException("The host save contains an invalid player.");
            if (entry.playerId == playerId) { player = entry; break; }
        }
        if (player == null)
        {
            player = new PlayerSave { playerId = playerId };
            data.players.Add(player);
        }
        player.hasLocation = true;
        player.location = location;
    }

    private static void ValidatePlayerLocation(SavedPlayerLocation location)
    {
        if (location == null || float.IsNaN(location.x) || float.IsInfinity(location.x)
            || float.IsNaN(location.y) || float.IsInfinity(location.y)
            || float.IsNaN(location.z) || float.IsInfinity(location.z)
            || float.IsNaN(location.yaw) || float.IsInfinity(location.yaw))
            throw new InvalidDataException("The player's saved location is invalid.");
        if (!string.IsNullOrEmpty(location.transport) && location.transport != "vehicle"
            && location.transport != "shuttle")
            throw new InvalidDataException("The player's saved transport is invalid.");
        if (location.transport == "vehicle" && string.IsNullOrWhiteSpace(location.vehicleId))
            throw new InvalidDataException("The player's saved vehicle ID is missing.");
    }

    public static bool TryPurchaseShuttleTicket(
        string playerId, int fare, List<SavedItem> items, out int updatedCredits)
    {
        if (string.IsNullOrWhiteSpace(playerId) || fare <= 0 || items == null)
            throw new InvalidDataException("Invalid shuttle ticket purchase.");

        SaveData data = ReadSaveData();
        PlayerSave player = null;
        foreach (PlayerSave entry in data.players)
        {
            if (entry == null) throw new InvalidDataException("The host save contains an invalid player.");
            if (entry.playerId == playerId) { player = entry; break; }
        }
        if (player == null)
        {
            player = new PlayerSave { playerId = playerId };
            data.players.Add(player);
        }
        if (player.credits < fare)
        {
            updatedCredits = player.credits;
            return false;
        }

        player.items = CloneItems(items);
        player.credits -= fare;
        WriteSaveData(data);
        updatedCredits = player.credits;
        return true;
    }

    public static bool TryPurchaseHousingDeed(
        string playerId, int price, List<SavedItem> items, out int updatedCredits)
    {
        if (string.IsNullOrWhiteSpace(playerId) || price < 0 || items == null)
            throw new InvalidDataException("Invalid housing deed purchase.");

        SaveData data = ReadSaveData();
        PlayerSave player = GetOrCreatePlayer(data, playerId);
        if (price > 0 && player.credits < price)
        {
            updatedCredits = player.credits;
            return false;
        }

        player.items = CloneItems(items);
        player.credits -= price;
        WriteSaveData(data);
        updatedCredits = player.credits;
        return true;
    }

    public static bool TryPlaceHousingStructure(
        string playerId, List<SavedItem> items, int deedSlot, SavedHousingStructure structure)
    {
        if (string.IsNullOrWhiteSpace(playerId) || items == null || deedSlot < 0
            || deedSlot >= items.Count || structure == null
            || structure.ownerPlayerId != playerId || string.IsNullOrWhiteSpace(structure.structureId)
            || structure.size < 0 || structure.size > 2 || structure.credits < 0
            || structure.damagePercent < 0f || structure.damagePercent >= 100f
            || float.IsNaN(structure.x) || float.IsInfinity(structure.x)
            || float.IsNaN(structure.y) || float.IsInfinity(structure.y)
            || float.IsNaN(structure.z) || float.IsInfinity(structure.z)
            || structure.lastMaintenanceUnixSeconds <= 0)
            throw new InvalidDataException("Invalid housing placement.");

        string expectedDeedId = HousingTerminal.GetDeedId(structure.size);
        SavedItem deed = items[deedSlot];
        if (deed == null || deed.itemId != expectedDeedId || deed.count <= 0)
            throw new InvalidDataException("The selected inventory slot does not contain this housing deed.");

        SaveData data = ReadSaveData();
        if (data.housingStructures.Exists(existing =>
            existing != null && existing.structureId == structure.structureId))
            throw new InvalidDataException("A housing structure with this ID already exists.");

        PlayerSave player = GetOrCreatePlayer(data, playerId);
        if (deed.count == 1) items.RemoveAt(deedSlot);
        else deed.count--;
        player.items = CloneItems(items);
        data.housingStructures.Add(CloneHousingStructure(structure));
        WriteSaveData(data);
        return true;
    }

    public static bool TryDepositHousingCredits(
        string playerId, string structureId, int amount, out int updatedCredits,
        out SavedHousingStructure updatedStructure)
    {
        if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(structureId) || amount <= 0)
            throw new InvalidDataException("Invalid housing credit deposit.");

        SaveData data = ReadSaveData();
        PlayerSave player = null;
        foreach (PlayerSave entry in data.players)
        {
            if (entry == null) throw new InvalidDataException("The host save contains an invalid player.");
            if (entry.playerId == playerId) { player = entry; break; }
        }
        updatedCredits = player != null ? player.credits : 0;
        updatedStructure = null;
        if (player == null || player.credits < amount) return false;

        foreach (SavedHousingStructure structure in data.housingStructures)
        {
            if (structure == null) throw new InvalidDataException("The host save contains an invalid housing structure.");
            if (structure.structureId != structureId) continue;
            if (structure.ownerPlayerId != playerId) return false;
            if (structure.credits > int.MaxValue - amount)
                throw new InvalidDataException("The housing credit balance cannot accept this deposit.");

            player.credits -= amount;
            structure.credits += amount;
            updatedCredits = player.credits;
            updatedStructure = CloneHousingStructure(structure);
            WriteSaveData(data);
            return true;
        }

        return false;
    }

    public static List<SavedHousingStructure> LoadHousingStructures()
    {
        SaveData data = ReadSaveData();
        List<SavedHousingStructure> structures = data.housingStructures;
        List<SavedHousingStructure> clones = new List<SavedHousingStructure>(structures.Count);
        foreach (SavedHousingStructure structure in structures)
        {
            if (structure == null) throw new InvalidDataException("The host save contains an invalid housing structure.");
            SavedHousingStructure clone = CloneHousingStructure(structure);
            if (string.IsNullOrWhiteSpace(clone.ownerName))
            {
                foreach (PlayerSave player in data.players)
                {
                    if (player == null) throw new InvalidDataException("The host save contains an invalid player.");
                    if (player.playerId == clone.ownerPlayerId)
                    {
                        clone.ownerName = player.characterName;
                        break;
                    }
                }
            }
            clones.Add(clone);
        }
        return clones;
    }

    private static SavedHousingStructure FindOwnedHousing(SaveData data, string playerId, string structureId)
    {
        SavedHousingStructure structure = FindHousing(data, structureId);
        return structure != null && structure.ownerPlayerId == playerId ? structure : null;
    }

    private static SavedHousingStructure FindHousing(SaveData data, string structureId)
    {
        foreach (SavedHousingStructure structure in data.housingStructures)
        {
            if (structure == null) throw new InvalidDataException("The host save contains an invalid housing structure.");
            if (structure.structureId == structureId) return structure;
        }
        return null;
    }

    public static bool TrySetHousingFloorLocked(string playerId, string structureId, bool locked,
        out SavedHousingStructure updatedStructure)
    {
        if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(structureId))
            throw new InvalidDataException("Invalid housing floor lock request.");
        SaveData data = ReadSaveData();
        bool success = SetHousingFloorLocked(data, playerId, structureId, locked, out updatedStructure);
        if (success) WriteSaveData(data);
        return success;
    }

    private static bool SetHousingFloorLocked(SaveData data, string playerId, string structureId, bool locked,
        out SavedHousingStructure updatedStructure)
    {
        updatedStructure = null;
        SavedHousingStructure structure = FindOwnedHousing(data, playerId, structureId);
        if (structure == null || structure.size != 0) return false;
        structure.floorTilesLocked = locked;
        updatedStructure = CloneHousingStructure(structure);
        return true;
    }

    public static bool TrySetHousingWallLight(string structureId, int index, int brightness,
        out SavedHousingStructure updatedStructure)
    {
        if (string.IsNullOrWhiteSpace(structureId) || index < 0 || index >= HousingStructure.WallLightCount
            || brightness < 0 || brightness > HousingStructure.MaximumWallLightBrightness)
            throw new InvalidDataException("Invalid housing wall light request.");
        SaveData data = ReadSaveData();
        bool success = SetHousingWallLight(data, structureId, index, brightness, out updatedStructure);
        if (success) WriteSaveData(data);
        return success;
    }

    private static bool SetHousingWallLight(SaveData data, string structureId, int index, int brightness,
        out SavedHousingStructure updatedStructure)
    {
        updatedStructure = null;
        SavedHousingStructure structure = FindHousing(data, structureId);
        if (structure == null) return false;
        int[] levels = GetHousingLightBrightness(structure);
        levels[index] = brightness;
        structure.wallLightBrightness = levels;
        updatedStructure = CloneHousingStructure(structure);
        return true;
    }

    internal static int[] GetHousingLightBrightness(SavedHousingStructure structure)
    {
        // JsonUtility yields an empty array (not null) when older saves lack this field.
        if (structure.wallLightBrightness == null || structure.wallLightBrightness.Length == 0)
            return new[] { HousingStructure.DefaultWallLightBrightness, HousingStructure.DefaultWallLightBrightness,
                HousingStructure.DefaultWallLightBrightness, HousingStructure.DefaultWallLightBrightness };
        if (structure.wallLightBrightness.Length != HousingStructure.WallLightCount)
            throw new InvalidDataException("The host save contains invalid housing wall lights.");
        int[] levels = (int[])structure.wallLightBrightness.Clone();
        foreach (int level in levels)
            if (level < 0 || level > HousingStructure.MaximumWallLightBrightness)
                throw new InvalidDataException("The host save contains an invalid housing wall light brightness.");
        return levels;
    }

    public static bool TryBuildHousingMedicalTerminal(string playerId, string structureId, int tileIndex,
        out int updatedCredits, out SavedHousingStructure updatedStructure)
    {
        if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(structureId)
            || tileIndex < 0 || tileIndex >= HousingStructure.FloorGridSize * HousingStructure.FloorGridSize)
            throw new InvalidDataException("Invalid housing medical terminal placement.");
        SaveData data = ReadSaveData();
        bool success = BuildHousingMedicalTerminal(data, playerId, structureId, tileIndex,
            out updatedCredits, out updatedStructure);
        if (success) WriteSaveData(data);
        return success;
    }

    private static bool BuildHousingMedicalTerminal(SaveData data, string playerId, string structureId,
        int tileIndex, out int updatedCredits, out SavedHousingStructure updatedStructure)
    {
        updatedCredits = 0;
        updatedStructure = null;
        SavedHousingStructure structure = FindOwnedHousing(data, playerId, structureId);
        if (structure == null || structure.size != 0 || structure.floorTilesLocked || tileIndex < 0
            || tileIndex >= HousingStructure.FloorGridSize * HousingStructure.FloorGridSize
            || ((structure.medicalTerminalTiles | structure.storageTerminalTiles) & (1UL << tileIndex)) != 0) return false;
        PlayerSave player = GetOrCreatePlayer(data, playerId);
        if (player.credits < HousingStructure.MedicalTerminalCost) return false;
        player.credits -= HousingStructure.MedicalTerminalCost;
        structure.medicalTerminalTiles |= 1UL << tileIndex;
        updatedCredits = player.credits;
        updatedStructure = CloneHousingStructure(structure);
        return true;
    }

    public static bool TryBuildHousingStorageTerminal(string playerId, string structureId, int tileIndex,
        out int updatedCredits, out SavedHousingStructure updatedStructure)
    {
        if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(structureId)
            || tileIndex < 0 || tileIndex >= HousingStructure.FloorGridSize * HousingStructure.FloorGridSize)
            throw new InvalidDataException("Invalid housing storage terminal placement.");
        SaveData data = ReadSaveData();
        bool success = BuildHousingStorageTerminal(data, playerId, structureId, tileIndex,
            out updatedCredits, out updatedStructure);
        if (success) WriteSaveData(data);
        return success;
    }

    private static bool BuildHousingStorageTerminal(SaveData data, string playerId, string structureId,
        int tileIndex, out int updatedCredits, out SavedHousingStructure updatedStructure)
    {
        updatedCredits = 0;
        updatedStructure = null;
        SavedHousingStructure structure = FindOwnedHousing(data, playerId, structureId);
        if (structure == null || structure.size != 0 || structure.floorTilesLocked || tileIndex < 0
            || tileIndex >= HousingStructure.FloorGridSize * HousingStructure.FloorGridSize
            || ((structure.medicalTerminalTiles | structure.storageTerminalTiles) & (1UL << tileIndex)) != 0)
            return false;
        PlayerSave player = GetOrCreatePlayer(data, playerId);
        if (player.credits < HousingStructure.StorageTerminalCost) return false;
        player.credits -= HousingStructure.StorageTerminalCost;
        structure.storageTerminalTiles |= 1UL << tileIndex;
        if (structure.storageTerminals == null) structure.storageTerminals = new List<SavedHousingStorage>();
        structure.storageTerminals.Add(new SavedHousingStorage { tileIndex = tileIndex });
        updatedCredits = player.credits;
        updatedStructure = CloneHousingStructure(structure);
        return true;
    }

    private static SavedHousingStorage FindHousingStorage(SavedHousingStructure structure, int tileIndex)
    {
        if (tileIndex < 0 || tileIndex >= HousingStructure.FloorGridSize * HousingStructure.FloorGridSize
            || (structure.storageTerminalTiles & (1UL << tileIndex)) == 0) return null;
        if (structure.storageTerminals != null)
            foreach (SavedHousingStorage storage in structure.storageTerminals)
                if (storage != null && storage.tileIndex == tileIndex)
                {
                    if (storage.items == null || storage.items.Count > HousingStructure.StorageTerminalSlots)
                        throw new InvalidDataException("The host save contains invalid housing storage contents.");
                    foreach (SavedItem item in storage.items)
                        if (item == null || string.IsNullOrWhiteSpace(item.itemId) || string.IsNullOrWhiteSpace(item.itemName)
                            || item.count <= 0 || item.count > PlayerInventory.MaximumStackSize
                            || System.Text.Encoding.UTF8.GetByteCount(item.itemId) > 29
                            || System.Text.Encoding.UTF8.GetByteCount(item.itemName) > 29)
                            throw new InvalidDataException("The host save contains an invalid housing storage item.");
                    return storage;
                }
        throw new InvalidDataException("The host save is missing a housing storage terminal.");
    }

    public static List<SavedItem> LoadHousingStorage(string playerId, string structureId, int tileIndex)
    {
        SaveData data = ReadSaveData();
        SavedHousingStructure structure = FindOwnedHousing(data, playerId, structureId);
        SavedHousingStorage storage = structure != null ? FindHousingStorage(structure, tileIndex) : null;
        return storage != null ? CloneItems(storage.items) : null;
    }

    public static bool SaveHousingStorageTransfer(string playerId, string structureId, int tileIndex,
        List<SavedItem> playerItems, List<SavedItem> storageItems)
    {
        if (playerItems == null || playerItems.Count > PlayerInventory.MaximumSlots || storageItems == null
            || storageItems.Count > HousingStructure.StorageTerminalSlots)
            throw new InvalidDataException("Invalid housing storage transfer.");
        SaveData data = ReadSaveData();
        SavedHousingStructure structure = FindOwnedHousing(data, playerId, structureId);
        SavedHousingStorage storage = structure != null ? FindHousingStorage(structure, tileIndex) : null;
        if (storage == null) return false;
        GetOrCreatePlayer(data, playerId).items = CloneItems(playerItems);
        storage.items = CloneItems(storageItems);
        WriteSaveData(data);
        return true;
    }

    public static bool TryWithdrawHousingCredits(string playerId, string structureId, int amount,
        out int updatedCredits, out SavedHousingStructure updatedStructure)
    {
        if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(structureId) || amount <= 0)
            throw new InvalidDataException("Invalid housing credit withdrawal.");
        SaveData data = ReadSaveData();
        bool success = WithdrawHousingCredits(data, playerId, structureId, amount,
            out updatedCredits, out updatedStructure);
        if (success) WriteSaveData(data);
        return success;
    }

    private static bool WithdrawHousingCredits(SaveData data, string playerId, string structureId, int amount,
        out int updatedCredits, out SavedHousingStructure updatedStructure)
    {
        updatedCredits = 0;
        updatedStructure = null;
        SavedHousingStructure structure = FindOwnedHousing(data, playerId, structureId);
        if (structure == null || structure.credits < amount) return false;
        PlayerSave player = GetOrCreatePlayer(data, playerId);
        if (player.credits > int.MaxValue - amount)
            throw new InvalidDataException("The player's credit balance cannot accept this withdrawal.");
        structure.credits -= amount;
        player.credits += amount;
        updatedCredits = player.credits;
        updatedStructure = CloneHousingStructure(structure);
        return true;
    }

    public static bool TryUpdateHousing(string playerId, string structureId, string houseName,
        int rotationQuarterTurns, out SavedHousingStructure updatedStructure)
    {
        if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(structureId)
            || string.IsNullOrWhiteSpace(houseName) || System.Text.Encoding.UTF8.GetByteCount(houseName) > 61
            || rotationQuarterTurns < 0 || rotationQuarterTurns > 3)
            throw new InvalidDataException("Invalid housing update.");
        SaveData data = ReadSaveData();
        bool success = UpdateHousing(data, playerId, structureId, houseName, rotationQuarterTurns, out updatedStructure);
        if (success) WriteSaveData(data);
        return success;
    }

    private static bool UpdateHousing(SaveData data, string playerId, string structureId,
        string houseName, int rotationQuarterTurns, out SavedHousingStructure updatedStructure)
    {
        SavedHousingStructure structure = FindOwnedHousing(data, playerId, structureId);
        updatedStructure = null;
        if (structure == null) return false;
        structure.houseName = houseName;
        structure.rotationQuarterTurns = rotationQuarterTurns;
        updatedStructure = CloneHousingStructure(structure);
        return true;
    }

    public static bool TrySetHousingPublic(string playerId, string structureId, bool isPublic,
        out SavedHousingStructure updatedStructure)
    {
        if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(structureId))
            throw new InvalidDataException("Invalid housing access request.");
        SaveData data = ReadSaveData();
        bool success = SetHousingPublic(data, playerId, structureId, isPublic, out updatedStructure);
        if (success) WriteSaveData(data);
        return success;
    }

    private static bool SetHousingPublic(SaveData data, string playerId, string structureId, bool isPublic,
        out SavedHousingStructure updatedStructure)
    {
        updatedStructure = null;
        SavedHousingStructure structure = FindOwnedHousing(data, playerId, structureId);
        if (structure == null) return false;
        structure.isPublic = isPublic;
        updatedStructure = CloneHousingStructure(structure);
        return true;
    }

    public static bool TryRemoveHousing(string playerId, string structureId, List<SavedItem> items,
        out int updatedCredits)
    {
        if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(structureId) || items == null)
            throw new InvalidDataException("Invalid housing removal.");
        SaveData data = ReadSaveData();
        bool success = RemoveHousing(data, playerId, structureId, items, out updatedCredits);
        if (success) WriteSaveData(data);
        return success;
    }

    private static bool RemoveHousing(SaveData data, string playerId, string structureId, List<SavedItem> items,
        out int updatedCredits)
    {
        updatedCredits = 0;
        SavedHousingStructure structure = FindOwnedHousing(data, playerId, structureId);
        if (structure == null) return false;
        PlayerSave player = GetOrCreatePlayer(data, playerId);
        if (structure.credits < 0 || player.credits > int.MaxValue - structure.credits)
            throw new InvalidDataException("The player's credit balance cannot accept the maintenance refund.");
        player.items = CloneItems(items);
        player.credits += structure.credits;
        updatedCredits = player.credits;
        data.housingStructures.Remove(structure);
        return true;
    }

    public static void ProcessHousingMaintenance(
        long nowUnixSeconds, out List<SavedHousingStructure> changedStructures, out List<string> destroyedIds)
    {
        if (nowUnixSeconds <= 0) throw new InvalidDataException("Invalid housing maintenance time.");
        SaveData data = ReadSaveData();
        changedStructures = new List<SavedHousingStructure>();
        destroyedIds = new List<string>();
        bool changed = false;
        const long secondsPerDay = 86400;

        for (int i = data.housingStructures.Count - 1; i >= 0; i--)
        {
            SavedHousingStructure structure = data.housingStructures[i];
            if (structure == null || string.IsNullOrWhiteSpace(structure.structureId)
                || string.IsNullOrWhiteSpace(structure.ownerPlayerId) || structure.size < 0 || structure.size > 2
                || structure.credits < 0 || float.IsNaN(structure.damagePercent)
                || float.IsInfinity(structure.damagePercent) || structure.damagePercent < 0f
                || structure.damagePercent >= 100f || structure.lastMaintenanceUnixSeconds <= 0
                || float.IsNaN(structure.x) || float.IsInfinity(structure.x)
                || float.IsNaN(structure.y) || float.IsInfinity(structure.y)
                || float.IsNaN(structure.z) || float.IsInfinity(structure.z))
                throw new InvalidDataException("The host save contains invalid housing data.");

            long elapsedDays = (nowUnixSeconds - structure.lastMaintenanceUnixSeconds) / secondsPerDay;
            if (elapsedDays <= 0) continue;

            int dailyCost = HousingTerminal.GetDailyMaintenance(structure.size);
            long daysProcessed = 0;
            while (daysProcessed < elapsedDays && structure.damagePercent < 100f)
            {
                if (structure.credits >= dailyCost) structure.credits -= dailyCost;
                else structure.damagePercent = Mathf.Min(100f, structure.damagePercent + 10f);
                daysProcessed++;
            }

            structure.lastMaintenanceUnixSeconds += daysProcessed * secondsPerDay;
            changed = true;
            if (structure.damagePercent >= 100f)
            {
                destroyedIds.Add(structure.structureId);
                data.housingStructures.RemoveAt(i);
            }
            else
            {
                changedStructures.Add(CloneHousingStructure(structure));
            }
        }

        if (changed) WriteSaveData(data);
    }

    public static int CompleteDelivery(string playerId, int reward, SavedVehicle vehicle)
    {
        if (string.IsNullOrWhiteSpace(playerId) || reward <= 0)
            throw new InvalidDataException("Invalid delivery reward.");
        SaveData data = ReadSaveData();
        PlayerSave player = null;
        foreach (PlayerSave entry in data.players)
        {
            if (entry == null) throw new InvalidDataException("The host save contains an invalid player.");
            if (entry.playerId == playerId) { player = entry; break; }
        }
        if (player == null)
        {
            player = new PlayerSave { playerId = playerId };
            data.players.Add(player);
        }
        AddDeliveryReward(player, reward);
        SetVehicle(data, vehicle);
        WriteSaveData(data);
        return player.credits;
    }

    private static void AddDeliveryReward(PlayerSave player, int reward)
    {
        if (player.credits > int.MaxValue - reward)
            throw new InvalidDataException("The player's credit balance cannot accept this reward.");
        player.credits += reward;
    }

    public static int ChargeFine(string playerId, int fine)
    {
        if (string.IsNullOrWhiteSpace(playerId) || fine <= 0)
            throw new InvalidDataException("Invalid fine.");
        SaveData data = ReadSaveData();
        int balance = ApplyFine(data, playerId, fine);
        WriteSaveData(data);
        return balance;
    }

    private static int ApplyFine(SaveData data, string playerId, int fine)
    {
        PlayerSave player = null;
        foreach (PlayerSave entry in data.players)
        {
            if (entry == null) throw new InvalidDataException("The host save contains an invalid player.");
            if (entry.playerId == playerId) { player = entry; break; }
        }
        if (player == null)
        {
            player = new PlayerSave { playerId = playerId };
            data.players.Add(player);
        }
        if (player.credits < int.MinValue + fine)
            throw new InvalidDataException("The player's credit balance cannot accept this fine.");
        player.credits -= fine;
        return player.credits;
    }

    public static List<string> LoadCollectedPickups()
    {
        return new List<string>(ReadSaveData().collectedPickups);
    }

    public static List<SavedPickup> LoadDroppedPickups()
    {
        List<SavedPickup> pickups = ReadSaveData().droppedPickups;
        List<SavedPickup> clones = new List<SavedPickup>(pickups.Count);
        for (int i = 0; i < pickups.Count; i++)
        {
            SavedPickup pickup = pickups[i];
            if (pickup != null)
            {
                clones.Add(ClonePickup(pickup));
            }
        }

        return clones;
    }

    public static SavedVehicle LoadVehicle(string vehicleId)
    {
        foreach (SavedVehicle vehicle in ReadSaveData().vehicles)
        {
            if (vehicle == null) throw new InvalidDataException("The host save contains an invalid vehicle.");
            if (vehicle.vehicleId == vehicleId) return vehicle;
        }
        return null;
    }

    public static List<SavedVehicle> LoadSpawnedVehicles()
    {
        return GetSpawnedVehicles(ReadSaveData());
    }

    private static List<SavedVehicle> GetSpawnedVehicles(SaveData data)
    {
        List<SavedVehicle> result = new List<SavedVehicle>();
        foreach (SavedVehicle vehicle in data.vehicles)
        {
            if (vehicle == null) throw new InvalidDataException("The host save contains an invalid vehicle.");
            if (!vehicle.destroyed && !vehicle.stored && !string.IsNullOrEmpty(vehicle.assetId)) result.Add(vehicle);
        }
        return result;
    }

    public static List<SavedVehicle> LoadStoredShips(string playerId, string assetId)
    {
        if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(assetId))
            throw new InvalidDataException("Cannot list stored ships without a player and ship type.");
        return GetStoredShips(ReadSaveData(), playerId, assetId);
    }

    private static List<SavedVehicle> GetStoredShips(SaveData data, string playerId, string assetId)
    {
        List<SavedVehicle> result = new List<SavedVehicle>();
        foreach (SavedVehicle vehicle in data.vehicles)
        {
            if (vehicle == null) throw new InvalidDataException("The host save contains an invalid vehicle.");
            if (vehicle.stored && !vehicle.destroyed && vehicle.ownerPlayerId == playerId
                && vehicle.assetId == assetId)
            {
                if (string.IsNullOrWhiteSpace(vehicle.vehicleId)
                    || System.Text.Encoding.UTF8.GetByteCount(vehicle.vehicleId) > 61)
                    throw new InvalidDataException("A stored ship has an invalid ID.");
                result.Add(vehicle);
            }
        }
        return result;
    }

    public static void SaveVehicle(SavedVehicle vehicle)
    {
        SaveData data = ReadSaveData();
        SetVehicle(data, vehicle);
        WriteSaveData(data);
    }

    public static void SaveInventory(
        string playerId,
        List<SavedItem> items,
        string collectedPickupId = null,
        SavedPickup droppedPickup = null,
        string removedDroppedPickupId = null,
        SavedVehicle vehicle = null)
    {
        SaveData data = ReadSaveData();
        PlayerSave player = null;
        for (int i = 0; i < data.players.Count; i++)
        {
            if (data.players[i] == null)
            {
                throw new InvalidDataException("The host inventory save file contains an invalid player entry.");
            }

            if (data.players[i].playerId == playerId)
            {
                player = data.players[i];
                break;
            }
        }

        if (player == null)
        {
            player = new PlayerSave { playerId = playerId };
            data.players.Add(player);
        }

        player.items = CloneItems(items);
        if (!string.IsNullOrEmpty(collectedPickupId)
            && !data.collectedPickups.Contains(collectedPickupId))
        {
            data.collectedPickups.Add(collectedPickupId);
        }

        if (!string.IsNullOrEmpty(removedDroppedPickupId))
        {
            for (int i = data.droppedPickups.Count - 1; i >= 0; i--)
            {
                if (data.droppedPickups[i] != null
                    && data.droppedPickups[i].pickupId == removedDroppedPickupId)
                {
                    data.droppedPickups.RemoveAt(i);
                }
            }
        }

        if (droppedPickup != null)
        {
            bool replaced = false;
            for (int i = 0; i < data.droppedPickups.Count; i++)
            {
                if (data.droppedPickups[i] != null
                    && data.droppedPickups[i].pickupId == droppedPickup.pickupId)
                {
                    data.droppedPickups[i] = ClonePickup(droppedPickup);
                    replaced = true;
                    break;
                }
            }

            if (!replaced)
            {
                data.droppedPickups.Add(ClonePickup(droppedPickup));
            }
        }

        if (vehicle != null) SetVehicle(data, vehicle);
        WriteSaveData(data);
    }

    private static void SetVehicle(SaveData data, SavedVehicle vehicle)
    {
        if (vehicle == null || string.IsNullOrWhiteSpace(vehicle.vehicleId))
            throw new InvalidDataException("Vehicle save has no ID.");

        for (int i = 0; i < data.vehicles.Count; i++)
        {
            if (data.vehicles[i] == null) throw new InvalidDataException("The host save contains an invalid vehicle.");
            if (data.vehicles[i].vehicleId == vehicle.vehicleId)
            {
                data.vehicles[i] = vehicle;
                return;
            }
        }
        data.vehicles.Add(vehicle);
    }

    private static SaveData ReadSaveData()
    {
        if (!File.Exists(SavePath))
        {
            return new SaveData();
        }

        string json = File.ReadAllText(SavePath);
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidDataException("The host inventory save file is empty.");
        }

        SaveData data = JsonUtility.FromJson<SaveData>(json);
        if (data == null)
        {
            throw new InvalidDataException("The host inventory save file is invalid.");
        }

        if (data.players == null)
        {
            data.players = new List<PlayerSave>();
        }

        if (data.collectedPickups == null)
        {
            data.collectedPickups = new List<string>();
        }

        if (data.droppedPickups == null)
        {
            data.droppedPickups = new List<SavedPickup>();
        }

        if (data.vehicles == null)
        {
            data.vehicles = new List<SavedVehicle>();
        }

        if (data.housingStructures == null)
        {
            data.housingStructures = new List<SavedHousingStructure>();
        }

        return data;
    }

    private static void WriteSaveData(SaveData data)
    {
        Directory.CreateDirectory(Application.persistentDataPath);
        string temporaryPath = SavePath + ".tmp";
        File.WriteAllText(temporaryPath, JsonUtility.ToJson(data));

        if (File.Exists(SavePath))
        {
            File.Replace(temporaryPath, SavePath, null);
        }
        else
        {
            File.Move(temporaryPath, SavePath);
        }
    }

    private static List<SavedItem> CloneItems(List<SavedItem> items)
    {
        List<SavedItem> clones = new List<SavedItem>();
        if (items == null) return clones;

        for (int i = 0; i < items.Count; i++)
        {
            SavedItem item = items[i];
            if (item != null)
            {
                clones.Add(new SavedItem
                {
                    itemId = item.itemId,
                    itemName = item.itemName,
                    count = item.count,
                    quality = item.quality,
                    conductivity = item.conductivity,
                    speed = item.speed,
                    experimentPoints = item.experimentPoints,
                    energyUsed = item.energyUsed,
                    potentialEnergy = item.potentialEnergy,
                    coldResistance = item.coldResistance,
                    decayResistance = item.decayResistance,
                    entangleResistance = item.entangleResistance
                });
            }
        }

        return clones;
    }

    private static List<SavedWaypoint> CloneWaypoints(List<SavedWaypoint> waypoints)
    {
        List<SavedWaypoint> clones = new List<SavedWaypoint>();
        if (waypoints == null) return clones;

        for (int i = 0; i < waypoints.Count; i++)
        {
            SavedWaypoint waypoint = waypoints[i];
            if (waypoint != null)
            {
                clones.Add(new SavedWaypoint
                {
                    name = waypoint.name,
                    scene = waypoint.scene,
                    x = waypoint.x,
                    y = waypoint.y,
                    z = waypoint.z,
                    radius = waypoint.radius
                });
            }
        }

        return clones;
    }

    private static SavedPickup ClonePickup(SavedPickup pickup)
    {
        return new SavedPickup
        {
            pickupId = pickup.pickupId,
            itemId = pickup.itemId,
            itemName = pickup.itemName,
            count = pickup.count,
            quality = pickup.quality,
            conductivity = pickup.conductivity,
            speed = pickup.speed,
            experimentPoints = pickup.experimentPoints,
            energyUsed = pickup.energyUsed,
            potentialEnergy = pickup.potentialEnergy,
            coldResistance = pickup.coldResistance,
            decayResistance = pickup.decayResistance,
            entangleResistance = pickup.entangleResistance,
            x = pickup.x,
            y = pickup.y,
            z = pickup.z
        };
    }

    private static SavedHousingStructure CloneHousingStructure(SavedHousingStructure structure)
    {
        List<SavedHousingStorage> storageTerminals = new List<SavedHousingStorage>();
        if (structure.storageTerminals != null)
            foreach (SavedHousingStorage storage in structure.storageTerminals)
            {
                if (storage == null) throw new InvalidDataException("The host save contains invalid housing storage.");
                storageTerminals.Add(new SavedHousingStorage { tileIndex = storage.tileIndex, items = CloneItems(storage.items) });
            }
        return new SavedHousingStructure
        {
            structureId = structure.structureId,
            ownerPlayerId = structure.ownerPlayerId,
            ownerName = structure.ownerName,
            houseName = structure.houseName,
            isPublic = structure.isPublic,
            size = structure.size,
            rotationQuarterTurns = structure.rotationQuarterTurns,
            x = structure.x,
            y = structure.y,
            z = structure.z,
            credits = structure.credits,
            damagePercent = structure.damagePercent,
            lastMaintenanceUnixSeconds = structure.lastMaintenanceUnixSeconds,
            medicalTerminalTiles = structure.medicalTerminalTiles,
            storageTerminalTiles = structure.storageTerminalTiles,
            storageTerminals = storageTerminals,
            floorTilesLocked = structure.floorTilesLocked,
            wallLightBrightness = GetHousingLightBrightness(structure)
        };
    }
}
