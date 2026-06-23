using UnityEngine;
using AdvancedProceduralSkybox;

[ExecuteInEditMode]
public class SkyboxController : MonoBehaviour
{
    [SerializeField] private Material skyboxMaterial;
    [SerializeField] private Transform sunTransform;

    void Update()
    {
        if (skyboxMaterial == null || sunTransform == null) return;
        SkyboxProperty.SetSunDirection(skyboxMaterial, -sunTransform.forward);
    }
}