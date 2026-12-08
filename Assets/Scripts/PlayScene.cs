using UnityEngine;

public class PlayScene : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    [SerializeField]
    private string SceneName = "";
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    public void PlayNewScene()
    {
        GameFlow.StartRealGame();
    }
}
