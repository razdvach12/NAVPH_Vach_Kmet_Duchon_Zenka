using UnityEngine;

// Simple UI button helper forwarding named scene transitions through LoadingScene.
public class SceneController : MonoBehaviour
{
    public void ChangeScene(string sceneName)
    {
        if (LoadingScene.IsBusy) return;
        LoadingScene.Load(sceneName); // Route all scene transitions through the loading overlay.
    }



}
