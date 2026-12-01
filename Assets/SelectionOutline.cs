using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class SelectionOutline : MonoBehaviour
{
    private readonly List<MeshRenderer> sourceRenderers = new List<MeshRenderer>();
    private readonly List<TMP_Text> nameplateTexts = new List<TMP_Text>();
    private GameObject selectionOrb;
    private Material orbMaterial;
    private Transform selectedTarget;

    public Transform Target => selectedTarget;

    public void SetTarget(Transform target)
    {
        if (selectedTarget == target) return;

        selectedTarget = target;
        if (selectedTarget == null)
        {
            if (selectionOrb != null) selectionOrb.SetActive(false);
            return;
        }

        if (selectionOrb == null)
        {
            orbMaterial = RuntimeGlowMaterial.Create(
                new Color(1f, 0.8f, 0.05f), new Color(5f, 4f, 0.1f));
            if (orbMaterial == null)
            {
                selectedTarget = null;
                return;
            }

            selectionOrb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            selectionOrb.name = "Selection Orb";
            selectionOrb.transform.localScale = Vector3.one * 0.5f;
            Collider orbCollider = selectionOrb.GetComponent<Collider>();
            orbCollider.enabled = false;
            Destroy(orbCollider);
            Renderer orbRenderer = selectionOrb.GetComponent<Renderer>();
            orbRenderer.sharedMaterial = orbMaterial;
            orbRenderer.shadowCastingMode = ShadowCastingMode.Off;
            orbRenderer.receiveShadows = false;
            Light glow = selectionOrb.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.8f, 0.1f);
            glow.intensity = 0.8f;
            glow.range = 1.5f;
            glow.shadows = LightShadows.None;
        }

        UpdateOrb();
    }

    private void LateUpdate()
    {
        if (selectedTarget == null || !selectedTarget.gameObject.activeInHierarchy)
        {
            selectedTarget = null;
            if (selectionOrb != null) selectionOrb.SetActive(false);
            return;
        }

        UpdateOrb();
    }

    private void UpdateOrb()
    {
        sourceRenderers.Clear();
        selectedTarget.GetComponentsInChildren(false, sourceRenderers);
        Bounds bounds = default;
        bool hasVisibleRenderer = false;
        foreach (MeshRenderer source in sourceRenderers)
        {
            if (!source.enabled || source.GetComponentInParent<TMP_Text>() != null) continue;

            if (!hasVisibleRenderer)
                bounds = source.bounds;
            else
                bounds.Encapsulate(source.bounds);
            hasVisibleRenderer = true;
        }

        selectionOrb.SetActive(hasVisibleRenderer);
        if (!hasVisibleRenderer) return;

        selectionOrb.layer = selectedTarget.gameObject.layer;
        float topY = bounds.max.y;
        nameplateTexts.Clear();
        selectedTarget.GetComponentsInChildren(false, nameplateTexts);
        foreach (TMP_Text nameplate in nameplateTexts)
        {
            if (!nameplate.enabled || string.IsNullOrEmpty(nameplate.text)) continue;
            Renderer nameplateRenderer = nameplate.GetComponent<Renderer>();
            if (nameplateRenderer != null && nameplateRenderer.enabled)
                topY = Mathf.Max(topY, nameplateRenderer.bounds.max.y);
        }

        selectionOrb.transform.position = new Vector3(bounds.center.x, topY + 0.4f, bounds.center.z);
    }

    private void OnDisable()
    {
        selectedTarget = null;
        if (selectionOrb != null) selectionOrb.SetActive(false);
    }

    private void OnDestroy()
    {
        if (selectionOrb != null) Destroy(selectionOrb);
        if (orbMaterial != null) Destroy(orbMaterial);
    }
}
