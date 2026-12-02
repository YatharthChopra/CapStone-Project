using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Goes on an object in the menu / death / end scenes.
// UI buttons can only call methods on a component, so these just pass the click on to GameFlow.
// It also makes the buttons work without the mouse: one button is always picked (and shown bigger), the arrow keys,
// stick or D-pad move between them, and Enter or A / Cross presses it.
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
        EventSystem events = EventSystem.current;
        if (events == null || buttons.Length == 0) return;

        // The keys and the controller can only press a button that is picked, so pick the top one if none is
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
        PlayerThrow.Unlocked = false;   // a new game: nothing to throw until she takes it in the apartment kitchen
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
