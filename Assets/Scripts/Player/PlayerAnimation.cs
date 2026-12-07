using Unity.Netcode;
using UnityEngine;

public class PlayerAnimation : NetworkBehaviour
{
    [SerializeField] private Animator anim;
    [SerializeField] private PlayerMovement playerMovement;
    [SerializeField] private InputManager inputManager;
    private PlayerState playerState;
    private LobbyManager lobbyManager;
    private PlayerClass playerClass;
    private RoundManager roundManager;
    private float groundedTime;

    void Start()
    {
        anim = GetComponent<Animator>();
        playerState = GetComponentInParent<PlayerState>();
        lobbyManager = FindFirstObjectByType<LobbyManager>();
        playerClass = GetComponentInParent<PlayerClass>();
        roundManager = FindFirstObjectByType<RoundManager>();
    }

    void Update()
    {
        //only the owner sets animation values so other clients keep the synced values
        if (!IsSpawned || !IsOwner)
            return;

        Vector3 velocity = playerMovement.rb.linearVelocity;
        Vector2 horizontalVelocity = new Vector2(velocity.x, velocity.z);

        //each class reaches its own run pose without speeding up the clip
        float movementAmount = Mathf.Clamp01(horizontalVelocity.magnitude / Mathf.Max(playerMovement.movementSpeed, 0.01f));
        anim.SetFloat("movementSpeed", movementAmount, 0.08f, Time.deltaTime);
        UpdateGrounded(velocity.y);
        anim.SetBool("isDashing", playerMovement.hasDashed);
        anim.SetFloat("verticalSpeed", velocity.y);
        anim.SetFloat("blortClass", (int)playerClass.CurrentClass);
        anim.SetBool("isWinner", roundManager != null && roundManager.HasRoundWinner && roundManager.WinnerClientId == OwnerClientId);
        //the animator handles idle actions while players stay on their podiums
        anim.SetBool("inLobby", lobbyManager != null && lobbyManager.ControlsLocked);
        //loop the lobby animation once the server confirms we are ready
        anim.SetBool("isReady", playerState.IsReady && playerState.Status == PlayerStatus.Lobby);
    }

    private void UpdateGrounded(float verticalSpeed)
    {
        //the wide movement probe can touch the floor while the body is still airborne
        Vector3 origin = playerMovement.groundCheck.position + Vector3.up * playerMovement.groundCheckRadius;
        float distance = playerMovement.groundCheckRadius + 0.04f;
        bool landed = inputManager.isGrounded && verticalSpeed <= 0.1f &&
            Physics.Raycast(origin, Vector3.down, distance, playerMovement.ground, QueryTriggerInteraction.Ignore);

        groundedTime = landed ? groundedTime + Time.deltaTime : 0f;
        anim.SetBool("isGrounded", groundedTime >= 0.06f);
    }
}
