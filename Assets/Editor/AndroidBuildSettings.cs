using System;
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

internal static class AndroidBuildSettings
{
    private const BuildTargetGroup Android = BuildTargetGroup.Android;
    private static readonly string OpenXRLoaderName = typeof(OpenXRLoader).FullName;

    [MenuItem("VR Ori/Configure Meta Quest")]
    private static void ConfigureQuest()
    {
        if (!BuildPipeline.IsBuildTargetSupported(Android, BuildTarget.Android))
        {
            Debug.LogError("Install Android Build Support before configuring Meta Quest.");
            return;
        }

        if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey,
                out XRGeneralSettingsPerBuildTarget settings))
        {
            settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(settings,
                AssetDatabase.GenerateUniqueAssetPath("Assets/Settings/XRGeneralSettingsPerBuildTarget.asset"));
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, settings, true);
        }

        if (!settings.HasManagerSettingsForBuildTarget(Android))
            settings.CreateDefaultManagerSettingsForBuildTarget(Android);

        XRGeneralSettings generalSettings = settings.SettingsForBuildTarget(Android);
        if (!XRPackageMetadataStore.AssignLoader(generalSettings.Manager, OpenXRLoaderName, Android))
        {
            Debug.LogError("Could not assign the Android OpenXR loader.");
            return;
        }

        FeatureHelpers.RefreshFeatures(Android);
        OpenXRSettings openXR = OpenXRSettings.GetSettingsForBuildTargetGroup(Android);
        EnableFeature<MetaQuestFeature>(openXR);
        EnableFeature<OculusTouchControllerProfile>(openXR);
        EnableFeature<MetaQuestTouchPlusControllerProfile>(openXR);
        EnableFeature<MetaQuestTouchProControllerProfile>(openXR);
        generalSettings.InitManagerOnStart = true;
        EditorUtility.SetDirty(generalSettings);
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        Debug.Log("Meta Quest configured. Build for Android.");
    }

    [MenuItem("VR Ori/Configure Android Phone")]
    private static void ConfigurePhone()
    {
        if (EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey,
                out XRGeneralSettingsPerBuildTarget settings) &&
            settings.HasManagerSettingsForBuildTarget(Android))
        {
            XRGeneralSettings generalSettings = settings.SettingsForBuildTarget(Android);
            if (XRPackageMetadataStore.IsLoaderAssigned(OpenXRLoaderName, Android) &&
                !XRPackageMetadataStore.RemoveLoader(generalSettings.Manager, OpenXRLoaderName, Android))
            {
                Debug.LogError("Could not remove the Android OpenXR loader.");
                return;
            }

            generalSettings.InitManagerOnStart = false;
            EditorUtility.SetDirty(generalSettings);
            AssetDatabase.SaveAssets();
        }

        Debug.Log("Android phone configured. Build for Android.");
    }

    private static void EnableFeature<T>(OpenXRSettings settings) where T : OpenXRFeature
    {
        T feature = settings.GetFeature<T>();
        if (feature == null)
            throw new InvalidOperationException($"Missing OpenXR feature {typeof(T).Name}.");

        feature.enabled = true;
        EditorUtility.SetDirty(feature);
    }
}
