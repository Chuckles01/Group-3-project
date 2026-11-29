using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// One of these per cache slot (Set x, Way y). Sits on an empty object placed on the shelf.
/// Shows a box when the slot holds a block, and an optional "empty" marker when it doesn't.
/// </summary>
public class CacheSlotView : MonoBehaviour
{
    [Header("Which slot is this?")]
    public CacheManager manager;     // optional: found automatically if left empty
    public int setIndex;
    public int wayIndex;

    [Header("Visuals (children of this object)")]
    public GameObject boxVisual;     // the box that appears on the shelf
    public TMP_Text label;           // text showing the address (put it under boxVisual)
    public GameObject emptyMarker;   // optional: outline / "EMPTY" shown while the slot is empty

    Vector3 boxScale = Vector3.one;
    Coroutine pop;

    void Awake()
    {
        if (manager == null) manager = FindFirstObjectByType<CacheManager>();
        if (manager != null) manager.RegisterSlot(this);
        if (boxVisual != null) boxScale = boxVisual.transform.localScale;
        SetEmpty();
    }

    public void SetEmpty()
    {
        if (boxVisual != null) boxVisual.SetActive(false);
        if (emptyMarker != null) emptyMarker.SetActive(true);
    }

    /// <summary>Called by the CacheManager when a block is placed in this slot.</summary>
    public void Show(string addressText)
    {
        if (emptyMarker != null) emptyMarker.SetActive(false);
        if (boxVisual == null) return;

        boxVisual.SetActive(true);
        if (label != null) label.text = addressText;

        if (pop != null) StopCoroutine(pop);
        pop = StartCoroutine(Pop());
    }

    IEnumerator Pop()
    {
        // quick "drop in" so the player notices the change (also plays when a block is replaced)
        Transform t = boxVisual.transform;
        float time = 0f, duration = 0.2f;
        while (time < duration)
        {
            time += Time.deltaTime;
            t.localScale = Vector3.Lerp(boxScale * 0.5f, boxScale, time / duration);
            yield return null;
        }
        t.localScale = boxScale;
        pop = null;
    }
}