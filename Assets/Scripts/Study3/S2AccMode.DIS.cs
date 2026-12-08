using Microsoft.MixedReality.Toolkit.Utilities;
using UnityEngine;

public partial class S2AccMode
{
    private SphereCollider disCollider;
    private DISSelectionRules disRules;
    private DISSelectionParameters disParameters;
    private DISSelectionRecorder disRecorder;
    private int disTrialId;
    private int disSeed;
    private int disAttempt;
    private bool disAttemptOpen;
    private bool disMineBallCueActive;
    private bool disContactFeedbackActive;
    private bool disTracking;
    private bool disPinched;
    private bool disReactReady;
    private bool disReactReported;
    private bool disWaitForExit;
    private bool disTargetCompleted;
    private Study3MotionSample disPreviousSample;
    private Vector3 disLastInsideTip;

    internal void ConfigureDisTarget(BallSpawner host, int trialId, int seed)
    {
        configuredBallSpawner = host;
        disTrialId = trialId;
        disSeed = seed;
    }

    private bool InitializeDisSelection()
    {
        if (!ballSpawner.UsesDisSelectionRules || standalonePreview) return false;

        disCollider = GetComponent<SphereCollider>();
        if (disCollider == null) return false;

        disMineBallCueActive = ballSpawner.enableMineBall && Player != null;
        if (disMineBallCueActive)
        {
            Player.InitializeDisMineBallCue(ballSpawner.redBall);
            Player.DisCueFirstVisible += RecordDisCueFirstVisible;
        }

        if (!DISSelectionRules.Supports((BallSpawner.Mode)modeSelected))
        {
            if (disMineBallCueActive) Study3HandPoseSource.JointSampleUpdated += RevealDisCueOnLegacyTarget;
            return false;
        }

        disContactFeedbackActive = !ballSpawner.enableMineBall && Player != null;
        if (disContactFeedbackActive) Player.InitializeDisContactFeedback(ballSpawner.redBall);

        StartDisContact();
        disTracking = Study3HandPoseSource.TryGetSample(out disPreviousSample);
        if (disTrialId > 0) disRecorder = ballSpawner.GetDisRecorder();
        if (modeSelected == (int)BallSpawner.Mode.release010 || modeSelected == (int)BallSpawner.Mode.time010)
            reactTap.InEvent.AddListener(MarkDisReactReady);
        Study3HandPoseSource.SelectedSourceLost += OnDisSourceLost;
        return true;
    }

    private void StartDisContact()
    {
        // One contact uses one snapshot, including when Inspector values change during Play.
        disParameters = JsonUtility.FromJson<DISSelectionParameters>(JsonUtility.ToJson(ballSpawner.DisSelection));
        disRules = new DISSelectionRules((BallSpawner.Mode)modeSelected, disParameters,
            ballSpawner.enableMineBall && isMineBall);
        disReactReported = false;
    }

    private void MarkDisReactReady() => disReactReady = true;

    private void RevealDisCueOnLegacyTarget(Study3JointSample sample)
    {
        if (ballSpawner.enable_trigger && TryGetDisJoint(sample, TrackedHandJoint.IndexTip, out Vector3 tip)
            && Study3MotionTracker.ContainsPoint(disCollider, tip))
            Player.RevealDisMineBallCue(isMineBall);
    }

