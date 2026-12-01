using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class CharacterProfileTests
{
    [Test]
    public void CharacterProfilePersistsIdentitySkillsAndHam()
    {
        Type store = Type.GetType("HostInventoryStore, Assembly-CSharp");
        Type dataType = Type.GetType("HostInventoryStore+SaveData, Assembly-CSharp");
        Assert.That(store, Is.Not.Null);
        Assert.That(dataType, Is.Not.Null);
        object data = JsonUtility.FromJson("{\"players\":[]}", dataType);
        MethodInfo getPlayer = store.GetMethod("GetOrCreatePlayer", BindingFlags.Static | BindingFlags.NonPublic);
        object player = getPlayer.Invoke(null, new[] { data, "profile-test" });
        Type playerType = player.GetType();
        playerType.GetField("characterName").SetValue(player, "Leia");
        playerType.GetField("characterRace").SetValue(player, "Human");
        playerType.GetField("skillPoints").SetValue(player, 240);
        playerType.GetField("skillBoxes").SetValue(player, new List<string> { "Novice Scout" });
        playerType.GetField("health").SetValue(player, 82f);
        playerType.GetField("action").SetValue(player, 64f);
        playerType.GetField("mind").SetValue(player, 91f);

        object roundTrip = JsonUtility.FromJson(JsonUtility.ToJson(data), dataType);
        object saved = getPlayer.Invoke(null, new[] { roundTrip, "profile-test" });
        Assert.That(playerType.GetField("characterName").GetValue(saved), Is.EqualTo("Leia"));
        Assert.That(playerType.GetField("characterRace").GetValue(saved), Is.EqualTo("Human"));
        Assert.That(playerType.GetField("skillPoints").GetValue(saved), Is.EqualTo(240));
        Assert.That(playerType.GetField("skillBoxes").GetValue(saved), Is.EqualTo(new[] { "Novice Scout" }));
        Assert.That(playerType.GetField("health").GetValue(saved), Is.EqualTo(82f));
        Assert.That(playerType.GetField("action").GetValue(saved), Is.EqualTo(64f));
        Assert.That(playerType.GetField("mind").GetValue(saved), Is.EqualTo(91f));
    }
}
