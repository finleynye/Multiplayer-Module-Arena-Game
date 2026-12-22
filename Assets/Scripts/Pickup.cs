using Unity.Netcode;
using UnityEngine;

public abstract class Pickup : NetworkBehaviour
{
    [SerializeField] private GameObject model;
    [SerializeField] private Collider pickupTrigger;
    [SerializeField] private ParticleSystem pickupEffect;

    private enum PickupState { Hidden, Available, Collected }

    private NetworkVariable<PickupState> state = new(PickupState.Hidden);

    public void SetAvailable(bool active)
    {
        if (IsServer)
            state.Value = active ? PickupState.Available : PickupState.Hidden;
    }

    public override void OnNetworkSpawn()
    {
        //hide pickups already collected before this client joined
        state.OnValueChanged += ShowPickup;
        ShowPickup(state.Value, state.Value);
    }

    public override void OnNetworkDespawn()
    {
        state.OnValueChanged -= ShowPickup;
    }

    //keep checking so a player can collect when they become able to
    private void OnTriggerStay(Collider other)
    {
        if (!IsServer || state.Value != PickupState.Available) return;

        PlayerTaser player = other.GetComponentInParent<PlayerTaser>();

        if (player != null && Collect(player)) state.Value = PickupState.Collected;
    }

    protected abstract bool Collect(PlayerTaser player);

    //hide the model on everyone but leave the collection effect able to play
    private void ShowPickup(PickupState previous, PickupState current)
    {
        bool available = current == PickupState.Available;
        model.SetActive(available);
        pickupTrigger.enabled = available;

        if (previous == PickupState.Available && current == PickupState.Collected)
            pickupEffect.Play(true);
    }
}
