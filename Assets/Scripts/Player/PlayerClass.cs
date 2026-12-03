using System;
using UnityEngine;
using Unity.Netcode;

public enum BlortClass
{
    Normal,
    Heavy,
    Light,
    Dasher
}

[Serializable]
public class ClassOption
{
    public float movementSpeed = 5f;
    public float pushForce = 20f;
    public float dashSpeed = 18f;
    public float diveForce = 20f;
    public float jumpForce = 12.5f;
    public float dashDuration = 0.425f;
    public float knockbackMultiplier = 1f;
    public float size = 1f;
    public Vector3 scale = Vector3.one;
}

public class PlayerClass : NetworkBehaviour
{
    [SerializeField] private PlayerMovement movement;
    [SerializeField] private PlayerAppearance appearance;
    [SerializeField] private Transform model;
    [SerializeField] private CapsuleCollider capsule;
    [SerializeField] private ClassOption[] classes;
    [SerializeField] private Vector3 normalScale;
    [SerializeField] private Vector3 normalPosition;
    [SerializeField] private Vector3 feetPosition;
    [SerializeField] private float normalRadius;
    [SerializeField] private float normalHeight;
    [SerializeField] private Vector3 normalCentre;

    //only the server chooses which class each player uses
    private NetworkVariable<BlortClass> selectedClass = new(BlortClass.Normal, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private GameStateManager gameStateManager;

    public BlortClass CurrentClass => selectedClass.Value;

    void Awake()
    {
        gameStateManager = FindFirstObjectByType<GameStateManager>();
    }

    public override void OnNetworkSpawn()
    {
        selectedClass.OnValueChanged += HandleClassChanged;
        HandleClassChanged(selectedClass.Value, selectedClass.Value);
    }

    public override void OnNetworkDespawn()
    {
        selectedClass.OnValueChanged -= HandleClassChanged;
    }

    public void SetClass(BlortClass nextClass)
    {
        if (!IsSpawned || !IsOwner)
            return;

        RequestClassRpc(nextClass);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RequestClassRpc(BlortClass nextClass)
    {
        //class changes are only allowed while choosing in the lobby
        if (gameStateManager == null || gameStateManager.CurrentGameState != GameState.Lobby ||
            nextClass < BlortClass.Normal || nextClass > BlortClass.Dasher)
            return;

        selectedClass.Value = nextClass;
    }

    private void HandleClassChanged(BlortClass previousClass, BlortClass nextClass)
    {
        ClassOption option = classes[(int)nextClass];
        movement.SetClassValues(option);


        model.localScale = normalScale * option.size;
        model.localPosition = normalPosition * option.size + feetPosition * (1f - option.size);
        appearance.SetBuild(nextClass);
        capsule.radius = normalRadius * Mathf.Max(option.scale.x, option.scale.z);
        capsule.height = normalHeight * option.scale.y;
        capsule.center = normalCentre + Vector3.up * normalHeight * 0.5f * (option.scale.y - 1f);
    }
}
