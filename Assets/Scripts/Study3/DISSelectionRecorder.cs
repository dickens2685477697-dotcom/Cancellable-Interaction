using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.MixedReality.Toolkit;
using Microsoft.MixedReality.Toolkit.Utilities;
using UnityEngine;

/// <summary>Buffered DIS diagnostics. File failures do not affect trial decisions.</summary>
internal sealed class DISSelectionRecorder : IDisposable
{
    private const int SchemaVersion = 1;
    private const string AttemptHeader = "sessionId,attemptSequence,participantId,blockLabel,techniqueNo,modeValue,modeName,trialId,attemptNo,targetIndex,condition,expectedAction,seed,settingsRevision,outcome,reason,startRealtime,startFrame,firstContactRealtime,firstContactFrame,cueRequestRealtime,cueRequestFrame,cueAppliedRealtime,cueAppliedFrame,cueFirstVisibleRealtime,cueFirstVisibleFrame,submitRealtime,submitFrame,cancelRealtime,cancelFrame,firstExitRealtime,firstExitFrame,settledRealtime,settledFrame,schemaVersion";
    private const string EventHeader = "sessionId,attemptSequence,eventSequence,phase,event,frame,fixedTime,realtime,sourceSampleSequence,sourceSampleReceivedRealtime,settingsRevision,details,schemaVersion";
    private const string SampleHeader = "sessionId,attemptSequence,frame,fixedTime,evaluatedRealtime,sourceSampleReceivedRealtime,sourceSampleSequence,sourceId,trackingEpoch,handedness,trackingStatus,inside,indexValid,indexX,indexY,indexZ,thumbValid,thumbX,thumbY,thumbZ,middleValid,middleX,middleY,middleZ,ringValid,ringX,ringY,ringZ,pinkyValid,pinkyX,pinkyY,pinkyZ,wristValid,wristX,wristY,wristZ,indexThumbDistance,releaseAverageDistance,speed,baselineSpeed,speedDelta,schemaVersion";
    private const string SettingsHeader = "sessionId,settingsRevision,blockLabel,techniqueNo,frame,realtime,parametersJson,schemaVersion";

    private readonly struct Stamp
    {
        public readonly double Realtime;
        public readonly int Frame;

        public Stamp(double realtime, int frame)
        {
            Realtime = realtime;
            Frame = frame;
        }
    }

    private sealed class Attempt
    {
        public long Sequence;
        public string ParticipantId, BlockLabel;
        public int TechniqueNo, TrialId, AttemptNo, TargetIndex, Seed, SettingsRevision;
        public BallSpawner.Mode Mode;
        public bool IsMineBall, CueEnabled;
        public Stamp Start;
        public readonly Dictionary<string, Stamp> Milestones = new Dictionary<string, Stamp>(StringComparer.Ordinal);
    }

    private readonly string sessionId;
    private StreamWriter attempts, events, handSamples, settings;
    private Attempt currentAttempt;
    private long attemptSequence, eventSequence;
    private int settingsRevision;
    private string lastSettings, lastSettingsBlock;
    private int? lastSettingsTechnique;
    private uint? cachedSourceId;
    private long cachedTrackingEpoch;
    private Handedness cachedHandedness;
    private double nextFlush;
    private bool failed, closed;

    public DISSelectionRecorder(string directory, string sessionId)
    {
        this.sessionId = sessionId;
        try
        {
            Directory.CreateDirectory(directory);
            attempts = Open(directory, "dis-attempts-v1", AttemptHeader);
            events = Open(directory, "dis-events-v1", EventHeader);
            handSamples = Open(directory, "dis-hand-samples-v1", SampleHeader);
            settings = Open(directory, "dis-settings-v1", SettingsHeader);
        }
        catch (Exception error) { Fail(error); }
    }

