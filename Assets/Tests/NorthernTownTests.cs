using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class NorthernTownTests
{
    [UnityTest]
    public IEnumerator CoronetDoesNotContainBuildingsOrNorthernTown()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        try
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Assert.That(root.name, Is.Not.EqualTo("Large Building Cube"));
                Assert.That(root.name, Is.Not.EqualTo("Northern Town"));
                Assert.That(root.name, Is.Not.EqualTo("Garage Buildings"));
            }
        }
        finally
        {
            SceneManager.UnloadSceneAsync(scene);
        }
    }
}
