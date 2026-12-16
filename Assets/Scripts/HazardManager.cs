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

        if (pickupsAt.Value == 0d) return;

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
        float height = Mathf.Clamp01(Mathf.Min(spin + warningTime, spinTime + 1f - spin));
        float seconds = Mathf.Clamp(spin, 0f, spinTime);
        float speed = Mathf.Lerp(startSpeed, endSpeed, seconds / spinTime);
        float angle = seconds * (startSpeed + speed) * 0.5f;

        hammer.SetPositionAndRotation(raisedPosition + Vector3.down * (1f - height) * 2f, Quaternion.Euler(0f, angle, 0f));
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
