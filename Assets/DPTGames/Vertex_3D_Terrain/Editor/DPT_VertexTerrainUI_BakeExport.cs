using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

using DPT.Core.Editor;
using PremiumStyles = DPT.Core.Editor.DPT_CoreGUI.PremiumStyles;

namespace DPT.Vertex3DTerrain.Editor
{
    public partial class DPT_Vertex3DTerrainUI
    {
        [Range(0f, 1f)] public float decimationStrength = 0.5f;
        private void DrawAOBakerSection()
        {
            foldoutAO = EditorGUI.Foldout(EditorGUILayout.GetControlRect(false), foldoutAO, DPT_Localization.T("Raycast AO Baker"), true, DPT_CoreGUI.FoldoutHeaderStyle);
            if (!foldoutAO)
            {
                return;
            }

            _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.Panel);
            float oldLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 125f;

            aoSamples = DPT_ResponsiveGUI.IntSlider(DPT_TerrainHotkeys.Content("Ray Samples Quality", "Number of hemisphere raycasts fired per vertex. Higher values produce smoother, cleaner contact shadow gradients."), aoSamples, 16, 256);
            DPT_TooltipHelper.Set("Ray Samples: Number of hemisphere raycasts fired per vertex (higher = smoother contact shadows).");
            aoMaxDistance = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Max Shadow Distance", "Maximum distance in world meters to search for occluding geometry (e.g. cliffs, crevices, overhangs)."), aoMaxDistance, 0.1f, 10f);
            DPT_TooltipHelper.Set("Max Shadow Distance: Maximum search distance in meters for occluding geometry.");
            aoIntensity = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("AO Contrast / Intensity", "Exponential contrast curve multiplier for deep ambient shadows in crevices."), aoIntensity, 0.1f, 3f);
            DPT_TooltipHelper.Set("AO Contrast / Intensity: Contrast multiplier for deep ambient crevice shadows.");

            EditorGUILayout.Space(6);
            GUI.backgroundColor = DPT_CoreGUI.ButtonOrange;
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Bake AO", "Fires multi-directional raycasts and bakes contact ambient occlusion directly into vertex UV2 for static meshes."), GUILayout.Height(26)))
            {
                BakeDirectVertexAO();
            }
            DPT_TooltipHelper.Set("Bake AO: Computes ambient occlusion raycasts and bakes them directly into vertex UV2.");
            GUI.backgroundColor = Color.white;