    private bool UpdateDisSelection(Study3JointSample sample)
    {
        if (disRules == null) return false;
        if (disTargetCompleted) return true;

        bool reactReadyThisSample = disReactReady;
        disReactReady = false;

        if (!TryGetDisJoint(sample, TrackedHandJoint.IndexTip, out Vector3 tip))
        {
            if (disAttemptOpen)
                disRecorder.RecordHandSample(sample, false, null, DisNumber(disRules.SpeedBaseline), null, "invalid_index_tip");
            InterruptDisTracking("invalid_index_tip");
            return true;
        }

        Vector3 previousTip = disPreviousSample.Position;
        double dt = sample.Timestamp - disPreviousSample.Timestamp;
        bool sameStream = disTracking && sample.SourceId == disPreviousSample.SourceId
            && sample.TrackingEpoch == disPreviousSample.TrackingEpoch;
        if (sameStream && (sample.Sequence <= disPreviousSample.Sequence || dt <= 0d)) return true;
        if (disTracking && (!sameStream || dt > Study3MotionTracker.MaximumAgeSeconds))
            InterruptDisTracking("hand_sample_discontinuity");

        bool hasMotion = disTracking;
        Vector3 velocity = hasMotion ? (tip - previousTip) / (float)dt : Vector3.zero;
        float speed = hasMotion ? velocity.magnitude : float.NaN;
        disTracking = true;
        disPreviousSample = new Study3MotionSample(sample.SourceId, sample.Sequence, sample.Timestamp, tip, sample.TrackingEpoch);

        bool inside = Study3MotionTracker.ContainsPoint(disCollider, tip);
        bool hadContact = disRules.HasContact;
        bool useExitRegion = modeSelected == (int)BallSpawner.Mode.contact010;
        bool cueRequestedOnContact = false;
        if (!hadContact && inside && !disWaitForExit && ballSpawner.enable_trigger)
        {
            if (disMineBallCueActive)
            {
                cueRequestedOnContact = !Player.DisCueRequestRealtime.HasValue;
                Player.RevealDisMineBallCue(isMineBall);
            }
            else if (disContactFeedbackActive) Player.RevealDisContactFeedback();
            StartDisContact();
            if (useExitRegion) ConfigureContact010Frame(disParameters.contact010TriggerRegionHalfExtentRatio);
        }
        bool hasThumb = TryGetDisJoint(sample, TrackedHandJoint.ThumbTip, out Vector3 thumb);
        if (hasThumb)
        {
            float pinchDistance = Vector3.Distance(tip, thumb);
            disPinched = disPinched
                ? pinchDistance <= Mathf.Max(disParameters.pinchStartDistance, disParameters.pinchEndDistance)
                : pinchDistance < disParameters.pinchStartDistance;
        }

        if (disWaitForExit)
        {
            if (!inside)
            {
                disWaitForExit = false;
                if (disMineBallCueActive && disRules.RequiresCancelToAdvance)
                    Player.InitializeDisMineBallCue(ballSpawner.redBall);
            }
            return true;
        }
        if (!ballSpawner.enable_trigger) return true;

        if (inside) disLastInsideTip = tip;
        if (hadContact && !inside && useExitRegion)
        {
            float exitRadius = rainbowArcRadius + disParameters.contact010ExitHysteresisMeters;
            if ((tip - rainbowArcCenter).sqrMagnitude <= exitRadius * exitRadius)
            {
                disRecorder?.RecordHandSample(sample, false, DisNumber(speed), null, null, "exit_hysteresis");
                return true;
            }
        }

        bool exitCancelZone = false;
        if (hadContact && !inside && useExitRegion)
        {
            float shellRadius = rainbowArcRadius * 1.01f;
            Vector3 crossing = GetContact010CrossingDirection(disLastInsideTip, tip, shellRadius);
            exitCancelZone = !IsRainbowCancelDirectionInFrame(crossing, shellRadius);
        }

        Vector3 towardUser = inside && IsDisDirectionMode()
            ? -GetViewerBackDirection(disCollider.bounds.center) : Vector3.zero;
        var measurement = new DISSelectionSample(sample.Timestamp, inside, disPinched, hasThumb, speed,
            velocity, DisReleaseDistance(sample, hasThumb, thumb), exitCancelZone, reactReadyThisSample, towardUser);
        DISSelectionOutcome outcome = disRules.Apply(measurement);
        double decisionRealtime = Time.realtimeSinceStartupAsDouble;
        if (!hadContact && disRules.HasContact) BeginDisAttempt(sample, cueRequestedOnContact);
        if (inside && disRules.HasContact && reactReadyThisSample && !disReactReported)
        {
            disReactReported = true;
            logWriter3.isReact = ballSpawner.isReact = true;
            logWriter3.reactFrequency++;
            logWriter3.reactTime = (float)(sample.Timestamp - disRules.ContactTime);
            RecordDisSampleEvent(sample, "react_ready", realtime: decisionRealtime);
        }
        if (disAttemptOpen)
            disRecorder.RecordHandSample(sample, inside, DisNumber(speed), DisNumber(disRules.SpeedBaseline), DisNumber(disRules.LastSpeedDelta));

        if (outcome != DISSelectionOutcome.None)
            FinishDisContact(sample, inside, speed, outcome, decisionRealtime);
        return true;
    }

