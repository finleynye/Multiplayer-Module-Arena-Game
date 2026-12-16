using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;

public class LobbyUI : MonoBehaviour
{
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private GameObject selectionPanel;
    [SerializeField] private GameObject changePanel;
    [SerializeField] private Button readyButton;
    [SerializeField] private Text statusLabel;
    [SerializeField] private Text hoodieLabel;
    [SerializeField] private Text classLabel;
    [SerializeField] private Text customisationButtonLabel;
    [SerializeField] private Text[] positionLabels;
    [SerializeField] private Slider red;
    [SerializeField] private Slider green;
    [SerializeField] private Slider blue;

    private PlayerState playerState;
    private PlayerAppearance appearance;
    private PlayerClass playerClass;
    private bool customising = true;

    void Awake()
    {
        if (gameStateManager == null)
            gameStateManager = FindFirstObjectByType<GameStateManager>();
    }

    void Update()
    {
        NetworkManager manager = NetworkManager.Singleton;
        bool connected = manager != null && (manager.IsServer || manager.IsConnectedClient);
        UpdatePositions();

        if (!connected)
            statusLabel.text = manager != null && manager.IsListening ? "CONNECTING..." : "NOT CONNECTED - BACK TO RETRY";
        else if (gameStateManager.CurrentGameState == GameState.Loading)
            statusLabel.text = "LOADING CASTLE SCAPE...";
        else
        {
            int readyCount = 0;

            foreach (PlayerState player in gameStateManager.players)
                if (player != null && player.IsReady)
                    readyCount++;

            int playerCount = gameStateManager.players.Count;
            string ready = playerCount == 0 ? "WAITING" : $"<color=#91DEB0>{readyCount}/{playerCount}</color> READY";
            statusLabel.text = $"<color=#D8C9AB>{playerCount}</color><color=#D0C9BB>/4</color> PLAYERS   <size=24>{ready}</size>";
        }

        //find our player once the server has spawned it
        if (playerState == null && connected && manager.IsClient && manager.LocalClient != null && manager.LocalClient.PlayerObject != null)
        {
            GameObject player = manager.LocalClient.PlayerObject.gameObject;
            playerState = player.GetComponent<PlayerState>();
            appearance = player.GetComponentInChildren<PlayerAppearance>();
            playerClass = player.GetComponent<PlayerClass>();
            Color tint = appearance.CurrentTint;
            red.SetValueWithoutNotify(tint.r);
            green.SetValueWithoutNotify(tint.g);
            blue.SetValueWithoutNotify(tint.b);
        }

        //only open customisation when requested
        bool inLobby = connected && gameStateManager.CurrentGameState == GameState.Lobby && playerState != null;
        selectionPanel.SetActive(inLobby && customising);
        changePanel.SetActive(inLobby);
        readyButton.gameObject.SetActive(inLobby);
        readyButton.interactable = inLobby && !playerState.IsReady;
        customisationButtonLabel.text = customising ? "CLOSE" : "CUSTOMISE";

        if (!inLobby) return;

        hoodieLabel.text = appearance.CurrentHoodie.ToString().ToUpper();

        if (appearance.CurrentHoodie == HoodieStyle.None)
            hoodieLabel.text = "NO HOODIE";

        classLabel.text = playerClass.CurrentClass.ToString().ToUpper();
    }

    private void UpdatePositions()
    {
        //show the server assigned positions and ready states
        for (int i = 0; i < positionLabels.Length; i++)
            positionLabels[i].text = $"PLAYER {i + 1}\n<size=28>WAITING</size>";

        foreach (PlayerState player in gameStateManager.players)
        {
            if (player == null) continue;

            int position = player.LobbyPosition;

            if (position < 0 || position >= positionLabels.Length) continue;

            string name = $"PLAYER {position + 1}";

            if (player.IsOwner)
                name = "YOU";

            if (player.IsReady)
                positionLabels[position].text = name + "\n<size=28><color=#91DEB0>READY</color></size>";
            else
                positionLabels[position].text = name + "\n<size=28><color=#D8C9AB>CHOOSING</color></size>";
        }
    }

    //ui events request changes through the player scripts
    public void ChangeHoodie(int direction)
    {
        if (appearance == null) return;

        const int hoodieCount = (int)HoodieStyle.Beacon + 1;
        int nextHoodie = ((int)appearance.CurrentHoodie + direction + hoodieCount) % hoodieCount;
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

    public void ToggleCustomisation()
    {
        customising = !customising;

        if (customising)
            SetReady(false);
    }

    public void SetReady(bool ready)
    {
        if (ready)
            customising = false;

        if (playerState != null)
            playerState.SetReady(ready);
    }
}
