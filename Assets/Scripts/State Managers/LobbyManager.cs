using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

public class LobbyManager : NetworkBehaviour
{
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private Transform[] startingPositions;
    [SerializeField] private GameObject lobbyRoot;
    [SerializeField] private string arenaScene = "Arena One - CastleScape";

    private NetworkVariable<bool> arenaReady = new(false);
    private readonly Dictionary<ulong, int> playerPositions = new Dictionary<ulong, int>();

    public bool ControlsLocked => !arenaReady.Value;

    public override void OnNetworkSpawn()
    {
        arenaReady.OnValueChanged += HandleArenaReady;
        HandleArenaReady(arenaReady.Value, arenaReady.Value);

        if (!IsServer) return;

        gameStateManager.PlayersReady += BeginGame;
        NetworkManager.OnClientConnectedCallback += AssignPosition;
        NetworkManager.OnClientDisconnectCallback += ReleasePosition;
        NetworkManager.SceneManager.OnLoadEventCompleted += HandleArenaLoaded;

        foreach (ulong clientId in NetworkManager.ConnectedClientsIds)
            AssignPosition(clientId);
    }

    public override void OnNetworkDespawn()
    {
        arenaReady.OnValueChanged -= HandleArenaReady;

        if (!IsServer) return;

        gameStateManager.PlayersReady -= BeginGame;
        NetworkManager.OnClientConnectedCallback -= AssignPosition;
        NetworkManager.OnClientDisconnectCallback -= ReleasePosition;
        NetworkManager.SceneManager.OnLoadEventCompleted -= HandleArenaLoaded;
        playerPositions.Clear();
    }

    private void AssignPosition(ulong clientId)
    {
        if (playerPositions.ContainsKey(clientId)) return;

        if (NetworkManager.ConnectedClients[clientId].PlayerObject == null) return;

        //give each connection a free position instead of using its client id
        for (int i = 0; i < startingPositions.Length; i++)
        {
            if (playerPositions.ContainsValue(i)) continue;

            playerPositions.Add(clientId, i);
            NetworkObject player = NetworkManager.ConnectedClients[clientId].PlayerObject;
            player.GetComponent<PlayerState>().AssignLobbyPosition(i);

            if (!arenaReady.Value)
            {
                Transform position = startingPositions[i];
                player.GetComponent<PlayerMovement>().PlaceInLobbyRpc(position.position, position.rotation);
            }
            return;
        }

        //a full lobby cannot assign another player to an occupied position
        NetworkManager.DisconnectClient(clientId);
    }

    private void ReleasePosition(ulong clientId)
    {
        playerPositions.Remove(clientId);
    }

    private void BeginGame()
    {
        if (gameStateManager.CurrentGameState != GameState.Lobby) return;

        //keep the players and shared managers while loading the arena
        SceneEventProgressStatus status = NetworkManager.SceneManager.LoadScene(arenaScene, LoadSceneMode.Additive);

        if (status == SceneEventProgressStatus.Started)
            gameStateManager.BeginLoading();
    }

    private void HandleArenaLoaded(string sceneName, LoadSceneMode mode, List<ulong> completed, List<ulong> timedOut)
    {
        if (sceneName != arenaScene) return;

        foreach (ulong clientId in timedOut)
            NetworkManager.DisconnectClient(clientId);

        arenaReady.Value = true;
        gameStateManager.GameStarted();
    }

    private void HandleArenaReady(bool previousReady, bool nextReady)
    {
        lobbyRoot.SetActive(!nextReady);

        if (!nextReady) return;

        SceneManager.SetActiveScene(SceneManager.GetSceneByName(arenaScene));
        RoundManager roundManager = FindFirstObjectByType<RoundManager>();

        foreach (PlayerState player in gameStateManager.players)
            if (player != null)
                player.GetComponent<PlayerMovement>().SetRoundManager(roundManager);
    }
}
