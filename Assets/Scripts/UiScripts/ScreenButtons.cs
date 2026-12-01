using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Goes on an object in the menu / death / end scenes.
// UI buttons can only call methods on a component, so these just pass the click on to GameFlow.
// It also makes the buttons work with a controller: one button is always picked (and shown bigger), the stick or
// D-pad moves between them, and A / Cross presses it.
public class ScreenButtons : MonoBehaviour
{
    private const float PickedSize = 1.15f;   // how much bigger the picked button is drawn

    private Button[] buttons;

    private void Start()
    {
        buttons = FindObjectsByType<Button>(FindObjectsInactive.Exclude);
    }

    private void Update()
    {
        // Only needed when a controller is plugged in. With just a mouse the screens look as before.
        EventSystem events = EventSystem.current;
        if (Gamepad.current == null || events == null || buttons.Length == 0) return;

        // A controller can only press a button that is picked, so pick the top one if none is
        // (this also puts it back after a mouse click on empty space)
        if (events.currentSelectedGameObject == null) events.SetSelectedGameObject(TopButton().gameObject);

        // Draw the picked one bigger, so the player can see which it is
        foreach (Button button in buttons)
        {
            bool picked = button.gameObject == events.currentSelectedGameObject;
            button.transform.localScale = Vector3.one * (picked ? PickedSize : 1f);
        }
    }

    // The highest button on the screen (Play, or Retry)
    private Button TopButton()
    {
        Button top = buttons[0];
        foreach (Button button in buttons)
        {
            if (button.transform.position.y > top.transform.position.y) top = button;
        }
        return top;
    }

    public void Play()
    {
        AudioManager.Play(SoundId.ButtonClick);
        GameFlow.StartGame();
    }

    // Retry goes back to the last checkpoint (or the start if no checkpoint was reached)
    public void Retry()
    {
        AudioManager.Play(SoundId.ButtonClick);
        GameFlow.RetryFromCheckpoint();
    }

    public void MainMenu()
    {
        AudioManager.Play(SoundId.ButtonClick);
        GameFlow.GoToMainMenu();
    }

    public void Quit()
    {
        GameFlow.QuitGame();
    }
}
