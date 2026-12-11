using UnityEngine;

internal static class PrimitiveVisual
{
    public static void Attach(GameObject root, GameObject prefab)
    {
        MeshFilter originalFilter = root.GetComponent<MeshFilter>();
        MeshRenderer originalRenderer = root.GetComponent<MeshRenderer>();
        Mesh originalMesh = originalFilter.sharedMesh;

        if (prefab == null)
        {
            GameObject visual = new GameObject("Visual", typeof(MeshFilter), typeof(MeshRenderer));
            visual.transform.SetParent(root.transform, false);
            visual.GetComponent<MeshFilter>().sharedMesh = originalMesh;
            visual.GetComponent<MeshRenderer>().sharedMaterials = originalRenderer.sharedMaterials;
        }
        else
        {
            GameObject visual = Object.Instantiate(prefab, root.transform, false);
            visual.name = "Visual";
            RemoveColliders(visual);
        }

        originalRenderer.enabled = false;
        Object.Destroy(originalRenderer);
        Object.Destroy(originalFilter);
    }

    public static void RemoveColliders(GameObject visual)
    {
        foreach (Collider collider in visual.GetComponentsInChildren<Collider>(true))
        {
            collider.enabled = false;
            Object.Destroy(collider);
        }
    }
}