            EditorGUIUtility.labelWidth = oldLabelWidth;
            DPT_ResponsiveGUI.EndVertical();
            EditorGUILayout.Space(4);
        }

        private void DrawLODSection()
        {
            foldoutLOD = EditorGUI.Foldout(EditorGUILayout.GetControlRect(false), foldoutLOD, DPT_Localization.T("Optimization & LODs"), true, DPT_CoreGUI.FoldoutHeaderStyle);
            if (!foldoutLOD)
            {
                return;
            }

            _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.Panel);
            float oldLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 140f;

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_Localization.T("Chunk Partitioning:"), DPT_Localization.TextWidth(140, DPT_Localization.T("Chunk Partitioning:"), GUI.skin.label));
            int[] gridOptions = { 1, 2, 4, 8 };
            string[] gridLabels = { "1x1 (Single)", "2x2 (4 Chunks)", "4x4 (16 Chunks)", "8x8 (64 Chunks)" };
            for (int g = 0; g < gridOptions.Length; g++)
            {
                int opt = gridOptions[g];
                bool isSel = lodChunkGrid == opt;
                GUI.backgroundColor = isSel ? DPT_CoreGUI.ButtonBlue : Color.white;
                GUIStyle style = (g == 0) ? PremiumStyles.MiniBtnLeft : (g == gridOptions.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                if (DPT_ResponsiveGUI.Button(new GUIContent(DPT_Localization.T(gridLabels[g]), DPT_Localization.T("Chunk grid: split the terrain into this many chunks.")), style, GUILayout.ExpandWidth(true)))
                {
                    lodChunkGrid = opt;
                }
            }
            GUI.backgroundColor = Color.white;
            DPT_ResponsiveGUI.EndHorizontal();
            DPT_TooltipHelper.Set("Chunk Partitioning: Slices large terrain meshes into an N x N spatial grid of chunks for distance culling and independent LOD levels.");

            EditorGUILayout.Space(4);
            lod1Ratio = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("LOD 1 Triangle Target", "Target polygon count ratio for LOD 1 (e.g. 0.50 = 50% of full mesh)."), lod1Ratio, 0.20f, 0.80f);
            DPT_TooltipHelper.Set("LOD 1 Triangle Target: Target polygon count ratio for LOD 1.");

            lod2Ratio = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("LOD 2 Triangle Target", "Target polygon count ratio for LOD 2 (e.g. 0.20 = 20% of full mesh)."), lod2Ratio, 0.05f, 0.40f);
            DPT_TooltipHelper.Set("LOD 2 Triangle Target: Target polygon count ratio for LOD 2.");

            lodAggression = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("LOD Reduction Strength", "Higher values permit more simplification and small changes to smooth biome or shading gradients. Hard paint seams and important terrain features remain protected. Triangle targets are best-effort."), lodAggression, 0f, 1f);
            DPT_TooltipHelper.Set("LOD Reduction Strength: Higher values simplify more aggressively within silhouette, topology and biome-boundary protections.");

            EditorGUILayout.Space(4);
            lod0ScreenHeight = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("LOD 0 Screen Height", "Screen-relative transition threshold for full-resolution LOD 0."), lod0ScreenHeight, 0.10f, 0.80f);
            DPT_TooltipHelper.Set("LOD 0 Screen Height: Screen-relative transition height where LOD 0 switches to LOD 1.");

            lod1ScreenHeight = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("LOD 1 Screen Height", "Screen-relative transition threshold for LOD 1."), lod1ScreenHeight, 0.04f, 0.40f);
            DPT_TooltipHelper.Set("LOD 1 Screen Height: Screen-relative transition height where LOD 1 switches to LOD 2.");

            lod2ScreenHeight = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("LOD 2 Screen Height", "Screen-relative transition threshold for LOD 2 before being culled."), lod2ScreenHeight, 0.005f, 0.15f);
            DPT_TooltipHelper.Set("LOD 2 Screen Height: Screen-relative transition height where LOD 2 is culled.");

            EditorGUILayout.Space(4);

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            lodAddCollider = DPT_ResponsiveGUI.ToggleLeft(DPT_TerrainHotkeys.Content("Add MeshCollider", "Adds a MeshCollider to each chunk using the full detail LOD 0 mesh for accurate terrain collision."), lodAddCollider, GUILayout.Width(150));
            DPT_TooltipHelper.Set("Add MeshCollider: Uses LOD 0 geometry to preserve terrain collision detail.");

            lodHideOriginal = DPT_ResponsiveGUI.ToggleLeft(DPT_TerrainHotkeys.Content("Hide Original Mesh", "Disables the original un-chunked terrain mesh in the Hierarchy after baking LODs."), lodHideOriginal, GUILayout.ExpandWidth(true));
            DPT_TooltipHelper.Set("Hide Original Mesh: Hides the original mesh GameObject after generating chunks.");
            DPT_ResponsiveGUI.EndHorizontal();

            EditorGUILayout.Space(6);

            GUI.backgroundColor = DPT_CoreGUI.ButtonGreen;
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Generate Chunks & LODGroups", "Slices the terrain into chunks, decimates LOD 1 and LOD 2 with locked seams, and sets up Unity LODGroup components automatically."), GUILayout.Height(28)))
            {
                DPT_SurfaceChunkUtility.ChunkGenerationSettings settings = new()
                {
                    gridX = lodChunkGrid,
                    gridZ = lodChunkGrid,
                    lod1Ratio = lod1Ratio,
                    lod2Ratio = lod2Ratio,
                    aggression = lodAggression,
                    lod0ScreenHeight = lod0ScreenHeight,
                    lod1ScreenHeight = lod1ScreenHeight,
                    lod2ScreenHeight = lod2ScreenHeight,
                    addMeshCollider = lodAddCollider,
                    hideOriginalMesh = lodHideOriginal,
                    animateCrossFading = true
                };

                List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                if (allTiles != null && allTiles.Count > 1)
                {
                    _ = DPT_SurfaceChunkUtility.GenerateChunksAndLODs(allTiles, settings, groundLibrary);
                }
                else if (targetObject != null)
                {
                    _ = DPT_SurfaceChunkUtility.GenerateChunksAndLODs(targetObject, settings, library: groundLibrary);
                }
            }
            DPT_TooltipHelper.Set("Generate Chunks & LODGroups: Slices terrain, bakes LODs with gapless locked seams, and configures native LODGroups.");
            GUI.backgroundColor = Color.white;

            EditorGUIUtility.labelWidth = oldLabelWidth;
            DPT_ResponsiveGUI.EndVertical();
            EditorGUILayout.Space(4);
        }

        private void DrawOutputSettingsSection()
        {
            foldoutOutput = EditorGUI.Foldout(EditorGUILayout.GetControlRect(false), foldoutOutput, DPT_Localization.T("Output Settings"), true, DPT_CoreGUI.FoldoutHeaderStyle);
            if (!foldoutOutput)
            {
                return;
            }

            _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.Panel);
            float oldLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 125f;

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            groundLibrary = (DPT_BiomeLibrary)DPT_ResponsiveGUI.ObjectField(DPT_TerrainHotkeys.Content("Biome Library", "The ScriptableObject asset holding all Biomes, color ramps, roughness, metallic, and texture parameters."), groundLibrary, typeof(DPT_BiomeLibrary), false);
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("New Preset", "Duplicates the active Biome Library into a new unique project asset and assigns it."), PremiumStyles.MiniBtn, DPT_Localization.TextWidth(85, DPT_TerrainHotkeys.Content("New Preset", "Duplicates the active Biome Library into a new unique project asset and assigns it."), PremiumStyles.MiniBtn)))
            {
                DuplicateLibraryAsset();
            }
            DPT_ResponsiveGUI.EndHorizontal();
            DPT_TooltipHelper.Set("Biome Library: ScriptableObject holding all Biomes, color ramps, and textures.");

            EditorGUILayout.Space(4);

            int resolvedRes = 512;
            int groundCount = groundLibrary != null && groundLibrary.terrainBiomes != null ? groundLibrary.terrainBiomes.Count : 0;
            TextureArrayCompression compMode = TextureArrayCompression.HighQuality_DXT5_BC7;

            if (groundLibrary != null)
            {
                DPT_GroundAtlasCompiler.SourceResolutionStats resStats = DPT_GroundAtlasCompiler.AnalyzeSourceResolutions(groundLibrary);
                resolvedRes = resStats.resolvedResolution;
                compMode = groundLibrary.compressionMode;

                EditorGUI.BeginChangeCheck();
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Label(DPT_Localization.T("Resolution:"), DPT_Localization.TextWidth(75, DPT_Localization.T("Resolution:"), GUI.skin.label));

                string autoLabel = $"Auto ({resolvedRes}x{resolvedRes})";
                string[] resLabels = { autoLabel, "256x256", "512x512", "1024x1024", "2048x2048", "4096x4096", "8192x8192" };
                int[] resValues = { 0, 256, 512, 1024, 2048, 4096, 8192 };

                int curResIdx = 0;
                for (int r = 0; r < resValues.Length; r++)
                {
                    if ((int)groundLibrary.compileResolution == resValues[r]) { curResIdx = r; break; }
                }

                int newResIdx = DPT_ResponsiveGUI.Popup(curResIdx, DPT_Localization.T(resLabels), GUILayout.ExpandWidth(true));

                DPT_TooltipHelper.Set("Texture resolution used when compiling the biome library.");
                if (newResIdx != curResIdx)
                {
                    groundLibrary.compileResolution = (TextureArrayResolution)resValues[newResIdx];
                }

                DPT_ResponsiveGUI.Space(6);
                DPT_ResponsiveGUI.Label(DPT_Localization.T("Compression:"), DPT_Localization.TextWidth(85, DPT_Localization.T("Compression:"), GUI.skin.label));
                groundLibrary.compressionMode = (TextureArrayCompression)DPT_ResponsiveGUI.EnumPopup(groundLibrary.compressionMode, GUILayout.ExpandWidth(true));

                DPT_TooltipHelper.Set("Texture array compression format used during compilation.");
                DPT_ResponsiveGUI.Space(6);
                groundLibrary.generateMipmaps = DPT_ResponsiveGUI.Toggle(groundLibrary.generateMipmaps, DPT_TerrainHotkeys.Content("Mipmaps", "Generates trilinear mipmaps for seamless distance filtering."), GUILayout.ExpandWidth(false));
                DPT_ResponsiveGUI.EndHorizontal();

                if (EditorGUI.EndChangeCheck())
                {
                    EditorUtility.SetDirty(groundLibrary);
                }

                if (resStats.hasUpscaleWarning)
                {
                    EditorGUILayout.Space(2);
                    EditorGUILayout.HelpBox(DPT_Localization.T($"Upscale Warning: '{resStats.minPresetName}' ({resStats.minTextureType}) is {resStats.minResolution}x{resStats.minResolution}, lower than the target {resStats.targetResolution}x{resStats.targetResolution}. Upscaling may cause blurriness. Consider using Auto or {resStats.minResolution}x{resStats.minResolution}."), MessageType.Warning);
                }

                if (resStats.targetResolution >= 4096)
                {
                    EditorGUILayout.Space(2);
                    string vramNote = resStats.targetResolution == 8192 ? "Extreme VRAM (1GB+) and may exceed slice limits on older GPUs" : "High VRAM requirement (~256MB - 512MB)";
                    EditorGUILayout.HelpBox(DPT_Localization.T($"Large Array Notice: {resStats.targetResolution}x{resStats.targetResolution} selected. {vramNote}. Compilation may take slightly longer."), MessageType.Info);
                }
            }

            EditorGUILayout.Space(4);

            Mesh mesh = null;
            if (targetObject != null && targetObject.TryGetComponent(out MeshFilter mf))
            {
                mesh = mf.sharedMesh;
            }

            if (mesh != null)
            {
                int vCount = mesh.vertexCount;
                int tCount = (int)mesh.GetIndexCount(0) / 3;
                long meshBytes = (vCount * 52L) + (tCount * 6L);

                Texture detailArr = targetObject.TryGetComponent(out MeshRenderer mr) && mr.sharedMaterial != null ? mr.sharedMaterial.GetTexture("_Ground_Detail_Array") : null;
                float bytesPerPixel = compMode == TextureArrayCompression.HighQuality_DXT5_BC7 ? 1.0f : 4.0f;
                float mipFactor = (groundLibrary != null && groundLibrary.generateMipmaps) ? 1.333f : 1.0f;
                string debugInfo = "Estimated array memory";
                long actualArrayBytes = detailArr != null
                    ? DPT_SurfaceFootprintComparer.GetTextureVRAMBytes(detailArr, out debugInfo)
                    : (long)(groundCount * 2L * (resolvedRes * resolvedRes * bytesPerPixel * mipFactor));
                _ = DPT_ResponsiveGUI.BeginVertical(EditorStyles.helpBox);
                DPT_ResponsiveGUI.Label(DPT_Localization.T("<b>Live Resource Footprint</b>"), RichLabelStyle);

                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.LabelField(DPT_Localization.T("Geometry"), $"{tCount:N0} tris  |  {vCount:N0} verts");
                DPT_ResponsiveGUI.LabelField(DPT_Localization.T("Mesh VRAM"), DPT_SurfaceFootprintComparer.FormatBytes(meshBytes));
                DPT_ResponsiveGUI.EndHorizontal();

                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.LabelField(new GUIContent(DPT_Localization.T("Array VRAM"), DPT_Localization.T(string.IsNullOrEmpty(debugInfo) ? "Estimated array memory" : debugInfo)), new GUIContent(DPT_Localization.T($"{DPT_SurfaceFootprintComparer.FormatBytes(actualArrayBytes)} ({groundCount} biomes)")));
                DPT_ResponsiveGUI.LabelField(DPT_Localization.T("Palette VRAM"), DPT_SurfaceFootprintComparer.FormatBytes(groundCount * 4 * 128 * 4));
                DPT_ResponsiveGUI.EndHorizontal();

                DPT_ResponsiveGUI.EndVertical();
                EditorGUILayout.Space(4);
            }

            EditorGUILayout.Space(2);
            _ = DPT_ResponsiveGUI.BeginHorizontal();
            GUI.backgroundColor = DPT_CoreGUI.ButtonGreen;
            if (GUILayout.Button(DPT_TerrainHotkeys.Content("Save to Prefab", "Saves all painted vertex colors, blend weights, and UV data permanently into the mesh asset and prefab on disk."), PremiumStyles.MiniBtnLeft, GUILayout.ExpandWidth(true), GUILayout.Height(26)))
            {
                SaveMeshChanges();
            }
            DPT_TooltipHelper.Set("Save to Prefab: Permanently saves painted vertex colors, blend weights, and UV data into the mesh asset on disk.");

            GUI.backgroundColor = new Color(0.2f, 0.85f, 0.45f);
            if (GUILayout.Button(DPT_TerrainHotkeys.Content("Bake Surface Data", "Bakes compact static and dynamic biome data for runtime raycasting without mesh Read/Write. When a scatter profile is assigned, also bakes placement geometry so scatter can generate from non-readable terrain meshes. Scatter generation runs synchronously on the main thread; rebake after terrain edits."), PremiumStyles.MiniBtnRight, GUILayout.ExpandWidth(true), GUILayout.Height(26)))
            {
                BakeSurfaceData();
            }
            DPT_TooltipHelper.Set("Bake Surface Data: Creates compact biome data for runtime raycasting. With a scatter profile assigned, includes placement geometry so runtime scatter does not need terrain mesh Read/Write. Scatter generation runs synchronously on the main thread; rebake after terrain edits.");
            GUI.backgroundColor = Color.white;
            DPT_ResponsiveGUI.EndHorizontal();

            EditorGUILayout.Space(2);
            _ = DPT_ResponsiveGUI.BeginHorizontal();
            GUI.backgroundColor = DPT_CoreGUI.ButtonBlue;
            if (GUILayout.Button(DPT_TerrainHotkeys.Content("Compile Terrain Textures", "Bakes all Biome color ramps into PNG micro-atlas and bundles detail/normal textures into Texture2DArrays directly in the terrain folder."), PremiumStyles.MiniBtnLeft, GUILayout.ExpandWidth(true), GUILayout.Height(26)))
            {
                RebuildLibraryAssets();
            }
            DPT_TooltipHelper.Set("Compile Terrain Textures: Compiles micro-atlas and texture arrays directly into the active terrain folder in 'Generated_Terrains'.");

            GUI.backgroundColor = DPT_CoreGUI.ButtonOrange;
            if (GUILayout.Button(DPT_TerrainHotkeys.Content("Make Standalone Copy", "Clones dedicated textures and a material copy directly into this terrain's folder ('Generated_Terrains'), isolating it from future changes to the shared library."), PremiumStyles.MiniBtnRight, GUILayout.ExpandWidth(true), GUILayout.Height(26)))
            {
                BakeStandaloneTerrainTextures();
            }
            DPT_TooltipHelper.Set("Make Standalone Copy: Creates dedicated local textures and material for this terrain tile, decoupling it from the shared library.");
            GUI.backgroundColor = Color.white;
            DPT_ResponsiveGUI.EndHorizontal();

            EditorGUIUtility.labelWidth = oldLabelWidth;
            DPT_ResponsiveGUI.EndVertical();
            EditorGUILayout.Space(4);
        }

        private string hotkeySearch = "";
        private bool hotkeyReference;
        private readonly System.Collections.Generic.HashSet<string> openHotkeyGroups = new() { "Tools" };
        private static string HotkeyGroup(DPT_TerrainHotkeys.Binding binding) =>
            binding.id.StartsWith("brush.") ? "Brush adjustments" : binding.id.StartsWith("palette.") ? "Biome palette" :
            binding.context == DPT_TerrainHotkeys.Context.General ? "Tools" : binding.context + " mode";

        private void DrawShortcutsCheatSheet()
        {
            foldoutShortcuts = EditorGUI.Foldout(EditorGUILayout.GetControlRect(false), foldoutShortcuts, DPT_Localization.T("Hotkey Sheet"), true, DPT_CoreGUI.FoldoutHeaderStyle);
            if (!foldoutShortcuts) { if (DPT_TerrainHotkeys.IsRecording) DPT_TerrainHotkeys.CancelRecording(); return; }
            DPT_ResponsiveGUI.BeginVertical(PremiumStyles.Panel);
            EditorGUILayout.HelpBox(DPT_Localization.T("Click a shortcut, then press its new key combination. Escape cancels recording. Changes save automatically for this editor user. Mode shortcuts can share keys with other modes. Text fields and fly-camera controls keep their normal keys."), MessageType.None);
            bool narrow = DPT_ResponsiveGUI.AvailableWidth < 520f;
            float resetWidth = Mathf.Max(50f, EditorStyles.miniButton.CalcSize(new GUIContent(DPT_Localization.T("Reset"))).x + 6f);
            Rect toolbar = EditorGUILayout.GetControlRect(false);
            float defaultsWidth = Mathf.Min(toolbar.width * .48f, EditorStyles.miniButton.CalcSize(new GUIContent(DPT_Localization.T("Restore Defaults"))).x + 8f);
            Rect searchRect = new(toolbar.x, toolbar.y, toolbar.width - defaultsWidth - 6, toolbar.height);
            GUI.SetNextControlName("TerrainHotkeySearch");
            hotkeySearch = EditorGUI.TextField(searchRect, hotkeySearch, EditorStyles.toolbarSearchField);
            if (hotkeySearch.Length == 0 && GUI.GetNameOfFocusedControl() != "TerrainHotkeySearch")
                GUI.Label(new Rect(searchRect.x + 16, searchRect.y, searchRect.width - 20, searchRect.height), DPT_Localization.T("Search shortcuts"), EditorStyles.miniLabel);
            if (GUI.Button(new Rect(toolbar.xMax - defaultsWidth, toolbar.y, defaultsWidth, toolbar.height), new GUIContent(DPT_Localization.T("Restore Defaults"), DPT_Localization.T("Restore every terrain shortcut to its original binding.")), EditorStyles.miniButton)) DPT_TerrainHotkeys.RestoreDefaults();
            if (DPT_TerrainHotkeys.IsRecording)
            {
                Rect recording = EditorGUILayout.GetControlRect(false);
                GUI.Label(new Rect(recording.x, recording.y, recording.width - resetWidth - 6, recording.height), DPT_Localization.T("Press a key combination…"), EditorStyles.boldLabel);
                if (GUI.Button(new Rect(recording.xMax - resetWidth, recording.y, resetWidth, recording.height), DPT_Localization.T("Cancel"), EditorStyles.miniButton)) DPT_TerrainHotkeys.CancelRecording();
            }
            if (!string.IsNullOrEmpty(DPT_TerrainHotkeys.BindingError)) EditorGUILayout.HelpBox(DPT_TerrainHotkeys.BindingError, MessageType.Warning);
            bool searching = !string.IsNullOrWhiteSpace(hotkeySearch);
            string[] groups = { "Tools", "Brush adjustments", "Biome palette", "Brush mode", "Mask mode", "Path mode", "Gradient mode", "Dusting mode" };
            GUIStyle descriptionStyle = new(EditorStyles.miniLabel) { wordWrap = true, alignment = TextAnchor.MiddleLeft };
            GUIStyle keyStyle = new(EditorStyles.miniButton) { clipping = TextClipping.Clip };
            foreach (string group in groups)
            {
                bool hasMatches = false;
                foreach (var binding in DPT_TerrainHotkeys.Bindings) if (HotkeyGroup(binding) == group && HotkeyMatchesSearch(binding)) { hasMatches = true; break; }
                if (!hasMatches) continue;
                EditorGUILayout.Space(3);
                bool open = searching || openHotkeyGroups.Contains(group);
                bool next = EditorGUI.Foldout(EditorGUILayout.GetControlRect(false), open, DPT_Localization.T(group), true);
                if (!searching) { if (next) openHotkeyGroups.Add(group); else openHotkeyGroups.Remove(group); }
                if (!next) continue;
                foreach (var binding in DPT_TerrainHotkeys.Bindings)
                {
                    if (HotkeyGroup(binding) != group || !HotkeyMatchesSearch(binding)) continue;
                    string description = DPT_Localization.T(binding.description);
                    float descriptionWidth = narrow ? DPT_ResponsiveGUI.AvailableWidth : Mathf.Max(80f, DPT_ResponsiveGUI.AvailableWidth - 240f - resetWidth);
                    float descriptionHeight = Mathf.Max(EditorGUIUtility.singleLineHeight, descriptionStyle.CalcHeight(new GUIContent(description), descriptionWidth));
                    Rect row = EditorGUILayout.GetControlRect(false, narrow ? descriptionHeight + EditorGUIUtility.singleLineHeight + 2 : descriptionHeight);
                    Rect text = new(row.x, row.y, narrow ? row.width : Mathf.Max(80, row.width - 240 - resetWidth), descriptionHeight);
                    GUI.Label(text, new GUIContent(description, binding.id), descriptionStyle);
                    float controlsX = narrow ? row.x : text.xMax + 6;
                    float controlsY = narrow ? text.yMax + 2 : row.y;
                    float available = row.xMax - controlsX;
                    Rect reset = new(row.xMax - resetWidth, controlsY, resetWidth, EditorGUIUtility.singleLineHeight);
                    Rect clear = new(reset.x - 26, controlsY, 22, reset.height);
                    Rect key = new(controlsX, controlsY, Mathf.Max(30, available - resetWidth - 32), reset.height);
                    bool capturing = DPT_TerrainHotkeys.RecordingId == binding.id;
                    Color previous = GUI.backgroundColor;
                    if (capturing) GUI.backgroundColor = new Color(.25f, .65f, 1f);
                    if (GUI.Button(key, new GUIContent(capturing ? DPT_Localization.T("Press keys…") : binding.Keys, DPT_Localization.T("Click to record a new shortcut. Escape cancels.") + "\n" + binding.Keys), keyStyle))
                    {
                        if (capturing) DPT_TerrainHotkeys.CancelRecording(); else DPT_TerrainHotkeys.BeginRecording(binding.id);
                    }
                    GUI.backgroundColor = previous;
                    using (new EditorGUI.DisabledScope(binding.key == KeyCode.None && !capturing))
                        if (GUI.Button(clear, new GUIContent("×", DPT_Localization.T("Clear this shortcut.")), EditorStyles.miniButton)) { DPT_TerrainHotkeys.CancelRecording(); DPT_TerrainHotkeys.TrySet(binding.id, KeyCode.None); }
                    using (new EditorGUI.DisabledScope(!binding.IsCustomized))
                        if (GUI.Button(reset, new GUIContent(DPT_Localization.T("Reset"), DPT_Localization.T("Restore this shortcut to its default.")), EditorStyles.miniButton)) { DPT_TerrainHotkeys.CancelRecording(); DPT_TerrainHotkeys.ResetBinding(binding.id); }
                }
            }
            hotkeyReference = EditorGUI.Foldout(EditorGUILayout.GetControlRect(false), hotkeyReference, DPT_Localization.T("Mouse gestures and Unity shortcuts"), true);
            if (hotkeyReference)
            {
                EditorGUILayout.HelpBox(DPT_Localization.T("These gestures and Unity undo/redo keys stay fixed."), MessageType.None);
                string[] keys = { "Shift + ScrollWheel", "Ctrl/Cmd + Z", "Shift + Drag", "Ctrl + Drag", "Ctrl + Click", "Shift + Click (Path)" };
                string[] descriptions = { "Interactive brush radius", "Undo (Shift for redo); Ctrl/Cmd + Y also redoes", "Temporarily smooth geometry / blend paint; subtract faces in Mask mode or endpoint picking", "Lower / deflate geometry", "Sample a biome in Paint mode", "Constrain new or dragged path nodes to X/Z" };
                for (int i = 0; i < keys.Length; i++) DPT_ResponsiveGUI.Label(keys[i] + ": " + DPT_Localization.T(descriptions[i]), descriptionStyle);
            }
            DPT_ResponsiveGUI.EndVertical();
            EditorGUILayout.Space(4);
        }
        private bool HotkeyMatchesSearch(DPT_TerrainHotkeys.Binding b) => string.IsNullOrWhiteSpace(hotkeySearch) ||
            (DPT_Localization.T(b.description) + " " + b.description + " " + b.id + " " + b.Keys + " " + DPT_Localization.T(HotkeyGroup(b)) + " " + HotkeyGroup(b)).IndexOf(hotkeySearch.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;

        private void BakeDirectVertexAO()
        {
            if (targetObject == null)
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("No Target Selected"), DPT_Localization.T("Please select a target mesh or object first."), DPT_Localization.T("OK"));
                return;
            }

            MeshFilter filter = targetObject.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null)
            {
                return;
            }

            using var undoScope = DPT_UndoUtility.BeginTerrainAction("Bake Ambient Occlusion");
            DPT_UndoUtility.RecordTileUndo(mesh, "Bake Ambient Occlusion", targetObject);
            float[] bakedAO = DPT_SurfaceAOBaker.BakeMeshAO(mesh, targetObject.transform, aoSamples, aoMaxDistance, aoIntensity);

            List<Vector2> uv2 = new();
            mesh.GetUVs(2, uv2);
            if (uv2 == null || uv2.Count != mesh.vertexCount)
            {
                uv2 = new List<Vector2>(new Vector2[mesh.vertexCount]);
            }

            for (int i = 0; i < mesh.vertexCount; i++)
            {
                float ao = (bakedAO != null && i < bakedAO.Length) ? bakedAO[i] : 1f;
                float featureID = uv2[i].y;
                uv2[i] = new Vector2(ao, featureID);
            }
            mesh.SetUVs(2, uv2);

            EditorUtility.SetDirty(mesh);
        }

        private void ExecuteSmartGeometryCleanup()
        {
            if (decimationStrength <= 0f)
            {
                return;
            }
            if (targetObject == null)
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("No Target Selected"), DPT_Localization.T("Please select a Vertex Terrain object in the Hierarchy to clean up its geometry."), DPT_Localization.T("OK"));
                return;
            }

            MeshFilter mf = targetObject.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null)
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("No Mesh Found"), DPT_Localization.T("Selected GameObject does not have a valid MeshFilter and Mesh."), DPT_Localization.T("OK"));
                return;
            }

            Mesh mesh = mf.sharedMesh;
            using var undoScope = DPT_UndoUtility.BeginTerrainAction("Clean Up Redundant Geometry");
            DPT_UndoUtility.RecordTilesUndo(DPT_GroundBrushUtility.GetAllActiveTerrainTiles(), "Clean Up Redundant Geometry");
            DPT_UndoUtility.RecordTileUndo(mesh, "Clean Up Redundant Geometry", targetObject);

            DPT_SurfaceDecimationUtility.CleanupResult res = DPT_SurfaceDecimationUtility.CleanupMeshGeometry(
                mesh,
                targetObject.transform,
                planarAngleTolerance: 1.8f,
                maxEdgeLength: 6.0f,
                protectBiomeBorders: true,
                strength: decimationStrength);

            if (res.success && res.cleanedTriangles < res.originalTriangles)
            {
                List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                if (allTiles.Count > 1)
                {
                    DPT_TileSeamLedger.SynchronizeSeams(allTiles, brushSettings.isSmoothShaded);
                    DPT_TileSeamLedger.SynchronizeSeamBiomes(allTiles);
                }

                string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(targetObject);
                if (!string.IsNullOrEmpty(folder))
                {
                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                }

            }

            Repaint();
            SceneView.RepaintAll();
        }

        private void ToggleMeshShading()
        {
            using var undoScope = DPT_UndoUtility.BeginTerrainAction("Toggle Mesh Shading");
            Undo.RecordObject(this, "Toggle Mesh Shading");
            brushSettings.isSmoothShaded = !brushSettings.isSmoothShaded;

            List<DPT_GroundBrushUtility.TerrainTileContext> tiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            if (tiles != null && tiles.Count > 0)
            {
                foreach (DPT_GroundBrushUtility.TerrainTileContext t in tiles)
                {
                    if (t.mesh == null)
                    {
                        continue;
                    }

                    DPT_UndoUtility.RecordTileUndo(t.mesh, "Toggle Mesh Shading");
                    DPT_SurfaceMathUtility.ApplyNormalsAndTangents(t.mesh, brushSettings.isSmoothShaded);
                    t.mesh.UploadMeshData(false);
                    EditorUtility.SetDirty(t.mesh);
                }
            }
            else if (targetObject != null)
            {
                MeshFilter mf = targetObject.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    DPT_UndoUtility.RecordTileUndo(mf.sharedMesh, "Toggle Mesh Shading");
                    DPT_SurfaceMathUtility.ApplyNormalsAndTangents(mf.sharedMesh, brushSettings.isSmoothShaded);
                    mf.sharedMesh.UploadMeshData(false);
                    EditorUtility.SetDirty(mf.sharedMesh);
                }
            }

            Repaint();
            SceneView.RepaintAll();
        }

        private void SaveMeshChanges()
        {
            if (targetObject == null)
            {
                return;
            }

            MeshFilter filter = targetObject.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null)
            {
                string existingPath = AssetDatabase.GetAssetPath(filter.sharedMesh);
                string terrainName = targetObject.name.Trim().Replace(" ", "_");
                string targetFolder = !string.IsNullOrEmpty(existingPath)
                    ? System.IO.Path.GetDirectoryName(existingPath).Replace('\\', '/')
                    : $"Assets/DPTGames/Vertex_3D_Terrain/Generated_Terrains/{terrainName}";
                DPT_SurfaceIOUtility.EnsureDirectoryExists(targetFolder);

                Mesh savedMesh = DPT_SurfaceIOUtility.SaveMeshAsset(filter.sharedMesh, targetFolder, $"{terrainName}_Mesh", true);
                if (savedMesh != null)
                {
                    filter.sharedMesh = savedMesh;
                    if (targetObject.TryGetComponent(out MeshCollider mc))
                    {
                        DPT_TerrainCollisionUtility.EnablePreBake(savedMesh, mc.convex);
                        mc.sharedMesh = savedMesh;
                    }
                }
                _ = DPT_SurfaceDataBaker.BakeSurfaceDataForObject(targetObject, groundLibrary, targetFolder);
                _ = DPT_SurfaceIOUtility.SaveAsNewPrefab(targetObject, targetFolder, terrainName);

                EditorUtility.SetDirty(filter.sharedMesh);
                AssetDatabase.SaveAssets();
            }
        }

        private void BakeSurfaceData()
        {
            if (targetTiles == null || targetTiles.Count == 0)
            {
                Debug.LogWarning(DPT_Localization.T("No terrain target tiles found."), this);
                return;
            }

            try
            {
                int bakedCount = DPT_SurfaceDataBaker.BakeAllActiveTiles(targetTiles, groundLibrary);
                if (bakedCount == 0)
                {
                    Debug.LogWarning(DPT_Localization.T("No active terrain tiles found to bake."), this);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SurfaceDataBaker] Failed to bake surface data: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private void BakeStandaloneTerrainTextures()
        {
            if (targetObject == null || groundLibrary == null)
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("Cannot Make Standalone"), DPT_Localization.T("Please assign a target terrain object and Biome Library first."), DPT_Localization.T("OK"));
                return;
            }

            string terrainName = targetObject.name.Trim().Replace(" ", "_");
            string targetFolder;
            MeshFilter filter = targetObject.GetComponent<MeshFilter>();
            string existingPath = filter != null && filter.sharedMesh != null ? AssetDatabase.GetAssetPath(filter.sharedMesh) : null;
            targetFolder = !string.IsNullOrEmpty(existingPath)
                ? System.IO.Path.GetDirectoryName(existingPath).Replace('\\', '/')
                : $"Assets/DPTGames/Vertex_3D_Terrain/Generated_Terrains/{terrainName}";

            string worldName = System.IO.Path.GetFileName(targetFolder);
            DPT_SurfaceIOUtility.EnsureDirectoryExists(targetFolder);

            string atlasFile = $"SYS_{worldName}_MicroAtlas.png";
            string detailFile = $"SYS_{worldName}_DetailArray.asset";

            EditorUtility.DisplayProgressBar("Making Standalone Terrain", "Baking Micro-Atlas...", 0.3f);
            Texture2D microAtlas = DPT_GroundAtlasCompiler.CompileMicroAtlas(groundLibrary, targetFolder, atlasFile);

            EditorUtility.DisplayProgressBar("Making Standalone Terrain", "Baking Texture Array...", 0.7f);
            Texture2DArray detailArray = DPT_GroundAtlasCompiler.CompileDetailArray(groundLibrary, targetFolder, detailFile);

            if (targetObject.TryGetComponent(out MeshRenderer mr) && mr.sharedMaterial != null)
            {
                Material oldMat = mr.sharedMaterial;
                string matPath = $"{targetFolder}/{worldName}_Mat.mat";
                Material standaloneMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (standaloneMat == null)
                {
                    standaloneMat = new Material(oldMat) { name = $"{worldName}_Mat" };
                    AssetDatabase.CreateAsset(standaloneMat, matPath);
                }

                DPT_GroundAtlasCompiler.BindCompiledAssetsToMaterial(standaloneMat, microAtlas, detailArray, groundLibrary.terrainBiomes.Count);
                mr.sharedMaterial = standaloneMat;
                EditorUtility.SetDirty(mr);

                MeshRenderer[] allRenderers = DPT_EditorCompat.FindSceneObjects<MeshRenderer>();
                foreach (MeshRenderer r in allRenderers)
                {
                    if (r != mr && r.sharedMaterial == oldMat && DPT_GroundBrushUtility.IsTerrainTile(r.gameObject))
                    {
                        r.sharedMaterial = standaloneMat;
                        EditorUtility.SetDirty(r);
                    }
                }
            }

            EditorUtility.ClearProgressBar();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ClearTextureCache();

            Repaint();
            SceneView.RepaintAll();
        }

        private void DuplicateLibraryAsset()
        {
            if (groundLibrary == null)
            {
                return;
            }

            string sourcePath = AssetDatabase.GetAssetPath(groundLibrary);
            string newPath = AssetDatabase.GenerateUniqueAssetPath(sourcePath.Replace(".asset", "_Copy.asset"));

            if (AssetDatabase.CopyAsset(sourcePath, newPath))
            {
                groundLibrary = AssetDatabase.LoadAssetAtPath<DPT_BiomeLibrary>(newPath);
                EditorUtility.SetDirty(this);
                AutoCompileAndBindLibrary();
            }
        }
    }
}
