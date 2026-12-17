using UnityEngine;

/// <summary>
/// Local progression: unlocks, city records, best completed run, stars and fastest hand.
/// </summary>
public static class CityProgress
{
#if UNITY_EDITOR
    private const string ProgressPrefix = "QDG2_EditorPlay_";
#else
    private const string ProgressPrefix = "QDG2_";
#endif
    private const string UnlockKey = ProgressPrefix + "UnlockCity";
    private const string SeasonPrefix = ProgressPrefix + HttpLeaderboards.Version + "_";
    private const string BestPrefix = SeasonPrefix + "Best_";
    private const string StarsPrefix = ProgressPrefix + "Stars_";
    private const string FastestKey = SeasonPrefix + "FastestMs";

#if UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetEditorProgress()
    {
        PlayerPrefs.DeleteKey(UnlockKey);
        PlayerPrefs.DeleteKey(FastestKey);
        PlayerPrefs.DeleteKey(RichestKey);
        for (int city = 0; city <= WorldRun.LastCity; city++)
        {
            PlayerPrefs.DeleteKey(BestPrefix + city);
            PlayerPrefs.DeleteKey(StarsPrefix + city);
        }
    }
#endif

    public static int HighestUnlockedCity
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt(UnlockKey, 0), 0, WorldRun.LastCity);
        private set => PlayerPrefs.SetInt(UnlockKey, value);
    }

    public static bool IsUnlocked(int cityIndex) => cityIndex <= HighestUnlockedCity;

    public static int GetBestDollars(int cityIndex) => PlayerPrefs.GetInt(BestPrefix + cityIndex, 0);

    public static int GetStars(int cityIndex) => PlayerPrefs.GetInt(StarsPrefix + cityIndex, 0);

    public static int GetFastestMs()
    {
        int v = PlayerPrefs.GetInt(FastestKey, -1);
        return v;
    }

    private const string RichestKey = SeasonPrefix + "BestRun";

    // Legacy values remain available for permanent progress, never for submission.
    public static int LifetimeBestRun => Mathf.Max(BestRun, PlayerPrefs.GetInt(ProgressPrefix + "BestRun"));
    public static bool HasClearedCity(int city) =>
        GetBestDollars(city) > 0 || PlayerPrefs.GetInt(ProgressPrefix + "Best_" + city) > 0;

    public static int BestRun => PlayerPrefs.GetInt(RichestKey, 0);

    public static void RecordRun(int netWorth)
    {
        if (netWorth > BestRun)
            PlayerPrefs.SetInt(RichestKey, netWorth);
        PlayerPrefs.Save();
    }

    public static void CommitCityClear(int cityIndex, int totalDollars, int stars, float bestFactTimeSeconds)
    {
        int prevBest = GetBestDollars(cityIndex);
        if (totalDollars > prevBest)
            PlayerPrefs.SetInt(BestPrefix + cityIndex, totalDollars);

        int prevStars = GetStars(cityIndex);
        if (stars > prevStars)
            PlayerPrefs.SetInt(StarsPrefix + cityIndex, stars);

        // No reaction time was measured if the city ended before the first bell.
        if (bestFactTimeSeconds > 0f && bestFactTimeSeconds < float.MaxValue)
        {
            int ms = Mathf.RoundToInt(bestFactTimeSeconds * 1000f);
            int prevFast = GetFastestMs();
            if (prevFast < 0 || ms < prevFast)
                PlayerPrefs.SetInt(FastestKey, ms);
        }

        if (cityIndex >= HighestUnlockedCity && cityIndex < WorldRun.LastCity)
            HighestUnlockedCity = cityIndex + 1;

#if !UNITY_EDITOR
        HttpLeaderboards.QueueCityClear(cityIndex);
#endif
    }
}

internal static class WorldRun
{
    internal enum Stage { Menu, Map, Duel, Shop, Result, Range }
    internal enum Item { BaseUpgrade, NewGun, NewUpgrade, Armor, Twin, Eagle, Storm, Worn, Feint }

