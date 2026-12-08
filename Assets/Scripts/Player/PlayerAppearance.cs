using System;
using UnityEngine;
using Unity.Netcode;

//current hoodie styles
public enum HoodieStyle
{
    None,
    Original,
    Trail,
    Beacon,
    Penguin
}

//serializable class so many hoodie options can be created
[Serializable]
public class HoodieOption
{
    public Mesh mesh;
    public Material[] materials;
}

public class PlayerAppearance : NetworkBehaviour
{
    [SerializeField] private SkinnedMeshRenderer body;
    [SerializeField] private SkinnedMeshRenderer hoodie;
    [SerializeField] private Mesh shirtBody;
    [SerializeField] private Mesh hoodedBody;
    [SerializeField] private Transform[] hoodieBones;
    [SerializeField] private HoodieOption[] hoodies;
    [SerializeField] private HoodieStyle hoodieStyle = HoodieStyle.Original;

    //everyone reads the appearance but only the server changes it
    private NetworkVariable<HoodieStyle> selectedHoodie = new(HoodieStyle.Original, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private NetworkVariable<Color> hoodieColour = new(new Color(0.11207492f, 0.7857769f, 0.81525064f, 1f), NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private GameStateManager gameStateManager;
    private MaterialPropertyBlock colourProperties;
    private BlortClass bodyBuild;

    public HoodieStyle CurrentHoodie => selectedHoodie.Value;
    public Color CurrentColour => hoodieColour.Value;

    void Awake()
    {
        gameStateManager = FindFirstObjectByType<GameStateManager>();
        ApplyHoodie();
    }

    private void OnValidate()
    {
        if (!Application.isPlaying)
            ApplyHoodie();
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
            selectedHoodie.Value = hoodieStyle;

        selectedHoodie.OnValueChanged += HandleHoodieChanged;
        hoodieColour.OnValueChanged += HandleColourChanged;

        //apply the appearance already received when joining
        HandleHoodieChanged(selectedHoodie.Value, selectedHoodie.Value);
    }

    public override void OnNetworkDespawn()
    {
        selectedHoodie.OnValueChanged -= HandleHoodieChanged;
        hoodieColour.OnValueChanged -= HandleColourChanged;
    }

    public void SetHoodie(HoodieStyle style)
    {
        if (!IsSpawned || !IsOwner)
            return;

        RequestHoodieRpc(style);
    }

    public void SetColour(Color colour)
    {
        if (!IsSpawned || !IsOwner)
            return;

        RequestColourRpc(colour);
    }

    public void SetBuild(BlortClass build)
    {
        bodyBuild = build;
        ApplyBuild(body);
        ApplyBuild(hoodie);
    }

    private void ApplyBuild(SkinnedMeshRenderer renderer)
    {
        if (renderer.sharedMesh == null) return;

        //use the authored body shapes without stretching the whole character
        int heavy = renderer.sharedMesh.GetBlendShapeIndex("Heavy");
        int light = renderer.sharedMesh.GetBlendShapeIndex("Light");
        int dasher = renderer.sharedMesh.GetBlendShapeIndex("Dasher");
        if (heavy >= 0)
            renderer.SetBlendShapeWeight(heavy, bodyBuild == BlortClass.Heavy ? 100f : 0f);
        if (light >= 0)
            renderer.SetBlendShapeWeight(light, bodyBuild == BlortClass.Light ? 100f : 0f);
        if (dasher >= 0)
            renderer.SetBlendShapeWeight(dasher, bodyBuild == BlortClass.Dasher ? 100f : 0f);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RequestHoodieRpc(HoodieStyle style)
    {
        //the server only accepts valid hoodie choices in the lobby
        if (gameStateManager == null || gameStateManager.CurrentGameState != GameState.Lobby ||
            style < HoodieStyle.None || style > HoodieStyle.Penguin)
            return;

        selectedHoodie.Value = style;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RequestColourRpc(Color colour)
    {
        //keep colour changes in the lobby and leave the fabric opaque
        if (gameStateManager == null || gameStateManager.CurrentGameState != GameState.Lobby ||
            float.IsNaN(colour.r) || float.IsNaN(colour.g) || float.IsNaN(colour.b))
            return;

        hoodieColour.Value = new Color(Mathf.Clamp01(colour.r), Mathf.Clamp01(colour.g), Mathf.Clamp01(colour.b), 1f);
    }

    private void HandleHoodieChanged(HoodieStyle previousStyle, HoodieStyle nextStyle)
    {
        hoodieStyle = nextStyle;
        ApplyHoodie();
    }

    private void HandleColourChanged(Color previousColour, Color nextColour)
    {
        ApplyColour();
    }

    private void ApplyHoodie()
    {
        if (body == null || hoodie == null)
            return;

        //restore the full body when no hoodie is worn
        if (hoodieStyle == HoodieStyle.None)
        {
            body.sharedMesh = shirtBody;
            ApplyBuild(body);
            hoodie.enabled = false;
            return;
        }

        int index = (int)hoodieStyle - 1;
        if (hoodies == null || index < 0 || index >= hoodies.Length)
            return;

        HoodieOption option = hoodies[index];
        if (option == null || option.mesh == null)
            return;

        //all hoodies use the shared rig including the hood and hem bones
        body.sharedMesh = hoodedBody;
        hoodie.enabled = false;
        hoodie.sharedMesh = null;
        hoodie.bones = hoodieBones;
        hoodie.sharedMesh = option.mesh;
        hoodie.sharedMaterials = option.materials;
        hoodie.enabled = true;
        ApplyBuild(body);
        ApplyBuild(hoodie);
        ApplyColour();
    }

    private void ApplyColour()
    {
        if (hoodie == null || !hoodie.enabled)
            return;

        if (colourProperties == null)
            colourProperties = new MaterialPropertyBlock();

        //colour the fabric directly without changing shared assets or body colour
        Material[] materials = hoodie.sharedMaterials;
        for (int i = 0; i < materials.Length; i++)
        {
            colourProperties.Clear();
            Color colour = hoodieColour.Value;
            if (hoodieStyle == HoodieStyle.Original && (i == 1 || i == 3))
                colour = materials[i].GetColor("_BaseColor");

            colourProperties.SetColor("_BaseColor", colour);
            hoodie.SetPropertyBlock(colourProperties, i);
        }
    }
}
