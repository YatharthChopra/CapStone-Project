using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;

// Every key and button the game uses, in one place. Jasmine's control list is set up here, and the other
// scripts just ask "was interact pressed?" so changing a key only ever means changing it in this file.
//
//   KEYBOARD                                    CONTROLLER
//   Left / Right arrow   move                   D-pad left / right (or left stick)  move
//   Up arrow             hide in an alcove      D-pad up (or stick up)              hide in an alcove
//   Down arrow           crouch (Up stands      D-pad down (or stick down)          crouch (Up stands up again);
//                        up again); also comes                                      also comes out of an alcove
//                        out of an alcove
//   Space                swing the weapon       A / Cross                           swing the weapon
//   Z                    throw (hold + release) X / Square                          throw
//   X                    flashlight on / off    B / Circle                          flashlight on / off
//   C                    interact               Y / Triangle                        interact
//   S                    short / far throw      R2                                  short / far throw
//   P                    pause                  Options / Start                     pause
//                                               L2 (hold, while throwing)           change the arc of the throw
//                        Esc                    L1                                  cancel a throw that is charging
//   Extras that are not on the list: Q = drop the held item (controller: L2), Left Ctrl = crouch
//   (controller: left stick click), and the left stick moves too.
//
// Alice's gravity is in now, so nobody walks up and down with the arrow keys any more. That means Up (hide) and
// Down (crouch) work the same in every level, winding ones included.
public static class GameControls
{
    // GameManager sets this while the game is paused, so nothing reacts to the keys until it is resumed
    public static bool Paused;

    // The keys do nothing while paused, or while Nin is in an animation the player has to wait for
    private static bool Blocked { get { return Paused || NinActions.Busy; } }

    private const float StickDeadZone = 0.5f;

    private static Keyboard Kb { get { return Keyboard.current; } }
    private static Gamepad Pad { get { return Gamepad.current; } }

    // ---------------------------------------------------------------- the stick as up / down buttons

    // Pushing the left stick up or down counts like pressing D-pad up or down (once per push).
    // GameManager calls Tick every frame, so a push held from before can never count as a new one.
    private static int stickFrame = -1;
    private static bool stickUpHeld;
    private static bool stickDownHeld;
    private static bool stickUpPushed;     // true for the one frame the stick goes up
    private static bool stickDownPushed;

    public static void Tick()
    {
        UpdateStick();
    }

    private static void UpdateStick()
    {
        if (stickFrame == Time.frameCount) return;
        stickFrame = Time.frameCount;

        float y = Pad != null ? Pad.leftStick.y.ReadValue() : 0f;
        bool up = y > StickDeadZone;
        bool down = y < -StickDeadZone;

        stickUpPushed = up && !stickUpHeld;
        stickDownPushed = down && !stickDownHeld;
        stickUpHeld = up;
        stickDownHeld = down;
    }

    // The Down press is used up by something this frame (leaving an alcove), so it must not also crouch
    private static int downUsedFrame = -1;
    public static void UseDownPress()
    {
        downUsedFrame = Time.frameCount;
    }

    // ---------------------------------------------------------------- which controller

    private static int checkedPadId = -1;
    private static bool padIsPlayStation;

    // True when the controller is a PlayStation one, so the tags and text can show Cross / Circle / Square / Triangle
    public static bool PlayStationPad
    {
        get
        {
            Gamepad pad = Gamepad.current;
            if (pad == null) return false;

            if (pad.deviceId != checkedPadId)
            {
                checkedPadId = pad.deviceId;
                string name = (pad.description.product + " " + pad.description.manufacturer + " " + pad.displayName).ToLowerInvariant();
                padIsPlayStation = pad is DualShockGamepad || name.Contains("dualshock") || name.Contains("dualsense")
                    || name.Contains("playstation") || name.Contains("wireless controller");
            }
            return padIsPlayStation;
        }
    }

    // ---------------------------------------------------------------- moving

    // -1 = left, +1 = right
    public static float MoveX
    {
        get
        {
            if (Blocked) return 0f;
            float x = 0f;
            if (Kb != null)
            {
                if (Kb.leftArrowKey.isPressed) x -= 1f;
                if (Kb.rightArrowKey.isPressed) x += 1f;
            }
            if (Pad != null)
            {
                if (Pad.dpad.left.isPressed) x -= 1f;
                if (Pad.dpad.right.isPressed) x += 1f;
                if (x == 0f && Mathf.Abs(Pad.leftStick.x.ReadValue()) > StickDeadZone) x = Mathf.Sign(Pad.leftStick.x.ReadValue());
            }
            return Mathf.Clamp(x, -1f, 1f);
        }
    }

    // -1 = down, +1 = up. Only used in the winding levels (everywhere else there is no walking up and down)
    public static float MoveY
    {
        get
        {
            if (Blocked) return 0f;
            float y = 0f;
            if (Kb != null)
            {
                if (Kb.downArrowKey.isPressed) y -= 1f;
                if (Kb.upArrowKey.isPressed) y += 1f;
            }
            if (Pad != null)
            {
                if (Pad.dpad.down.isPressed) y -= 1f;
                if (Pad.dpad.up.isPressed) y += 1f;
                if (y == 0f && Mathf.Abs(Pad.leftStick.y.ReadValue()) > StickDeadZone) y = Mathf.Sign(Pad.leftStick.y.ReadValue());
            }
            return Mathf.Clamp(y, -1f, 1f);
        }
    }

