using Unity.Netcode;
using UnityEngine;

public class HazardManager : NetworkBehaviour
{
    [SerializeField] private RoundManager roundManager;
    [SerializeField] private TaserPickup[] tasers;
    [SerializeField] private Vector2 delay = new Vector2(10f, 15f);
    [SerializeField] private float pickupTime = 10f;

    [Header("Spinning Hammer")]
    [SerializeField] private Transform hammer;
    [SerializeField] private float warningTime = 2f;
    [SerializeField] private float spinTime = 14f;
    [SerializeField] private float startSpeed = 65f;
    [SerializeField] private float endSpeed = 135f;
    [SerializeField] private float armForce = 14f;
    [SerializeField] private float headForce = 26f;
    [SerializeField] private LayerMask playerLayer;

    private readonly Collider[] hits = new Collider[16];

    //everyone works out the hammer position from the same start time
    private NetworkVariable<double> pickupsAt = new(0d);
    private bool pickupsActive;
    private Vector3 raisedPosition;

    public string Warning { get; private set; }

    void Awake()
    {
        raisedPosition = hammer.position;
        hammer.gameObject.SetActive(false);
    }

    void Update()
    {
        Warning = "";

        if (!IsSpawned || !roundManager.RoundIsActive)
        {
            if (IsSpawned && IsServer && pickupsAt.Value != 0d)
            {
                pickupsAt.Value = 0d;
                SetPickups(false);
            }

            hammer.gameObject.SetActive(false);
            return;
        }

        double now = NetworkManager.ServerTime.Time;

        //leave a random break before each set of hazards
        if (IsServer && (pickupsAt.Value == 0d || now >= pickupsAt.Value + pickupTime + warningTime + spinTime + 1f))
            pickupsAt.Value = now + Random.Range(delay.x, delay.y);

        if (pickupsAt.Value == 0d)
        {
            hammer.gameObject.SetActive(false);
            return;
        }

        float elapsed = (float)(now - pickupsAt.Value);

        if (IsServer)
            SetPickups(elapsed >= 0f && elapsed < pickupTime);

        float spin = elapsed - pickupTime - warningTime;

        if (elapsed >= 0f && elapsed < 1.5f)
            Warning = "TASERS!";
        else if (spin >= -warningTime && spin < 0f)
            Warning = "HAMMER!";

        hammer.gameObject.SetActive(spin >= -warningTime && spin < spinTime + 1f);

        if (!hammer.gameObject.activeSelf) return;

        //raise the hammer before it spins and lower it once it stops
        float height = Mathf.SmoothStep(0f, 1f, Mathf.Min(spin + warningTime, spinTime + 1f - spin));
        hammer.SetPositionAndRotation(raisedPosition + Vector3.down * (1f - height) * 2f, HammerRotation(spin));
    }

    private Quaternion HammerRotation(float spin)
    {
        float seconds = Mathf.Clamp(spin, 0f, spinTime);
        float ramp = Mathf.Min(1.5f, spinTime * 0.5f);

        //give the hammer time to get moving and slow down before it drops
        if (seconds < ramp)
            seconds = seconds * seconds / (2f * ramp);
            
        else if (seconds > spinTime - ramp)
        {
            float remaining = spinTime - seconds;
            seconds = spinTime - ramp - remaining * remaining / (2f * ramp);
        }
        else
            seconds -= ramp * 0.5f;

        float speed = Mathf.Lerp(startSpeed, endSpeed, seconds / (spinTime - ramp));
        float angle = seconds * (startSpeed + speed) * 0.5f;

        return Quaternion.Euler(0f, angle, 0f);
    }

    void FixedUpdate()
    {
        if (!IsSpawned || !IsServer || !roundManager.RoundIsActive || pickupsAt.Value == 0d) return;

        float spin = (float)(NetworkManager.ServerTime.Time - pickupsAt.Value) - pickupTime - warningTime;

        if (spin < 0f || spin >= spinTime) return;

        //check the head first where the two parts meet
        Quaternion rotation = HammerRotation(spin);
        CheckHits(rotation, new Vector3(-10.1f, 0.84f, 0f), new Vector3(0.8f, 0.8f, 2f), headForce);
        CheckHits(rotation, new Vector3(-4.7f, 0.61f, 0f), new Vector3(4.7f, 0.25f, 0.25f), armForce);
    }

    private void CheckHits(Quaternion rotation, Vector3 centre, Vector3 halfSize, float force)
    {
        Vector3 position = raisedPosition + rotation * centre;
        int count = Physics.OverlapBoxNonAlloc(position, halfSize, hits, rotation, playerLayer, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            if (hits[i].TryGetComponent(out PlayerCombat player))
                player.HitByHammer(rotation * Vector3.forward, force);
        }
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
