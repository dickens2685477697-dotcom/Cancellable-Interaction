using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.MixedReality.Toolkit.Utilities;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
internal static class DISPlayModeCheck_20261127
{
    private const string ScenePath = "Assets/Scenes/DIS_study/DIS_study.unity";
    private const string RunPath = "Temp/DISPlayModeCheck.run";
    private const string ResultPath = "Temp/DISPlayModeCheck.result.txt";
    private const string Active = "DISPlayModeCheck_20261127_Active";
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo Evaluated = typeof(Study3HandPoseSource).GetField("JointSampleEvaluated",
        BindingFlags.Static | BindingFlags.NonPublic);
    private static Stack<IEnumerator> steps;
    private static int nextFrame;
    private static double deadline;
    private static BallSpawner host;
    private static S2AccMode target;
    private static long sequence;
    private static double lastStamp;
    private static int checks;
    private static string logDirectory;
    private static Camera renderCamera;

    static DISPlayModeCheck_20261127()
    {
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += PlayStateChanged;
        if (EditorApplication.isPlaying && SessionState.GetBool(Active, false)) RunInPlay();
    }

    private static void Tick()
    {
        try
        {
            if (EditorApplication.isPlaying && SceneManager.GetActiveScene().path == ScenePath
                && !EditorApplication.isCompiling && !EditorApplication.isUpdating
                && steps == null && File.Exists(RunPath))
            {
                File.Delete(RunPath);
                File.WriteAllText(ResultPath, "Running in the active DIS Play session." + Environment.NewLine);
                SessionState.SetBool(Active, true);
                EditorApplication.isPaused = false;
                RunInPlay();
            }
            if (!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling
                && !EditorApplication.isUpdating && File.Exists(RunPath))
            {
                File.Delete(RunPath);
                File.WriteAllText(ResultPath, "");
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    if (SceneManager.GetSceneAt(i).isDirty)
                    {
                        Note("BLOCKED: Save the dirty open scene before running this harness.");
                        if (Application.isBatchMode) EditorApplication.Exit(2);
                        return;
                    }
                }
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                SessionState.SetBool(Active, true);
                Note("Opened " + SceneManager.GetActiveScene().path + "; entering Play.");
                EditorApplication.isPlaying = true;
                return;
            }
            if (steps == null || !EditorApplication.isPlaying) return;
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Play-mode harness timed out.");
            EditorApplication.QueuePlayerLoopUpdate();
            if (Time.frameCount < nextFrame) return;
            while (steps.Count > 0)
            {
                IEnumerator step = steps.Peek();
                if (!step.MoveNext()) { steps.Pop(); continue; }
                if (step.Current is IEnumerator child) { steps.Push(child); continue; }
                nextFrame = Time.frameCount + 1;
                return;
            }
            Note("PASS " + checks + " assertions. CSV_DIRECTORY=" + logDirectory);
            EndPlay();
        }
        catch (Exception error)
        {
            Note("FAIL " + error);
            EndPlay();
        }
    }

    private static void PlayStateChanged(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Active, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode && steps == null) RunInPlay();
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            SessionState.SetBool(Active, false);
            Note("Exited Play.");
            if (Application.isBatchMode)
                EditorApplication.Exit(File.ReadAllText(ResultPath).Contains("PASS ") ? 0 : 1);
        }
    }

    private static void RunInPlay()
    {
        steps = new Stack<IEnumerator>();
        steps.Push(Run());
        nextFrame = Time.frameCount + 1;
        deadline = EditorApplication.timeSinceStartup + 120;
    }

    private static void EndPlay()
    {
        steps = null;
        if (SessionState.GetBool(Active, false) && EditorApplication.isPlaying) EditorApplication.isPlaying = false;
    }

    private static IEnumerator Run()
    {
        yield return null;
        host = GameObject.Find("Spawner")?.GetComponent<BallSpawner>();
        Check(host != null, "Active DIS Spawner exists");
        Check(SceneManager.GetActiveScene().path == ScenePath, "Running actual DIS scene");
        host.enableMineBall = false;
        host.enableMineBallRevealDelay = true;
        host.mineBallRevealDelayTime = 1f;
        host.studyParticipantId = "DIS_PLAY_VALIDATION";
        host.studyProtocolVersion = "validation";
        if (!Application.isBatchMode)
        {
            var gameViewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            if (gameViewType != null) EditorWindow.GetWindow(gameViewType).Focus();
        }
        renderCamera = new GameObject("DIS validation camera").AddComponent<Camera>();
        renderCamera.orthographic = true;
        renderCamera.orthographicSize = .30f;
        renderCamera.depth = 100;
        renderCamera.stereoTargetEye = StereoTargetEyeMask.None;
        logDirectory = Path.Combine(Application.persistentDataPath, "Logs", host.LogSessionTimestamp);
        Note("CSV_DIRECTORY=" + logDirectory);

        yield return NewRound(BallSpawner.Mode.dwell, false, "contact-feedback-no-mine");
        Vector3 center = Center(target);
        float radius = Radius(target);
        Vector3 outside = center + Vector3.right * (radius + .012f);
        S2Player player = target.GetComponentInChildren<S2Player>();
        Send(outside);
        Check(RendererOf(target).sharedMaterial == host.redBall, "No-MineBall target stays red outside");
        Send(center);
        Check(RendererOf(target).sharedMaterial == player.pinkBall, "No-MineBall contact shows the touch material");
        yield return null;
        Check(RendererOf(target).sharedMaterial == player.pinkBall, "No-MineBall touch material persists through a frame");
        Send(outside);
        Check(RendererOf(target).sharedMaterial == host.redBall, "No-MineBall exit restores scene red");
        Send(center);
        Check(RendererOf(target).sharedMaterial == player.pinkBall, "No-MineBall reentry shows the touch material again");
        Send(center, indexValid: false);
        Check(RendererOf(target).sharedMaterial == host.redBall, "Tracking interruption restores scene red");
        Send(center);
        Check(RendererOf(target).sharedMaterial == host.redBall, "Tracking recovery waits for exit");
        Send(outside);
        Send(center);
        Check(RendererOf(target).sharedMaterial == player.pinkBall, "Contact after tracking recovery shows the touch material");
        Send(outside);
        Check(RendererOf(target).sharedMaterial == host.redBall, "Final exit restores scene red");

        host.enableMineBall = true;
        yield return NewRound(BallSpawner.Mode.pinchReleaseTrigger, false, "pinch-commit");
        center = Center(target);
        radius = Radius(target);
        Send(center + new Vector3(.8f * radius, .8f * radius, 0), false, true, center);
        Check(RendererOf(target).sharedMaterial == host.redBall, "Distal contact and bounding-box corner do not reveal cue");
        Send(center, true, false, center);
        Check(RendererOf(target).sharedMaterial == host.redBall, "Missing index tip does not reveal cue");
        Send(center + Vector3.right * (radius + .012f), true);
        Send(center, true);
        CheckCue(false);
        Check(!Completed(target), "Pinch held before entry does not commit");
        yield return ObserveCueFrame();
        Send(center, false);
        Check(!Completed(target), "Opening existing pinch does not commit");
        Send(center, true);
        Check(Completed(target), "#1 fresh pinch commits");
        yield return null;

        yield return NewRound(BallSpawner.Mode.pinchReleaseTrigger, true, "pinch-exit-cancel");
        center = Center(target);
        Send(center);
        CheckCue(true);
        yield return ObserveCueFrame();
        Send(center + Vector3.right * (Radius(target) + .012f));
        Check(Completed(target), "#1 yellow cancels on fingertip exit");
        yield return null;

        yield return NewRound(BallSpawner.Mode.pinchDwell, true, "pinch-dwell-cancel");
        center = Center(target);
        double entry = Send(center);
        CheckCue(true);
        yield return ObserveCueFrame();
        double dwell = 0.7f;
        while (Time.realtimeSinceStartupAsDouble - entry < dwell - .06)
        {
            Send(center);
            Check(!Completed(target), "#2 pending before dwell threshold", false);
            yield return null;
        }
        Check(!Completed(target), "#2 contact still pending just before timeout");
        while (!Completed(target) && Time.realtimeSinceStartupAsDouble - entry < dwell + .3)
        {
            Send(center);
            yield return null;
        }
        Check(Completed(target), "#2 dwell cancels without pinch");
        yield return null;

        yield return NewRound(BallSpawner.Mode.pinchDirection, true, "pinch-direction-cancel");
        center = Center(target);
        double contact = Time.realtimeSinceStartupAsDouble - .075;
        Send(center + Vector3.forward * .016f, t: contact);
        CheckCue(true);
        for (int i = 1; i <= 3; i++)
        {
            Send(center + Vector3.forward * (.016f - i * .005f), t: contact + .0125 * i);
            Check(!Completed(target), "#3 requires four accepted direction samples", false);
        }
        Send(center + Vector3.back * .004f, t: contact + .05);
        Check(Completed(target), "#3 world -Z index motion cancels before pinch");
        yield return null;

        yield return NewRound(BallSpawner.Mode.pinchThumbSwipe, true, "pinch-release-cancel");
        center = Center(target);
        Send(center, releaseDistance: .02f);
        CheckCue(true);
        Send(center, releaseDistance: .025f);
        Check(!Completed(target), "#4 Release below threshold does not cancel");
        Send(center, releaseDistance: .035f);
        Check(Completed(target), "#4 folded-finger Release cancels");
        yield return null;

        yield return NewRound(BallSpawner.Mode.speed, false, "speed-delta-commit");
        center = Center(target);
        radius = Radius(target);
        const float unit = 1f / 128f;
        Vector3 edge = center;
        edge.x = Mathf.Floor((center.x + radius) / unit) * unit - unit;
        outside = edge + Vector3.right * (2f * unit);
        Check(!Study3MotionTracker.ContainsPoint(target.GetComponent<Collider>(), outside)
            && Study3MotionTracker.ContainsPoint(target.GetComponent<Collider>(), edge),
            "Speed fixture crosses actual sphere");
        contact = Time.realtimeSinceStartupAsDouble - .125;
        Send(outside, t: contact - .125);
        Send(edge, t: contact);
        CheckCue(false);
        Check(Mathf.Abs(Value<float>(Rules(), "SpeedBaseline") - .125f) < .000001f,
            "Speed baseline captured at first contact: 0.125 m/s");
        yield return ObserveCueFrame();
        Send(edge, t: contact + .03125);
        Check(!Completed(target), "Speed below delta threshold does not commit");
        Send(edge - Vector3.right * (3f * unit), t: contact + .09375);
        Check(Value<float>(Rules(), "LastSpeedDelta") == .25f, "Speed delta equals exactly 0.25 m/s");
        Check(!Completed(target), "Speed equal to threshold does not commit");
        Send(edge - Vector3.right * (5f * unit), t: contact + .125);
        Check(Completed(target), "Speed greater than threshold commits in the sphere");
        yield return null;

        yield return NewRound(BallSpawner.Mode.speed, true, "speed-exit-cancel");
        center = Center(target);
        Send(center + Vector3.right * (Radius(target) + .003f));
        Send(center);
        CheckCue(true);
        yield return ObserveCueFrame();
        Send(center + Vector3.right * (Radius(target) + .003f));
        Check(Completed(target), "Speed yellow cancels on exit without accelerated in-ball sample");
        yield return null;

        yield return NewRound(BallSpawner.Mode.speedDwell, true, "speed-dwell-cancel");
        center = Center(target);
        entry = Send(center);
        CheckCue(true);
        while (!Completed(target) && Time.realtimeSinceStartupAsDouble - entry < .95)
        {
            Send(center);
            yield return null;
        }
        Check(Completed(target), "#9 yellow cancels after the in-ball dwell");
        yield return null;

        yield return NewRound(BallSpawner.Mode.speedRelease, true, "speed-release-cancel");
        center = Center(target);
        Send(center, releaseDistance: .02f);
        CheckCue(true);
        Send(center, releaseDistance: .035f);
        Check(Completed(target), "#10 yellow cancels on folded-finger Release");
        yield return null;

        yield return NewRound(BallSpawner.Mode.speedDirection, true, "speed-direction-cancel");
        center = Center(target);
        contact = Time.realtimeSinceStartupAsDouble - .075;
        Send(center + Vector3.forward * .01f, t: contact);
        CheckCue(true);
        for (int i = 1; i <= 4; i++)
            Send(center + Vector3.forward * (.01f - i * .00125f), t: contact + .0125 * i);
        Check(Completed(target), "#11 yellow cancels after the configured direction samples");
        yield return null;

        CheckTime010Settlement();
        CheckDwellReleaseSameSamplePriority();
        yield return CheckYellowRetries();

        foreach (string suffix in new[] { "dis-attempts-v1", "dis-events-v1", "dis-hand-samples-v1", "dis-settings-v1" })
        {
            string path = Path.Combine(logDirectory, host.LogSessionTimestamp + "-" + suffix + ".csv");
            int lines = 0;
            if (File.Exists(path))
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream))
                    while (reader.ReadLine() != null) lines++;
            }
            Check(lines > 1, suffix + " written with " + (lines - 1) + " data rows");
        }
    }

    private static void CheckTime010Settlement()
    {
        DISSelectionSample Sample(double timestamp, bool inside, bool reactReady = false)
            => new DISSelectionSample(timestamp, inside, false, false, float.NaN, Vector3.zero,
                float.NaN, false, reactReady);

        var parameters = new DISSelectionParameters();
        var submit = new DISSelectionRules(BallSpawner.Mode.time010, parameters, true);
        Check(submit.Apply(Sample(1, true, true)) == DISSelectionOutcome.None,
            "#13 React readiness starts the timer without submitting");
        Check(submit.Apply(Sample(1.3, false)) == DISSelectionOutcome.Commit,
            "#13 exit before the time threshold submits and ends contact");
        Check(submit.Apply(Sample(1.8, true)) == DISSelectionOutcome.None,
            "#13 the settled submit cannot later time-cancel");

        var dwell = new DISSelectionRules(BallSpawner.Mode.time010, parameters, true);
        dwell.Apply(Sample(1, true));
        Check(dwell.Apply(Sample(1.8, true)) == DISSelectionOutcome.None,
            "#13 time before React readiness does not count");
        Check(dwell.Apply(Sample(2, true, true)) == DISSelectionOutcome.None
            && dwell.Apply(Sample(2.65, true)) == DISSelectionOutcome.None,
            "#13 contact remains pending before a full dwell after React readiness");
        Check(dwell.Apply(Sample(2.75, true)) == DISSelectionOutcome.Cancel,
            "#13 in-ball dwell can cancel an unsettled contact");
    }

    private static void CheckDwellReleaseSameSamplePriority()
    {
        var rules = new DISSelectionRules(BallSpawner.Mode.dwellRelease, new DISSelectionParameters(), true);
        rules.Apply(new DISSelectionSample(1, true, false, false, 0f, Vector3.zero, .02f, false, false));
        var sample = new DISSelectionSample(1.75, true, false, false, 0f, Vector3.zero, .04f, false, false);
        Check(rules.Apply(sample) == DISSelectionOutcome.Cancel && rules.OutcomeReason == "release_cancel",
            "#6 Release takes priority if both thresholds are first met on the same sample");
    }

    private static IEnumerator CheckYellowRetries()
    {
        var modes = new[]
        {
            BallSpawner.Mode.pinchDwell, BallSpawner.Mode.pinchDirection, BallSpawner.Mode.pinchThumbSwipe,
            BallSpawner.Mode.dwellRelease, BallSpawner.Mode.dwellDirection,
            BallSpawner.Mode.speedDwell, BallSpawner.Mode.speedRelease, BallSpawner.Mode.speedDirection
        };

        foreach (BallSpawner.Mode mode in modes)
        {
            string label = "yellow-retry-" + mode;
            yield return NewRound(mode, true, label);
            S2AccMode current = target;
            S2Player player = current.GetComponentInChildren<S2Player>();
            Check(host.redBall != null, label + " has a red material");
            int trial = host.expTime;
            int completedTrials = host.caseTime;
            Vector3 center = Center(current);
            float radius = Radius(current);
            Vector3 approach = center + Vector3.right * (.8f * radius);
            Vector3 outside = center + Vector3.right * (radius + .012f);
            // Space the samples below the tracking-gap threshold without waiting for each synthetic contact.
            double stamp = Time.realtimeSinceStartupAsDouble - 3.0;
            Send(outside, t: stamp);
            Send(approach, t: stamp += .10);
            CheckCue(true);

            Send(outside, t: stamp += .10);
            CheckSameTargetMaterial(current, trial, completedTrials, host.redBall, label + " is red after exit");
            Check(!Value<double?>(player, "DisCueAppliedRealtime").HasValue, label + " cleared the cue timestamp on exit");

            for (int i = 1; i <= 4; i++)
                Send(outside + Vector3.back * (.004f * i), releaseDistance: .04f, t: stamp += .02);
            stamp = HoldPosition(outside, stamp, .80);
            CheckSameTargetMaterial(current, trial, completedTrials, host.redBall,
                label + " stays red during off-ball gestures and dwell");

            Send(approach, t: stamp += .10);
            double contactStart = stamp;
            CheckSameTargetMaterial(current, trial, completedTrials, player.shallowYellowBall,
                label + " is yellow again on reentry");
            Check(Value<double?>(player, "DisCueAppliedRealtime").HasValue
                && Value<int?>(player, "DisCueAppliedFrame") == Time.frameCount, label + " recorded a new cue on reentry");
            switch (mode)
            {
                case BallSpawner.Mode.pinchDwell:
                case BallSpawner.Mode.pinchDirection:
                case BallSpawner.Mode.pinchThumbSwipe:
                    Send(center, pinched: true, t: stamp += .02);
                    Send(center, t: stamp += .02);
                    break;
                case BallSpawner.Mode.dwellRelease:
                    // Replay the measured Dwell-Release event with a 7 mm opening at the dwell threshold.
                    stamp = HoldPosition(center, stamp, .65);
                    Send(center, releaseDistance: .02704f, t: stamp += .05849);
                    break;
                case BallSpawner.Mode.dwellDirection:
                    stamp = HoldPosition(center, stamp, .75);
                    break;
                case BallSpawner.Mode.speedDwell:
                case BallSpawner.Mode.speedRelease:
                case BallSpawner.Mode.speedDirection:
                    Send(center, t: stamp += .01);
                    Check(Value<float>(Rules(), "LastSpeedDelta") > .25f, label + " exceeded the speed submit threshold");
                    break;
            }
            CheckSameTargetMaterial(current, trial, completedTrials, player.shallowYellowBall,
                label + " stays yellow after incorrect submit");

            bool timedCancel = mode == BallSpawner.Mode.pinchDwell || mode == BallSpawner.Mode.speedDwell;
            stamp = timedCancel
                ? HoldPosition(center, stamp, contactStart + .80 - stamp)
                : SendCancellationGesture(mode, current, center, radius, stamp, label);
            CheckSameTargetMaterial(current, trial, completedTrials, player.shallowYellowBall,
                label + " cannot cancel after a submit in the same contact");

            Send(outside, t: stamp += .10);
            CheckSameTargetMaterial(current, trial, completedTrials, host.redBall,
                label + " is red on exit after the submit");
            Send(center, t: stamp += .10);
            CheckSameTargetMaterial(current, trial, completedTrials, player.shallowYellowBall,
                label + " is yellow after a fresh reentry");

            if (timedCancel)
            {
                stamp = HoldPosition(center, stamp, .65);
                CheckSameTargetMaterial(current, trial, completedTrials, player.shallowYellowBall,
                    label + " stays yellow before a full fresh dwell");
                HoldPosition(center, stamp, .10);
            }
            else
            {
                SendCancellationGesture(mode, current, center, radius, stamp, label);
            }

            Check(Completed(current) && host.expTime == trial + 1 && host.caseTime == completedTrials + 1
                && !host.TargetObjects.Contains(current.gameObject), label + " advanced exactly once after cancellation");
            yield return null;
        }
    }

    private static double SendCancellationGesture(
        BallSpawner.Mode mode, S2AccMode current, Vector3 center, float radius, double stamp, string label)
    {
        if (mode == BallSpawner.Mode.dwellRelease)
            return Send(center, releaseDistance: .03313f, t: stamp + .055784);
        if (mode == BallSpawner.Mode.pinchThumbSwipe || mode == BallSpawner.Mode.speedRelease)
            return Send(center, releaseDistance: .04f, t: stamp + .02);

        for (int i = 1; i <= 4; i++)
        {
            Send(center + Vector3.back * (radius * .2f * i), t: stamp += .02);
            if (i < 4) Check(!Completed(current), label + " pending before four direction samples", false);
        }
        return stamp;
    }

    private static double HoldPosition(Vector3 position, double start, double seconds)
    {
        double end = start + seconds;
        for (double stamp = start + .1; stamp < end; stamp += .1)
            Send(position, t: stamp);
        Send(position, t: end);
        return end;
    }

    private static void CheckSameTargetMaterial(
        S2AccMode current, int trial, int completedTrials, Material expected, string label)
    {
        Check(!Completed(current) && host.expTime == trial && host.caseTime == completedTrials
            && host.TargetObjects.Contains(current.gameObject), label + " on the same target and trial");
        Check(RendererOf(current).sharedMaterial == expected, label);
    }

    private static IEnumerator NewRound(BallSpawner.Mode mode, bool yellow, string label)
    {
        host.expTime = 0;
        host.ID = 1;
        host.modeSelected = mode;
        host.enabledOb = false;
        host.studyBlockLabel = label;
        host.ResetExp();
        yield return null;
        // Skip the uncounted practice target and choose a deterministic test condition.
        host.mineIndices.Clear();
        if (yellow) host.mineIndices.AddRange(Enumerable.Range(0, host.NumberOfBalls));
        host.getNewTarget();
        yield return null;
        target = host.TargetObjects.Where(ball => ball != null).Select(ball => ball.GetComponent<S2AccMode>())
            .Single(modeComponent => modeComponent != null);
        renderCamera.transform.position = Center(target) - Vector3.forward;
        renderCamera.transform.rotation = Quaternion.identity;
        Check(target.isMineBall == yellow, label + " formal target condition initialized");
        Check(RendererOf(target).sharedMaterial == host.redBall, label + " starts neutral red");
    }

    private static void CheckCue(bool yellow)
    {
        S2Player player = target.GetComponentInChildren<S2Player>();
        Material expected = yellow ? player.shallowYellowBall : player.shallowGreenBall;
        Check(RendererOf(target).sharedMaterial == expected, (yellow ? "Yellow" : "Green")
            + " cue applied immediately on contact with legacy delay enabled");
        Check(Value<int?>(player, "DisCueAppliedFrame") == Time.frameCount, "Cue applied on the same Unity frame");
    }

    private static IEnumerator ObserveCueFrame()
    {
        S2Player player = target.GetComponentInChildren<S2Player>();
        yield return null;
        int? visibleFrame = Value<int?>(player, "DisCueFirstVisibleFrame");
        Note("VISIBLE_FRAME=" + (visibleFrame?.ToString() ?? "unavailable")
            + " APPLIED_FRAME=" + Value<int?>(player, "DisCueAppliedFrame"));
    }

    private static double Send(Vector3 index, bool pinched = false, bool indexValid = true,
        Vector3? distal = null, float releaseDistance = .02f, double? t = null)
    {
        Vector3 thumb = index + Vector3.up * (pinched ? .008f : .035f);
        var joints = new Dictionary<TrackedHandJoint, MixedRealityPose>
        {
            { TrackedHandJoint.IndexDistalJoint, Pose(distal ?? index + Vector3.down * .02f) },
            { TrackedHandJoint.ThumbTip, Pose(thumb) },
            { TrackedHandJoint.MiddleTip, Pose(thumb + Vector3.right * releaseDistance) },
            { TrackedHandJoint.RingTip, Pose(thumb + Vector3.forward * releaseDistance) },
            { TrackedHandJoint.PinkyTip, Pose(thumb + Vector3.back * releaseDistance) },
            { TrackedHandJoint.Wrist, Pose(index + Vector3.down * .06f) }
        };
        if (indexValid) joints.Add(TrackedHandJoint.IndexTip, Pose(index));
        double stamp = t ?? Math.Max(Time.realtimeSinceStartupAsDouble, lastStamp + .000001);
        lastStamp = stamp;
        host.enable_trigger = true;
        var dispatch = (Action<Study3JointSample>)Evaluated.GetValue(null);
        if (dispatch == null) throw new InvalidOperationException("Runtime hand sample event has no subscribers.");
        dispatch(new Study3JointSample(432109, 1, ++sequence, stamp, joints));
        return stamp;
    }

    private static MixedRealityPose Pose(Vector3 value) => new MixedRealityPose(value, Quaternion.identity);
    private static MeshRenderer RendererOf(S2AccMode component) => component.GetComponentInChildren<S2Player>().GetComponent<MeshRenderer>();
    private static Vector3 Center(S2AccMode component)
    {
        SphereCollider sphere = component.GetComponent<SphereCollider>();
        return sphere.transform.TransformPoint(sphere.center);
    }

    private static float Radius(S2AccMode component)
    {
        SphereCollider sphere = component.GetComponent<SphereCollider>();
        Vector3 scale = sphere.transform.lossyScale;
        return sphere.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
    }
    private static bool Completed(S2AccMode component) => (bool)typeof(S2AccMode).GetField("disTargetCompleted", PrivateInstance).GetValue(component);
    private static object Rules() => typeof(S2AccMode).GetField("disRules", PrivateInstance).GetValue(target);
    private static T Value<T>(object obj, string name) => (T)obj.GetType().GetProperty(name, PrivateInstance | BindingFlags.Public).GetValue(obj);

    private static void Check(bool condition, string description, bool report = true)
    {
        if (!condition) throw new InvalidOperationException(description);
        checks++;
        if (report) Note("OK " + description);
    }

    private static void Note(string line)
    {
        File.AppendAllText(ResultPath, line + Environment.NewLine);
        if (Application.isBatchMode && (line.StartsWith("PASS ", StringComparison.Ordinal)
            || line.StartsWith("FAIL ", StringComparison.Ordinal)))
            Debug.Log(line);
    }
}
