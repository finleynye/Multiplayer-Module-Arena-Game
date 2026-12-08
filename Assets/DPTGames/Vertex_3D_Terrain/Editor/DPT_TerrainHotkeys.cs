using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    internal static partial class DPT_TerrainHotkeys
    {
        internal static bool IsTextInputActive => EditorGUIUtility.editingTextField && GUIUtility.keyboardControl != 0;
        internal static bool IsFlyCameraActive => Tools.viewToolActive && Tools.viewTool == ViewTool.FPS;

        internal enum Context { General, Brush, Mask, Path, Gradient, Dusting }
        internal sealed class Binding
        {
            internal string id, description;
            internal KeyCode key;
            internal bool shift, control, alt;
            internal Context context;
            internal readonly KeyCode defaultKey;
            internal readonly bool defaultShift, defaultControl, defaultAlt;
            internal Binding(string id, KeyCode key, string description, bool shift = false, Context context = Context.General, bool control = false, bool alt = false)
            { this.id = id; this.key = defaultKey = key; this.description = description; this.shift = defaultShift = shift; this.context = context; this.control = defaultControl = control; this.alt = defaultAlt = alt; }
            internal bool IsCustomized => key != defaultKey || shift != defaultShift || control != defaultControl || alt != defaultAlt;
            internal string Keys => key == KeyCode.None ? DPT_Localization.T("Unassigned") : (control ? "Ctrl/Cmd + " : "") + (alt ? "Alt + " : "") + (shift ? "Shift + " : "") + KeyName(key);
            internal void Reset() { key = defaultKey; shift = defaultShift; control = defaultControl; alt = defaultAlt; }
            internal bool Matches(Event e, Context current)
            {
                return e != null && e.type == EventType.KeyDown && key != KeyCode.None && e.alt == alt && NormalizeKey(e.keyCode) == key && e.shift == shift &&
                (e.control || e.command) == control && (context == Context.General || context == current || (context == Context.Brush && current == Context.Dusting));
            }
        }
        private static string KeyName(KeyCode key)
        {
            return key switch
            {
                KeyCode.Return => "Enter",
                KeyCode.BackQuote => "`",
                KeyCode.Equals => "=",
                KeyCode.Minus => "-",
                KeyCode.Alpha1 => "1",
                KeyCode.Alpha2 => "2",
                KeyCode.Alpha3 => "3",
                KeyCode.Alpha4 => "4",
                KeyCode.Alpha5 => "5",
                KeyCode.Alpha6 => "6",
                KeyCode.Alpha7 => "7",
                KeyCode.Alpha8 => "8",
                KeyCode.Alpha9 => "9",
                KeyCode.Alpha0 => "0",
                KeyCode.LeftBracket => "[",
                KeyCode.RightBracket => "]",
                _ => key.ToString()
            };
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        internal static readonly Binding[] Bindings = {
            new("tools.Cancel", KeyCode.Escape, "Deactivate tools / finish endpoint picking"),
            new("brush.RadiusDecrease", KeyCode.LeftBracket, "Decrease brush radius / path width"),
            new("brush.RadiusIncrease", KeyCode.RightBracket, "Increase brush radius / path width"),
            new("brush.RadiusFineDecrease", KeyCode.PageDown, "Decrease radius / path width in fine steps", true, control: true),
            new("brush.RadiusFineIncrease", KeyCode.PageUp, "Increase radius / path width in fine steps", true, control: true),
            new("brush.SpeedDecrease", KeyCode.DownArrow, "Decrease geometry speed / cleanup strength", true, control: true),
            new("brush.SpeedIncrease", KeyCode.UpArrow, "Increase geometry speed / cleanup strength", true, control: true),
            new("brush.OpacityDecrease", KeyCode.LeftArrow, "Decrease paint opacity / dusting strength", true, control: true),
            new("brush.OpacityIncrease", KeyCode.RightArrow, "Increase paint opacity / dusting strength", true, control: true),
            new("brush.StrengthDecrease", KeyCode.Minus, "Decrease geometry and surface strength", true, control: true),
            new("brush.StrengthIncrease", KeyCode.Equals, "Increase geometry and surface strength", true, control: true),
            new("palette.Next", KeyCode.Tab, "Next biome page"),
            new("palette.Previous", KeyCode.Tab, "Previous biome page", true),
            new("palette.Slot0", KeyCode.Alpha1, "Select biome slot 1", true, alt: true),
            new("palette.Slot1", KeyCode.Alpha2, "Select biome slot 2", true, alt: true),
            new("palette.Slot2", KeyCode.Alpha3, "Select biome slot 3", true, alt: true),
            new("palette.Slot3", KeyCode.Alpha4, "Select biome slot 4", true, alt: true),
            new("palette.Slot4", KeyCode.Alpha5, "Select biome slot 5", true, alt: true),
            new("palette.Slot5", KeyCode.Alpha6, "Select biome slot 6", true, alt: true),
            new("palette.Slot6", KeyCode.Alpha7, "Select biome slot 7", true, alt: true),
            new("palette.Slot7", KeyCode.Alpha8, "Select biome slot 8", true, alt: true),
            new("palette.Slot8", KeyCode.Alpha9, "Select biome slot 9", true, alt: true),
            new("palette.Slot9", KeyCode.Alpha0, "Select biome slot 10", true, alt: true),
            new("geometry.Sculpt", KeyCode.H, "Toggle Sculpt", true, control: true),
            new("geometry.Inflate", KeyCode.I, "Toggle Inflate", true, control: true),
            new("geometry.Smooth", KeyCode.U, "Toggle Smooth", true, control: true),
            new("geometry.Grab", KeyCode.J, "Toggle Grab", true, control: true),
            new("geometry.Cave", KeyCode.K, "Toggle Cave", true, control: true),
            new("geometry.CleanUp", KeyCode.N, "Toggle Cleanup", true),
            new("geometry.Path", KeyCode.O, "Toggle Path", true, control: true),
            new("geometry.FaceMask", KeyCode.M, "Toggle Face Mask", true),
            new("surface.Paint", KeyCode.B, "Toggle Paint"),
            new("surface.Dusting", KeyCode.B, "Toggle Dusting", true),
            new("surface.Fill", KeyCode.F1, "Toggle Fill", true, control: true),
            new("surface.Smear", KeyCode.J, "Toggle Smear", true),
            new("surface.Blend", KeyCode.J, "Toggle Biome Blend"),
            new("surface.Gradient", KeyCode.E, "Toggle Gradient", true, control: true),
            new("surface.Eyedropper", KeyCode.I, "Toggle Eyedropper"),
            new("shape.Circle", KeyCode.O, "Circle brush", context: Context.Brush),
            new("shape.Square", KeyCode.U, "Square brush", context: Context.Brush),
            new("shape.Diamond", KeyCode.F2, "Diamond brush", true, Context.Brush, control: true),
            new("shape.NoiseJitter", KeyCode.F3, "Jitter brush", true, Context.Brush, control: true),
            new("paint.Multi", KeyCode.M, "Toggle multi-biome brush", true, Context.Brush, control: true),
            new("paint.Swap", KeyCode.X, "Swap primary and secondary biomes", true, control: true),
            new("scene.Topology", KeyCode.T, "Toggle Dynamic Topology", true, control: true),
            new("scene.Worklight", KeyCode.W, "Toggle Worklight", true, control: true),
            new("scene.Focus", KeyCode.Q, "Frame active terrain", true, control: true),
            new("mask.ToggleEditing", KeyCode.L, "Toggle editing mask", true, control: true),
            new("scene.Hud", KeyCode.Y, "Toggle Scene tools HUD", true, control: true),
            new("mask.Clear", KeyCode.Backspace, "Clear face selection", context: Context.Mask),
            new("mask.Delete", KeyCode.Delete, "Delete masked faces", true, Context.Mask, control: true),
            new("mask.Grow", KeyCode.Equals, "Grow mask by one face ring", true, Context.Mask),
            new("mask.Shrink", KeyCode.Minus, "Shrink mask by one face ring", true, Context.Mask),
            new("mask.Invert", KeyCode.U, "Invert face selection", true, Context.Mask),
            new("mask.All", KeyCode.F4, "Select all editable faces", true, Context.Mask, control: true),
            new("mask.Deselect", KeyCode.D, "Clear face selection", true, Context.Mask, control: true),
            new("mask.Slope", KeyCode.W, "Select faces within slope limits", true, Context.Mask),
            new("mask.Biome", KeyCode.X, "Select faces using the configured biome", true, Context.Mask),
            new("mask.Generate", KeyCode.Return, "Generate selected mask shape", context: Context.Mask),
            new("mask.Paint", KeyCode.Return, "Paint masked faces", true, Context.Mask),
            new("mask.Scale", KeyCode.S, "Scale masked faces using Scale Factors", true, Context.Mask),
            new("mask.Level", KeyCode.L, "Level masked faces", true, Context.Mask),
            new("mask.Flatten", KeyCode.F8, "Flatten masked faces to surface orientation", true, Context.Mask, control: true),
            new("mask.Subdivide", KeyCode.F5, "Subdivide masked faces", true, Context.Mask, control: true),
            new("mask.Hole", KeyCode.Q, "Fill selected hole boundaries", true, Context.Mask),
            new("mask.Shape0", KeyCode.F1, "Extrusion / plateau preset", true, Context.Mask),
            new("mask.Shape1", KeyCode.F2, "Pillar preset", true, Context.Mask),
            new("mask.Shape2", KeyCode.F3, "Arch preset", true, Context.Mask),
            new("mask.Shape3", KeyCode.F4, "Boulder preset", true, Context.Mask),
            new("mask.Select0", KeyCode.F5, "Brush face selection", true, Context.Mask),
            new("mask.Select1", KeyCode.F6, "Single-face selection", true, Context.Mask),
            new("mask.Select2", KeyCode.F7, "Flood-island selection", true, Context.Mask),
            new("mask.BrushCircle", KeyCode.O, "Circular face selection brush", context: Context.Mask),
            new("mask.BrushSquare", KeyCode.U, "Square face selection brush", context: Context.Mask),
            new("path.Clear", KeyCode.Backspace, "Clear all path nodes", context: Context.Path),
            new("path.Delete", KeyCode.Delete, "Delete selected path node", true, Context.Path, control: true),
            new("path.ClearAlias", KeyCode.P, "Clear all path nodes (alternative)", true, Context.Path),
            new("path.Kind0", KeyCode.F1, "Surface path", true, Context.Path),
            new("path.Kind1", KeyCode.F2, "Tunnel path", true, Context.Path),
            new("path.Kind2", KeyCode.F3, "Bridge path", true, Context.Path),
            new("path.Sculpt0", KeyCode.F4, "Surface path: grade and level", true, Context.Path),
            new("path.Sculpt1", KeyCode.F5, "Surface path: raise embankment", true, Context.Path),
            new("path.Sculpt2", KeyCode.F6, "Surface path: carve trench / riverbed", true, Context.Path),
            new("path.Sculpt3", KeyCode.F7, "Surface path: smooth corridor", true, Context.Path),
            new("path.Sculpt4", KeyCode.F8, "Surface path: steps", true, Context.Path),
            new("path.Loop", KeyCode.F6, "Toggle closed path loop", true, Context.Path, control: true),
            new("path.Create", KeyCode.Return, "Create and paint path / tunnel, or create bridge", context: Context.Path),
            new("path.Paint", KeyCode.Return, "Paint surface path or tunnel walls", true, Context.Path),
            new("path.Geometry", KeyCode.Return, "Create path geometry / tunnel / bridge", context: Context.Path, control: true),
            new("path.PinStart", KeyCode.S, "Pick start endpoint faces", true, Context.Path),
            new("path.PinEnd", KeyCode.E, "Pick end endpoint faces", true, Context.Path),
            new("path.SelectionCircle", KeyCode.O, "Endpoint selection: circle brush", context: Context.Path),
            new("path.SelectionSquare", KeyCode.U, "Endpoint selection: square brush", context: Context.Path),
            new("path.SelectionSingle", KeyCode.F7, "Endpoint selection: single face", true, Context.Path, control: true),
            new("gradient.Mode0", KeyCode.F1, "Cone volume gradient", true, Context.Gradient),
            new("gradient.Mode1", KeyCode.F2, "Directional gradient", true, Context.Gradient),
            new("gradient.Mode2", KeyCode.F3, "Whole altitude gradient", true, Context.Gradient),
            new("gradient.Mode3", KeyCode.F4, "Whole slope gradient", true, Context.Gradient),
            new("gradient.Apply", KeyCode.Return, "Apply cone / altitude / slope gradient", context: Context.Gradient),
            new("gradient.Fit", KeyCode.W, "Fit cone to active terrain", true, Context.Gradient),
            new("gradient.Peak", KeyCode.S, "Snap cone to highest vertex", true, Context.Gradient),
            new("dusting.Action0", KeyCode.F1, "Paint dusting", true, Context.Dusting),
            new("dusting.Action1", KeyCode.F2, "Soften / blend dusting", true, Context.Dusting),
            new("dusting.Action2", KeyCode.F3, "Clear dusting", true, Context.Dusting),
            new("dusting.Action3", KeyCode.F4, "Fill biome with dusting", true, Context.Dusting),
        };
        internal static Binding Find(string id) { foreach (Binding binding in Bindings) { if (binding.id == id) { return binding; } } return null; }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static string preferenceKey = "DPT.Vertex3DTerrain.Hotkeys.v1";
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        internal static string RecordingId { get; private set; }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        internal static string BindingError { get; private set; }
        internal static bool IsRecording => RecordingId != null;
        [Serializable] private sealed class SavedBindings { public List<SavedBinding> bindings = new(); }
        [Serializable] private sealed class SavedBinding { public string id; public KeyCode key; public bool shift, control, alt; }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeLoaded]
        private static void InitializeStaticLifecycle()
#else
        static DPT_TerrainHotkeys()
#endif
        { LoadOverrides(); }

        internal static KeyCode NormalizeKey(KeyCode key)
        {
            if (key >= KeyCode.Keypad0 && key <= KeyCode.Keypad9) return KeyCode.Alpha0 + (key - KeyCode.Keypad0);
            return key switch { KeyCode.KeypadEnter => KeyCode.Return, KeyCode.KeypadPlus => KeyCode.Equals, KeyCode.KeypadMinus => KeyCode.Minus, _ => key };
        }
        private static bool IsAssignable(KeyCode key, bool shift, bool control, bool alt)
        {
            if (!Enum.IsDefined(typeof(KeyCode), key) || key is KeyCode.LeftShift or KeyCode.RightShift or KeyCode.LeftControl or KeyCode.RightControl or KeyCode.LeftAlt or KeyCode.RightAlt or KeyCode.LeftCommand or KeyCode.RightCommand or KeyCode.LeftWindows or KeyCode.RightWindows or KeyCode.AltGr || key >= KeyCode.Mouse0 && key <= KeyCode.Joystick8Button19) return false;
            return !(control && !alt && (key == KeyCode.Z || key == KeyCode.Y && !shift));
        }
        private static bool Overlaps(Context a, Context b) => a == b || a == Context.General || b == Context.General || a == Context.Brush && b == Context.Dusting || b == Context.Brush && a == Context.Dusting;
        private static Binding Conflict(Binding target, KeyCode key, bool shift, bool control, bool alt)
        {
            if (key == KeyCode.None) return null;
            foreach (Binding other in Bindings)
                if (other != target && other.key == key && other.shift == shift && other.control == control && other.alt == alt && Overlaps(target.context, other.context)) return other;
            return null;
        }
        internal static bool TrySet(string id, KeyCode key, bool shift = false, bool control = false, bool alt = false)
        {
            Binding target = Find(id);
            if (target == null) return false;
            key = NormalizeKey(key);
            if (key == KeyCode.None) shift = control = alt = false;
            if (!IsAssignable(key, shift, control, alt)) { BindingError = DPT_Localization.T("Choose a key other than a modifier, mouse button or Unity undo/redo shortcut."); return false; }
            Binding conflict = Conflict(target, key, shift, control, alt);
            if (conflict != null)
            {
                BindingError = DPT_Localization.T("Already assigned to: ") + DPT_Localization.T(conflict.description) + " (" + DPT_Localization.T(conflict.context.ToString()) + "). " + DPT_Localization.T("Clear or change that binding first.");
                return false;
            }
            target.key = key; target.shift = shift; target.control = control; target.alt = alt;
            BindingError = null; SaveOverrides(); RepaintEditors(); return true;
        }
        internal static bool ResetBinding(string id)
        {
            Binding b = Find(id);
            return b != null && TrySet(id, b.defaultKey, b.defaultShift, b.defaultControl, b.defaultAlt);
        }
        internal static void RestoreDefaults()
        {
            foreach (Binding b in Bindings) b.Reset();
            CancelRecording(); BindingError = null; EditorPrefs.DeleteKey(preferenceKey); RepaintEditors();
        }
        private static void SaveOverrides()
        {
            SavedBindings saved = new();
            foreach (Binding b in Bindings)
                if (b.IsCustomized) saved.bindings.Add(new SavedBinding { id = b.id, key = b.key, shift = b.shift, control = b.control, alt = b.alt });
            if (saved.bindings.Count == 0) EditorPrefs.DeleteKey(preferenceKey);
            else EditorPrefs.SetString(preferenceKey, JsonUtility.ToJson(saved));
        }
        private static void LoadOverrides()
        {
            foreach (Binding b in Bindings) b.Reset();
            try
            {
                SavedBindings saved = JsonUtility.FromJson<SavedBindings>(EditorPrefs.GetString(preferenceKey, ""));
                if (saved?.bindings == null) return;
                foreach (SavedBinding item in saved.bindings)
                {
                    if (item == null) continue;
                    Binding b = Find(item.id); KeyCode key = NormalizeKey(item.key);
                    if (b == null) continue;
                    if (!IsAssignable(key, item.shift, item.control, item.alt)) throw new ArgumentException("Invalid terrain shortcut.");
                    b.key = key; b.shift = key != KeyCode.None && item.shift; b.control = key != KeyCode.None && item.control; b.alt = key != KeyCode.None && item.alt;
                }
                foreach (Binding b in Bindings)
                    if (Conflict(b, b.key, b.shift, b.control, b.alt) != null) throw new ArgumentException("Conflicting terrain shortcuts.");
            }
            catch (ArgumentException) { foreach (Binding b in Bindings) b.Reset(); }
        }
        internal static void BeginRecording(string id)
        {
            RecordingId = Find(id) != null ? id : null; BindingError = null;
            GUIUtility.keyboardControl = 0; EditorGUIUtility.editingTextField = false; RepaintEditors();
        }
        internal static void CancelRecording() { RecordingId = null; RepaintEditors(); }
        internal static bool HandleCaptureEvent(Event e)
        {
            if (!IsRecording || e == null || e.type != EventType.KeyDown) return false;
            if (e.keyCode == KeyCode.Escape) { CancelRecording(); BindingError = null; }
            else if (e.keyCode == KeyCode.None || e.keyCode is KeyCode.LeftShift or KeyCode.RightShift or KeyCode.LeftControl or KeyCode.RightControl or KeyCode.LeftAlt or KeyCode.RightAlt or KeyCode.LeftCommand or KeyCode.RightCommand or KeyCode.LeftWindows or KeyCode.RightWindows or KeyCode.AltGr) { }
            else if (TrySet(RecordingId, e.keyCode, e.shift, e.control || e.command, e.alt)) CancelRecording();
            e.Use(); RepaintEditors(); return true;
        }
        private static void RepaintEditors()
        {
            var editor = DPT_Vertex3DTerrainUI.Instance;
            if (editor != null) editor.Repaint();
            SceneView.RepaintAll();
        }
        internal static bool Matches(string id, Event e, Context context = Context.General) => !IsRecording && Find(id)?.Matches(e, context) == true;
        internal static string Keys(string id) => Find(id)?.Keys ?? DPT_Localization.T("Unassigned");
        internal static string Tips(string description, params string[] ids)
        {
            string result = DPT_Localization.T(description);
            foreach (string id in ids) { Binding b = Find(id); if (b != null) result += "\n" + DPT_Localization.T(b.description) + ": " + b.Keys; }
            return result;
        }
        internal static string Tip(string id, string description)
        {
            Binding binding = Find(id);
            return binding != null ? DPT_Localization.T(description) + DPT_Localization.T(" Hotkey: ") + binding.Keys +
                (binding.context != Context.General ? " (" + DPT_Localization.T(binding.context.ToString()) + DPT_Localization.T(" mode).") : ".") : DPT_Localization.T(description);
        }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<string, string> labels = new()
        {
            { "Grow", "mask.Grow" }, { "Shrink", "mask.Shrink" }, { "Invert", "mask.Invert" },
            { "Select Slope", "mask.Slope" }, { "Select Biome Faces", "mask.Biome" }, { "Select All", "mask.All" },
            { "Scale Mask", "mask.Scale" }, { "Level", "mask.Level" }, { "Flatten", "mask.Flatten" }, { "Subdivide Mask", "mask.Subdivide" },
            { "Fill Hole", "mask.Hole" }, { "Delete Faces", "mask.Delete" }, { "Clear Nodes", "path.Clear" }, { "Delete Node", "path.Delete" },
            { "Paint Path", "path.Paint" }, { "Paint Tunnel", "path.Paint" }, { "Create Tunnel", "path.Create" },
            { "Create Bridge", "path.Create" }, { "Create & Paint", "path.Create" },
            { "Raise Embankment", "path.Geometry" }, { "Carve Riverbed", "path.Geometry" },
            { "Smooth Path", "path.Geometry" }, { "Carve Steps", "path.Geometry" }, { "Create Path", "path.Geometry" },
            { "Apply Cone Gradient", "gradient.Apply" }, { "Apply Whole Altitude", "gradient.Apply" }, { "Apply Altitude Gradient", "gradient.Apply" },
            { "Apply Whole Slope", "gradient.Apply" }, { "Fit Mountain", "gradient.Fit" }, { "Snap to Peak", "gradient.Peak" }
        };
        internal static GUIContent Content(string label, string description = null)
        {
            return labels.TryGetValue(label, out string id)
                ? new GUIContent(DPT_Localization.T(label), DPT_Localization.T(Tip(id, description ?? Find(id).description + ".")))
                : new GUIContent(DPT_Localization.T(label), description != null ? DPT_Localization.T(description) : DPT_Localization.T(label.Trim().TrimEnd(':')) + DPT_Localization.T(": adjust this setting."));
        }
        internal static string RadiusTip => Tips("Brush radius in world metres. Shift + ScrollWheel also adjusts radius.", "brush.RadiusDecrease", "brush.RadiusIncrease", "brush.RadiusFineDecrease", "brush.RadiusFineIncrease");
        internal static string SpeedTip => Tips("Geometry displacement rate.", "brush.SpeedDecrease", "brush.SpeedIncrease", "brush.StrengthDecrease", "brush.StrengthIncrease");
        internal static string OpacityTip => Tips("Surface paint opacity or dusting strength.", "brush.OpacityDecrease", "brush.OpacityIncrease", "brush.StrengthDecrease", "brush.StrengthIncrease");
    }

    public partial class DPT_Vertex3DTerrainUI
    {
        private DPT_TerrainHotkeys.Context HotkeyContext => isPathMode ? DPT_TerrainHotkeys.Context.Path :
            isFaceMaskMode ? DPT_TerrainHotkeys.Context.Mask : isGradientMode ? DPT_TerrainHotkeys.Context.Gradient : brushSettings.isDustingMode ? DPT_TerrainHotkeys.Context.Dusting : DPT_TerrainHotkeys.Context.Brush;

        private bool TryToolHotkey(Event e)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (DPT_TerrainHotkeys.Binding binding in DPT_TerrainHotkeys.Bindings)
                {
                    if (binding.context == DPT_TerrainHotkeys.Context.General != (pass == 1) || !binding.Matches(e, HotkeyContext))
                    {
                        continue;
                    }

                    if (binding.id.StartsWith("path.Selection") && _pendingEndpointFacePick < 0)
                    {
                        continue;
                    }

                    if (endpointStrokeControl != 0)
                    {
                        FinishEndpointSelectionStroke();
                    }

                    if (binding.id.StartsWith("brush.") || binding.id.StartsWith("palette.") || binding.id == "tools.Cancel")
                        return ApplyAdjustmentHotkey(binding.id);
                    ApplyToolHotkey(binding.id); return true;
                }
            }

            return false;
        }
        private void FinishHotkeyEndpointPicking()
        {
            FinishEndpointSelectionStroke(); _pendingEndpointFacePick = -1;
            if (!HasAnyPinnedEndpointFace()) RestoreAutomaticVolumeEndpointRotations();
        }
        private bool ApplyAdjustmentHotkey(string id)
        {
            if (id == "tools.Cancel")
            {
                if (isPathMode && _pendingEndpointFacePick >= 0) FinishHotkeyEndpointPicking();
                else { _pendingEndpointFacePick = -1; _isDraggingSplineNode = false; ActiveGeometryMode = GeometryToolMode.None; ActiveSurfaceMode = SurfaceToolMode.None; }
                return true;
            }
            bool geometry = ActiveGeometryMode != GeometryToolMode.None && !isPathMode && !isFaceMaskMode;
            bool surface = ActiveSurfaceMode != SurfaceToolMode.None;
            float direction = id.EndsWith("Decrease") ? -1f : 1f;
            if (id.StartsWith("brush.Radius"))
            {
                if (!id.Contains("Fine") && ActiveGeometryMode == GeometryToolMode.None && !surface || DPT_GroundBrushUtility.IsFillOnly(brushSettings)) return false;
                AdjustHotkeyRadius(direction * (id.Contains("Fine") ? .1f : .5f)); return true;
            }
            if (id.StartsWith("brush.Speed")) { if (!geometry) return false; brushSettings.AdjustGeometryStrength(direction * .05f); return true; }
            if (id.StartsWith("brush.Opacity")) { if (!surface) return false; AdjustHotkeyOpacity(direction * .05f); return true; }
            if (id.StartsWith("brush.Strength"))
            {
                if (geometry) brushSettings.AdjustGeometryStrength(direction * .05f);
                if (surface) AdjustHotkeyOpacity(direction * .05f);
                return geometry || surface;
            }
            if (groundLibrary == null) return false;
            List<BiomePreset> active = groundLibrary.GetActiveBiomes(brushSettings.pipelineMode);
            if (id is "palette.Next" or "palette.Previous")
            {
                int groups = Mathf.Max(1, Mathf.CeilToInt(active.Count / 10f));
                if (groups <= 1) return false;
                palettePageIndex = (palettePageIndex + (id == "palette.Previous" ? groups - 1 : 1)) % groups; return true;
            }
            if (id.StartsWith("palette.Slot"))
            {
                int index = palettePageIndex * 10 + (id[^1] - '0');
                if (index < 0 || index >= active.Count) return false;
                if (brushSettings.enableMultiBiomeBrush && !isPathMode) brushSettings.ToggleBiomeInMultiSelect(active[index].id);
                else { brushSettings.activeGroundID = editingGroundID = active[index].id; showGroundEditor = true; }
                return true;
            }
            return false;
        }
        private void SetHotkeyShape(BrushShape shape)
        {
            brushSettings.shape = shape;
            if (ActiveGeometryMode != GeometryToolMode.None)
            {
                brushSettings.geometryShape = shape;
            }

            if (ActiveSurfaceMode != SurfaceToolMode.None)
            {
                brushSettings.surfaceShape = shape;
            }

            if (ActiveGeometryMode == GeometryToolMode.None && ActiveSurfaceMode == SurfaceToolMode.None)
            {
                brushSettings.geometryShape = brushSettings.surfaceShape = shape;
            }
        }
        private void ClearPathNodes()
        {
            Undo.RecordObject(this, "Clear Spline Nodes");
            splineNodes.Clear(); selectedSplineNode = -1; _pendingEndpointFacePick = -1; _isDraggingSplineNode = false;
            SceneView.RepaintAll();
            Repaint();
        }
        private void DeleteSelectedPathNode()
        {
            if (selectedSplineNode < 0 || selectedSplineNode >= splineNodes.Count)
            {
                return;
            }

            FinishEndpointSelectionStroke();
            Undo.RecordObject(this, "Delete Spline Node");
            splineNodes.RemoveAt(selectedSplineNode);
            selectedSplineNode = -1;
            _pendingEndpointFacePick = -1;
            _isDraggingSplineNode = false;
            SceneView.RepaintAll();
            Repaint();
        }
        private void SetPathKind(int kind)
        {
            Undo.RecordObject(this, "Change Path Type");
            isTunnelMode = kind == 1; isBridgeMode = kind == 2; _pendingEndpointFacePick = -1;
            foreach (SplineNode node in splineNodes)
            {
                node.useWorldSpacePath = IsVolumePathMode;
            }

            DPT_SurfaceSplineUtility.ClearPlanetoidSphereCache();
        }
        private void ToggleEndpointFacePick(int end)
        {
            FinishEndpointSelectionStroke();
            bool entering = _pendingEndpointFacePick != end;
            if (entering && !HasAnyPinnedEndpointFace())
            {
                ResetVolumeNodeRotationsToWorldBase();
            }

            _pendingEndpointFacePick = entering ? end : -1;
            if (_pendingEndpointFacePick < 0 && !HasAnyPinnedEndpointFace())
            {
                RestoreAutomaticVolumeEndpointRotations();
            }
        }
        private void SetGradientKind(int kind)
        {
            SetGradientSubMode((GradientSubMode)kind);
        }
        private void SetDustingAction(int action)
        {
            brushSettings.isBlendMode = action == 1;
            brushSettings.dustingFillMode = action == 3;
            if (action == 0)
            {
                brushSettings.activeEffectLayer = SurfaceEffectLayer.Dusting;
            }
            else if (action == 2)
            {
                brushSettings.activeEffectLayer = SurfaceEffectLayer.None;
            }
        }
        private void ApplyToolHotkey(string id)
        {
            if (id.StartsWith("geometry."))
            {
                var mode = (GeometryToolMode)Enum.Parse(typeof(GeometryToolMode), id[9..]);
                ActiveGeometryMode = ActiveGeometryMode == mode ? GeometryToolMode.None : mode; return;
            }
            if (id.StartsWith("surface."))
            {
                var mode = (SurfaceToolMode)Enum.Parse(typeof(SurfaceToolMode), id[8..]);
                ActiveSurfaceMode = ActiveSurfaceMode == mode ? SurfaceToolMode.None : mode; return;
            }
            if (id.StartsWith("shape.")) { SetHotkeyShape((BrushShape)Enum.Parse(typeof(BrushShape), id[6..])); return; }
            if (id.StartsWith("dusting.Action")) { SetDustingAction(id[^1] - '0'); return; }
            if (id.StartsWith("mask.Shape")) { faceMaskTool.extrudeShapeMode = (ExtrudeShapeMode)(id[^1] - '0'); return; }
            if (id.StartsWith("mask.Select")) { faceMaskTool.maskSelectionMode = (DPT_FaceMaskTool.MaskSelectionMode)(id[^1] - '0'); return; }
            if (id.StartsWith("path.Kind")) { SetPathKind(id[^1] - '0'); return; }
            if (id.StartsWith("path.Sculpt")) { SetPathKind(0); splineSculptMode = (SplineSculptMode)(id[^1] - '0'); return; }
            if (id.StartsWith("gradient.Mode")) { SetGradientKind(id[^1] - '0'); return; }
            switch (id)
            {
                case "paint.Multi": if (!isPathMode) { brushSettings.enableMultiBiomeBrush = !brushSettings.enableMultiBiomeBrush; } break;
                case "paint.Swap": (brushSettings.activeGroundID, gradientSecondaryGroundID) = (gradientSecondaryGroundID, brushSettings.activeGroundID); brushSettings.secondaryGroundID = gradientSecondaryGroundID; editingGroundID = brushSettings.activeGroundID; break;
                case "mask.ToggleEditing": faceMaskTool?.SetEditingMaskEnabled(!faceMaskTool.EditingMaskEnabled, this); break;
                case "scene.Topology": brushSettings.enableDynamicTopology = !brushSettings.enableDynamicTopology; break;
                case "scene.Worklight": ToggleSceneWorklight(); break;
                case "scene.Hud": DPT_Vertex3DTerrainSceneTools.Enabled = !DPT_Vertex3DTerrainSceneTools.Enabled; break;
                case "scene.Focus":
                    if (targetObject != null)
                    {
                        Selection.activeGameObject = targetObject;
                        SceneView sceneView = SceneView.lastActiveSceneView;
                        if (sceneView != null)
                        {
                            _ = sceneView.FrameSelected();
                        }
                    }
                    break;
                case "mask.Clear": case "mask.Deselect": ClearMask(); break;
                case "mask.Delete": faceMaskTool.ExecuteDeleteFaces(this); break;
                case "mask.Grow": faceMaskTool.ModifyMaskBoundary(this, true); break;
                case "mask.Shrink": faceMaskTool.ModifyMaskBoundary(this, false); break;
                case "mask.Invert": faceMaskTool.InvertMask(this); break;
                case "mask.All": faceMaskTool.SelectMaskFaces(this, 0); break;
                case "mask.Slope": faceMaskTool.SelectMaskFaces(this, 1); break;
                case "mask.Biome": faceMaskTool.SelectMaskFaces(this, 2); break;
                case "mask.Generate": faceMaskTool.ExecuteExtrude(this); break;
                case "mask.Paint": faceMaskTool.ExecuteFill(brushSettings.activeGroundID, this); break;
                case "mask.Scale": if (faceMaskTool.maskScale.x > 0 && faceMaskTool.maskScale.y > 0 && faceMaskTool.maskScale.z > 0) { faceMaskTool.ExecuteScale(this); } break;
                case "mask.Level": faceMaskTool.ExecuteLevel(this); break;
                case "mask.Flatten": faceMaskTool.ExecuteFlatten(this); break;
                case "mask.Subdivide": faceMaskTool.ExecuteSubdivide(this); break;
                case "mask.Hole": faceMaskTool.ExecuteFillHoles(this); break;
                case "mask.BrushCircle": SetHotkeyShape(BrushShape.Circle); break;
                case "mask.BrushSquare": SetHotkeyShape(BrushShape.Square); break;
                case "path.Clear": case "path.ClearAlias": ClearPathNodes(); break;
                case "path.Loop": Undo.RecordObject(this, "Toggle Spline Loop"); isSplineClosed = !isSplineClosed; break;
                case "path.Delete":
                    DeleteSelectedPathNode(); break;
                case "path.SelectionCircle":
                case "path.SelectionSquare":
                case "path.SelectionSingle":
                    if (_pendingEndpointFacePick < 0)
                    {
                        return;
                    }

                    endpointSelectionMode = id == "path.SelectionCircle" ? 0 : id == "path.SelectionSquare" ? 1 : 2; break;
                case "path.PinStart": case "path.PinEnd": if (IsVolumePathMode && splineNodes.Count >= 2) { ToggleEndpointFacePick(id == "path.PinStart" ? 0 : 1); } break;
                case "path.Create":
                    if (_pendingEndpointFacePick >= 0) { FinishHotkeyEndpointPicking(); break; }
                    if (splineNodes.Count >= 2)
                    {
                        if (isBridgeMode)
                        {
                            ExecuteBridgePathCreate();
                        }
                        else if (isTunnelMode)
                        {
                            ExecuteTunnelCreateAndPaint();
                        }
                        else
                        {
                            ExecuteSplineCreateAndPaint();
                        }
                    }
                    break;
                case "path.Geometry":
                    if (splineNodes.Count >= 2)
                    {
                        if (isBridgeMode)
                        {
                            ExecuteBridgePathCreate();
                        }
                        else if (isTunnelMode)
                        {
                            ExecuteTunnelPathCarve();
                        }
                        else
                        {
                            ExecuteSplineTerrainCarve();
                        }
                    }
                    break;
                case "path.Paint":
                    if (splineNodes.Count >= 2 && !isBridgeMode)
                    {
                        if (isTunnelMode)
                        {
                            ExecuteTunnelPathPaint();
                        }
                        else
                        {
                            ExecuteSplineBiomePaint();
                        }
                    }
                    break;
                case "gradient.Apply":
                    if (gradientSubMode == GradientSubMode.ConeVolume)
                    {
                        ApplyConeVolumeGradientAction();
                    }
                    else if (gradientSubMode == GradientSubMode.DirectionalLine)
                    {
                        ApplyDirectionalGradientAction();
                    }
                    else if (gradientSubMode == GradientSubMode.WholeAltitude)
                    {
                        ApplyHeightGradientAction();
                    }
                    else if (gradientSubMode == GradientSubMode.WholeSlope)
                    {
                        ApplySlopeGradientAction();
                    }
                    break;
                case "gradient.Fit": if (gradientSubMode == GradientSubMode.ConeVolume) { FitConeToTarget(); } break;
                case "gradient.Peak": if (gradientSubMode == GradientSubMode.ConeVolume) { SnapConePeakToHighest(); } break;
            }
        }
    }
}
