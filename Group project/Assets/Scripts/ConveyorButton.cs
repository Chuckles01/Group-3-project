using UnityEngine;
using Google.XR.Cardboard;

public class ConveyorButton : MonoBehaviour
{
    public BoxConveyor box;
    public CacheManager manager;   // drag GameManager here

    void Update()
    {
        // Mouse click (editor) or Cardboard button (phone)
        bool pressed = Input.GetMouseButtonDown(0) || Api.IsTriggerPressed;
        if (!pressed) return;

        // Shoot a ray from the exact center of the main camera (0.5, 0.5)
        Ray ray = Camera.main.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

        if (Physics.Raycast(ray, out RaycastHit hit) && hit.transform == transform)
        {
            Press();
        }
    }

    void Press()
    {
        // Ignore the press until the current crate has been answered correctly.
        if (manager != null && !manager.NextCrate()) return;

        if (box != null)
        {
            box.ResetToStart();   // put the crate back at the start...
            box.StartMoving();    // ...and send it down the belt
        }
    }
}