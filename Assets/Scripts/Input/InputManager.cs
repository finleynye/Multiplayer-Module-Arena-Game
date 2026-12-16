using System;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

public class InputManager : MonoBehaviour
{
    [Header("Action Asset")]
    //input action asset
    public InputActionAsset actions;

    [Header("Move Input")]
    private InputAction moveAction;
    public Vector2 moveInput;

    [Header("Jump Input")]
    private InputAction jumpAction;
    public bool isGrounded;
    public float jumpBufferEnd;

    [Header("Dash Input")]
    private InputAction dashAction;
    public float dashCooldownTime = 1.2f;
    public bool dashReady;

    [Header("Push Input")]
    private InputAction pushAction;
    public float pushCooldownTime = 2f;
    public bool pushReady;

    void Awake()
    {
        moveAction = actions.FindAction("Move", true);
        jumpAction = actions.FindAction("Jump", true);
        dashAction = actions.FindAction("Dash", true);
        pushAction = actions.FindAction("Interact", true);
    }

    void OnEnable()
    {
        actions.Enable();

        moveAction.performed += OnMove;
        moveAction.canceled += OnMove;

        jumpAction.performed += OnJump;

        dashAction.performed += OnDash;

        pushAction.performed += OnPush;
    }

    void OnDisable()
    {
        actions.Disable();
        jumpBufferEnd = 0f;

        moveAction.performed -= OnMove;
        moveAction.canceled -= OnMove;

        jumpAction.performed -= OnJump;
        dashAction.performed -= OnDash;
        pushAction.performed -= OnPush;
    }

    void OnMove(InputAction.CallbackContext ctx)
    {
        moveInput = moveAction.ReadValue<Vector2>();
        //Debug.Log(moveInput);
    }

    //remember a jump pressed just before landing
    void OnJump(InputAction.CallbackContext ctx)
    {
        jumpBufferEnd = Time.time + 0.1f;
    }

    void OnDash(InputAction.CallbackContext ctx)
    {
        //optional lock for dash to be in air or not
        //if(isGrounded)

        dashReady = true;

        Debug.Log(dashReady);
    }

    void OnPush(InputAction.CallbackContext ctx)
    {
        pushReady = true;
    }
}
