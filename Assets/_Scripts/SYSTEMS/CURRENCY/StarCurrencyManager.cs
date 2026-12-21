using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Describes the currency claim created for one completed Story Mode level.
/// The wallet is persisted immediately; UI may present the receipt gradually.
/// </summary>
public struct StarLevelRewardReceipt
{
    public string LevelId { get; private set; }
    public int PreviouslyClaimedStars { get; private set; }
    public int CurrentEarnedStars { get; private set; }
    public int AwardedCoins { get; private set; }
    public int BalanceBefore { get; private set; }
    public int BalanceAfter { get; private set; }

    public StarLevelRewardReceipt(
        string levelId,
        int previouslyClaimedStars,
        int currentEarnedStars,
        int awardedCoins,
        int balanceBefore,
        int balanceAfter)
    {
        LevelId = levelId;
        PreviouslyClaimedStars = previouslyClaimedStars;
        CurrentEarnedStars = currentEarnedStars;
        AwardedCoins = awardedCoins;
        BalanceBefore = balanceBefore;
        BalanceAfter = balanceAfter;
    }

    public int NewlyEarnedStars => Mathf.Max(0, CurrentEarnedStars - PreviouslyClaimedStars);
}

/// <summary>
/// Offline star currency wallet. All balance changes go through this class.
/// One coin is awarded for each newly earned star (including star improvements).
/// </summary>
[DefaultExecutionOrder(-10000)]
public sealed class StarCurrencyManager : MonoBehaviour
{
    public static StarCurrencyManager Instance { get; private set; }

    public event Action<int> BalanceChanged;

    public int Balance => Mathf.Max(0, PlayerPrefs.GetInt(BalanceKey, 0));

    private const string BalanceKey = "BA.Currency.Balance.v1";
    private const string ClaimedStarsKey = "BA.Currency.ClaimedStars.v1";
    private const string MigrationKey = "BA.Currency.LegacyMigration.v1";
    private const string TransactionLogKey = "BA.Currency.Transactions.v1";
    private const int MaxBalance = 2000000000;
    private const int MaxTransactions = 100;
    private EventBinding<OnLevelCompletedEvent> levelCompletedBinding;
    private StarLevelRewardReceipt lastLevelReward;
    private bool hasLastLevelReward;

    /// <summary>The most recently processed Story Mode level reward, if any.</summary>
    public bool TryGetLastLevelReward(string levelId, out StarLevelRewardReceipt receipt)
    {
        receipt = lastLevelReward;
        return hasLastLevelReward &&
               !string.IsNullOrWhiteSpace(levelId) &&
               string.Equals(lastLevelReward.LevelId, levelId, StringComparison.Ordinal);
    }

    [Serializable] private sealed class IntEntry { public string id; public int value; }
    [Serializable] private sealed class IntEntryList { public List<IntEntry> entries = new List<IntEntry>(); }
    [Serializable]
    private sealed class Transaction
    {
        public string source;
        public int delta;
        public int balanceAfter;
        public string utc;
    }
    [Serializable] private sealed class TransactionList { public List<Transaction> entries = new List<Transaction>(); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var root = new GameObject("[BA Runner] Star Currency");
        root.AddComponent<StarCurrencyManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        SanitizeStoredData();
        levelCompletedBinding = new EventBinding<OnLevelCompletedEvent>(OnLevelCompleted);
        EventBus<OnLevelCompletedEvent>.Register(levelCompletedBinding);
    }

    private void OnDestroy()
    {
        if (levelCompletedBinding != null)
            EventBus<OnLevelCompletedEvent>.Deregister(levelCompletedBinding);
        if (Instance == this) Instance = null;
    }

