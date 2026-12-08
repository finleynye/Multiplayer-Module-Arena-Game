using UnityEngine;
using TMPro;
using Unity.Netcode;
public class RoundUI : NetworkBehaviour
{
    [SerializeField] private RoundManager roundManager;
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

        ((RectTransform)roundPanel.transform).sizeDelta = new Vector2(360, roundManager.BetweenRounds ? 165 : 86);
        countdownLabel.gameObject.SetActive(roundManager.BetweenRounds);

        //show the next round while waiting
        if (roundManager.BetweenRounds)
        {

            roundPanel.SetActive(true);
            roundBeginningLabel.text = roundManager.OpeningCountdown ? "ROUND 1" : roundManager.CurrentRound == 4 ? "MATCH COMPLETE" : $"ROUND {roundManager.CurrentRound + 2}";
            //show each player the result above the countdown message
            if (!roundManager.OpeningCountdown)
            {
                string result;

                if (!roundManager.HasRoundWinner)
                    result = "ROUND DRAW";
                else if (roundManager.WinnerClientId ==
                        NetworkManager.Singleton.LocalClientId)
                    result = "YOU WIN!";
                else
                {
                    PlayerState winner = gameStateManager.players.Find(player => player != null && player.OwnerClientId == roundManager.WinnerClientId);
                    result = winner != null ? $"PLAYER {winner.LobbyPosition + 1} WINS!" : "ROUND COMPLETE";
                }

                roundBeginningLabel.text = result + "\n" + roundBeginningLabel.text;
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
        roundPanel.SetActive(beginningTime > 0);
        roundBeginningLabel.text = "GO!";
        countdownLabel.text = "";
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
            tag.anchoredPosition = position;
            playerLabels[i].text = player.IsOwner ? $"YOU (P{i + 1})" : $"PLAYER {i + 1}";
            playerLabels[i].color = player.IsOwner ? new Color(0.847f, 0.788f, 0.671f) : new Color(0.953f, 0.925f, 0.875f);
        }
    }
}
