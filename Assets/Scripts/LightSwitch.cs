using UnityEngine;

public class LightSwitch : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    [SerializeField] private GameObject Light;
    public bool StartingState;
    [SerializeField] private bool currentState;
    private bool InTrigger = false;
    void Start()
    {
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
                currentState = !currentState;
                TurnOnLight(currentState);
            }
        }
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision.tag == "Player")
        {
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
    }

    public void GmStateChange(bool newState)
    {
        currentState = newState;
        TurnOnLight(newState);
    }
}
