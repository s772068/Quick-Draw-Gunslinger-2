using UnityEngine;

/// <summary>
/// GDD 0.4: keep Direction bottom-right, Direction top-left, and Crossfire center colinear
/// by rotating PlayerGun. Does not touch shake/recoil parameters.
/// </summary>
[ExecuteAlways]
public class PlayerGunAim : MonoBehaviour
{
    [SerializeField] private RectTransform playerGun;
    [SerializeField] private RectTransform direction;
    [SerializeField] private RectTransform crossfire;
    [SerializeField] private bool aimWhenCrossfireVisible = true;

    private readonly Vector3[] _corners = new Vector3[4];
    private Quaternion _restLocalRotation;
    private bool _hasRest;
    private bool _aiming;
    private bool _frozen;

    private void Awake()
    {
        AutoFindIfNeeded();
        CaptureRest();
    }

    private void OnEnable()
    {
        AutoFindIfNeeded();
        CaptureRest();
    }

    private void LateUpdate()
    {
        if (_frozen)
            return;

        if (playerGun == null || direction == null || crossfire == null)
            return;

        bool shouldAim = _aiming;
        if (aimWhenCrossfireVisible)
            shouldAim = shouldAim || (crossfire.gameObject.activeInHierarchy && playerGun.gameObject.activeInHierarchy);

        if (!shouldAim)
        {
            if (_hasRest)
                playerGun.localRotation = _restLocalRotation;
            return;
        }

        AlignToCrossfire();
    }

    public void SetAiming(bool aiming)
    {
        _aiming = aiming;
        if (!aiming && !_frozen && _hasRest && playerGun != null)
            playerGun.localRotation = _restLocalRotation;
    }

    public void Freeze()
    {
        _frozen = true;
    }

    public void Unfreeze()
    {
        _frozen = false;
    }

    public void CaptureRestPose()
    {
        CaptureRest();
    }

    public void Configure(RectTransform gun, RectTransform dir, RectTransform cf)
    {
        if (gun != null)
            playerGun = gun;
        if (dir != null)
            direction = dir;
        if (cf != null)
            crossfire = cf;
        CaptureRest();
    }

    private void CaptureRest()
    {
        if (playerGun == null)
            return;
        _restLocalRotation = playerGun.localRotation;
        _hasRest = true;
    }

    private void AutoFindIfNeeded()
    {
        if (playerGun == null)
            playerGun = GetComponent<RectTransform>();

        if (direction == null && playerGun != null)
        {
            var t = playerGun.Find("Direction");
            if (t != null)
                direction = t as RectTransform;
        }
    }

    private void AlignToCrossfire()
    {
        direction.GetWorldCorners(_corners);
        Vector2 axis = _corners[1] - _corners[3]; // BR to TL
        Vector2 toCenter = crossfire.position - playerGun.position;
        if (axis.sqrMagnitude < .0001f || toCenter.sqrMagnitude < .0001f)
            return;

        // The signed distance from the pivot to the Direction line is
        // invariant under rotation. Solve once about that fixed pivot.
        axis.Normalize();
        Vector2 corner = _corners[1] - playerGun.position;
        float offset = axis.x * corner.y - axis.y * corner.x;
        float correction = Mathf.Asin(Mathf.Clamp(offset / toCenter.magnitude, -1f, 1f));
        float angle = Mathf.Atan2(axis.x * toCenter.y - axis.y * toCenter.x, Vector2.Dot(axis, toCenter));
        float delta = (angle - correction) * Mathf.Rad2Deg;
        if (Mathf.Abs(delta) >= .01f)
            playerGun.Rotate(0f, 0f, delta, Space.World);
    }
}