    private void BeginDisAttempt(Study3JointSample sample, bool cueRequestedOnContact)
    {
        ballSpawner.intargetTimes++;
        ballSpawner.area_type = 1;
        ballSpawner.index = ballIndex;
        logWriter3.handInBall = true;
        pendingStateTimer.Contact(1, true, sample.Timestamp);
        pendingStateTimer.EnterPending(sample.Timestamp);
        attributionBridge?.Custom(true, true, "contact", null);

        if (disRecorder != null)
        {
            BallSpawner.Mode mode = (BallSpawner.Mode)modeSelected;
            int technique = DisTechniqueNumber(mode);
            string settings = Study3LogEncoding.Json(new System.Collections.Generic.Dictionary<string, object> {
                { "techniqueParameters", JsonUtility.ToJson(disParameters) },
                { "enableMineBall", ballSpawner.enableMineBall },
                { "ballSize", ballSpawner.BallSize },
                { "ringRadius", ballSpawner.CircleRadius },
                { "protocolVersion", ballSpawner.studyProtocolVersion },
                { "roundId", ballSpawner.currentRoundID },
                { "mineIndices", ballSpawner.mineIndices.ToArray() },
                { "seedMeaning", "obstacle_layout_seed" },
                { "visibilityTimestamp", "unity_end_of_frame_renderer_visibility_estimate" },
                { "velocitySource", "index_tip_displacement_over_hand_sample_interval" },
                { "cueContact", "valid_index_tip_inside_target_sphere" }
            });
            string block = string.IsNullOrWhiteSpace(ballSpawner.studyBlockLabel)
                ? $"round_{ballSpawner.expRound}" : ballSpawner.studyBlockLabel;
            int revision = disRecorder.CaptureSettings(settings, block, technique);
            disRecorder.BeginAttempt(ballSpawner.studyParticipantId, block, technique, mode,
                disTrialId, ++disAttempt, ballIndex, isMineBall, disSeed, revision,
                disMineBallCueActive, sample.Timestamp, Time.frameCount);
            disAttemptOpen = true;
            RecordDisSampleEvent(sample, "first_contact", realtime: sample.Timestamp);
        }

        if (cueRequestedOnContact && disAttemptOpen)
        {
            if (Player.DisCueRequestRealtime.HasValue)
                disRecorder.RecordEvent("cue", "cue_request", null, sample.Sequence,
                    Player.DisCueRequestRealtime, Player.DisCueRequestFrame, sample.Timestamp);
            if (Player.DisCueAppliedRealtime.HasValue)
                disRecorder.RecordEvent("cue", "cue_applied", null, sample.Sequence,
                    Player.DisCueAppliedRealtime, Player.DisCueAppliedFrame, sample.Timestamp);
        }
    }

