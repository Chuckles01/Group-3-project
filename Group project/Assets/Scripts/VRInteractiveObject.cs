using System.Collections;
using UnityEngine;

public class VRInteractiveObject : MonoBehaviour
{
    [Header("Cache slot (leave Manager empty for non-slot objects)")]
    public CacheManager manager;
    public int setIndex;   // Set0 -> 0, Set1 -> 1
    public int wayIndex;   // Way0 -> 0, Way1 -> 1

    [Header("Feedback")]
    public Color correctColor = Color.green;
    public Color wrongColor = Color.red;
    public float flashSeconds = 0.35f;

    private Renderer objectRenderer;
    private Color originalColor;
    private Coroutine flashRoutine;
    private Vector3 originalScale;

    void Start()
    {
        originalScale = transform.localScale;   // whatever it is in the scene (e.g. 0.5)
        objectRenderer = GetComponent<Renderer>();
        originalColor = objectRenderer.material.color;
    }

    public void OnSelected()
    {
        Debug.Log($"[VRInteractiveObject] {transform.parent?.name}/{name} selected. manager {(manager == null ? "is EMPTY" : "assigned")}, set {setIndex}, way {wayIndex}");

        // Not a cache slot: keep the old behaviour.
        if (manager == null)
        {
            objectRenderer.material.color = Random.ColorHSV();
            Debug.Log(gameObject.name + " was selected!");
            return;
        }

        ClickResult? result = manager.OnSlotClicked(setIndex, wayIndex);
        if (result == null) return;

        if (flashRoutine != null) StopCoroutine(flashRoutine);
        flashRoutine = StartCoroutine(Flash(result == ClickResult.Correct ? correctColor : wrongColor));
    }

    IEnumerator Flash(Color c)
    {
        objectRenderer.material.color = c;
        yield return new WaitForSeconds(flashSeconds);
        objectRenderer.material.color = originalColor;
        flashRoutine = null;
    }

    public void OnGazeEnter()
    {
        transform.localScale = originalScale * 1.1f;
    }

    public void OnGazeExit()
    {
        transform.localScale = originalScale;
    }
}