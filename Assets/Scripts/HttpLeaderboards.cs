using System;
using System.Collections;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Cloudflare Worker leaderboards and persistent delivery of completed city records.
/// </summary>
public class HttpLeaderboards : MonoBehaviour
{
    public const string SureBoard = "sure";
    public const string RichestBoard = "richest";
    public const string FastestBoard = "fastest";
    public const string SteadyBoard = "steady";

    // Keep in sync with VERSION in the Worker. Never reuse an earlier season's queue.
    internal const string Version = "v2";
    private const string BaseUrl = "https://qdg2-leaderboards.s772068.workers.dev/" + Version;

    public static HttpLeaderboards Instance { get; private set; }
    public static event Action<string, bool> DeliveryCompleted;
    internal static event Action<int, ScoreResponse> RunDelivered;

#if UNITY_WEBGL && !UNITY_EDITOR && NEWGROUNDS
    [DllImport("__Internal")]
    private static extern int Newgrounds_OnlineLeaderboardsEnabled();
#endif

    public static bool OnlineAccessAllowed
    {
        get
        {
#if UNITY_WEBGL && !UNITY_EDITOR && NEWGROUNDS
            return Newgrounds_OnlineLeaderboardsEnabled() != 0;
#else
            return true;
#endif
        }
    }

    public static bool SupportsScoreSubmission
    {
        get
        {
#if UNITY_EDITOR
            return false;
#else
            return OnlineAccessAllowed;
#endif
        }
    }

    private static readonly string[] CityBoards = LevelSystem.Cities;
    private static readonly string[] PendingBoards =
        new System.Collections.Generic.List<string>(CityBoards) { FastestBoard }.ToArray();
    private bool _flushing;
    private bool _sendingRun;

    private static string PendingKey(string board) => "QDG2_LeaderboardPending_" + Version + "_" + board;
    private static string ConfirmedKey(string board) => "QDG2_LeaderboardConfirmed_" + Version + "_" + board;

    public static bool HasPendingRecord(string board) =>
        SupportsScoreSubmission && PlayerPrefs.HasKey(PendingKey(board));

    private static void QueueRecord(string board, int score)
    {
        if (PlayerPrefs.GetInt(ConfirmedKey(board), -1) != score)
            PlayerPrefs.SetInt(PendingKey(board), score);
    }

    public static void QueueRun(int score)
    {
        if (!SupportsScoreSubmission || score <= 0 ||
            score <= PlayerPrefs.GetInt(ConfirmedKey(RichestBoard)) ||
            score <= PlayerPrefs.GetInt(PendingKey(RichestBoard)))
            return;

        QueueRecord(RichestBoard, score);
        PlayerPrefs.Save();
    }

    public static void QueueCityClear(int cityIndex)
    {
        if (!OnlineAccessAllowed)
            return;

        QueueSavedRecords(cityIndex);
        PlayerPrefs.Save();
    }

    private static void QueueSavedRecords(int completedCity)
    {
        for (int i = 0; i < CityBoards.Length; i++)
        {
            int best = CityProgress.GetBestDollars(i);
            if (i == completedCity || best > 0)
                QueueRecord(CityBoards[i], best);
        }
        int fastest = CityProgress.GetFastestMs();
        if (fastest >= 0)
            QueueRecord(FastestBoard, fastest);
    }

    private IEnumerator Start()
    {
        if (!SupportsScoreSubmission)
            yield break;

        // Only recover records from this season.
        QueueSavedRecords(completedCity: -1);
        PlayerPrefs.Save();

        while (true)
        {
            FlushPending();
            yield return new WaitForSecondsRealtime(30f);
        }
    }

    public void FlushPending()
    {
        if (!SupportsScoreSubmission || !PlayerIdentity.HasNickname)
            return;
        // The results panel needs the returned rank now, even when city
        // scores are still in flight or waiting for their retry.
        if (!_sendingRun && HasPendingRecord(RichestBoard))
            StartCoroutine(DeliverRun());
        if (!_flushing)
            StartCoroutine(DeliverPending());
    }

    private IEnumerator DeliverRun()
    {
        _sendingRun = true;
        string key = PendingKey(RichestBoard);
        int score;
        do
        {
            score = PlayerPrefs.GetInt(key);
            yield return DeliverRecord(RichestBoard, score, PlayerIdentity.Nickname);
            // A newer record may have arrived while this request was running.
        } while (HasPendingRecord(RichestBoard) && PlayerPrefs.GetInt(key) > score);
        _sendingRun = false;
    }

    private IEnumerator DeliverPending()
    {
        _flushing = true;
        string nick = PlayerIdentity.Nickname;
        foreach (string board in PendingBoards)
        {
            string key = PendingKey(board);
            if (!PlayerPrefs.HasKey(key))
                continue;

            yield return DeliverRecord(board, PlayerPrefs.GetInt(key), nick);
        }
        _flushing = false;
    }

    private IEnumerator DeliverRecord(string board, int score, string nick)
    {
        ScoreResponse response = null;
        yield return PostScore(board, score, nick, result => response = result);
        bool acknowledged = response != null && response.ok;
        if (acknowledged)
        {
            PlayerPrefs.SetInt(ConfirmedKey(board), score);
            if (PlayerPrefs.GetInt(PendingKey(board)) == score)
                PlayerPrefs.DeleteKey(PendingKey(board));
            PlayerPrefs.Save();
        }
        if (board == RichestBoard)
            RunDelivered?.Invoke(score, response);
        if (acknowledged)
            LeaderboardCache.Refresh(board);
        DeliveryCompleted?.Invoke(board, acknowledged);
    }

