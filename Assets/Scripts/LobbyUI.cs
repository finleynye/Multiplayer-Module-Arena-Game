using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;

public class LobbyUI : MonoBehaviour
{
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private GameObject connectionPanel;
    [SerializeField] private GameObject selectionPanel;
    [SerializeField] private GameObject changePanel;
    [SerializeField] private Text statusLabel;
    [SerializeField] private Text hoodieLabel;
    [SerializeField] private Text classLabel;
    [SerializeField] private Text classDescription;
    [SerializeField] private Text[] positionLabels;
    [SerializeField] private Slider red;
    [SerializeField] private Slider green;
    [SerializeField] private Slider blue;
    [SerializeField] private string[] classDescriptions;

    private PlayerState playerState;
    private PlayerAppearance appearance;
    private PlayerClass playerClass;

    void Awake()
    {
        if (gameStateManager == null)
            gameStateManager = FindFirstObjectByType<GameStateManager>();
    }

    void Update()
    {
        NetworkManager manager = NetworkManager.Singleton;
        bool connected = manager != null && manager.IsListening;
        connectionPanel.SetActive(!connected);
        UpdatePositions();

        if (!connected)
            statusLabel.text = "HOST A LOBBY OR JOIN A HOST";
        else if (gameStateManager.CurrentGameState == GameState.Loading)
            statusLabel.text = "LOADING CASTLE SCAPE...";
        else
            statusLabel.text = $"{gameStateManager.players.Count}/4 PLAYERS - READY WHEN YOU ARE";

        //find our player once the server has spawned it
        if (playerState == null && connected && manager.IsClient && manager.LocalClient != null && manager.LocalClient.PlayerObject != null)
        {
            GameObject player = manager.LocalClient.PlayerObject.gameObject;
            playerState = player.GetComponent<PlayerState>();
            appearance = player.GetComponentInChildren<PlayerAppearance>();
            playerClass = player.GetComponent<PlayerClass>();
            Color colour = appearance.CurrentColour;
            red.SetValueWithoutNotify(colour.r);
            green.SetValueWithoutNotify(colour.g);
            blue.SetValueWithoutNotify(colour.b);
        }

        //shared readiness decides which panel is shown
        bool inLobby = connected && gameStateManager.CurrentGameState == GameState.Lobby && playerState != null;
        selectionPanel.SetActive(inLobby && !playerState.IsReady);
        changePanel.SetActive(inLobby && playerState.IsReady);
        if (!inLobby) return;

        hoodieLabel.text = appearance.CurrentHoodie.ToString().ToUpper();
        if (appearance.CurrentHoodie == HoodieStyle.None)
            hoodieLabel.text = "NO HOODIE";

        classLabel.text = playerClass.CurrentClass.ToString().ToUpper();
        classDescription.text = classDescriptions[(int)playerClass.CurrentClass];
    }

    private void UpdatePositions()
    {
        //show the server assigned positions and ready states
        for (int i = 0; i < positionLabels.Length; i++)
            positionLabels[i].text = $"PLAYER {i + 1}\nWAITING";

        foreach (PlayerState player in gameStateManager.players)
        {
            if (player == null) continue;
            int position = player.LobbyPosition;
            if (position < 0 || position >= positionLabels.Length) continue;

            string name = $"PLAYER {position + 1}";
            if (player.IsOwner)
                name = "YOU";

            if (player.IsReady)
                positionLabels[position].text = name + "\nREADY";
            else
                positionLabels[position].text = name + "\nCHOOSING";
        }
    }

    //ui events request changes through the player scripts
    public void ChangeHoodie(int direction)
    {
        if (appearance == null) return;
        int nextHoodie = ((int)appearance.CurrentHoodie + direction + 5) % 5;
        appearance.SetHoodie((HoodieStyle)nextHoodie);
    }

    public void ChangeClass(int direction)
    {
        if (playerClass == null) return;
        int nextClass = ((int)playerClass.CurrentClass + direction + 4) % 4;
        playerClass.SetClass((BlortClass)nextClass);
    }

    public void ChangeColour()
    {
        if (appearance != null)
            appearance.SetColour(new Color(red.value, green.value, blue.value, 1f));
    }

    public void SetReady(bool ready)
    {
        if (playerState != null)
            playerState.SetReady(ready);
    }
}
