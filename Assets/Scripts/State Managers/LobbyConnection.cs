using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;

public class LobbyConnection : MonoBehaviour
{
    private NetworkManager manager;

    void Start()
    {
        manager = GetComponent<NetworkManager>();
        UnityTransport transport = GetComponent<UnityTransport>();

        //clients use the chosen host address, hosts and servers listen on all interfaces
        string address = NetworkManagerUI.connectionType == ConnectionType.Client ? NetworkManagerUI.hostAddress : "127.0.0.1";
        transport.SetConnectionData(address, transport.ConnectionData.Port, "0.0.0.0");

        if (NetworkManagerUI.connectionType == ConnectionType.Host)
            manager.StartHost();
        else if (NetworkManagerUI.connectionType == ConnectionType.Client)
            manager.StartClient();
        else if (NetworkManagerUI.connectionType == ConnectionType.Server)
            manager.StartServer();

        //consume the menu choice so it does not start another connection
        NetworkManagerUI.connectionType = ConnectionType.None;
    }

    public void BackToMenu()
    {
        if (!manager.ShutdownInProgress)
            StartCoroutine(Disconnect());
    }

    //finish shutting down netcode before replacing the lobby with the menu
    private IEnumerator Disconnect()
    {
        manager.Shutdown();
        while (manager.ShutdownInProgress)
            yield return null;

        Destroy(gameObject);
        SceneManager.LoadScene("Multiplayer Menu");
    }
}