    // Down on its own (Down arrow, D-pad down or the stick pushed down)
    private static bool DownPressedNow
    {
        get
        {
            UpdateStick();
            return (Kb != null && Kb.downArrowKey.wasPressedThisFrame)
                || (Pad != null && Pad.dpad.down.wasPressedThisFrame)
                || stickDownPushed;
        }
    }

    // Crouch (Down arrow, D-pad down or the stick pushed down). Standing up again is Up, see StandUpPressed.
    public static bool CrouchPressed
    {
        get
        {
            if (Blocked) return false;
            if (downUsedFrame == Time.frameCount) return false;   // that Down press already did something else
            return DownPressedNow;
        }
    }

    // Extra way to crouch: Left Ctrl or clicking the left stick switches between crouching and standing
    public static bool CrouchTogglePressed
    {
        get
        {
            if (Blocked) return false;
            return (Kb != null && Kb.leftCtrlKey.wasPressedThisFrame)
                || (Pad != null && Pad.leftStickButton.wasPressedThisFrame);
        }
    }

    // Up on its own (Up arrow, D-pad up or the stick pushed up)
    private static bool UpPressedNow
    {
        get
        {
            UpdateStick();
            return (Kb != null && Kb.upArrowKey.wasPressedThisFrame)
                || (Pad != null && Pad.dpad.up.wasPressedThisFrame)
                || stickUpPushed;
        }
    }

    // Stand up from a crouch (Up), the same way Down comes out of an alcove
    public static bool StandUpPressed
    {
        get
        {
            if (Blocked) return false;
            if (upUsedFrame == Time.frameCount) return false;
            return UpPressedNow;
        }
    }

    // The Up press is used up by standing up this frame, so it must not also hide her in an alcove
    private static int upUsedFrame = -1;
    public static void UseUpPress()
    {
        upUsedFrame = Time.frameCount;
    }

    // ---------------------------------------------------------------- hiding and interacting

    // Go into an alcove (Up arrow, D-pad up or the stick pushed up). Coming out is LeaveAlcovePressed.
    public static bool HidePressed
    {
        get
        {
            if (Blocked) return false;
            if (upUsedFrame == Time.frameCount) return false;   // that Up press just stood her up from a crouch
            return UpPressedNow;
        }
    }

    // Come out of an alcove (Down, so she doesn't crouch in there)
    public static bool LeaveAlcovePressed
    {
        get
        {
            if (Blocked) return false;
            return DownPressedNow;
        }
    }

    // Open a door, pick an item up, or use the held item on something
    public static bool InteractPressed
    {
        get
        {
            if (Blocked) return false;
            return (Kb != null && Kb.cKey.wasPressedThisFrame)
                || (Pad != null && Pad.buttonNorth.wasPressedThisFrame);
        }
    }

    // ---------------------------------------------------------------- items and throwing

    // Swing the held weapon
    public static bool SwingPressed
    {
        get
        {
            if (Blocked) return false;
            return (Kb != null && Kb.spaceKey.wasPressedThisFrame)
                || (Pad != null && Pad.buttonSouth.wasPressedThisFrame);
        }
    }

    // Put the held item back down
    public static bool DropPressed
    {
        get
        {
            if (Blocked) return false;
            if (PlayerThrow.Charging) return false;   // L2 changes the throw's arc while a throw is held, it doesn't drop
            return (Kb != null && Kb.qKey.wasPressedThisFrame)
                || (Pad != null && Pad.leftTrigger.wasPressedThisFrame);
        }
    }

    // Throw: press to start charging, let go to throw
    public static bool ThrowPressed
    {
        get
        {
            if (Blocked) return false;
            return (Kb != null && Kb.zKey.wasPressedThisFrame)
                || (Pad != null && Pad.buttonWest.wasPressedThisFrame);
        }
    }

    public static bool ThrowReleased
    {
        get
        {
            return (Kb != null && Kb.zKey.wasReleasedThisFrame)
                || (Pad != null && Pad.buttonWest.wasReleasedThisFrame);
        }
    }

    // Cancel a throw that is being charged
    public static bool ThrowCancelPressed
    {
        get
        {
            return (Kb != null && Kb.escapeKey.wasPressedThisFrame)
                || (Pad != null && Pad.leftShoulder.wasPressedThisFrame);   // L1 / LB
        }
    }

    // Controller only: holding L2 raises the arc of the throw (+1), for the short and the far throw. When it reaches
    // the top it starts again from the bottom, so holding it lets her pick any height. (L1 is the cancel button.)
    public static float ThrowAimAdjust
    {
        get
        {
            if (Pad == null) return 0f;
            return Pad.leftTrigger.ReadValue() > 0.3f ? 1f : 0f;
        }
    }

    // ---------------------------------------------------------------- flashlight and pause

    public static bool FlashlightTogglePressed
    {
        get
        {
            if (Blocked) return false;
            return (Kb != null && Kb.xKey.wasPressedThisFrame)
                || (Pad != null && Pad.buttonEast.wasPressedThisFrame);
        }
    }

    // Switch the throw between the short one and the far one (S, or R2 on a controller)
    public static bool ThrowModePressed
    {
        get
        {
            if (Blocked) return false;
            return (Kb != null && Kb.sKey.wasPressedThisFrame)
                || (Pad != null && Pad.rightTrigger.wasPressedThisFrame);
        }
    }

    public static bool PausePressed
    {
        get
        {
            return (Kb != null && Kb.pKey.wasPressedThisFrame)
                || (Pad != null && Pad.startButton.wasPressedThisFrame);
        }
    }
}
