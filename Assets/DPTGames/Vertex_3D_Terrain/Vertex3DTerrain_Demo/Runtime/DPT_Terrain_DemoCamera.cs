using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DPT.Vertex3DTerrain.Demo
{
    [AddComponentMenu("DPT/Terrain Demo Camera")]
    public class DPT_Terrain_DemoCamera : MonoBehaviour
    {
        [Header("Movement Settings")]
        public float movementSpeed = 10f;
        public float fastMovementMultiplier = 2.5f;

        [Header("Look Settings")]
        public float lookSensitivity = 3f;

        [Header("UI Settings")]
        [Tooltip("Show the on-screen control hint bar.")]
        public bool showControlsOverlay = true;

        private bool isControlled = true;
        private float rotationX = 0f;
        private float rotationY = 0f;
        private GUIStyle helpBoxStyle;

        private void Start()
        {
            Vector3 euler = transform.localRotation.eulerAngles;
            rotationX = euler.y;
            rotationY = euler.x;
        }

        private void Update()
        {
            if (!isControlled)
            {
                return;
            }

            HandleRotation();
            HandleMovement();
        }

        private void HandleRotation()
        {
            bool isLooking = false;
            float mouseX = 0f;
            float mouseY = 0f;

#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                isLooking = Mouse.current.rightButton.isPressed;
                Vector2 delta = Mouse.current.delta.ReadValue();
                mouseX = delta.x * lookSensitivity * 0.05f;
                mouseY = delta.y * lookSensitivity * 0.05f;
            }
#else
            isLooking = Input.GetMouseButton(1);
            mouseX = Input.GetAxis("Mouse X") * lookSensitivity;
            mouseY = Input.GetAxis("Mouse Y") * lookSensitivity;
#endif

            if (isLooking)
            {
                rotationX += mouseX;
                rotationY -= mouseY;
                rotationY = Mathf.Clamp(rotationY, -85f, 85f);

                transform.localRotation = Quaternion.Euler(rotationY, rotationX, 0f);
            }
        }

        private void HandleMovement()
        {
            float moveForward = 0f;
            float moveStrafe = 0f;
            float moveVertical = 0f;
            bool isBoosted = false;

#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                if (Keyboard.current.wKey.isPressed)
                {
                    moveForward += 1f;
                }

                if (Keyboard.current.sKey.isPressed)
                {
                    moveForward -= 1f;
                }

                if (Keyboard.current.dKey.isPressed)
                {
                    moveStrafe += 1f;
                }

                if (Keyboard.current.aKey.isPressed)
                {
                    moveStrafe -= 1f;
                }

                if (Keyboard.current.spaceKey.isPressed)
                {
                    moveVertical += 1f;
                }

                if (Keyboard.current.leftCtrlKey.isPressed || Keyboard.current.cKey.isPressed)
                {
                    moveVertical -= 1f;
                }

                if (Keyboard.current.leftShiftKey.isPressed)
                {
                    isBoosted = true;
                }
            }
#else
            if (Input.GetKey(KeyCode.W)) moveForward += 1f;
            if (Input.GetKey(KeyCode.S)) moveForward -= 1f;
            if (Input.GetKey(KeyCode.D)) moveStrafe += 1f;
            if (Input.GetKey(KeyCode.A)) moveStrafe -= 1f;

            if (Input.GetKey(KeyCode.Space)) moveVertical += 1f;
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C)) moveVertical -= 1f;

            if (Input.GetKey(KeyCode.LeftShift)) isBoosted = true;
#endif

            Vector3 moveDirection = (transform.forward * moveForward) + (transform.right * moveStrafe) + (Vector3.up * moveVertical);
            float currentSpeed = movementSpeed * (isBoosted ? fastMovementMultiplier : 1f);

            if (moveDirection.sqrMagnitude > 0.001f)
            {
                transform.position += moveDirection.normalized * (currentSpeed * Time.deltaTime);
            }
        }

        private void OnGUI()
        {
            if (!showControlsOverlay)
            {
                return;
            }
            float scale = Mathf.Max(1f, Screen.height / 1080f);

            helpBoxStyle ??= new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                normal = { textColor = Color.white }
            };

            helpBoxStyle.fontSize = Mathf.RoundToInt(14f * scale);
            helpBoxStyle.padding = new RectOffset(
                Mathf.RoundToInt(10f * scale),
                Mathf.RoundToInt(10f * scale),
                Mathf.RoundToInt(6f * scale),
                Mathf.RoundToInt(6f * scale)
            );

            float boxWidth = Mathf.Min(700f * scale, Screen.width - (40f * scale));
            float boxHeight = 36f * scale;
            float boxX = (Screen.width - boxWidth) * 0.5f;
            float boxY = Screen.height - boxHeight - (15f * scale);

            Rect boxRect = new(boxX, boxY, boxWidth, boxHeight);
            string label = "WASD Move · Space / Ctrl Elevate · Hold RMB Look · Shift Boost";

            GUI.Box(boxRect, label, helpBoxStyle);
        }

        public void SetEnabled(bool state)
        {
            isControlled = state;
        }
    }
}