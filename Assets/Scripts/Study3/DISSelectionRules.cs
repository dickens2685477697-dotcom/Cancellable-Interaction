using System;
using UnityEngine;

[Serializable]
public sealed class DISDirectionParameters
{
    [Tooltip("Use the horizontal direction toward the user instead of the world axis below.")]
    public bool useTowardUser;
    [Tooltip("World space axis for the cancellation cone. The default is world -Z.")]
    public Vector3 worldAxis = Vector3.back;
    [Range(0f, 180f)] public float angle = 45f;
    [Min(0f)] public float minimumSpeed = 0.05f;
    [Min(1)] public int consecutiveSamples = 4;
}

[Serializable]
public sealed class DISSelectionParameters
{
    [Header("1–4. Pinch")]
    [Tooltip("Maximum index-to-thumb distance for the start of a new pinch, in meters.")]
    [Min(0f)] public float pinchStartDistance = 0.02f;
    [Tooltip("Distance required to open the fingers again before another pinch, in meters.")]
    [Min(0f)] public float pinchEndDistance = 0.024f;
    [Tooltip("#2 contact duration before cancel, in seconds.")]
    [Min(0f)] public float pinchDwellCancelSeconds = 0.7f;
    [Tooltip("#3 index-tip movement before pinching.")]
    public DISDirectionParameters pinchDirection = new DISDirectionParameters();
    [Tooltip("#4 increase in mean thumb-to-middle/ring/pinky distance, in meters.")]
    [Min(0f)] public float pinchReleaseDistanceDelta = 0.01f;

    [Header("5–7. Dwell")]
    [Tooltip("Contact duration required for Dwell submission, in seconds.")]
    [Min(0f)] public float dwellCommitSeconds = 0.7f;
    [Tooltip("#6 increase in mean thumb-to-middle/ring/pinky distance, in meters.")]
    [Min(0f)] public float dwellReleaseDistanceDelta = 0.01f;
    public DISDirectionParameters dwellDirection = new DISDirectionParameters();

    [Header("8–11. Speed")]
    [Tooltip("Index-tip speed must increase by more than this value from its speed at first contact, in m/s.")]
    [Min(0f)] public float speedIncrementThreshold = 0.25f;
    [Tooltip("#9 contact duration before cancel, in seconds.")]
    [Min(0f)] public float speedDwellCancelSeconds = 0.7f;
    [Tooltip("#10 increase in mean thumb-to-middle/ring/pinky distance, in meters.")]
    [Min(0f)] public float speedReleaseDistanceDelta = 0.01f;
    public DISDirectionParameters speedDirection = new DISDirectionParameters();

    [Header("12–15. 010")]
    [Tooltip("#12 increase in mean thumb-to-middle/ring/pinky distance, in meters.")]
    [Min(0f)] public float release010DistanceDelta = 0.01f;
    [Tooltip("#13 duration from React readiness to cancellation, in seconds.")]
    [Min(0f)] public float time010CancelSeconds = 0.7f;
    public DISDirectionParameters direction010 = new DISDirectionParameters();
    [Tooltip("#15 submit region half extent as a multiple of the target radius.")]
    [Min(0.01f)] public float contact010TriggerRegionHalfExtentRatio = 1.1f;
    [Tooltip("#15 fingertip distance beyond the sphere surface required to accept an exit, in meters.")]
    [Min(0f)] public float contact010ExitHysteresisMeters;

    [Header("Contact")]
    [Tooltip("Time limit for a contact in seconds. Zero disables the limit.")]
    [Min(0f)] public float contactTimeoutSeconds;
}

public readonly struct DISSelectionSample
{
    public readonly double Timestamp;
    public readonly bool IsInside;
    public readonly bool IsPinched;
    public readonly bool HasPinchData;
    public readonly float IndexSpeed;
    public readonly Vector3 IndexVelocity;
    public readonly float ReleaseDistance;
    public readonly bool IsExitCancelZone;
    public readonly bool Is010CommitEligible;
    public readonly Vector3 TowardUser;

    public DISSelectionSample(double timestamp, bool isInside, bool isPinched, bool hasPinchData,
        float indexSpeed, Vector3 indexVelocity, float releaseDistance, bool isExitCancelZone,
        bool is010CommitEligible, Vector3 towardUser = default)
    {
        Timestamp = timestamp;
        IsInside = isInside;
        IsPinched = isPinched;
        HasPinchData = hasPinchData;
        IndexSpeed = indexSpeed;
        IndexVelocity = indexVelocity;
        ReleaseDistance = releaseDistance;
        IsExitCancelZone = isExitCancelZone;
        Is010CommitEligible = is010CommitEligible;
        TowardUser = towardUser;
    }
}

public enum DISSelectionOutcome { None, Commit, Cancel, EarlyExit, Timeout, RejectedCommit }

/// <summary>Decides one continuous contact with a target using ordered, valid hand samples.</summary>
public sealed class DISSelectionRules
{
    private readonly BallSpawner.Mode mode;
    private readonly DISSelectionParameters parameters;
    private readonly bool needsCancel;
    private bool settled;
    private bool rejectedCommit;
    private bool wasPinchOpen;
    private double reactReadyTime = double.NaN;
    private int matchingDirections;
    private float releaseMinimum = float.NaN;
    private double lastTimestamp = double.NegativeInfinity;

