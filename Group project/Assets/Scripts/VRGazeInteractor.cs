using UnityEngine;
using Google.XR.Cardboard;

public class VRGazeInteractor : MonoBehaviour
{
    public float interactionDistance = 10f;

    private VRInteractiveObject currentObject;

    void Update()
    {
        Ray ray = new Ray(
            transform.position,
            transform.forward
        );

        RaycastHit hit;

        VRInteractiveObject newObject = null;

        if (Physics.Raycast(ray, out hit, interactionDistance))
        {
            newObject =
                hit.collider.GetComponentInParent<VRInteractiveObject>();
        }

        if (newObject != currentObject)
        {
            if (currentObject != null)
            {
                currentObject.OnGazeExit();
            }

            currentObject = newObject;

            if (currentObject != null)
            {
                currentObject.OnGazeEnter();
            }
        }

        bool triggered = Api.IsTriggerPressed;
#if UNITY_EDITOR
        triggered |= Input.GetMouseButtonDown(0);   // editor-only: left click acts as the Cardboard button
#endif

        if (currentObject != null && triggered)
        {
            currentObject.OnSelected();
        }
    }
}