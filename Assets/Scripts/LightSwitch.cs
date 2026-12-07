using UnityEngine;

public class LightSwitch : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    [SerializeField] private GameObject Light;
    public bool StartingState;
    [SerializeField] private bool currentState;
    private bool InTrigger = false;
    private GameManager gameManager = GameManager.Instance;
    void Start()
    {
        StartingState = gameManager.LivingRoomLightOn;
        currentState = StartingState;
        TurnOnLight(currentState);
        
    }

    // Update is called once per frame
    void Update()
    {
        if (InTrigger)
        {
            if (GameControls.InteractPressed)
            {
                if(!gameManager.IsHintDone("lightswitch")) gameManager.MarkHintDone("lightswitch");
                currentState = !currentState;
                TurnOnLight(currentState);
            }
        }
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision.tag == "Player")
        {
            if (!gameManager.IsHintDone("flashlightOn")) gameManager.MarkHintDone("flashlightOn");
            InTrigger = true;
        }
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        if (collision.tag == "Player")
        {
            InTrigger = false;
        }
    }

    private void TurnOnLight(bool state)
    {
        Light.SetActive(state);
        gameManager.LivingRoomLightOn = state;
    }

    public void GmStateChange(bool newState)
    {
        currentState = newState;
        TurnOnLight(newState);
    }
}
