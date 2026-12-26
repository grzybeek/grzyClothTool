using System;
using System.Collections.Generic;

namespace CodeWalker
{
    /// <summary>
    /// Minimal translation bridge for the 3D preview form. The host application
    /// (grzyClothTool) fills <see cref="Strings"/> whenever its UI language changes;
    /// missing keys fall back to English, then to the key itself.
    /// </summary>
    public static class PvLang
    {
        public static Dictionary<string, string> Strings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, string> English = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Pv_Initialising"] = "Initialising",
            ["Pv_Scanning"] = "Scanning...",
            ["Pv_Geometries"] = "{0} geometries",
            ["Pv_Status"] = "Drawn: {0} geom, Loaded: {1} dr, {2} tx, Vram: {3}, Fps: {4}",
            ["Pv_CloudsWarning"] = "Warning: Clouds loading failed",
            ["Pv_GtaFilesCorrupted"] = "Error: GTA V files not found or corrupted. 3D Preview unavailable.",
            ["Pv_KeysNotFound"] = "Keys not found! This shouldn't happen.",
            ["Pv_ShaderError"] = "Error loading shaders!",
            ["Pv_SelectedNode"] = "Selected ({0})",
            ["Pv_SavedNode"] = "Saved ({0})",
            ["Pv_LodHigh"] = "High Detail",
            ["Pv_LodMed"] = "Medium Detail",
            ["Pv_LodLow"] = "Low Detail",
            ["Pv_LodVLow"] = "Very Low Detail",
            ["Pv_TabPed"] = "Ped",
            ["Pv_TabModels"] = "Models",
            ["Pv_TabTextures"] = "Textures",
            ["Pv_TabOptions"] = "Options",
            ["Pv_TabCamera"] = "Camera",
            ["Pv_Ped"] = "Ped:",
            ["Pv_Custom"] = "Custom:",
            ["Pv_PolygonCount"] = "Polygon count: ",
            ["Pv_VertexCount"] = "Vertex count:",
            ["Pv_SelectedDrawable"] = "Selected drawable:",
            ["Pv_Animation"] = "Animation:",
            ["Pv_Clip"] = "Clip:",
            ["Pv_ClipDict"] = "Clip Dict:",
            ["Pv_PlaybackSpeed"] = "Playback speed:",
            ["Pv_EnableAnimation"] = "Enable animation",
            ["Pv_EnableRootMotion"] = "Enable root motion",
            ["Pv_LiveTexturePreview"] = "Live texture preview",
            ["Pv_Diffuse"] = "Diffuse",
            ["Pv_Normal"] = "Normal",
            ["Pv_Specular"] = "Specular",
            ["Pv_Enable"] = "Enable",
            ["Pv_Disable"] = "Disable",
            ["Pv_OnlySelectedDrawable"] = "Only Selected Drawable",
            ["Pv_AutoRotatePed"] = "Auto rotate Ped",
            ["Pv_EnableFloor"] = "Enable floor",
            ["Pv_Wireframe"] = "Wireframe",
            ["Pv_ShowSkeletons"] = "Show Skeletons",
            ["Pv_Shadows"] = "Shadows",
            ["Pv_HdrRendering"] = "HDR rendering",
            ["Pv_StatusBar"] = "Status bar",
            ["Pv_ErrorConsole"] = "Error console",
            ["Pv_TexSampler"] = "Tex sampler:",
            ["Pv_RenderMode"] = "Render mode:",
            ["Pv_TexCoords"] = "Tex coords:",
            ["Pv_TimeOfDay"] = "Time of day:",
            ["Pv_ControlLightDirection"] = "Control light direction",
            ["Pv_SaveAsDefault"] = "Save as default",
            ["Pv_ResetCamera"] = "Reset Camera",
            ["Pv_AddPreset"] = "Add preset",
            ["Pv_Position"] = "Position:",
            ["Pv_Rotation"] = "Rotation:",
            ["Pv_Distance"] = "Distance:",
            ["Pv_EmptyModelHint"] = "({0} for empty model)",
            ["Pv_NoFolderSpecified"] = "No folder specified",
            ["Pv_FolderDoesNotExist"] = "Folder \"{0}\" does not exist",
            ["Pv_ExeNotFound"] = "GTA5.exe not found in folder \"{0}\"",
            ["Pv_LoadingTimecycles"] = "Loading timecycles...",
            ["Pv_TimecycleFailed"] = "Warning: Timecycle loading failed",
            ["Pv_LoadingMaterials"] = "Loading materials...",
            ["Pv_MaterialsFailed"] = "Warning: Materials loading failed",
            ["Pv_LoadingWeather"] = "Loading weather...",
            ["Pv_WeatherFailed"] = "Warning: Weather loading failed",
            ["Pv_LoadingClouds"] = "Loading clouds...",
            ["Pv_AnimAlreadyLoaded"] = "Animation already loaded: {0}",
            ["Pv_AnimLoaded"] = "Loaded custom animation: {0}  ({1} clips)",
            ["Pv_InvalidAnimFile"] = "Invalid animation file: {0}",
            ["Pv_FileLoadError"] = "Error loading file {0}:\n{1}",
            ["Pv_Error"] = "Error",
        };

        /// <summary>Translate a key; falls back to English, then the key itself.</summary>
        public static string T(string key, params object[] args)
        {
            if (!Strings.TryGetValue(key, out var s) && !English.TryGetValue(key, out s))
            {
                s = key;
            }
            return args == null || args.Length == 0 ? s : string.Format(s, args);
        }

        /// <summary>Resolve a Pv_* key back from a translated value (for controls keyed by text).</summary>
        public static string KeyOf(string value)
        {
            foreach (var kv in Strings)
            {
                if (string.Equals(kv.Value, value, StringComparison.Ordinal)) return kv.Key;
            }
            foreach (var kv in English)
            {
                if (string.Equals(kv.Value, value, StringComparison.Ordinal)) return kv.Key;
            }
            return null;
        }
    }
}
