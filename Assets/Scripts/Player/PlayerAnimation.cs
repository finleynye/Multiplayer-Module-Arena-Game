using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

public class PlayerAnimation : NetworkBehaviour
{
    [SerializeField] private Animator anim;
    [SerializeField] private PlayerMovement playerMovement;
    [SerializeField] private InputManager inputManager;
    [SerializeField] private ParticleSystem landingEffect;
    [SerializeField] private ParticleSystem jumpEffect;
    [SerializeField] private ParticleSystem runningEffect;
    private PlayerState playerState;
    private LobbyManager lobbyManager;
    private PlayerClass playerClass;
    private RoundManager roundManager;
    private float groundedTime;
    private bool wasFalling;
    private NetworkAnimator networkAnimator;

    void Awake()
    {
        anim = GetComponent<Animator>();
        networkAnimator = GetComponent<NetworkAnimator>();
        playerState = GetComponentInParent<PlayerState>();
        lobbyManager = FindFirstObjectByType<LobbyManager>();
        playerClass = GetComponentInParent<PlayerClass>();
        roundManager = FindFirstObjectByType<RoundManager>();
    }

    public void PlayAction(string action)
    {
        networkAnimator.SetTrigger(action);
    }

    public void PlayHitReaction(bool diveHit, float knockbackMultiplier)
    {
        string reaction = "ShoveStanding";

        if (!inputManager.isGrounded)
            reaction = "AirborneHit";
        else if (diveHit)
            reaction = "DiveHit";
        else if (knockbackMultiplier > 1f)
            reaction = "ShoveFalling";

        PlayAction(reaction);
    }

    void Update()
    {
        if (!IsSpawned) return;

        //use the shared animation values for running clouds on every client
        bool running = anim.GetBool("isGrounded") && anim.GetFloat("movementSpeed") > 0.2f &&
            !anim.GetBool("isDashing") && !anim.GetBool("inLobby") && playerState.Status != PlayerStatus.Eliminated;

        if (running && !runningEffect.isEmitting)
            runningEffect.Play();
        else if (!running && runningEffect.isEmitting)
            runningEffect.Stop(true, ParticleSystemStopBehavior.StopEmitting);

        //only the owner sets animation values so other clients keep the synced values
        if (!IsOwner)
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
        if (playerState.Status == PlayerStatus.Eliminated || (lobbyManager != null && lobbyManager.ControlsLocked) || (roundManager != null && roundManager.ControlsLocked))
            wasFalling = false;
        else if (verticalSpeed < -1f)
            wasFalling = true;

        //the wide movement probe can touch the floor while the body is still airborne
        Vector3 origin = playerMovement.groundCheck.position + Vector3.up * playerMovement.groundCheckRadius;
        float distance = playerMovement.groundCheckRadius + 0.04f;
        RaycastHit hit = default;
        bool landed = inputManager.isGrounded && verticalSpeed <= 0.1f &&
            Physics.Raycast(origin, Vector3.down, out hit, distance, playerMovement.ground, QueryTriggerInteraction.Ignore);

        groundedTime = landed ? groundedTime + Time.deltaTime : 0f;
        anim.SetBool("isGrounded", groundedTime >= 0.06f);

        if (groundedTime >= 0.06f && wasFalling)
        {
            PlayLandingRpc(hit.point, hit.normal);
            wasFalling = false;
        }
    }

    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Owner)]
    public void PlayJumpRpc(Vector3 position)
    {
        jumpEffect.transform.position = position;
        jumpEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        jumpEffect.Play(true);
    }

    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Owner)]
    private void PlayLandingRpc(Vector3 position, Vector3 normal)
    {
        landingEffect.transform.SetPositionAndRotation(position, Quaternion.FromToRotation(Vector3.up, normal));
        landingEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        landingEffect.Play(true);
    }
}
