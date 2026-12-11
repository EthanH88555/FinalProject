using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Simple first-person controller: WASD / left stick to move, mouse / right stick to look,
/// Shift to sprint, Space to jump. Esc releases the cursor, left click locks it again.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] Transform cameraPivot;

    [Header("Movement")]
    [SerializeField] float walkSpeed = 4f;
    [SerializeField] float sprintSpeed = 7f;
    [SerializeField] float jumpHeight = 1.2f;
    [SerializeField] float gravity = -20f;

    [Header("Look")]
    [SerializeField] float mouseSensitivity = 0.1f;   // degrees per pixel
    [SerializeField] float gamepadLookSpeed = 150f;   // degrees per second
    [SerializeField] float maxPitch = 85f;

    CharacterController controller;
    float pitch;
    float verticalVelocity;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (cameraPivot == null)
        {
            var cam = GetComponentInChildren<Camera>();
            if (cam != null) cameraPivot = cam.transform;
        }
    }

    void OnEnable() => LockCursor(true);
    void OnDisable() => LockCursor(false);

    void Update()
    {
        if (PauseMenu.IsPaused) return; // pause menu owns the cursor and input
        HandleCursor();
        HandleLook();
        HandleMove();
    }

    void HandleCursor()
    {
        var keyboard = Keyboard.current;
        var mouse = Mouse.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) LockCursor(false);
        else if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked) LockCursor(true);
    }

    void HandleLook()
    {
        Vector2 look = Vector2.zero;
        if (Mouse.current != null && Cursor.lockState == CursorLockMode.Locked)
            look += Mouse.current.delta.ReadValue() * mouseSensitivity * GameSettings.MouseSensitivity;
        if (Gamepad.current != null)
            look += Gamepad.current.rightStick.ReadValue() * gamepadLookSpeed * Time.deltaTime;

        transform.Rotate(0f, look.x, 0f);
        pitch = Mathf.Clamp(pitch - look.y, -maxPitch, maxPitch);
        if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    void HandleMove()
    {
        var keyboard = Keyboard.current;
        var gamepad = Gamepad.current;

        Vector2 input = Vector2.zero;
        bool sprint = false, jump = false;
        if (keyboard != null)
        {
            if (keyboard.wKey.isPressed) input.y += 1f;
            if (keyboard.sKey.isPressed) input.y -= 1f;
            if (keyboard.dKey.isPressed) input.x += 1f;
            if (keyboard.aKey.isPressed) input.x -= 1f;
            sprint |= keyboard.leftShiftKey.isPressed;
            jump |= keyboard.spaceKey.wasPressedThisFrame;
        }
        if (gamepad != null)
        {
            input += gamepad.leftStick.ReadValue();
            sprint |= gamepad.leftStickButton.isPressed;
            jump |= gamepad.buttonSouth.wasPressedThisFrame;
        }
        input = Vector2.ClampMagnitude(input, 1f);

        float speed = sprint ? sprintSpeed : walkSpeed;
        Vector3 move = (transform.right * input.x + transform.forward * input.y) * speed;

        if (controller.isGrounded)
        {
            verticalVelocity = -2f; // keep the controller snapped to the ground
            if (jump) verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }
        verticalVelocity += gravity * Time.deltaTime;
        move.y = verticalVelocity;

        controller.Move(move * Time.deltaTime);
    }

    static void LockCursor(bool locked) => CursorLock.Set(locked);
}
