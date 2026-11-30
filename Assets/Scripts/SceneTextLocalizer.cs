using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Pushes Localization Tables strings onto scene labels, including texts laid out by hand.
/// Hint D/P/F and live counters are left alone.
/// </summary>
public static class SceneTextLocalizer
{
    public static void Apply()
    {
        TMP_Text[] labels = Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < labels.Length; i++)
        {
            TMP_Text label = labels[i];
            if (label == null)
                continue;

            string key = KeyFor(label.transform);
            if (string.IsNullOrEmpty(key))
                continue;

            label.text = LocalizationTables.Get(key, LocalizationTables.IsReady ? null : label.text);
        }
    }

    public static void SetButton(Button button, string key)
    {
        if (button == null || string.IsNullOrEmpty(key))
            return;

        TMP_Text tmp = button.GetComponentInChildren<TMP_Text>(true);
        if (tmp != null)
            tmp.text = LocalizationTables.Get(key);
    }

    private static string KeyFor(Transform t)
    {
        if (t.name == "Hint")
            return null;

        if (HasAncestor(t, "RunShopModal"))
        {
            return t.name switch
            {
                "Title" => "shop_title",
                "BalanceText (1)" => "shop_purchase_note",
                "Label" => t.parent?.name switch
                {
                    "Exit" => "return_to_menu",
                    "Map" => "return_to_map",
                    "NextCity" => "next_town",
                    _ => null
                },
                "Name" => t.parent?.name switch
                {
                    "Armor" => "shop_armor",
                    "Gun1" => "shop_worn_colt",
                    "Gun1Upgrade" => "shop_upgrade_worn_colt",
                    "Gun2" => "shop_gunslingers_colt",
                    "Gun2Upgrade" => "shop_upgrade_gunslingers_colt",
                    _ => null
                },
                _ => null
            };
        }

        if (HasAncestor(t, "RunResultModal"))
        {
            bool confirmingAbort = HasAncestor(t, "MiddleLineIfAbort");
            return t.name switch
            {
                "FinalText" => confirmingAbort ? "current_net_worth" : "final_net_worth",
                "Are you sure" => "end_current_run",
                "Placeholder" when t.parent?.name == "InputNickname" => LocalizationTables.Keys.NicknamePlaceholder,
                "Label" => t.parent?.name switch
                {
                    "Continue Run" => LocalizationTables.Keys.Continue,
                    "Exit" => confirmingAbort ? "confirm_abort" : "return_to_menu",
                    "Submit" => LocalizationTables.Keys.SubmitScore,
                    _ => null
                },
                _ => null
            };
        }

        if (t.name == "Title" && HasAncestor(t, "PauseMenu"))
            return "pause";
        if (t.name == "PauseTitle" || t.name == "TitlePause")
            return HasAncestor(t, "ModalAreYouSureAbort") ? "abort_run" : "pause";
        if (t.name == "NextEnemy")
            return HasAncestor(t, "ModalLevelStartPanel") ? "first_target" : "next_target";
        if (t.name == "Text" && t.parent?.name == "EarningsLine")
            return "town_earnings";
        if (t.name == "Placeholder" && t.parent?.name == "InputNickname")
            return LocalizationTables.Keys.NicknamePlaceholder;

        if (t.name == "Title" && HasAncestor(t, "WorldMap"))
            return LocalizationTables.Keys.Towns;
        if (t.name == "Title" && t.parent?.name == "Top panel" && HasAncestor(t, "World map"))
            return "gunslingers_trail";
        if (t.name == "Your Networth" && t.parent?.name == "Balance badge")
            return "your_net_worth";

        switch (t.name)
        {
            case "FastestScore":
            case "SteadyScore":
            case "SureScore":
            case "FastestPlace":
            case "SteadyPlace":
            case "SurePlace":
            case "RoundResult":
            case "Reason":
            case "BoardLabel":
            case "LocalBest":
            case "Rank":
            case "Name":
            case "Score":
            case "EmptyLabel":
                return null;
        }

        Transform parent = t.parent;
        if (parent != null)
        {
            string fromParent = KeyForObjectName(parent.name);
            if (!string.IsNullOrEmpty(fromParent))
                return fromParent;
        }

        if (t.name == "Label" && parent != null && parent.name == "LeaderboardsPanel")
            return LocalizationTables.Keys.LeaderboardsTitle;

        return KeyForObjectName(t.name);
    }

    private static bool HasAncestor(Transform t, string name)
    {
        Transform parent = t.parent;
        while (parent != null)
        {
            if (parent.name == name)
                return true;
            parent = parent.parent;
        }

        return false;
    }

    private static string KeyForObjectName(string name)
    {
        switch (name)
        {
            case "StartBtn": return LocalizationTables.Keys.StartSeries;
            case "Start label": return "menu_start";
            case "Game title": return LocalizationTables.Keys.GameTitle;
            case "Player column heading": return "player_heading";
            case "BestText": return "town_top_result";
            case "SecuredText": return "town_secured";
            case "SubmitBtn": return LocalizationTables.Keys.SubmitScore;
            case "EnemyShotDelay_Debug": return "enemy_shot_delay";
            case "Begin": return LocalizationTables.Keys.MenuBegin;
            case "Training": return LocalizationTables.Keys.MenuTraining;
            case "Ok": return LocalizationTables.Keys.Ok;
            case "Retry": return LocalizationTables.Keys.TrainingRetry;
            case "Ready": return LocalizationTables.Keys.TrainingReady;
            case "Title": return LocalizationTables.Keys.GameTitle;
            case "ReadyLabel": return LocalizationTables.Keys.Ready;
            case "Continue":
            case "PauseContinue": return LocalizationTables.Keys.Continue;
            case "Exit":
            case "ExitBtn":
            case "PauseExit": return LocalizationTables.Keys.Exit;
            case "FinishSeriesBtn": return LocalizationTables.Keys.FinishSeries;
            case "ContinueSeriesBtn": return LocalizationTables.Keys.ContinueSeries;
            case "RestartSeriesBtn": return LocalizationTables.Keys.RestartSeries;
            case "Yes": return LocalizationTables.Keys.Yes;
            case "No": return LocalizationTables.Keys.No;
            case "SureText": return LocalizationTables.Keys.AreYouSure;
            case "SeriesResultText": return LocalizationTables.Keys.SeriesResult;
            case "ScoreText": return LocalizationTables.Keys.ScoreLabel;
            case "PlaceText": return LocalizationTables.Keys.PlaceLabel;
            case "AuthText": return LocalizationTables.Keys.AuthPrompt;
            case "LoginBtn": return LocalizationTables.Keys.AuthLogin;
            case "SkipBtn": return LocalizationTables.Keys.AuthSkip;
            default: return null;
        }
    }
}
