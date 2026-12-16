using Unity.Netcode;
using UnityEngine;

public abstract class Pickup : NetworkBehaviour
{
    [SerializeField] private GameObject model;
    [SerializeField] private Collider pickupTrigger;
    [SerializeField] private ParticleSystem pickupEffect;

    //only the server decides when the pickup has been taken
    private NetworkVariable<bool> available = new(true);

    public override void OnNetworkSpawn()
    {
        //hide pickups already collected before this client joined
        available.OnValueChanged += ShowPickup;
        ShowPickup(available.Value, available.Value);
    }

    public override void OnNetworkDespawn() => available.OnValueChanged -= ShowPickup;

    //keep checking so a player can collect when they become able to
    private void OnTriggerStay(Collider other)
    {
        if (!IsServer || !available.Value) return;

        PlayerTaser player = other.GetComponentInParent<PlayerTaser>();

        if (player != null && Collect(player)) available.Value = false;
    }

    //each pickup decides whether the player can take its item
    protected abstract bool Collect(PlayerTaser player);

    //hide the model on everyone but leave the collection effect able to play
    private void ShowPickup(bool previous, bool current)
    {
        model.SetActive(current);
        pickupTrigger.enabled = current;

        if (previous && !current) pickupEffect.Play(true);
    }
}
