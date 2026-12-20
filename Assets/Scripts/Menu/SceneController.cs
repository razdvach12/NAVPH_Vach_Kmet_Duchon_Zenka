using UnityEngine;

/// <summary>
/// Simple UI button helper forwarding named scene transitions through <see cref="LoadingScene"/>.
/// </summary>
public class SceneController : MonoBehaviour
{
    public void ChangeScene(string sceneName)
    {
        if (LoadingScene.IsBusy) return;
        LoadingScene.Load(sceneName); // Route all scene transitions through the loading overlay.
    }



}