    private void FinishDisContact(Study3JointSample sample, bool inside, float speed, DISSelectionOutcome outcome,
        double decisionRealtime)
    {
        string reason = disRules.OutcomeReason;
        bool commit = outcome == DISSelectionOutcome.Commit;
        bool cancel = outcome == DISSelectionOutcome.Cancel;

        if (!inside)
        {
            RecordDisSampleEvent(sample, "first_exit", realtime: sample.Timestamp);
            attributionBridge?.Custom(false, true, "contact_exit", null);
        }
        string details = Study3LogEncoding.Json(new System.Collections.Generic.Dictionary<string, object> {
            { "reason", reason }, { "speed", DisNumber(speed) },
            { "speedBaseline", DisNumber(disRules.SpeedBaseline) }, { "speedDelta", DisNumber(disRules.LastSpeedDelta) },
            { "speedIncrementThreshold", disParameters.speedIncrementThreshold },
            { "contactSeconds", sample.Timestamp - disRules.ContactTime },
            { "sameSamplePriority", "cancel_then_commit" }
        });
        RecordDisSampleEvent(sample, "decision", details, decisionRealtime);
        if (outcome == DISSelectionOutcome.RejectedCommit)
        {
            RecordDisSampleEvent(sample, "false_commit", reason, decisionRealtime);
            ballSpawner.PlaySoundWrong();
            return;
        }
        if (commit || cancel) RecordDisSampleEvent(sample, commit ? "submit" : "cancel", reason, decisionRealtime);

        string result = commit ? (isMineBall ? "false_commit" : "correct_commit")
            : cancel ? (isMineBall ? "correct_cancel" : "false_cancel")
            : outcome == DISSelectionOutcome.Timeout ? "contact_timeout" : "early_exit";
        EndDisAttempt(result, reason);

        if (cancel)
        {
            logWriter3.RecordCancelReason(reason);
            logWriter3.cancelTimes++;
        }
        else if (!commit)
        {
            logWriter3.RecordNoTriggerReason(reason);
        }

        logWriter3.isMineBall = isMineBall;
        logWriter3.successfully_Canceled = cancel && isMineBall;
        if (disReactReported) logWriter3.isReact = ballSpawner.isReact = false;
        logWriter3.handInBall = false;
        pendingStateTimer.Contact(1, false, sample.Timestamp);
        HideRainbowArc();

        if (commit || logWriter3.successfully_Canceled)
        {
            disTargetCompleted = true;
            ballSpawner.caseTime++;
            if (commit && isMineBall) ballSpawner.PlaySoundWrong();
            else ballSpawner.PlaySound2();
            CompleteSelection();
            return;
        }

        if (cancel)
        {
            attributionBridge?.Finish("cancel", reason);
            attributionBridge?.Custom(false, true, "contact_exit", null);
            ballSpawner.PlaySoundWrong();
        }
        else if (inside)
        {
            attributionBridge?.Custom(false, true, "contact_exit", null);
        }

        logWriter3.triggerTime = 0f;
        pendingStateTimer.Reset();
        disWaitForExit = inside;
        StartDisContact();
        if (disMineBallCueActive && (!inside || !disRules.RequiresCancelToAdvance))
            Player.InitializeDisMineBallCue(ballSpawner.redBall);
        else if (disContactFeedbackActive) Player.ResetDisContactFeedback();
    }

    private bool UpdateDisSelectionLifetime()
    {
        if (disRules == null) return false;
        if (disAttemptOpen) disRecorder.Tick();
        if (disTracking && Time.realtimeSinceStartupAsDouble - disPreviousSample.Timestamp > Study3MotionTracker.MaximumAgeSeconds)
            InterruptDisTracking("stale_hand_sample");
        return true;
    }

    private void OnDisSourceLost(uint sourceId)
    {
        if (disTracking && sourceId == disPreviousSample.SourceId) InterruptDisTracking("tracking_lost");
    }

    private void InterruptDisTracking(string reason)
    {
        if (disTargetCompleted || disRules == null) return;
        if (disRules.HasContact)
        {
            disRecorder?.RecordEvent("tracking", "tracking_lost", reason);
            EndDisAttempt("aborted", reason);
            AttributionMotionUnavailable(reason);
            if (disReactReported) logWriter3.isReact = ballSpawner.isReact = false;
            logWriter3.handInBall = false;
            logWriter3.triggerTime = 0f;
            pendingStateTimer.Reset();
            HideRainbowArc();
            StartDisContact();
            disWaitForExit = true;
            if (disMineBallCueActive) Player.InitializeDisMineBallCue(ballSpawner.redBall);
            else if (disContactFeedbackActive) Player.ResetDisContactFeedback();
        }
        disTracking = false;
        disPinched = false;
        disReactReady = false;
    }

