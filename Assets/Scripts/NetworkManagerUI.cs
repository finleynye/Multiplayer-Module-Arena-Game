using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public enum ConnectionType
{
    None,
    Host,
    Client,
    Server
}

public class NetworkManagerUI : MonoBehaviour
{
    [SerializeField] private Button serverButton;
    [SerializeField] private Button hostButton;
    [SerializeField] private Button clientButton;
    [SerializeField] private InputField addressInput;
    [SerializeField] private Text statusLabel;

    public static ConnectionType connectionType;
    public static string hostAddress = "127.0.0.1";

    private void Awake()
    {
        serverButton.onClick.AddListener(() => OpenLobby(ConnectionType.Server));
        hostButton.onClick.AddListener(() => OpenLobby(ConnectionType.Host));
        clientButton.onClick.AddListener(() => OpenLobby(ConnectionType.Client));
        addressInput.text = hostAddress;
    }

    private void OpenLobby(ConnectionType type)
    {
        hostAddress = addressInput.text.Trim();

        if (hostAddress.Length == 0)
            hostAddress = "127.0.0.1";

        if (type == ConnectionType.Client && !System.Net.IPAddress.TryParse(hostAddress, out _))
        {
            statusLabel.text = "ENTER A VALID HOST IP ADDRESS";
            return;
        }

        connectionType = type;
        SceneManager.LoadScene("Lobby");
    }

    public void QuitGame()
    {
        Application.Quit();
    }
}
