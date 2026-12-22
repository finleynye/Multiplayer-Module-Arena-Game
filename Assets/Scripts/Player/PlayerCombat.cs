using Unity.Netcode;
using UnityEngine;
using System.Collections.Generic;

public class PlayerCombat : NetworkBehaviour
{
    [SerializeField] private ParticleSystem impactEffect;

    [Header("Push Force")]
    [SerializeField] private float pushForce = 5f;
    [SerializeField] private float pushUpForce = 3f;
    public LayerMask pushLayer;
    private float pushCheckRadius = 1.5f;
    private float nextPushTime;

    //the server checks its own cooldown instead of trusting the owner
    private float nextServerPushTime;

    [Header("Knockback")]
    [SerializeField] private float knockbackTime = 0.3f;
    private float knockbackEndTime;
    private float nextHammerHit;
    private float knockbackMultiplier = 1f;
    private float diveForce;

    //save the accepted dive direction and time for checking hits on the server
    private float serverDiveEndTime;
    private Vector3 serverDiveDirection;

    //only hit each player once during a dive
    private readonly HashSet<PlayerCombat> diveHits = new HashSet<PlayerCombat>();
    private readonly HashSet<PlayerCombat> serverDiveHits = new HashSet<PlayerCombat>();

    private PlayerMovement movement;
    private PlayerAnimation playerAnimation;
    private InputManager inputManager;
    private PlayerTaser taser;

    public bool IsKnockedBack => Time.time < knockbackEndTime;

    void Awake()
    {
        movement = GetComponent<PlayerMovement>();
        taser = GetComponent<PlayerTaser>();
        playerAnimation = GetComponentInChildren<PlayerAnimation>();
        inputManager = movement.inputManager;
        diveForce = pushForce;
    }

    //movement calls this after the owner and control lock checks
    public void Push()
    {
        if (taser.HasTaser && inputManager.pushReady)
        {
            taser.Fire();
            inputManager.pushReady = false;
            return;
        }

        if (movement.CanInteract && inputManager.pushReady && Time.time >= nextPushTime)
        {
            RequestPushRpc();
            playerAnimation.PlayAction("Push");
            nextPushTime = Time.time + inputManager.pushCooldownTime;
        }

        inputManager.pushReady = false;
    }

    //tell the server when our dive starts
    public void StartDive()
    {
        diveHits.Clear();
        StartDiveRpc();
    }

    //the server checks the push and tells each hit player to apply knockback
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RequestPushRpc()
    {
        if (!movement.CanInteract || Time.time < nextServerPushTime)
            return;

        nextServerPushTime = Time.time + inputManager.pushCooldownTime;
        Vector3 pushDirection = movement.orientation.forward;
        Vector3 checkPosition = movement.orientation.position + pushDirection;
        Collider[] hits = Physics.OverlapSphere(checkPosition, pushCheckRadius, pushLayer);
        HashSet<PlayerCombat> pushedPlayers = new HashSet<PlayerCombat>();

        foreach (Collider hit in hits)
        {
            PlayerCombat target = hit.GetComponentInParent<PlayerCombat>();

            if (target == null || target == this || !target.movement.CanInteract)
                continue;

            //ragdoll colliders should not count as extra players
            if (!pushedPlayers.Add(target))
                continue;

            Vector3 knockback = pushDirection * pushForce + Vector3.up * pushUpForce;
            target.ApplyKnockbackRpc(knockback * target.knockbackMultiplier, false, movement.rb.position);
            target.PlayImpactRpc(hit.ClosestPoint(checkPosition), -pushDirection);
        }
    }

    private void OnCollisionStay(Collision collision)
    {
        if (!movement.CanInteract || !IsOwner || !movement.DiveIsActive) return;

        PlayerCombat target = collision.collider.GetComponentInParent<PlayerCombat>();

        if (target != null && target != this && target.movement.CanInteract && diveHits.Add(target))
            RequestDiveHitRpc(target.NetworkObject);
    }

    private void OnCollisionEnter(Collision collision) => OnCollisionStay(collision);

    //record the dive on the server before accepting collision reports
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void StartDiveRpc()
    {
        if (!movement.CanInteract) return;

        serverDiveDirection = Vector3.ProjectOnPlane(movement.orientation.forward, Vector3.up).normalized;
        serverDiveEndTime = Time.time + movement.DashDuration;
        serverDiveHits.Clear();
    }

    //the owner reports a collision, the server checks the target and active dive
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RequestDiveHitRpc(NetworkObjectReference targetReference)
    {
        if (!movement.CanInteract || Time.time >= serverDiveEndTime || !targetReference.TryGet(out NetworkObject targetObject)) return;

        PlayerCombat target = targetObject.GetComponent<PlayerCombat>();

        if (target == null || target == this || !target.movement.CanInteract) return;

        //check the distance known by the server before accepting a dive hit
        if (Vector3.Distance(movement.rb.position, target.movement.rb.position) > pushCheckRadius * 2f) return;

        if (serverDiveHits.Add(target))
        {
            Vector3 knockback = serverDiveDirection * diveForce + Vector3.up * pushUpForce;
            target.ApplyKnockbackRpc(knockback * target.knockbackMultiplier, true, movement.rb.position);
        }
    }

    //dont knock the same player back twice as the hammer passes
    public void HitByHammer(Vector3 direction, float force)
    {
        if (!IsServer || !movement.CanInteract || Time.time < nextHammerHit) return;

        nextHammerHit = Time.time + 1f;
        Vector3 contact = movement.rb.position - direction * 0.5f;
        ApplyKnockbackRpc((direction * force + Vector3.up * 6f) * knockbackMultiplier, true, contact);
        PlayImpactRpc(contact, direction);
    }

    //show the confirmed impact in the same place for everyone
    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
    private void PlayImpactRpc(Vector3 position, Vector3 direction)
    {
        impactEffect.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
        impactEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        impactEffect.Play(true);
    }

    //only the owner applies the force confirmed by the server
    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void ApplyKnockbackRpc(Vector3 force, bool diveHit, Vector3 attackerPosition)
    {
        if (!movement.CanInteract) return;

        playerAnimation.PlayHitReaction(diveHit, knockbackMultiplier);
        knockbackEndTime = Time.time + knockbackTime;
        Rigidbody rb = movement.rb;
        Vector3 facing = Vector3.ProjectOnPlane(attackerPosition - rb.position, Vector3.up);

        if (facing.sqrMagnitude > 0f)
            rb.rotation = Quaternion.LookRotation(facing);

        movement.LockRotation();
        rb.angularVelocity = Vector3.zero;
        rb.linearVelocity = new Vector3(rb.linearVelocity.x, Mathf.Max(0f, rb.linearVelocity.y), rb.linearVelocity.z);
        rb.AddForce(force, ForceMode.Impulse);
    }

    //class dependant push, dive and knockback force setter
    public void SetClassValues(ClassOption option)
    {
        pushForce = option.pushForce;
        diveForce = option.diveForce;
        knockbackMultiplier = option.knockbackMultiplier;
    }

    public void ResetCombat()
    {
        taser.ResetTaser();
        serverDiveEndTime = 0f;
        diveHits.Clear();
        serverDiveHits.Clear();
        nextHammerHit = 0f;
        knockbackEndTime = 0f;
    }
}