    internal const int LastCity = 11;
    internal static Stage Current { get; set; }
    internal static int City { get; private set; }
    internal static int SecuredCities { get; private set; }
    internal static bool CanReopenShop => Current == Stage.Map && SecuredCities > 0 && City == SecuredCities;
    internal static int PendingChapter { get; private set; }
    private static bool falconSpent;
    internal static bool FalconEquipped => Current == Stage.Duel && Equipped == Item.Eagle;
    internal static bool FalconCharged => FalconEquipped && !falconSpent;
    internal static void ReadChapter() => PendingChapter = 0;
    internal static int NetWorth { get; private set; }
    internal static int PreviousBest { get; private set; }
    internal static int GangOffset { get; private set; }
    internal static int LostToGang { get; set; } = -1;
    internal static string LostToLeader { get; set; }
    internal static bool Defeated { get; private set; }
    // The result view lives in MainMenu, after the duel scene has been unloaded.
    internal static bool FalseStart { get; private set; }
    internal static bool MissHintShown { get; set; }
    internal static int LostDollars { get; private set; }
    internal static string OpponentId { get; private set; }
    internal static Sprite Opponent { get; private set; }
    internal static Sprite Scenery { get; private set; }
    private static readonly System.Collections.Generic.HashSet<Item> Inventory = new();
    internal static Item Equipped { get; private set; } = Item.Worn;
    internal static bool IsGun(Item item) =>
        item is Item.Worn or Item.Twin or Item.Eagle or Item.Storm or Item.NewGun;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        Current = Stage.Menu;
        GangOffset = Random.Range(0, 64);
    }

    internal static void Begin(int city = 0)
    {
        City = SecuredCities = city;
        NetWorth = 0;
        GangOffset = (GangOffset + 17) % 64;
        LostToGang = -1;
        LostToLeader = null;
        Inventory.Clear();
        PendingChapter = 0;
        falconSpent = false;
        Equipped = Item.Worn;
        Defeated = false;
        FalseStart = false;
        MissHintShown = false;
        LostDollars = 0;
        OpponentId = null;
        ClearResultArt();
        Current = Stage.Map;
    }

    internal static void ClearResultArt()
    {
        Opponent = null;
        Scenery = null;
    }

    internal static void Lose(int dollars, bool early, RoundDefinition opponent, Sprite background)
    {
        LostDollars = dollars;
        FalseStart = early;
        OpponentId = opponent != null ? opponent.enemyId : null;
        Opponent = opponent != null ? opponent.enemySprite : null;
        Scenery = background;
        Finish(defeated: true);
    }

    internal static void CompleteCity(int dollars)
    {
        NetWorth += dollars;
        SecuredCities = City + 1;
        PendingChapter = SecuredCities % 2 == 0 ? SecuredCities : 0;
        falconSpent = false;
        if (SecuredCities == 6)
        {
            Inventory.Add(Item.Eagle);
            Equipped = Item.Eagle;
        }
        if (City == LastCity)
            Finish();
        else
        {
            City++;
            Current = Stage.Map;
        }
    }

    internal static void Finish(bool defeated = false)
    {
        Defeated = defeated;
        Current = Stage.Result;
        PreviousBest = CityProgress.BestRun;
        CityProgress.RecordRun(NetWorth);
    }

    internal static bool HasItem(Item item) => item == Item.Worn || Inventory.Contains(item);

    internal static int Price(Item item) => item switch
    {
        Item.Armor => 300,
        Item.Feint => 150,
        Item.BaseUpgrade => 450,
        Item.Twin => 850,
        Item.Storm => 1850,
        Item.NewGun => 3400,
        Item.NewUpgrade => 1150,
        _ => 0
    };

    internal static bool CanBuy(Item item) => Current == Stage.Shop && Price(item) > 0 &&
        NetWorth >= Price(item) && !HasItem(item) && (item != Item.NewUpgrade || HasItem(Item.NewGun));

    internal static void Buy(Item item)
    {
        if (CanBuy(item))
        {
            NetWorth -= Price(item);
            Inventory.Add(item);
        }
        if (Current == Stage.Shop && HasItem(item) && IsGun(item))
            Equipped = item;
    }

    internal static bool HasArmorCharge => Current == Stage.Duel && HasItem(Item.Armor);
    internal static bool HasFeint => Current == Stage.Duel && HasItem(Item.Feint);
    internal static bool UseFeint() => HasFeint && Inventory.Remove(Item.Feint);

    internal static bool TryAbsorbHit()
    {
        // Spend the renewable charge first. A purchased vest carries over.
        if (FalconCharged)
        {
            falconSpent = true;
            return true;
        }
        if (!HasArmorCharge)
            return false;

        Inventory.Remove(Item.Armor);
        return true;
    }
}

/// <summary>
/// In-memory run for one city (5 rounds). Burned on lose/abort.
/// </summary>
public class CityRun
{
    public int CityIndex { get; private set; }
    public int RoundNumber { get; private set; } = 1;
    public int RunDollars { get; private set; }
    public int LastRoundDollars { get; private set; }
    public float LastFactTime { get; private set; }
    public float BestFactTime { get; private set; } = float.MaxValue;
    public bool Active { get; private set; }

    public void Begin(int cityIndex)
    {
        CityIndex = cityIndex;
        RoundNumber = 1;
        RunDollars = 0;
        LastRoundDollars = 0;
        LastFactTime = 0f;
        BestFactTime = float.MaxValue;
        Active = true;
    }

    public void Restore(int cityIndex, int roundNumber, int runDollars, float bestFactTime)
    {
        CityIndex = Mathf.Clamp(cityIndex, 0, WorldRun.LastCity);
        RoundNumber = Mathf.Clamp(roundNumber, 1, 5);
        RunDollars = Mathf.Max(0, runDollars);
        LastRoundDollars = 0;
        LastFactTime = 0f;
        BestFactTime = bestFactTime > 0f ? bestFactTime : float.MaxValue;
        Active = true;
    }

    public void Clear()
    {
        Active = false;
        RoundNumber = 1;
        RunDollars = 0;
        LastRoundDollars = 0;
        LastFactTime = 0f;
        BestFactTime = float.MaxValue;
    }

    public void RegisterWin(float factTimeSeconds, int dollars)
    {
        LastFactTime = Mathf.Max(0f, factTimeSeconds);
        if (LastFactTime < BestFactTime)
            BestFactTime = LastFactTime;
        LastRoundDollars = Mathf.Max(0, dollars);
        RunDollars += LastRoundDollars;
    }

    public void AdvanceRound()
    {
        RoundNumber = Mathf.Min(5, RoundNumber + 1);
    }

    public bool IsFinalRound => RoundNumber >= 5;
}
