using Unity.Netcode;
using UnityEngine;

public class PlayerMovement : NetworkBehaviour
{
    [Header("Input")]
    public InputManager inputManager;

    [Header("Move Values")]
    public float movementSpeed = 5f;
    public Transform orientation;
    public float turnSpeed = 540f; //degrees per second model turns

    [Header("Dash Inpulse Speed")]
    public float dashImpulseSpeed = 10f;
    [SerializeField] private float dashUpImpulse = 1.5f;
    public bool hasDashed;
    [SerializeField] private float dashDuration = 0.15f;
    private float dashEndTime;
    private float nextDashTime;

    [Header("Jump Force")]
    public float jumpForce = 5f;

    [Header("Ground Detection")]
    public LayerMask ground;
    public Transform groundCheck;
    public float groundCheckRadius = 0.2f;
    public float groundCheckDelay = 0.2f;
    private float nextGroundCheckTime;
    private bool rotationLocked;
    private Quaternion lockedRotation;

    [Header("Components")]
    public Rigidbody rb;
    private PlayerAnimation playerAnimation;
    private PlayerCombat combat;
    private PlayerTaser taser;
    private RoundManager roundManager;
    private LobbyManager lobbyManager;
    private bool isDead;
    private PlayerState playerState;

    //allow lobby interactions or active players before a winner is chosen
    public bool CanInteract
    {
        get
        {
            if (!IsSpawned || taser.IsTased || playerState.Status == PlayerStatus.Eliminated) return false;
            if (roundManager == null || roundManager.ControlsLocked) return false;

            return playerState.Status == PlayerStatus.Lobby || (roundManager.RoundIsActive && roundManager.RoundWinner == null);
        }
    }


