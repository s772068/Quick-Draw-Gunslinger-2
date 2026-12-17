using UnityEngine;

/// <summary>
/// Inspector settings for one gun. Lives on a child of the Guns root.
/// </summary>
public class GunDefinition : MonoBehaviour
{
    [Header("Aim path")]
    [Tooltip("Radius of the crosshair path around the enemy (UI units).")]
    public float aimRadius = 300f;

    [Tooltip("Time from Pull to the second pass (single pass for the lesson).")]
    public Vector2 timeToMiddleRange = new Vector2(2f, 3f);

    [Header("Crossfire shake")]
    [Tooltip("How far the crosshair wobbles sideways from the path (UI units).")]
    public float crossfireShakeIntensity = 50f;

    [Tooltip("How many full side-to-side cycles per second.")]
    public float crossfireShakeFrequency = 3f;

    [Header("Miss bounce")]
    [Tooltip("How far the crosshair bounces up on a player miss (UI units).")]
    public float missBounceUp = 40f;

    [Tooltip("Duration of the miss bounce-up (seconds).")]
    public float missBounceDuration = 0.12f;

    [Tooltip("Duration returning from the miss bounce to the path (seconds).")]
    public float missToMidDuration = 0.25f;

    [Header("First-person presentation")]
    public Sprite extendedSprite;
    [Tooltip("Small equipment icon shown in the duel HUD.")]
    public Sprite badge;

    [Header("Duel")]
    [Min(0), Tooltip("Zero allows continuous fire.")] public int shotsPerPull = 1;
    [Min(0)] public float areaRadius;
    public float gunShakeAmount = 6f;
    public float gunShakeDuration = 0.18f;
    public float gunRecoilAmount = 28f;
    public float gunRecoilDuration = 0.2f;
    public AudioClip drawSound;
    public AudioClip pullSound;
    public AudioClip fireSound;
}
