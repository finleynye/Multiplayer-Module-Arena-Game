using Unity.Netcode;
using UnityEngine;

public class PlayerAnimation : NetworkBehaviour
{
    [SerializeField] private Animator anim;
    [SerializeField] private PlayerMovement playerMovement;
    [SerializeField] private InputManager inputManager;
    private PlayerState playerState;
    private LobbyManager lobbyManager;

    void Start()
    {
        anim = GetComponent<Animator>();
        playerState = GetComponentInParent<PlayerState>();
        lobbyManager = FindFirstObjectByType<LobbyManager>();
    }

    void Update()
    {
        //only the owner sets animation values so other clients keep the synced values
        if (!IsSpawned || !IsOwner)
            return;

        Vector3 velocity = playerMovement.rb.linearVelocity;
        velocity.y = 0f;

        anim.SetFloat("movementSpeed", velocity.magnitude, 0.025f, Time.deltaTime);
        anim.SetBool("isGrounded", inputManager.isGrounded);
        anim.SetBool("isDashing", playerMovement.hasDashed);
        //the animator handles idle actions while players stay on their podiums
        anim.SetBool("inLobby", lobbyManager != null && lobbyManager.ControlsLocked);
        //loop the lobby animation once the server confirms we are ready
        anim.SetBool("isReady", playerState.IsReady && playerState.Status == PlayerStatus.Lobby);
    }
}