    private StreamWriter Open(string directory, string suffix, string header)
    {
        string path = Path.Combine(directory, sessionId + "-" + suffix + ".csv");
        var writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read),
            new UTF8Encoding(false), 65536);
        try
        {
            writer.WriteLine(header);
            return writer;
        }
        catch
        {
            CloseWriter(writer);
            throw;
        }
    }

    public int CaptureSettings(string parametersJson, string blockLabel = null, int? techniqueNo = null, bool force = false)
    {
        if (failed || closed) return settingsRevision;
        if (!force && parametersJson == lastSettings && blockLabel == lastSettingsBlock
            && techniqueNo == lastSettingsTechnique && settingsRevision > 0)
            return settingsRevision;

        try
        {
            lastSettings = parametersJson;
            lastSettingsBlock = blockLabel;
            lastSettingsTechnique = techniqueNo;
            settings.WriteLine(Study3LogEncoding.Row(sessionId, ++settingsRevision, blockLabel, techniqueNo,
                Time.frameCount, Time.realtimeSinceStartupAsDouble, parametersJson, SchemaVersion));
        }
        catch (Exception error) { Fail(error); }
        return settingsRevision;
    }

    public void BeginAttempt(string participantId, string blockLabel, int techniqueNo, BallSpawner.Mode mode,
        int trialId, int attemptNo, int targetIndex, bool isMineBall, int seed, int settingsRevision,
        bool cueEnabled = true, double? startRealtime = null, int? startFrame = null)
    {
        if (failed || closed) return;
        if (currentAttempt != null) EndAttempt("aborted", "next_attempt_before_settlement");
        if (failed) return;

        currentAttempt = new Attempt
        {
            Sequence = ++attemptSequence,
            ParticipantId = participantId,
            BlockLabel = blockLabel,
            TechniqueNo = techniqueNo,
            Mode = mode,
            TrialId = trialId,
            AttemptNo = attemptNo,
            TargetIndex = targetIndex,
            IsMineBall = isMineBall,
            CueEnabled = cueEnabled,
            Seed = seed,
            SettingsRevision = settingsRevision,
            Start = new Stamp(startRealtime ?? Time.realtimeSinceStartupAsDouble, startFrame ?? Time.frameCount)
        };
        RecordEvent("ready", "attempt_start", realtime: currentAttempt.Start.Realtime, frame: currentAttempt.Start.Frame);
    }

    public void RecordEvent(string phase, string eventName, string details = null, long? sourceSampleSequence = null,
        double? realtime = null, int? frame = null, double? sourceSampleTimestamp = null)
    {
        if (failed || closed || currentAttempt == null) return;
        try
        {
            var stamp = new Stamp(realtime ?? Time.realtimeSinceStartupAsDouble, frame ?? Time.frameCount);
            if (IsMilestone(eventName) && !currentAttempt.Milestones.ContainsKey(eventName))
                currentAttempt.Milestones.Add(eventName, stamp);
            events.WriteLine(Study3LogEncoding.Row(sessionId, currentAttempt.Sequence, ++eventSequence,
                phase, eventName, stamp.Frame, Time.fixedTimeAsDouble, stamp.Realtime, sourceSampleSequence,
                sourceSampleTimestamp, settingsRevision, details, SchemaVersion));
        }
        catch (Exception error) { Fail(error); }
        Tick();
    }

    private static bool IsMilestone(string eventName)
    {
        switch (eventName)
        {
            case "first_contact":
            case "cue_request":
            case "cue_applied":
            case "cue_first_visible":
            case "submit":
            case "cancel":
            case "first_exit":
            case "settled":
                return true;
            default:
                return false;
        }
    }

    public void RecordHandSample(Study3JointSample sample, bool inside, float? speed, float? baseline, float? delta,
        string trackingStatus = "tracked")
    {
        if (failed || closed || currentAttempt == null) return;
        try
        {
            Vector3? index = Position(sample, TrackedHandJoint.IndexTip);
            Vector3? thumb = Position(sample, TrackedHandJoint.ThumbTip);
            Vector3? middle = Position(sample, TrackedHandJoint.MiddleTip);
            Vector3? ring = Position(sample, TrackedHandJoint.RingTip);
            Vector3? pinky = Position(sample, TrackedHandJoint.PinkyTip);
            Vector3? wrist = Position(sample, TrackedHandJoint.Wrist);
            float? pinch = index.HasValue && thumb.HasValue ? Vector3.Distance(index.Value, thumb.Value) : (float?)null;
            float? release = thumb.HasValue && middle.HasValue && ring.HasValue && pinky.HasValue
                ? (Vector3.Distance(thumb.Value, middle.Value) + Vector3.Distance(thumb.Value, ring.Value)
                    + Vector3.Distance(thumb.Value, pinky.Value)) / 3f
                : (float?)null;

            handSamples.WriteLine(Study3LogEncoding.Row(sessionId, currentAttempt.Sequence, Time.frameCount,
                Time.fixedTimeAsDouble, Time.realtimeSinceStartupAsDouble, sample.Timestamp, sample.Sequence,
                sample.SourceId, sample.TrackingEpoch, HandFor(sample), trackingStatus, inside,
                index.HasValue, index?.x, index?.y, index?.z, thumb.HasValue, thumb?.x, thumb?.y, thumb?.z,
                middle.HasValue, middle?.x, middle?.y, middle?.z, ring.HasValue, ring?.x, ring?.y, ring?.z,
                pinky.HasValue, pinky?.x, pinky?.y, pinky?.z, wrist.HasValue, wrist?.x, wrist?.y, wrist?.z,
                pinch, release, speed, baseline, delta, SchemaVersion));
        }
        catch (Exception error) { Fail(error); }
        Tick();
    }

    private static Vector3? Position(Study3JointSample sample, TrackedHandJoint joint)
    {
        if (!sample.TryGetJointPose(joint, out MixedRealityPose pose)) return null;
        Vector3 position = pose.Position;
        return IsFinite(position.x) && IsFinite(position.y) && IsFinite(position.z) ? position : (Vector3?)null;
    }

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    private Handedness HandFor(Study3JointSample sample)
    {
        if (cachedSourceId == sample.SourceId && cachedTrackingEpoch == sample.TrackingEpoch)
            return cachedHandedness;

        var controllers = CoreServices.InputSystem?.DetectedControllers;
        if (controllers == null) return Handedness.None;
        foreach (var controller in controllers)
        {
            if (controller.InputSource?.SourceId != sample.SourceId) continue;
            cachedSourceId = sample.SourceId;
            cachedTrackingEpoch = sample.TrackingEpoch;
            cachedHandedness = controller.ControllerHandedness;
            return cachedHandedness;
        }
        return Handedness.None;
    }

    public void EndAttempt(string outcome, string reason)
    {
        if (failed || closed || currentAttempt == null) return;
        RecordEvent("terminal", "settled", Study3LogEncoding.Json(new Dictionary<string, object>
        {
            { "outcome", outcome }, { "reason", reason }
        }));
        if (failed) return;

        Attempt attempt = currentAttempt;
        currentAttempt = null;
        try
        {
            Stamp settled = attempt.Milestones["settled"];
            Stamp? contact = Milestone(attempt, "first_contact");
            Stamp? requested = Milestone(attempt, "cue_request");
            Stamp? applied = Milestone(attempt, "cue_applied");
            Stamp? visible = Milestone(attempt, "cue_first_visible");
            Stamp? submit = Milestone(attempt, "submit");
            Stamp? cancel = Milestone(attempt, "cancel");
            Stamp? exit = Milestone(attempt, "first_exit");
            string condition = attempt.CueEnabled ? (attempt.IsMineBall ? "yellow" : "green") : "none";
            string expectedAction = attempt.IsMineBall ? "cancel" : "commit";
            attempts.WriteLine(Study3LogEncoding.Row(sessionId, attempt.Sequence, attempt.ParticipantId, attempt.BlockLabel,
                attempt.TechniqueNo, (int)attempt.Mode, attempt.Mode, attempt.TrialId, attempt.AttemptNo, attempt.TargetIndex,
                condition, expectedAction, attempt.Seed, attempt.SettingsRevision, outcome, reason,
                attempt.Start.Realtime, attempt.Start.Frame, contact?.Realtime, contact?.Frame, requested?.Realtime,
                requested?.Frame, applied?.Realtime, applied?.Frame, visible?.Realtime, visible?.Frame, submit?.Realtime,
                submit?.Frame, cancel?.Realtime, cancel?.Frame, exit?.Realtime, exit?.Frame, settled.Realtime,
                settled.Frame, SchemaVersion));
            Flush();
        }
        catch (Exception error) { Fail(error); }
    }

    private static Stamp? Milestone(Attempt attempt, string eventName)
        => attempt.Milestones.TryGetValue(eventName, out Stamp stamp) ? stamp : (Stamp?)null;

    public void Tick()
    {
        if (failed || closed || Time.realtimeSinceStartupAsDouble < nextFlush) return;
        Flush();
    }

    private void Flush()
    {
        try
        {
            attempts.Flush();
            events.Flush();
            handSamples.Flush();
            settings.Flush();
            nextFlush = Time.realtimeSinceStartupAsDouble + 0.5;
        }
        catch (Exception error) { Fail(error); }
    }

    private void Fail(Exception error)
    {
        failed = true;
        currentAttempt = null;
        CloseWriters();
        Debug.LogError("DIS sidecar recording stopped. The experiment can continue. " + error.Message);
    }

    private void CloseWriters()
    {
        CloseWriter(attempts);
        CloseWriter(events);
        CloseWriter(handSamples);
        CloseWriter(settings);
    }

    private static void CloseWriter(StreamWriter writer)
    {
        try { writer?.Dispose(); } catch (Exception) { }
    }

    public void Dispose()
    {
        if (closed) return;
        EndAttempt("aborted", "session_closed");
        closed = true;
        CloseWriters();
    }
}
