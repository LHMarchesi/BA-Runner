using System;
using DG.Tweening;
using TMPro;
using UnityEngine;

/// <summary>
/// Displays the shared offline Star Currency balance.
/// Add one instance to each UI screen that should show the wallet
/// (for example Level Mode, Survival, the Level Selector or Main Menu).
/// This component only displays the balance; it never grants or spends currency.
/// </summary>
[DisallowMultipleComponent]
public sealed class StarCurrencyHUD : MonoBehaviour
{
    [Header("Display")]
    [SerializeField] private TMP_Text balanceText;
    [SerializeField] private string textFormat = "COINS: {0:N0}";
    [SerializeField] private Transform counterPunchTarget;
    [SerializeField, Min(0f)] private float counterPunchStrength = 0.14f;

    private StarCurrencyManager subscribedManager;
    private int displayedBalance;
    private bool rewardPresentationActive;
    private Tween activeBalanceTween;
    private bool hasWarnedMissingManager;

    private void Awake()
    {
        ResolveTextReference();
    }

    private void OnEnable()
    {
        AttachToWallet();
        Refresh();
    }

    private void Start()
    {
        // Retry once after scene startup in case this component enabled before
        // the persistent wallet finished bootstrapping.
        AttachToWallet();
        Refresh();
    }

    private void OnDisable()
    {
        EndRewardPresentation();
        DetachFromWallet();
    }

    private void ResolveTextReference()
    {
        if (balanceText != null)
            return;

        balanceText = GetComponent<TMP_Text>();
        if (balanceText == null)
            balanceText = GetComponentInChildren<TMP_Text>(true);

        if (balanceText == null)
        {
            Debug.LogError(
                "[Currency HUD] No TMP text assigned. Assign Balance Text in the Inspector or place this component on a TMP object.",
                this);
        }
    }

    private void AttachToWallet()
    {
        StarCurrencyManager wallet = StarCurrencyManager.Instance;
        if (wallet == subscribedManager)
            return;

        DetachFromWallet();
        subscribedManager = wallet;

        if (subscribedManager != null)
        {
            subscribedManager.BalanceChanged += OnBalanceChanged;
            hasWarnedMissingManager = false;
        }
        else if (!hasWarnedMissingManager)
        {
            Debug.LogWarning(
                "[Currency HUD] StarCurrencyManager.Instance is not available yet. The HUD will retry during Start/Refresh.",
                this);
            hasWarnedMissingManager = true;
        }
    }

    private void DetachFromWallet()
    {
        if (subscribedManager != null)
            subscribedManager.BalanceChanged -= OnBalanceChanged;

        subscribedManager = null;
    }

    private void OnBalanceChanged(int newBalance)
    {
        // The wallet has already saved the final balance. Gameplay_UIHandler
        // temporarily presents the previous balance and advances it one coin
        // per newly revealed star. Outside that sequence, update immediately.
        if (!rewardPresentationActive)
            ApplyBalance(newBalance);
    }

    /// <summary>Refreshes the visible balance. Safe to call from other UI scripts.</summary>
    public void Refresh()
    {
        ResolveTextReference();
        if (balanceText == null || rewardPresentationActive)
            return;

        AttachToWallet();
        int balance = subscribedManager != null
            ? subscribedManager.Balance
            : 0;

        ApplyBalance(balance);
    }

    /// <summary>
    /// Begins a visual-only reward presentation from the pre-reward balance.
    /// The real wallet is already persisted at its final value.
    /// </summary>
    public void BeginRewardPresentation(int startingBalance)
    {
        ResolveTextReference();
        AttachToWallet();
        if (activeBalanceTween != null && activeBalanceTween.IsActive())
            activeBalanceTween.Kill();

        rewardPresentationActive = true;
        displayedBalance = Mathf.Max(0, startingBalance);
        ApplyBalance(displayedBalance);

        Transform punchTarget = ResolvePunchTarget();
        if (punchTarget != null)
            punchTarget.localScale = Vector3.one;
    }

    /// <summary>
    /// Creates one synchronized +1 coin count-up and counter punch.
    /// The returned unscaled DOTween sequence can be joined to a star reveal.
    /// </summary>
    public Sequence CreateRewardStepTween(int targetBalance, float duration)
    {
        ResolveTextReference();
        Sequence sequence = DOTween.Sequence().SetUpdate(true);
        if (balanceText == null)
            return sequence;

        int safeTarget = Mathf.Max(displayedBalance, targetBalance);
        float safeDuration = Mathf.Max(0.01f, duration);

        activeBalanceTween = DOTween.To(
                () => displayedBalance,
                value =>
                {
                    displayedBalance = value;
                    ApplyBalance(value);
                },
                safeTarget,
                safeDuration)
            .SetEase(Ease.OutCubic)
            .SetUpdate(true);

        sequence.Join(activeBalanceTween);

        Transform punchTarget = ResolvePunchTarget();
        if (punchTarget != null && counterPunchStrength > 0f)
        {
            sequence.Join(
                punchTarget.DOPunchScale(
                    Vector3.one * counterPunchStrength,
                    safeDuration,
                    8,
                    0.82f).SetUpdate(true));
        }

        return sequence;
    }

    /// <summary>Ends the visual sequence and reconciles the text with the real wallet.</summary>
    public void EndRewardPresentation()
    {
        if (activeBalanceTween != null && activeBalanceTween.IsActive())
            activeBalanceTween.Kill();
        activeBalanceTween = null;
        rewardPresentationActive = false;

        int finalBalance = subscribedManager != null
            ? subscribedManager.Balance
            : (StarCurrencyManager.Instance != null ? StarCurrencyManager.Instance.Balance : displayedBalance);
        ApplyBalance(finalBalance);

        Transform punchTarget = ResolvePunchTarget();
        if (punchTarget != null)
            punchTarget.localScale = Vector3.one;
    }

    private Transform ResolvePunchTarget()
    {
        if (counterPunchTarget != null)
            return counterPunchTarget;
        return balanceText != null ? balanceText.transform : null;
    }

    private void ApplyBalance(int balance)
    {
        displayedBalance = Mathf.Max(0, balance);
        if (balanceText == null)
            return;

        string safeFormat = string.IsNullOrWhiteSpace(textFormat)
            ? "{0:N0}"
            : textFormat;

        try
        {
            balanceText.text = string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                safeFormat,
                Mathf.Max(0, balance));
        }
        catch (FormatException)
        {
            balanceText.text = Mathf.Max(0, balance).ToString("N0");
            Debug.LogWarning(
                "[Currency HUD] Invalid Text Format. Falling back to the numeric balance.",
                this);
        }
    }
}
