using UnityEngine;

public class SceneController : MonoBehaviour
{
    public void ChangeScene(string sceneName)
    {
        if (LoadingScene.IsBusy) return;
        LoadingScene.Load(sceneName); // Všetky prechody medzi scénami idú cez loading obrazovku
    }



}