    /// <summary>
    /// Converts existing best-star records into the initial wallet exactly once.
    /// The records are copied into claimed stars, so they cannot be paid twice.
    /// Called by ProgressionManager after loading its legacy save.
    /// </summary>
    public static void MigrateLegacyBestStars(IDictionary<string, int> legacyBestStars)
    {
        if (PlayerPrefs.GetInt(MigrationKey, 0) == 1)
            return;

        var claimed = LoadIntDictionary(ClaimedStarsKey);
        long migratedTotal = 0;
        if (legacyBestStars != null)
        {
            foreach (var pair in legacyBestStars)
            {
                if (string.IsNullOrWhiteSpace(pair.Key)) continue;
                int stars = Mathf.Clamp(pair.Value, 0, 5);
                if (stars <= 0) continue;
                int oldClaimed = claimed.TryGetValue(pair.Key, out int old) ? Mathf.Clamp(old, 0, 5) : 0;
                if (stars > oldClaimed)
                {
                    migratedTotal += stars - oldClaimed;
                    claimed[pair.Key] = stars;
                }
            }
        }

        int currentBalance = Mathf.Clamp(PlayerPrefs.GetInt(BalanceKey, 0), 0, MaxBalance);
        int safeMigration = (int)Math.Min(migratedTotal, MaxBalance - (long)currentBalance);
        PlayerPrefs.SetInt(BalanceKey, currentBalance + safeMigration);
        SaveIntDictionary(ClaimedStarsKey, claimed);
        AppendTransaction("Legacy best-star migration", safeMigration, currentBalance + safeMigration);
        PlayerPrefs.SetInt(MigrationKey, 1);
        PlayerPrefs.Save();
        Debug.Log($"[Currency] Migración completada: +{safeMigration} monedas desde récords anteriores.");
    }

    private void OnLevelCompleted(OnLevelCompletedEvent result)
    {
        hasLastLevelReward = false;

        if (ProgressionManager.Instance == null || ProgressionManager.Instance.CurrentLevel == null)
        {
            Debug.LogWarning("[Currency] No se pudo identificar el nivel completado; no se acreditaron monedas.");
            return;
        }

        // Wallet rewards belong to the original Story campaign only.
        // NG+ has independent violet records and must not mint another set of stars.
        if (ProgressionManager.Instance.IsNewGamePlusActive)
        {
            Debug.Log("[Currency] Recompensa omitida: New Game+ no concede moneda de Story Mode.");
            return;
        }

        string levelId = ProgressionManager.Instance.CurrentLevel.LevelID;
        TryClaimLevelStars(levelId, result.stars);
    }

    /// <summary>Credits only the increase over the highest star count already claimed for this level.</summary>
    public bool TryClaimLevelStars(string levelId, int earnedStars)
    {
        hasLastLevelReward = false;

        // Currency is earned only through Story Mode. NG+ stars are a separate
        // mastery track and must never create additional wallet currency.
        if (ProgressionManager.Instance != null && ProgressionManager.Instance.IsNewGamePlusActive)
        {
            Debug.Log("[Currency] TryClaimLevelStars ignored during New Game+.");
            return false;
        }

        if (string.IsNullOrWhiteSpace(levelId) || earnedStars < 1 || earnedStars > 5)
            return false;

        var claimed = LoadIntDictionary(ClaimedStarsKey);
        int previouslyClaimed = claimed.TryGetValue(levelId, out int previous)
            ? Mathf.Clamp(previous, 0, 5)
            : 0;
        int reward = Mathf.Max(0, earnedStars - previouslyClaimed);
        int balance = Balance;

        if (reward <= 0)
        {
            // A receipt is still created so the victory UI knows these stars
            // were already owned and must not replay their reward animation.
            lastLevelReward = new StarLevelRewardReceipt(
                levelId, previouslyClaimed, earnedStars, 0, balance, balance);
            hasLastLevelReward = true;
            return false;
        }

        if (balance > MaxBalance - reward)
        {
            Debug.LogWarning("[Currency] Saldo máximo alcanzado; recompensa omitida.");
            lastLevelReward = new StarLevelRewardReceipt(
                levelId, previouslyClaimed, earnedStars, 0, balance, balance);
            hasLastLevelReward = true;
            return false;
        }

        int newBalance = balance + reward;

        // Persist the final claim and wallet atomically before the visual sequence.
        // If the app closes during the animation, the reward cannot be claimed twice.
        claimed[levelId] = Mathf.Max(previouslyClaimed, earnedStars);
        SaveIntDictionary(ClaimedStarsKey, claimed);
        PlayerPrefs.SetInt(BalanceKey, newBalance);
        AppendTransaction("Level: " + levelId, reward, newBalance);
        PlayerPrefs.Save();

        lastLevelReward = new StarLevelRewardReceipt(
            levelId, previouslyClaimed, earnedStars, reward, balance, newBalance);
        hasLastLevelReward = true;

        BalanceChanged?.Invoke(newBalance);
        Debug.Log($"[Currency] +{reward} moneda(s) por {levelId}. Saldo: {newBalance}.");
        return true;
    }

