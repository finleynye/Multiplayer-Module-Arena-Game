using System;
using UnityEngine;

public enum HoodieStyle
{
    None,
    Original,
    Trail,
    Beacon,
    Penguin
}

[Serializable]
public class HoodieOption
{
    public Mesh mesh;
    public Material[] materials;
}

public class PlayerAppearance : MonoBehaviour
{
    [SerializeField] private SkinnedMeshRenderer body;
    [SerializeField] private SkinnedMeshRenderer hoodie;
    [SerializeField] private Mesh shirtBody;
    [SerializeField] private Mesh hoodedBody;
    [SerializeField] private Transform[] hoodieBones;
    [SerializeField] private HoodieOption[] hoodies;
    [SerializeField] private HoodieStyle hoodieStyle = HoodieStyle.Original;

    void Awake()
    {
        ApplyHoodie();
    }

    private void OnValidate()
    {
        ApplyHoodie();
    }

    public void SetHoodie(HoodieStyle style)
    {
        hoodieStyle = style;
        ApplyHoodie();
    }

    private void ApplyHoodie()
    {
        if (body == null || hoodie == null)
            return;

        //restore the full body when no hoodie is worn
        if (hoodieStyle == HoodieStyle.None)
        {
            body.sharedMesh = shirtBody;
            hoodie.enabled = false;
            return;
        }

        int index = (int)hoodieStyle - 1;
        if (hoodies == null || index < 0 || index >= hoodies.Length)
            return;

        HoodieOption option = hoodies[index];
        if (option == null || option.mesh == null)
            return;

        //the original hoodie also uses its hood and hem bones
        body.sharedMesh = hoodedBody;
        hoodie.bones = hoodieStyle == HoodieStyle.Original ? hoodieBones : body.bones;
        hoodie.sharedMesh = option.mesh;
        hoodie.sharedMaterials = option.materials;
        hoodie.enabled = true;
    }
}
