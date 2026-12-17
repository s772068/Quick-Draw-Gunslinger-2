using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// Loads the main-menu boards once per page load, before the menu is shown.
/// </summary>
public class LeaderboardCache : MonoBehaviour
{
    public static bool IsReady { get; private set; }
    public static event Action Ready;
    public static event Action<string> BoardChanged;

    private static readonly Dictionary<string, YandexLeaderboards.BoardPage> Pages =
        new Dictionary<string, YandexLeaderboards.BoardPage>();
    private static readonly Dictionary<string, int> Requests = new Dictionary<string, int>();
    private static readonly HashSet<string> FailedLoads = new HashSet<string>();

    // Existing board views keep their cached rows on a network error. A result
    // comparison must distinguish those rows from a fresh rank confirmation.
    internal static bool IsStale(string board) => FailedLoads.Contains(board);

    public static void Refresh(string board, Action finished = null)
    {
        if (HttpLeaderboards.Instance == null)
        {
            finished?.Invoke();
            return;
        }

        Requests.TryGetValue(board, out int previous);
        int request = previous + 1;
        Requests[board] = request;
        HttpLeaderboards.Instance.LoadBoard(board, page =>
        {
            if (Requests[board] == request)
            {
                if (page.Ok)
                    FailedLoads.Remove(board);
                else
                    FailedLoads.Add(board);
                if (page.Ok || !Pages.TryGetValue(board, out var cached) || !cached.Ok)
                    Pages[board] = page;
                BoardChanged?.Invoke(board);
            }
            finished?.Invoke();
        });
    }

    private static bool _bootStarted;
    private const float LoadTimeoutSeconds = 8f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (_bootStarted || IsReady)
            return;

        _bootStarted = true;
        var go = new GameObject("LeaderboardCache");
        DontDestroyOnLoad(go);
        go.AddComponent<LeaderboardCache>();
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")]
    private static extern void HideUnityLoadingBar();
#endif

    private void Start()
    {
        StartCoroutine(Prefetch());
    }

    public static bool TryGet(string board, out YandexLeaderboards.BoardPage page)
    {
        if (string.IsNullOrEmpty(board))
        {
            page = default;
            return false;
        }

        return Pages.TryGetValue(board, out page);
    }

    private IEnumerator Prefetch()
    {
        if (!HttpLeaderboards.OnlineAccessAllowed)
        {
            MarkReady();
            yield break;
        }

        float waitForApi = 0f;
        while (HttpLeaderboards.Instance == null && waitForApi < 2f)
        {
            waitForApi += Time.unscaledDeltaTime;
            yield return null;
        }

        if (HttpLeaderboards.Instance == null)
        {
            Debug.LogWarning("Leaderboards API missing; opening the menu without boards.");
            MarkReady();
            yield break;
        }

        string[] boards =
        {
            LevelSystem.CityBoardId(0),
            LevelSystem.CityBoardId(1),
            LevelSystem.CityBoardId(2),
            HttpLeaderboards.RichestBoard,
            HttpLeaderboards.FastestBoard
        };

        int pending = 0;
        for (int i = 0; i < boards.Length; i++)
        {
            string id = boards[i];
            if (Pages.ContainsKey(id))
                continue;

            pending++;
            Refresh(id, () => pending--);
        }

        float wait = 0f;
        while (pending > 0 && wait < LoadTimeoutSeconds)
        {
            wait += Time.unscaledDeltaTime;
            yield return null;
        }

        if (pending > 0)
            Debug.LogWarning("Leaderboards timed out; opening the menu with what arrived.");

        MarkReady();
    }

    private static void MarkReady()
    {
        if (IsReady)
            return;

        IsReady = true;
        Ready?.Invoke();
        HideLoadingBar();
    }

    private static void HideLoadingBar()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        try
        {
            HideUnityLoadingBar();
        }
        catch (Exception e)
        {
            Debug.LogWarning("HideUnityLoadingBar failed: " + e.Message);
        }
#endif
    }
}
