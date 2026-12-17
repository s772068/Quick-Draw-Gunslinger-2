using UnityEngine;

public class RoundDefinition : MonoBehaviour
{
    public string enemyId = "bungler";
    public string enemyNameEn = "Bungler";
    public string enemyNameRu = "Недотёпа";
    public Sprite enemySprite;
    public Sprite enemyShotSprite;
    [Tooltip("Flash position on the action sprite, from the bottom left.")]
    public Vector2 flashPosition = new Vector2(.5f, .5f);
    [Tooltip("Named leader with companions positioned around the centre.")]
    public bool gangLeader;
    [Tooltip("Breakable cover over the lower half of the leader.")]
    public Sprite coverSprite;
    [Range(1, 3)] public int lives = 1;
    [Tooltip("Additional opponents in order. Only their character and lives are used.")]
    public RoundDefinition[] companions;
    [Tooltip("X in seconds. Opening shots before X are harmless. Normal miss chance starts at X.")]
    public float enemyReactionTime = 2.2f;
    [Range(0f, 1f)] public float enemyMissChance = 0.25f;
    [HideInInspector, Min(0)] public int guaranteedOpeningMisses; // Legacy scene data. The safe period is now time-based.

    public float EnemyReactionTime => Mathf.Max(0.2f, enemyReactionTime);

    public int GetDifficult(Vector2 reshotDelayRange)
    {
        float missChance = Mathf.Clamp01(enemyMissChance);
        if (missChance >= 1f)
            return 0;

        // A geometric sequence of shots has p / (1 - p) misses before the first hit.
        float meanReshotDelay = (reshotDelayRange.x + reshotDelayRange.y) * 0.5f;
        float meanMisses = missChance / (1f - missChance);
        float meanTimeToHit = EnemyReactionTime + meanReshotDelay * meanMisses;
        return Mathf.RoundToInt(100f / meanTimeToHit);
    }

    public string LocalizedEnemyName =>
        LocalizationTables.Get("enemy_" + enemyId, LocalizationTables.IsRussian ? enemyNameRu : enemyNameEn);
}