    internal bool RequiresCancelToAdvance { get; }
    public bool HasContact { get; private set; }
    public double ContactTime { get; private set; }
    public float SpeedBaseline { get; private set; } = float.NaN;
    public float LastSpeedDelta { get; private set; } = float.NaN;
    public string OutcomeReason { get; private set; }

    public DISSelectionRules(BallSpawner.Mode mode, DISSelectionParameters parameters, bool needsCancel)
    {
        this.mode = mode;
        this.parameters = parameters ?? throw new ArgumentNullException(nameof(parameters));
        this.needsCancel = needsCancel;
        RequiresCancelToAdvance = needsCancel && (mode == BallSpawner.Mode.pinchDwell
            || mode == BallSpawner.Mode.pinchDirection || mode == BallSpawner.Mode.pinchThumbSwipe
            || mode == BallSpawner.Mode.dwellRelease || mode == BallSpawner.Mode.dwellDirection
            || mode == BallSpawner.Mode.speedDwell || mode == BallSpawner.Mode.speedRelease
            || mode == BallSpawner.Mode.speedDirection);
    }

    public static bool Supports(BallSpawner.Mode mode) => IsPinch(mode) || IsDwell(mode) || IsSpeed(mode)
        || mode == BallSpawner.Mode.release010 || mode == BallSpawner.Mode.time010
        || mode == BallSpawner.Mode.direction010 || mode == BallSpawner.Mode.contact010;

    public DISSelectionOutcome Apply(DISSelectionSample sample)
    {
        if (settled || double.IsNaN(sample.Timestamp) || double.IsInfinity(sample.Timestamp)
            || sample.Timestamp <= lastTimestamp)
        {
            return DISSelectionOutcome.None;
        }

        lastTimestamp = sample.Timestamp;
        if (!HasContact)
        {
            if (!sample.IsInside) return DISSelectionOutcome.None;

            HasContact = true;
            ContactTime = sample.Timestamp;
            wasPinchOpen = sample.HasPinchData && !sample.IsPinched;
            NoteReactReadiness(sample);
            if (IsSpeed(mode) && ValidMeasurement(sample.IndexSpeed))
            {
                SpeedBaseline = sample.IndexSpeed;
                LastSpeedDelta = 0f;
            }
            if (ValidMeasurement(sample.ReleaseDistance)) releaseMinimum = sample.ReleaseDistance;
            return DISSelectionOutcome.None;
        }

        if (!sample.IsInside) return ResolveExit(sample);

        NoteReactReadiness(sample);
        double elapsed = sample.Timestamp - ContactTime;
        bool newPinch = sample.HasPinchData && sample.IsPinched && wasPinchOpen;
        wasPinchOpen = sample.HasPinchData && !sample.IsPinched;
        if (IsSpeed(mode) && ValidMeasurement(SpeedBaseline) && ValidMeasurement(sample.IndexSpeed))
            LastSpeedDelta = sample.IndexSpeed - SpeedBaseline;
        else
            LastSpeedDelta = float.NaN;

        if (!rejectedCommit)
        {
            // Cancellation takes priority when both actions are first detected in one sample.
            string cancelReason = InsideCancelReason(sample, elapsed);
            if (cancelReason != null) return Settle(DISSelectionOutcome.Cancel, cancelReason);

            if (IsPinch(mode) && newPinch) return ResolveCommit("pinch_start");
            if (IsDwell(mode) && elapsed >= parameters.dwellCommitSeconds)
                return ResolveCommit("dwell_threshold");
            if (IsSpeed(mode) && LastSpeedDelta > parameters.speedIncrementThreshold)
                return ResolveCommit("speed_delta");
        }

        if (parameters.contactTimeoutSeconds > 0f && elapsed >= parameters.contactTimeoutSeconds)
            return Settle(DISSelectionOutcome.Timeout, "contact_timeout");

        return DISSelectionOutcome.None;
    }

    private DISSelectionOutcome ResolveCommit(string reason)
    {
        if (!RequiresCancelToAdvance) return Settle(DISSelectionOutcome.Commit, reason);

        rejectedCommit = true;
        OutcomeReason = reason;
        return DISSelectionOutcome.RejectedCommit;
    }

    private DISSelectionOutcome ResolveExit(DISSelectionSample sample)
    {
        switch (mode)
        {
            case BallSpawner.Mode.pinchReleaseTrigger:
            case BallSpawner.Mode.dwell:
            case BallSpawner.Mode.speed:
                if (needsCancel) return Settle(DISSelectionOutcome.Cancel, "exit_cancel");
                break;
            case BallSpawner.Mode.release010:
            case BallSpawner.Mode.time010:
                if (mode == BallSpawner.Mode.time010 && IsTime010Expired(sample.Timestamp))
                    return Settle(DISSelectionOutcome.Cancel, "dwell_cancel");
                if (!double.IsNaN(reactReadyTime)) return Settle(DISSelectionOutcome.Commit, "react_exit");
                break;
            case BallSpawner.Mode.direction010:
                return Settle(DISSelectionOutcome.Commit, "exit_commit");
            case BallSpawner.Mode.contact010:
                return sample.IsExitCancelZone
                    ? Settle(DISSelectionOutcome.Cancel, "exit_cancel_zone")
                    : Settle(DISSelectionOutcome.Commit, "exit_commit_zone");
        }
        return Settle(DISSelectionOutcome.EarlyExit, "early_exit");
    }

