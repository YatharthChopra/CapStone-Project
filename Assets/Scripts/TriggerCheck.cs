using UnityEngine;

public class TriggerCheck : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    private RotationScript rotScript;
    void Start()
    {
        rotScript = GetComponentInParent<RotationScript>();
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        //Debug.Log("collided");
        rotScript.SmallHitboxTriggerd(collision);
    }
}
