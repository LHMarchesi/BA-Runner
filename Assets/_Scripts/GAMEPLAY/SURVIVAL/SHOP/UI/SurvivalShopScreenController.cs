using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Owns the transition between the existing Survival menu and the independent
/// Survival Shop screen. MainMenu_UiHandler remains untouched.
/// </summary>
[DisallowMultipleComponent]
public sealed class SurvivalShopScreenController : MonoBehaviour
{
    [Header("Existing Survival Menu")]
    [SerializeField] private Button shopButton;
    [SerializeField] private GameObject[] menuElementsToHide;

    [Header("Shop Screen")]
    [SerializeField] private GameObject shopScreenRoot;
    [SerializeField] private SurvivalShopUIController shopUI;
    [SerializeField] private bool closeOnEscape = true;

    private readonly Dictionary<GameObject, bool> previousActiveStates =
        new Dictionary<GameObject, bool>();

    private CanvasGroup screenCanvasGroup;
    private RectTransform screenRect;
    private SurvivalShopInteractionFeedback interactionFeedback;
    private bool isOpen;
    private bool isTransitioning;

    private void Awake()
    {
        if (shopButton == null)
            Debug.LogError("[Survival Shop UI] ShopButton reference is missing.", this);
        else
        {
            shopButton.onClick.RemoveListener(OpenShop);
            shopButton.onClick.AddListener(OpenShop);
        }

        if (shopScreenRoot == null)
        {
            Debug.LogError("[Survival Shop UI] Shop screen root is missing.", this);
            return;
        }

        screenRect = shopScreenRoot.transform as RectTransform;
        screenCanvasGroup = shopScreenRoot.GetComponent<CanvasGroup>();
        if (screenCanvasGroup == null)
            screenCanvasGroup = shopScreenRoot.AddComponent<CanvasGroup>();

        interactionFeedback = shopScreenRoot.GetComponent<SurvivalShopInteractionFeedback>();
        shopUI = shopUI != null ? shopUI : shopScreenRoot.GetComponent<SurvivalShopUIController>();
        shopScreenRoot.SetActive(false);
    }

    private void Update()
    {
        if (!closeOnEscape || !isOpen || isTransitioning || !WasCancelPressedThisFrame())
            return;

        CancelShop();
    }

    /// <summary>
    /// Reads cancel input through the project's active Input System package.
    /// Escape closes the Shop on keyboard; the gamepad east face button (B/Circle)
    /// provides the equivalent Cancel action for controllers.
    /// </summary>
    private static bool WasCancelPressedThisFrame()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            return true;

        Gamepad gamepad = Gamepad.current;
        return gamepad != null && gamepad.buttonEast.wasPressedThisFrame;
    }

    private void OnDestroy()
    {
        if (shopButton != null)
            shopButton.onClick.RemoveListener(OpenShop);
    }

    public void OpenShop()
    {
        if (isOpen || isTransitioning || shopScreenRoot == null)
            return;

        // The entry button is hidden immediately by the transition, so play its
        // navigation cue here rather than relying on a pointer callback afterward.
        if (interactionFeedback == null)
            interactionFeedback = shopScreenRoot.GetComponent<SurvivalShopInteractionFeedback>();
        if (interactionFeedback != null)
            interactionFeedback.PlayNavigation();

        CacheAndHideMenuElements();
        shopScreenRoot.SetActive(true);
        isOpen = true;
        isTransitioning = true;

        if (interactionFeedback == null)
            interactionFeedback = shopScreenRoot.GetComponent<SurvivalShopInteractionFeedback>();
        if (shopUI == null)
            shopUI = shopScreenRoot.GetComponent<SurvivalShopUIController>();

        if (shopUI != null)
            shopUI.RefreshAll();
        else
            Debug.LogError("[Survival Shop UI] SurvivalShopUIController was not found on the shop screen.", this);

        if (interactionFeedback != null)
            interactionFeedback.AnimateScreenIn(screenRect, screenCanvasGroup, CompleteOpenTransition);
        else
        {
            if (screenCanvasGroup != null)
            {
                screenCanvasGroup.alpha = 1f;
                screenCanvasGroup.interactable = true;
                screenCanvasGroup.blocksRaycasts = true;
            }
            CompleteOpenTransition();
        }
    }

    public void CloseShop()
    {
        if (!isOpen || isTransitioning)
            return;

        isTransitioning = true;
        if (interactionFeedback != null)
            interactionFeedback.AnimateScreenOut(screenRect, screenCanvasGroup, FinalizeClose);
        else
            FinalizeClose();
    }

    /// <summary>Used by Escape / platform back input. Button navigation plays its own cue.</summary>
    public void CancelShop()
    {
        if (!isOpen || isTransitioning)
            return;

        if (interactionFeedback != null)
            interactionFeedback.PlayNavigation();
        CloseShop();
    }

    private void CompleteOpenTransition()
    {
        isTransitioning = false;
        if (shopUI != null)
        {
            shopUI.RefreshAll();
            shopUI.FocusDefaultSelection();
        }
    }

    private void FinalizeClose()
    {
        if (screenCanvasGroup != null)
        {
            screenCanvasGroup.alpha = 0f;
            screenCanvasGroup.interactable = false;
            screenCanvasGroup.blocksRaycasts = false;
        }

        if (shopScreenRoot != null)
            shopScreenRoot.SetActive(false);

        RestoreMenuElements();
        isOpen = false;
        isTransitioning = false;

        if (shopButton != null && EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(shopButton.gameObject);
    }

    private void CacheAndHideMenuElements()
    {
        previousActiveStates.Clear();

        if (menuElementsToHide == null)
            return;

        for (int i = 0; i < menuElementsToHide.Length; i++)
        {
            GameObject target = menuElementsToHide[i];
            if (target == null || target == shopScreenRoot)
                continue;

            if (!previousActiveStates.ContainsKey(target))
                previousActiveStates.Add(target, target.activeSelf);

            target.SetActive(false);
        }
    }

    private void RestoreMenuElements()
    {
        foreach (KeyValuePair<GameObject, bool> pair in previousActiveStates)
        {
            if (pair.Key != null)
                pair.Key.SetActive(pair.Value);
        }

        previousActiveStates.Clear();
    }
}
