mergeIntoSingleFile: true

var BootLoadingLib = {
    HideUnityLoadingBar: function () {
        if (typeof window.hideUnityLoadingBar === "function")
            window.hideUnityLoadingBar();
    },
    Newgrounds_OnlineLeaderboardsEnabled: function () {
        return window.qdg2NewgroundsOnlineLeaderboards === true ? 1 : 0;
    }
};

mergeInto(LibraryManager.library, BootLoadingLib);