    public bool DiveIsActive => hasDashed && Time.time < dashEndTime;
    public float DashDuration => dashDuration;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        playerState = GetComponent<PlayerState>();
        playerAnimation = GetComponentInChildren<PlayerAnimation>();
        combat = GetComponent<PlayerCombat>();
        taser = GetComponent<PlayerTaser>();
        roundManager = FindFirstObjectByType<RoundManager>();
        lobbyManager = FindFirstObjectByType<LobbyManager>();
    }

    void FixedUpdate()
    {
        //only move the player owned by this client after it has spawned
        if (!IsSpawned || !IsOwner || isDead)
            return;

        if ((lobbyManager != null && lobbyManager.ControlsLocked) || (roundManager != null && roundManager.ControlsLocked))
        {
            //use a standing pose while held at the spawn point
            inputManager.isGrounded = true;
            ClearInputs();

            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;

            return;
        }

        if (taser.IsTased)
        {
            Grounded();
            ClearInputs();
            rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
            rb.angularVelocity = Vector3.zero;
            return;
        }

        //consume ground check rotation of player and dash impulse on input
        Grounded();
        RotatePlayer();
        Dash();
        combat.Push();

        //dont overwrite horizontal velocity while dashing or being pushed
        if (!hasDashed && !combat.IsKnockedBack)
            rb.linearVelocity = new Vector3(inputManager.moveInput.x * movementSpeed, rb.linearVelocity.y, inputManager.moveInput.y * movementSpeed);

        //use the buffered jump once were grounded and no longer moving upwards
        if (!hasDashed && Time.time < inputManager.jumpBufferEnd && inputManager.isGrounded && rb.linearVelocity.y <= 0f)
        {
            inputManager.jumpBufferEnd = 0f;
            rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
            playerAnimation.PlayJumpRpc(groundCheck.position);
            nextGroundCheckTime = Time.time + groundCheckDelay;
            inputManager.isGrounded = false;
        }

        //when not grounded apply extra downward force on the character
        if (!inputManager.isGrounded)
            rb.AddForce(Vector3.down * 20f, ForceMode.Acceleration);
    }

    //check within a radius around groundCheck transform and ground layer whether we can jump
    private void Grounded()
    {
        inputManager.isGrounded = Time.time >= nextGroundCheckTime && Physics.CheckSphere(groundCheck.position, groundCheckRadius, ground);

        //keep dive movement locked until we land, even after the hit window ends
        if (hasDashed && Time.time >= dashEndTime && inputManager.isGrounded && Mathf.Abs(rb.linearVelocity.y) < 0.1f)
            hasDashed = false;

        if (inputManager.isGrounded && Mathf.Abs(rb.linearVelocity.y) < 0.1f && !DiveIsActive && !combat.IsKnockedBack)
            rotationLocked = false;
    }

    public void RotatePlayer()
    {
        if (rotationLocked)
        {
            rb.MoveRotation(lockedRotation);
            return;
        }

        //current move direction is the x and y input of WASD or GamePad Left Stick
        Vector3 moveDirection = new Vector3(inputManager.moveInput.x, 0f, inputManager.moveInput.y);

        if (moveDirection.sqrMagnitude > 0f)
        {
            //rotate the player root so netcode syncs the direction
            Quaternion nextRotation = Quaternion.RotateTowards(rb.rotation, Quaternion.LookRotation(moveDirection), turnSpeed * Time.fixedDeltaTime);

            rb.MoveRotation(nextRotation);
        }
    }

    //move our player straight away then tell the server were diving
    private void Dash()
    {
        //don't start a dash while were being pushed
        if (CanInteract && !hasDashed && inputManager.dashReady && Time.time >= nextDashTime && !combat.IsKnockedBack)
        {
            //calculate the dash trajectory and normalize its
            Vector3 dashDirection = Vector3.ProjectOnPlane(orientation.forward, Vector3.up).normalized;

            //add force in the direction that the orientation is facing with a slight upward arc
            rb.AddForce(dashDirection * dashImpulseSpeed + Vector3.up * dashUpImpulse, ForceMode.Impulse);

            nextDashTime = Time.time + inputManager.dashCooldownTime;
            hasDashed = true;
            LockRotation();
            dashEndTime = Time.time + dashDuration;
            combat.StartDive();

            //send the dash trigger through netcode so everyone sees it
            playerAnimation.PlayAction("Dash");
        }

        inputManager.dashReady = false;
    }

    public void LockRotation()
    {
        lockedRotation = rb.rotation;
        rotationLocked = true;
    }

    //the server assigns the lobby position and the owner moves their player
    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    public void PlaceInLobbyRpc(Vector3 position, Quaternion rotation)
    {
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.position = position;
        rb.rotation = rotation;
    }

    public void SetRoundManager(RoundManager manager)
    {
        roundManager = manager;
    }

    //apply the values from the class confirmed by the server
    public void SetClassValues(ClassOption option)
    {
        movementSpeed = option.movementSpeed;
        dashImpulseSpeed = option.dashSpeed;
        jumpForce = option.jumpForce;
        dashDuration = option.dashDuration;
        combat.SetClassValues(option);
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        playerState.StateChanged += HandlePlayerStateChanged;
        HandlePlayerStateChanged(playerState.Status);

        if (!IsOwner || playerState.Status == PlayerStatus.Eliminated) return;

        SpawnManager spawnManager = FindFirstObjectByType<SpawnManager>();

        if (spawnManager != null)
            spawnManager.SpawnPlayer(this);
    }

    public override void OnNetworkDespawn()
    {
        playerState.StateChanged -= HandlePlayerStateChanged;
        base.OnNetworkDespawn();
    }

    //the player state checks whether the server can accept this death
    public void Die()
    {
        playerState.Eliminate();
    }

    //apply the shared status without deciding deaths locally
    private void HandlePlayerStateChanged(PlayerStatus status)
    {
        if (status != PlayerStatus.Eliminated)
        {
            if (isDead)
                ResetForNextRound();

            return;
        }

        if (isDead) return;

        isDead = true;
        hasDashed = false;
        combat.ResetCombat();
        GetComponentInChildren<ActivateRagdoll>().EnableRagdoll();
    }

    public void ResetForNextRound()
    {
        if (IsOwner)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        GetComponentInChildren<ActivateRagdoll>().DisableRagdoll();

        isDead = false;
        hasDashed = false;
        rotationLocked = false;
        combat.ResetCombat();

        ClearInputs();
    }

    private void ClearInputs()
    {
        inputManager.jumpBufferEnd = 0f;
        inputManager.dashReady = false;
        inputManager.pushReady = false;
    }
}
