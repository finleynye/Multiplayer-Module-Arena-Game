using Unity.Netcode;
using UnityEngine;

public class HazardManager : NetworkBehaviour
{
    [SerializeField] private RoundManager roundManager;
    [SerializeField] private TaserPickup[] tasers;
    [SerializeField] private Vector2 delay = new Vector2(10f, 15f);
    [SerializeField] private float pickupTime = 10f;

    private double pickupsAt;
    private bool pickupsActive;

    void Update()
    {
        if (!IsSpawned || !IsServer) return;

        if (!roundManager.RoundIsActive)
        {
            pickupsAt = 0d;
            SetPickups(false);
            return;
        }

        //choose a new delay each time the pickups are due
        double now = NetworkManager.ServerTime.Time;

        if (pickupsAt == 0d || now >= pickupsAt + pickupTime)
            pickupsAt = now + Random.Range(delay.x, delay.y);

        SetPickups(now >= pickupsAt);
    }

    private void SetPickups(bool active)
    {
        //collected pickups stay hidden until the next event
        if (pickupsActive == active) return;

        pickupsActive = active;

        foreach (TaserPickup taser in tasers)
            taser.SetAvailable(active);
    }
}
