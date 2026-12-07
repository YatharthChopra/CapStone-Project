using UnityEngine;
using UnityEngine.Rendering.Universal;

public class FlashlightScript : MonoBehaviour
{
    // i should make a manager so that the scripts aren't all calling their own updates.
    public bool flashlightOn = false;
    private GameObject flashlightObject;
    private BoxCollider2D body;

    // Whether the flashlight is on when a room loads. If the player switches it off it stays off in the next rooms
    // (a new run from the main menu switches it back on, see GameManager.ResetHints). Also read by ControlHints.
    public static bool StartsOn = false;

    // The flashlight is held at this fraction of Nin's height, up from her feet (about hand height).
    // It is worked out from her collider, so it stays right when she is resized or crouches.
    private const float HandHeight = 0.6f;

    void Start()
    {
        flashlightObject = GetComponentInChildren<Light2D>().gameObject; // this gets the flashlight object.
        body = GetComponent<BoxCollider2D>();

        // Keep it the way the player left it
        flashlightOn = StartsOn;
        flashlightObject.SetActive(flashlightOn);
    }

    // Update is called once per frame
    void Update()
    {
        // The key and button are set in GameControls (X on the keyboard, B / Circle on a controller)
        if (GameControls.FlashlightTogglePressed)
        {
            flashlightOn = !flashlightOn;
            flashlightObject.SetActive(flashlightOn);
            StartsOn = flashlightOn;
        }

        // (S / R2 used to be "change flashlight type", which did nothing. They now switch the throw, see PlayerThrow.)

        // Point the flashlight the way Nin is walking (left / right)
        float x = GameControls.MoveX;
        if (x < 0f) flashlightObject.transform.localEulerAngles = new Vector3(0, 0, -270);
        else if (x > 0f) flashlightObject.transform.localEulerAngles = new Vector3(0, 0, -90);
        
    }

    // Keeps the light at hand height, also while she crouches
    void LateUpdate()
    {
        if (body == null) return;

        float feetY = body.offset.y - body.size.y / 2f;
        Vector3 position = flashlightObject.transform.localPosition;
        position.x = body.offset.x;
        position.y = feetY + body.size.y * HandHeight;
        flashlightObject.transform.localPosition = position;
    }
}
