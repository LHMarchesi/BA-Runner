using UnityEngine;

/// <summary>
/// Compatibility component retained for existing scene references.
/// BA RUNNER Mobile uses direct touch interaction; it does not assign or restore
/// EventSystem selection and does not display a keyboard/gamepad navigation cursor.
/// </summary>
[DisallowMultipleComponent]
public class MenuNavigation : MonoBehaviour
{
    [Header("Legacy fields — retained for scene compatibility")]
    [SerializeField] private RectTransform navigationRoot;
    [SerializeField] private RectTransform indicator;
    [SerializeField] private GameObject initialSelected;
    [SerializeField] private AudioClip navigateSound;

    private void Awake()
    {
        if (indicator != null)
            indicator.gameObject.SetActive(false);
    }

    /// <summary>Legacy API retained so existing managers continue to compile.</summary>
    public void AssignButton(GameObject target) { }

    /// <summary>Legacy API retained so existing managers continue to compile.</summary>
    public void AssignButton() { }

    /// <summary>Touch-only UI does not maintain a selected object.</summary>
    public void ClearSelection() { }
}
