using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(BallSpawner))]
[CanEditMultipleObjects]
public sealed class BallSpawnerEditor : Editor
{
    // The existing menu follows declaration order, which differs from the stored enum values.
    private static readonly FieldInfo[] DisModeFields = typeof(BallSpawner.Mode)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .OrderBy(field => field.MetadataToken)
        .ToArray();

    private static readonly int[] DisModeValues = DisModeFields
        .Select(field => (int)field.GetRawConstantValue())
        .ToArray();

    private static GUIContent[] disModeOptions;

    private static readonly string[] PrimaryFieldNames =
    {
        "modeSelected",
        "targetSelectionMode",
        "able_to_process",
        "enable_preview",
        "enableMineBall",
        "enableMineBallRevealDelay",
        "mineBallRevealDelayTime",
        "idLogicMode",
        "ID",
        "enabledOb",
        "disableNonTargetBallTriggers",
        "start",
        "rotationDirection"
    };

    private static readonly string[] SharedFieldNames =
    {
        "m_Script",
        "SelectionSettings",
        "rainbowArcPlacement",
        "showContact010TriggerRegion",
        "showModeReadyRing",
        "showDirectionCDArrow",
        "showDirectionCancelCone",
        "directionCancelConeLength",
        "useEntryDirectionAxisForDirectionCancel",
        "entryDirectionConeHalfAngle",
        "directionCancelMinSpeed",
        "direction010CDAngleThreshold",
        "direction010SmoothingAlpha",
        "direction010MinSpeedThreshold",
        "direction010WindowFrameCount",
        "pinchDirectionCDAngleThreshold",
        "pinchDirectionSmoothingAlpha",
        "pinchDirectionMinSpeedThreshold",
        "pinchDirectionWindowFrameCount",
        "direction010TestCDAngleThreshold",
        "direction010TestSmoothingAlpha",
        "direction010TestMinSpeedThreshold",
        "direction010TestWindowFrameCount",
        "swing010CancelAngleThreshold",
        "releaseDistanceDeltaThreshold",
        "reactReleaseIndexSpeedThreshold",
        "speedMinThreshold",
        "speedMaxThreshold",
        "longPressTimeThreshold",
        "magicTap2SpeedThreshold",
        "magicTap2AccelerationThreshold",
        "dynamicStopSampleMs",
        "dynamicStopSpeedMin",
        "dynamicStopSpeedMax",
        "dynamicStopSpeedGain",
        "dynamicStopAccelMin",
        "dynamicStopAccelMax",
        "dynamicStopAccelGain",
        "dynamicStopHistorySeconds",
        "ixdlAccelerationThreshold",
        "ixdlInputSpeedMin",
        "ixdlInputSpeedMax",
        "ixdlSpeedThresholdMin",
        "ixdlSpeedThresholdMax",
        "pinchReleaseOpeningSpeedThreshold",
        "pinchEndDistanceThreshold",
        "pinchThumbSwipeDistanceThreshold",
        "pinchThumbSwipeContactDistanceThreshold",
        "pinchThumbSwipeDirectionRatioThreshold",
        "pinchDwellCancelTime",
        "pinchWristTiltCancelAngleThreshold",
        "pressSpeedThershold",
        "dwellWithdrawCancelAngleThreshold"
    };

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        SerializedProperty disRules = serializedObject.FindProperty("useDisSelectionRules");
        bool isDisSpawner = !disRules.hasMultipleDifferentValues && disRules.boolValue;

        foreach (string fieldName in PrimaryFieldNames)
        {
            if (isDisSpawner && (fieldName == "enableMineBallRevealDelay" || fieldName == "mineBallRevealDelayTime"))
                continue;
            SerializedProperty primaryProperty = serializedObject.FindProperty(fieldName);
            if (isDisSpawner && fieldName == "modeSelected")
                EditorGUI.IntPopup(EditorGUILayout.GetControlRect(), primaryProperty, GetDisModeOptions(), DisModeValues);
            else
                Study3DirectionInspectorGUI.DrawProperty(primaryProperty, GetSelectedMode());
        }

        if (isDisSpawner)
        {
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("disSelection"),
                new GUIContent("DIS Technique Parameters"), true);
        }

        EditorGUILayout.Space();
        SerializedProperty settingsProperty = serializedObject.FindProperty("SelectionSettings");
        EditorGUILayout.LabelField("Shared Selection Technique Settings", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(settingsProperty);
        serializedObject.ApplyModifiedProperties();

        Study3SelectionSettings settings = settingsProperty.objectReferenceValue as Study3SelectionSettings;
        if (settings != null && !settingsProperty.hasMultipleDifferentValues)
        {
            DrawInlineSettings(settings);
        }
        else if (!settingsProperty.hasMultipleDifferentValues)
        {
            EditorGUILayout.HelpBox(
                "No shared settings asset is assigned. This Spawner will continue using its legacy serialized values.",
                MessageType.Info);
        }

        EditorGUILayout.Space();
        serializedObject.Update();
        string[] excludedFields = settings != null
            ? SharedFieldNames
            : new[] { "m_Script", "SelectionSettings" };
        SerializedProperty property = serializedObject.GetIterator();
        bool enterChildren = true;
        while (property.NextVisible(enterChildren))
        {
            enterChildren = false;
            if (property.name == "disSelection" || System.Array.IndexOf(PrimaryFieldNames, property.name) >= 0
                || System.Array.IndexOf(excludedFields, property.name) >= 0)
            {
                continue;
            }

            Study3DirectionInspectorGUI.DrawProperty(property, GetSelectedMode());
        }
        serializedObject.ApplyModifiedProperties();
    }

    private static GUIContent[] GetDisModeOptions()
    {
        // Unity's name formatter can only run after the Inspector has been created.
        return disModeOptions ??= DisModeFields
            .Select(field => new GUIContent(
                BallSpawner.GetDisModeDisplayName((BallSpawner.Mode)(int)field.GetRawConstantValue())
                ?? field.GetCustomAttribute<InspectorNameAttribute>()?.displayName
                ?? ObjectNames.NicifyVariableName(field.Name)))
            .ToArray();
    }

    private BallSpawner.Mode? GetSelectedMode()
    {
        SerializedProperty mode = serializedObject.FindProperty("modeSelected");
        return mode.hasMultipleDifferentValues ? (BallSpawner.Mode?)null : (BallSpawner.Mode)mode.intValue;
    }

    private void DrawInlineSettings(Study3SelectionSettings settings)
    {
        SerializedObject settingsObject = new SerializedObject(settings);
        settingsObject.Update();

        EditorGUI.indentLevel++;
        EditorGUI.BeginChangeCheck();
        SerializedProperty property = settingsObject.GetIterator();
        bool enterChildren = true;
        while (property.NextVisible(enterChildren))
        {
            enterChildren = false;
            if (property.name == "m_Script")
            {
                continue;
            }

            Study3DirectionInspectorGUI.DrawProperty(property, GetSelectedMode());
        }

        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(settings, "Edit Study3 Selection Settings");
            settingsObject.ApplyModifiedProperties();
            EditorUtility.SetDirty(settings);

            foreach (Object inspectedTarget in targets)
            {
                BallSpawner spawner = inspectedTarget as BallSpawner;
                if (spawner == null)
                {
                    continue;
                }

                Undo.RecordObject(spawner, "Apply Study3 Selection Settings");
                spawner.ApplySelectionSettings();
                EditorUtility.SetDirty(spawner);
            }
        }
        else
        {
            settingsObject.ApplyModifiedProperties();
        }

        EditorGUI.indentLevel--;
    }
}
