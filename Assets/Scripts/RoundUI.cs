using UnityEngine;
using TMPro;
using Unity.Netcode;

public class RoundUI : NetworkBehaviour
{
    [SerializeField] private RoundManager roundManager;
    [SerializeField] private HazardManager hazards;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private GameObject roundPanel;
    [SerializeField] private TMP_Text roundBeginningLabel;
    [SerializeField] private TMP_Text countdownLabel;
    [SerializeField] private Camera viewCamera;
    [SerializeField] private TMP_Text[] playerLabels;

    private int lastRound = -1;
    private float beginningTime;

    void Awake()
    {
        if (gameStateManager == null)
            gameStateManager = FindFirstObjectByType<GameStateManager>();
    }

    void Update()
    {
        if (roundManager == null || gameStateManager == null) return;

        if (!gameStateManager.GameHasStarted)
        {
            roundPanel.SetActive(false);
            lastRound = -1;
            return;
        }

        RectTransform panel = (RectTransform)roundPanel.transform;
        countdownLabel.gameObject.SetActive(roundManager.BetweenRounds);

        if (roundManager.BetweenRounds)
        {
            panel.sizeDelta = new Vector2(310, 146);
            roundPanel.SetActive(true);

            if (roundManager.OpeningCountdown)
                roundBeginningLabel.text = "ROUND 1";
            else
            {
                string nextRound = roundManager.CurrentRound == 4 ? "MATCH COMPLETE" : $"ROUND {roundManager.CurrentRound + 2}";
                roundBeginningLabel.text = GetRoundResult() + "\n" + nextRound;
            }

            countdownLabel.text = Mathf.CeilToInt(roundManager.Countdown).ToString();
            return;
        }

        //show the beginning of each round briefly
        if (lastRound != roundManager.CurrentRound)
        {
            lastRound = roundManager.CurrentRound;
            beginningTime = 0.65f;
        }

        beginningTime -= Time.deltaTime;
        bool warning = !string.IsNullOrEmpty(hazards.Warning);

        panel.sizeDelta = warning ? new Vector2(240, 72) : new Vector2(126, 72);

        roundPanel.SetActive(beginningTime > 0 || warning);
        roundBeginningLabel.text = warning ? hazards.Warning : "GO!";
        countdownLabel.text = "";
    }

    private string GetRoundResult()
    {
        if (!roundManager.HasRoundWinner) return "ROUND DRAW";
        if (roundManager.WinnerClientId == NetworkManager.Singleton.LocalClientId) return "YOU WIN!";

        foreach (PlayerState player in gameStateManager.players)
        {
            if (player != null && player.OwnerClientId == roundManager.WinnerClientId)
                return $"PLAYER {player.LobbyPosition + 1} WINS!";
        }

        return "ROUND COMPLETE";
    }

    void LateUpdate()
    {
        if (roundManager == null || gameStateManager == null) return;

        bool visible = gameStateManager.GameHasStarted && (roundManager.BetweenRounds || beginningTime > 0f);

        for (int i = 0; i < playerLabels.Length; i++)
        {
            PlayerState player = null;

            foreach (PlayerState candidate in gameStateManager.players)
                if (candidate != null && candidate.LobbyPosition == i)
                {
                    player = candidate;
                    break;
                }

            RectTransform tag = (RectTransform)playerLabels[i].transform.parent;
            tag.gameObject.SetActive(visible && player != null);

            if (!visible || player == null) continue;

            Vector3 screenPoint = viewCamera.WorldToScreenPoint(player.NameTagPosition);

            if (screenPoint.z <= 0f)
            {
                tag.gameObject.SetActive(false);
                continue;
            }

            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)tag.parent, screenPoint, null, out Vector2 position);

            //match the arena's panini projection with distance and crop set to 1
            float edge = Mathf.Tan(viewCamera.fieldOfView * Mathf.Deg2Rad * 0.5f) * viewCamera.aspect;
            float offset = (screenPoint.x / viewCamera.pixelWidth * 2f - 1f) * edge;
            float scale = (1f + Mathf.Sqrt(1f + edge * edge)) / (1f + Mathf.Sqrt(1f + offset * offset));

            tag.anchoredPosition = position * scale + Vector2.up * 20f;
            playerLabels[i].text = player.IsOwner ? $"YOU  P{i + 1}" : $"PLAYER {i + 1}";
            playerLabels[i].color = player.IsOwner ? new Color(1f, 0.88f, 0.62f) : new Color(0.953f, 0.925f, 0.875f);
        }
    }
}