    [Serializable]
    private class BoardResponse
    {
        public bool ok;
        public int userRank;
        public BoardEntry[] entries;
    }

    [Serializable]
    private class BoardEntry
    {
        public string playerId;
        public string name;
        public int score;
        public int rank;
    }

    [Serializable]
    private class ScoreRequest
    {
        public string playerId;
        public string name;
        public int score;
    }

    [Serializable]
    internal class ScoreResponse
    {
        public bool ok;
        public bool accepted;
        public int best;
        public int rank;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Ensure()
    {
        if (Instance != null)
            return;

        var go = new GameObject("HttpLeaderboards");
        DontDestroyOnLoad(go);
        go.AddComponent<HttpLeaderboards>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    public static string BoardName(LeaderboardKind kind)
    {
        switch (kind)
        {
            case LeaderboardKind.Fastest: return FastestBoard;
            case LeaderboardKind.Steady: return SteadyBoard;
            default: return SureBoard;
        }
    }

    public static LeaderboardKind KindFromBoard(string board)
    {
        if (board == FastestBoard)
            return LeaderboardKind.Fastest;
        if (board == SteadyBoard)
            return LeaderboardKind.Steady;
        return LeaderboardKind.Sure;
    }

    public void Load(LeaderboardKind kind, Action<YandexLeaderboards.BoardPage> callback)
    {
        StartCoroutine(LoadRoutine(BoardName(kind), callback));
    }

    public void LoadBoard(string board, Action<YandexLeaderboards.BoardPage> callback)
    {
        StartCoroutine(LoadRoutine(board, callback));
    }

    public void LoadRank(string board, Action<int> callback)
    {
        StartCoroutine(LoadRoutine(board, page => callback?.Invoke(page.Ok ? page.UserRank : 0)));
    }

    public IEnumerator Submit(string board, int score, string name, Action<bool> completed = null) =>
        PostScore(board, score, name, result => completed?.Invoke(result != null && result.ok));

    private IEnumerator PostScore(string board, int score, string name, Action<ScoreResponse> completed)
    {
        if (!OnlineAccessAllowed)
        {
            completed?.Invoke(null);
            yield break;
        }

        string nick = PlayerIdentity.SanitizeName(name);
        if (string.IsNullOrEmpty(nick))
        {
            Debug.LogWarning("HttpLeaderboards submit skipped: bad name");
            yield break;
        }

        var body = new ScoreRequest
        {
            playerId = PlayerIdentity.PlayerId,
            name = nick,
            score = score
        };

        string url = BaseUrl + "/boards/" + board + "/score";
        byte[] raw = Encoding.UTF8.GetBytes(JsonUtility.ToJson(body));

        using (UnityWebRequest req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
        {
            req.uploadHandler = new UploadHandlerRaw(raw);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = 10;

            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning("HttpLeaderboards submit failed: " + req.error + " " + req.downloadHandler?.text);
                yield break;
            }

            ScoreResponse parsed = null;
            try
            {
                parsed = JsonUtility.FromJson<ScoreResponse>(req.downloadHandler.text);
            }
            catch (Exception e)
            {
                Debug.LogWarning("HttpLeaderboards submit parse: " + e.Message);
            }

            if (parsed == null || !parsed.ok)
                Debug.LogWarning("HttpLeaderboards submit rejected for " + board);
            completed?.Invoke(parsed);
        }
    }

    private IEnumerator LoadRoutine(string board, Action<YandexLeaderboards.BoardPage> callback)
    {
        if (!OnlineAccessAllowed)
        {
            callback?.Invoke(new YandexLeaderboards.BoardPage(false, 0, null));
            yield break;
        }

        string url = BaseUrl + "/boards/" + board + "?playerId=" + UnityWebRequest.EscapeURL(PlayerIdentity.PlayerId);
        using (UnityWebRequest req = UnityWebRequest.Get(url))
        {
            req.timeout = 10;
            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning($"HttpLeaderboards: {board} load failed ({req.result}, HTTP {req.responseCode}): {req.error}");
                callback?.Invoke(new YandexLeaderboards.BoardPage(false, 0, null));
                yield break;
            }

            callback?.Invoke(ParseBoard(req.downloadHandler.text));
        }
    }

    private static YandexLeaderboards.BoardPage ParseBoard(string json)
    {
        if (string.IsNullOrEmpty(json))
            return new YandexLeaderboards.BoardPage(false, 0, null);

        BoardResponse parsed;
        try
        {
            parsed = JsonUtility.FromJson<BoardResponse>(json);
        }
        catch
        {
            return new YandexLeaderboards.BoardPage(false, 0, null);
        }

        if (parsed == null || !parsed.ok)
            return new YandexLeaderboards.BoardPage(false, 0, null);

        BoardEntry[] src = parsed.entries ?? Array.Empty<BoardEntry>();
        var entries = new YandexLeaderboards.Entry[src.Length];
        for (int i = 0; i < src.Length; i++)
        {
            BoardEntry e = src[i];
            entries[i] = new YandexLeaderboards.Entry(
                e != null ? e.rank : 0,
                e != null ? e.name : string.Empty,
                e != null ? e.score : 0,
                string.Empty);
        }

        return new YandexLeaderboards.BoardPage(true, parsed.userRank, entries);
    }
}