    private void DisableDisSelection()
    {
        Study3HandPoseSource.JointSampleUpdated -= RevealDisCueOnLegacyTarget;
        Study3HandPoseSource.SelectedSourceLost -= OnDisSourceLost;
        if (reactTap != null) reactTap.InEvent.RemoveListener(MarkDisReactReady);
        if (Player != null) Player.DisCueFirstVisible -= RecordDisCueFirstVisible;
        if (disContactFeedbackActive && Player != null) Player.ResetDisContactFeedback();
        EndDisAttempt("aborted", "target_disabled");
    }

    private void EndDisAttempt(string outcome, string reason)
    {
        if (!disAttemptOpen) return;
        disAttemptOpen = false;
        disRecorder.EndAttempt(outcome, reason);
    }

    private void RecordDisCueFirstVisible()
    {
        if (disAttemptOpen)
            disRecorder.RecordEvent("cue", "cue_first_visible", null, null,
                Player.DisCueFirstVisibleRealtime, Player.DisCueFirstVisibleFrame);
    }

    private void RecordDisSampleEvent(Study3JointSample sample, string kind, string details = null, double? realtime = null)
    {
        if (disAttemptOpen)
            disRecorder.RecordEvent("contact", kind, details, sample.Sequence, realtime, null, sample.Timestamp);
    }

    private bool IsDisDirectionMode() => modeSelected == (int)BallSpawner.Mode.pinchDirection
        || modeSelected == (int)BallSpawner.Mode.dwellDirection || modeSelected == (int)BallSpawner.Mode.speedDirection
        || modeSelected == (int)BallSpawner.Mode.direction010;

    private static float? DisNumber(float value) => float.IsNaN(value) || float.IsInfinity(value) ? (float?)null : value;

    private static bool TryGetDisJoint(Study3JointSample sample, TrackedHandJoint joint, out Vector3 position)
    {
        bool valid = sample.TryGetJointPose(joint, out MixedRealityPose pose);
        position = pose.Position;
        return valid && DisNumber(position.x).HasValue && DisNumber(position.y).HasValue && DisNumber(position.z).HasValue;
    }

    private static float DisReleaseDistance(Study3JointSample sample, bool hasThumb, Vector3 thumb)
    {
        if (!hasThumb || !TryGetDisJoint(sample, TrackedHandJoint.MiddleTip, out Vector3 middle)
            || !TryGetDisJoint(sample, TrackedHandJoint.RingTip, out Vector3 ring)
            || !TryGetDisJoint(sample, TrackedHandJoint.PinkyTip, out Vector3 pinky)) return float.NaN;
        return (Vector3.Distance(thumb, middle) + Vector3.Distance(thumb, ring) + Vector3.Distance(thumb, pinky)) / 3f;
    }

    private static int DisTechniqueNumber(BallSpawner.Mode mode)
    {
        switch (mode)
        {
            case BallSpawner.Mode.pinchReleaseTrigger: return 1;
            case BallSpawner.Mode.pinchDwell: return 2;
            case BallSpawner.Mode.pinchDirection: return 3;
            case BallSpawner.Mode.pinchThumbSwipe: return 4;
            case BallSpawner.Mode.dwell: return 5;
            case BallSpawner.Mode.dwellRelease: return 6;
            case BallSpawner.Mode.dwellDirection: return 7;
            case BallSpawner.Mode.speed: return 8;
            case BallSpawner.Mode.speedDwell: return 9;
            case BallSpawner.Mode.speedRelease: return 10;
            case BallSpawner.Mode.speedDirection: return 11;
            case BallSpawner.Mode.release010: return 12;
            case BallSpawner.Mode.time010: return 13;
            case BallSpawner.Mode.direction010: return 14;
            case BallSpawner.Mode.contact010: return 15;
            default: return 0;
        }
    }
}
