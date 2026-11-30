using System;
using System.Text;
using UnityEngine;

public static class CharacterLoginManager
{
    public static readonly string[] Races =
    {
        "Human", "Bothan", "Mon Calamari", "Rodian", "Trandoshan",
        "Twi'lek", "Wookiee", "Zabrak", "Sullustan", "Ithorian"
    };

    public static string LocalCharacterName = "Citizen";
    public static string LocalCharacterRace = "Human";

    public static void Load()
    {
        LocalCharacterName = NormalizeName(PlayerPrefs.GetString("CharacterName", "Citizen"));
        string race = PlayerPrefs.GetString("CharacterRace", "Human");
        if (Array.IndexOf(Races, race) < 0)
        {
            Debug.LogWarning($"Unknown saved character race '{race}'; using Human.");
            race = "Human";
        }
        LocalCharacterRace = race;
    }

    public static void Save(string name, string race)
    {
        if (Array.IndexOf(Races, race) < 0)
            throw new ArgumentException("Unknown character race.", nameof(race));

        LocalCharacterName = NormalizeName(name);
        LocalCharacterRace = race;
        PlayerPrefs.SetString("CharacterName", LocalCharacterName);
        PlayerPrefs.SetString("CharacterRace", race);
        PlayerPrefs.Save();
    }

    public static string NormalizeName(string name)
    {
        string value = string.IsNullOrWhiteSpace(name) ? "Citizen" : name.Trim();
        int length = value.Length;
        while (length > 0 && Encoding.UTF8.GetByteCount(value.Substring(0, length)) > 29)
        {
            length--;
            if (length > 0 && char.IsHighSurrogate(value[length - 1]) && char.IsLowSurrogate(value[length]))
                length--;
        }
        return value.Substring(0, length);
    }
}