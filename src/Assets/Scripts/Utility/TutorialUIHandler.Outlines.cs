using System;
using System.Collections.Generic;
using UnityEngine;

// Outline material swap helpers for items, doors, and furniture used by the tutorial overlay.
public partial class TutorialUIHandler
{
    private void ApplyItemOutline(GameObject target)
    {
        if (itemOutlineMaterial == null || target == null) return;

        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
        if (renderers == null || renderers.Length == 0) return;

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer rend = renderers[i];
            if (rend == null || _outlinedItemOriginalMats.ContainsKey(rend))
                continue;

            Material[] originalMats = rend.sharedMaterials;
            if (originalMats == null)
                continue;

            var newMats = new Material[originalMats.Length + 1];
            originalMats.CopyTo(newMats, 0);
            newMats[newMats.Length - 1] = itemOutlineMaterial;

            _outlinedItemOriginalMats[rend] = originalMats;
            rend.sharedMaterials = newMats;
        }
    }

    private void RemoveItemOutline()
    {
        if (_outlinedItemOriginalMats.Count == 0)
            return;

        foreach (var kvp in _outlinedItemOriginalMats)
        {
            if (kvp.Key != null)
                kvp.Key.sharedMaterials = kvp.Value;
        }

        _outlinedItemOriginalMats.Clear();
    }

    private void ApplyDoorOutline(Door door)
    {
        if (FurnitureOutline == null || door == null)
            return;

        Renderer[] renderers = door.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || _outlinedDoorOriginalMats.ContainsKey(renderer))
                continue;

            Material[] originalMaterials = renderer.sharedMaterials;
            if (originalMaterials == null)
                continue;

            Material[] outlinedMaterials = new Material[originalMaterials.Length + 1];
            Array.Copy(originalMaterials, outlinedMaterials, originalMaterials.Length);
            outlinedMaterials[outlinedMaterials.Length - 1] = FurnitureOutline;

            _outlinedDoorOriginalMats[renderer] = originalMaterials;
            renderer.sharedMaterials = outlinedMaterials;
        }
    }

    private void RemoveDoorOutlines()
    {
        foreach (KeyValuePair<Renderer, Material[]> pair in _outlinedDoorOriginalMats)
        {
            if (pair.Key != null)
                pair.Key.sharedMaterials = pair.Value;
        }

        _outlinedDoorOriginalMats.Clear();
    }

    private void ApplyFurnitureOutline(GameObject target)
    {
        if (FurnitureOutline == null || target == null)
            return;

        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || _outlinedFurnitureOriginalMats.ContainsKey(renderer))
                continue;

            Material[] originalMaterials = renderer.sharedMaterials;
            if (originalMaterials == null)
                continue;

            Material[] outlinedMaterials = new Material[originalMaterials.Length + 1];
            Array.Copy(originalMaterials, outlinedMaterials, originalMaterials.Length);
            outlinedMaterials[outlinedMaterials.Length - 1] = FurnitureOutline;

            _outlinedFurnitureOriginalMats[renderer] = originalMaterials;
            renderer.sharedMaterials = outlinedMaterials;
        }
    }

    private void RemoveFurnitureOutlines()
    {
        foreach (KeyValuePair<Renderer, Material[]> pair in _outlinedFurnitureOriginalMats)
        {
            if (pair.Key != null)
                pair.Key.sharedMaterials = pair.Value;
        }

        _outlinedFurnitureOriginalMats.Clear();
    }
}