    public bool TrySpend(int amount, string reason = "Purchase")
    {
        if (amount <= 0 || amount > MaxBalance) return false;
        int balance = Balance;
        if (balance < amount) return false;
        PlayerPrefs.SetInt(BalanceKey, balance - amount);
        AppendTransaction(string.IsNullOrWhiteSpace(reason) ? "Purchase" : reason, -amount, balance - amount);
        PlayerPrefs.Save();
        BalanceChanged?.Invoke(balance - amount);
        return true;
    }

    /// <summary>Intentionally does not clear claimed stars; progression resets cannot be used to farm currency.</summary>
    public void ResetWalletForNewProfile()
    {
        PlayerPrefs.SetInt(BalanceKey, 0);
        PlayerPrefs.DeleteKey(ClaimedStarsKey);
        PlayerPrefs.DeleteKey(TransactionLogKey);
        PlayerPrefs.SetInt(MigrationKey, 1); // do not re-migrate old records after an intentional full reset
        PlayerPrefs.Save();
        BalanceChanged?.Invoke(0);
    }

    public IReadOnlyList<string> GetRecentTransactions()
    {
        var data = LoadTransactions();
        var result = new List<string>();
        foreach (var item in data.entries)
            result.Add($"{item.utc} | {item.source} | {item.delta:+#;-#;0} | saldo {item.balanceAfter}");
        return result.AsReadOnly();
    }

    private void SanitizeStoredData()
    {
        int balance = PlayerPrefs.GetInt(BalanceKey, 0);
        int sanitized = Mathf.Clamp(balance, 0, MaxBalance);
        if (sanitized != balance) PlayerPrefs.SetInt(BalanceKey, sanitized);
        var claimed = LoadIntDictionary(ClaimedStarsKey);
        foreach (var key in new List<string>(claimed.Keys))
            claimed[key] = Mathf.Clamp(claimed[key], 0, 5);
        SaveIntDictionary(ClaimedStarsKey, claimed);
        PlayerPrefs.Save();
    }

    private static Dictionary<string, int> LoadIntDictionary(string key)
    {
        var result = new Dictionary<string, int>();
        if (!PlayerPrefs.HasKey(key)) return result;
        try
        {
            var wrapper = JsonUtility.FromJson<IntEntryList>(PlayerPrefs.GetString(key, ""));
            if (wrapper?.entries == null) return result;
            foreach (var entry in wrapper.entries)
                if (entry != null && !string.IsNullOrWhiteSpace(entry.id))
                    result[entry.id] = Mathf.Clamp(entry.value, 0, 5);
        }
        catch (Exception ex) { Debug.LogWarning("[Currency] Datos de estrellas reclamadas inválidos: " + ex.Message); }
        return result;
    }

    private static void SaveIntDictionary(string key, Dictionary<string, int> values)
    {
        var wrapper = new IntEntryList();
        foreach (var pair in values) wrapper.entries.Add(new IntEntry { id = pair.Key, value = pair.Value });
        PlayerPrefs.SetString(key, JsonUtility.ToJson(wrapper));
    }

    private static TransactionList LoadTransactions()
    {
        try
        {
            var loaded = JsonUtility.FromJson<TransactionList>(PlayerPrefs.GetString(TransactionLogKey, ""));
            return loaded ?? new TransactionList();
        }
        catch { return new TransactionList(); }
    }

    private static void AppendTransaction(string source, int delta, int balanceAfter)
    {
        if (delta == 0) return;
        var log = LoadTransactions();
        log.entries.Add(new Transaction { source = source, delta = delta, balanceAfter = balanceAfter, utc = DateTime.UtcNow.ToString("o") });
        while (log.entries.Count > MaxTransactions) log.entries.RemoveAt(0);
        PlayerPrefs.SetString(TransactionLogKey, JsonUtility.ToJson(log));
    }
}