    private string InsideCancelReason(DISSelectionSample sample, double elapsed)
    {
        switch (mode)
        {
            case BallSpawner.Mode.pinchDwell:
                return elapsed >= parameters.pinchDwellCancelSeconds ? "dwell_cancel" : null;
            case BallSpawner.Mode.pinchDirection:
                if (!sample.HasPinchData || sample.IsPinched)
                {
                    matchingDirections = 0;
                    return null;
                }
                return DirectionMet(sample, parameters.pinchDirection) ? "direction_cancel" : null;
            case BallSpawner.Mode.pinchThumbSwipe:
                return ReleaseMet(sample.ReleaseDistance, parameters.pinchReleaseDistanceDelta) ? "release_cancel" : null;
            case BallSpawner.Mode.dwellRelease:
                return ReleaseMet(sample.ReleaseDistance, parameters.dwellReleaseDistanceDelta) ? "release_cancel" : null;
            case BallSpawner.Mode.dwellDirection:
                return DirectionMet(sample, parameters.dwellDirection) ? "direction_cancel" : null;
            case BallSpawner.Mode.speedDwell:
                return elapsed >= parameters.speedDwellCancelSeconds ? "dwell_cancel" : null;
            case BallSpawner.Mode.speedRelease:
                return ReleaseMet(sample.ReleaseDistance, parameters.speedReleaseDistanceDelta) ? "release_cancel" : null;
            case BallSpawner.Mode.speedDirection:
                return DirectionMet(sample, parameters.speedDirection) ? "direction_cancel" : null;
            case BallSpawner.Mode.release010:
                return !double.IsNaN(reactReadyTime) && ReleaseMet(sample.ReleaseDistance, parameters.release010DistanceDelta)
                    ? "release_cancel" : null;
            case BallSpawner.Mode.time010:
                return IsTime010Expired(sample.Timestamp) ? "dwell_cancel" : null;
            case BallSpawner.Mode.direction010:
                return DirectionMet(sample, parameters.direction010) ? "direction_cancel" : null;
            default:
                return null;
        }
    }

    private void NoteReactReadiness(DISSelectionSample sample)
    {
        if (!sample.Is010CommitEligible || !double.IsNaN(reactReadyTime)) return;

        reactReadyTime = sample.Timestamp;
        if (mode == BallSpawner.Mode.release010) releaseMinimum = sample.ReleaseDistance;
    }

    private bool IsTime010Expired(double timestamp) => timestamp - reactReadyTime >= parameters.time010CancelSeconds;

    private bool ReleaseMet(float distance, float threshold)
    {
        if (!ValidMeasurement(distance)) return false;
        if (!ValidMeasurement(releaseMinimum) || distance < releaseMinimum) releaseMinimum = distance;
        float delta = distance - releaseMinimum;
        return delta > 0f && delta >= threshold;
    }

    private bool DirectionMet(DISSelectionSample sample, DISDirectionParameters direction)
    {
        Vector3 axis = direction.useTowardUser ? sample.TowardUser : direction.worldAxis;
        Vector3 movement = sample.IndexVelocity;
        if (direction.useTowardUser)
        {
            axis.y = 0f;
            movement.y = 0f;
        }

        bool match = ValidMeasurement(sample.IndexSpeed) && sample.IndexSpeed >= direction.minimumSpeed
            && movement.sqrMagnitude > 0f && axis.sqrMagnitude > 0f
            && Vector3.Angle(movement, axis) <= direction.angle;
        matchingDirections = match ? matchingDirections + 1 : 0;
        return matchingDirections >= Mathf.Max(1, direction.consecutiveSamples);
    }

    private DISSelectionOutcome Settle(DISSelectionOutcome outcome, string reason)
    {
        settled = true;
        OutcomeReason = reason;
        return outcome;
    }

    private static bool ValidMeasurement(float value) => value >= 0f && value < float.MaxValue;

    private static bool IsPinch(BallSpawner.Mode mode) => mode == BallSpawner.Mode.pinchReleaseTrigger
        || mode == BallSpawner.Mode.pinchDwell || mode == BallSpawner.Mode.pinchDirection
        || mode == BallSpawner.Mode.pinchThumbSwipe;

    private static bool IsDwell(BallSpawner.Mode mode) => mode == BallSpawner.Mode.dwell
        || mode == BallSpawner.Mode.dwellRelease || mode == BallSpawner.Mode.dwellDirection;

    private static bool IsSpeed(BallSpawner.Mode mode) => mode == BallSpawner.Mode.speed
        || mode == BallSpawner.Mode.speedDwell || mode == BallSpawner.Mode.speedRelease
        || mode == BallSpawner.Mode.speedDirection;
}
