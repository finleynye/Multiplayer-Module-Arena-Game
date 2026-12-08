using System.Collections;
using Unity.Netcode;
using UnityEngine;

public class PlayerTaser : NetworkBehaviour
{
    [SerializeField] private GameObject taserModel;
    [SerializeField] private Transform muzzle;
    [SerializeField] private ParticleSystem fireEffect;
    [SerializeField] private ParticleSystem shockEffect;
    [SerializeField] private LineRenderer beam;
    [SerializeField] private float range = 7f;
    [SerializeField] private float coneAngle = 65f;
    [SerializeField] private float stunTime = 1.5f;
    //only the server changes who has a taser and when the stun ends
    private NetworkVariable<bool> carrying = new(false);
    //use server time so everyone finishes the stun together
    private NetworkVariable<double> stunnedUntil = new(0d);
    private PlayerMovement movement;
    private PlayerAnimation playerAnimation;
    //local effect end times, separate from the shared stun time
    private float beamUntil;
    private float shockUntil;
    private float modelUntil;

    public bool HasTaser => carrying.Value;
    public bool IsTased => IsSpawned && NetworkManager.ServerTime.Time < stunnedUntil.Value;

    void Awake()
    {
        movement = GetComponent<PlayerMovement>();
        playerAnimation = GetComponentInChildren<PlayerAnimation>();
    }

    public override void OnNetworkSpawn()
    {
        //apply the current held item too when joining late
        carrying.OnValueChanged += ShowTaser;
        ShowTaser(false, carrying.Value);
    }

    public override void OnNetworkDespawn() => carrying.OnValueChanged -= ShowTaser;
    private void ShowTaser(bool previous, bool current) => taserModel.SetActive(current);

    void LateUpdate()
    {
        //follow the animated muzzle after the animator has moved the hand
        beam.enabled = Time.time < beamUntil;
        if (beam.enabled)
        {
            beam.SetPosition(0, muzzle.position);
            fireEffect.transform.SetPositionAndRotation(muzzle.position, muzzle.rotation);
        }
        
        taserModel.SetActive(HasTaser || Time.time < modelUntil);
        if (Time.time >= shockUntil && shockEffect.isEmitting) shockEffect.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    //leave the pickup available if this player cannot take it
    public bool CollectTaser()
    {
        if (!IsServer || carrying.Value || !movement.CanInteract) return false;
        carrying.Value = true;
        return true;
    }

    public void Fire()
    {
        if (IsOwner && HasTaser && movement.CanInteract) FireRpc();
    }

    //the owner requests a shot, the server chooses the target and applies the stun
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void FireRpc()
    {
        if (!carrying.Value || !movement.CanInteract)
            return;

        //one shot uses the taser even when it misses
        carrying.Value = false;

        Vector3 origin = movement.rb.position + Vector3.up * 0.5f;
        Vector3 end = origin + movement.orientation.forward * range;
        PlayerTaser target = FindTarget(origin);

        if (target != null)
        {
            target.stunnedUntil.Value = NetworkManager.ServerTime.Time + stunTime;
            target.ShockRpc();
            end = target.movement.rb.position + Vector3.up * 0.5f;
        }

        ShotRpc(end);
    }

    //choose the closest player in front of us who is not behind a wall
    private PlayerTaser FindTarget(Vector3 origin)
    {
        PlayerTaser nearest = null;
        float nearestDistance = range;

        foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null)
                continue;
            
            PlayerTaser target = client.PlayerObject.GetComponent<PlayerTaser>();
            if (target == null || target == this)
                continue;

            if (!target.movement.CanInteract)
                continue;
            
            Vector3 direction = target.movement.rb.position - movement.rb.position;
            float distance = direction.magnitude;
            float angle = Vector3.Angle(movement.orientation.forward, direction);

            if (distance >= nearestDistance || angle > coneAngle)
                continue;

            if (IsBlocked(origin, direction, distance))
                continue;

            nearest = target;
            nearestDistance = distance;
        }

        return nearest;
    }

    //ignore player colliders when checking what is between the players
    private bool IsBlocked(Vector3 origin, Vector3 direction, float distance)
    {
        RaycastHit[] hits = Physics.RaycastAll(
            origin, direction.normalized, distance, ~0, QueryTriggerInteraction.Ignore);

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.GetComponentInParent<PlayerMovement>() == null)
                return true;
        }

        return false;
    }

    //show the shot on every client, the owner syncs the firing animation
    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
    private void ShotRpc(Vector3 end)
    {
        //keep the spent taser visible until the firing animation finishes
        modelUntil = Time.time + 0.9f;
        if (IsOwner) playerAnimation.PlayAction("TaserFire");
        StartCoroutine(ShowShot(end));
    }

    //wait for the firing pose before showing the beam from the muzzle
    private IEnumerator ShowShot(Vector3 end)
    {
        yield return new WaitForSeconds(0.12f);
        fireEffect.transform.SetPositionAndRotation(muzzle.position, muzzle.rotation);
        fireEffect.Play(true);
        beam.SetPosition(0, muzzle.position);
        beam.SetPosition(1, end);
        beamUntil = Time.time + 0.2f;
    }

    //show the shock on every client, the owner syncs the hit animation
    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
    private void ShockRpc()
    {
        shockEffect.Play(true);
        shockUntil = Time.time + stunTime;
        if (IsOwner) playerAnimation.PlayAction("ElectricShock");
    }

    //clear local effects and let the server reset the held item and stun
    public void ResetTaser()
    {
        StopAllCoroutines();
        shockUntil = 0f;
        beamUntil = 0f;
        modelUntil = 0f;
        if (!IsServer) return;
        carrying.Value = false;
        stunnedUntil.Value = 0d;
    }
}
