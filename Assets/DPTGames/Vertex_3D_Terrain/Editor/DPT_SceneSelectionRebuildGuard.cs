using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    internal sealed class DPT_SceneSelectionRebuildGuard
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly PropertyInfo DeferredRebuild = typeof(ActiveEditorTracker).GetProperty(
            "delayFlushDirtyRebuild", BindingFlags.Static | BindingFlags.NonPublic);
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly MethodInfo RebuildAll = typeof(ActiveEditorTracker).GetMethod(
            "RebuildAllIfNecessary", BindingFlags.Static | BindingFlags.NonPublic);
        private bool ownsLeftMouse;

        internal readonly struct InputSnapshot
        {
            internal readonly EventType type;
            internal readonly EventType rawType;
            internal readonly int button;
            internal readonly bool valid;

            internal InputSnapshot(Event evt)
            {
                valid = evt != null;
                type = evt != null ? evt.type : EventType.Ignore;
                rawType = evt != null ? evt.rawType : EventType.Ignore;
                button = evt != null ? evt.button : -1;
            }
        }

        internal void End(InputSnapshot input, Event evt)
        {
            if (!input.valid || evt == null || input.button != 0)
            {
                return;
            }

            bool consumedHere = input.type != EventType.Used && evt.type == EventType.Used;
            if (input.rawType == EventType.MouseDown)
            {
                ownsLeftMouse = consumedHere;
            }
            else if (consumedHere && input.rawType == EventType.MouseDrag)
            {
                ownsLeftMouse = true;
            }

            if (input.rawType == EventType.MouseUp && (ownsLeftMouse || consumedHere))
            {
                ownsLeftMouse = false;
                ReleaseDeferredRebuild();
            }
        }

        internal void Cancel()
        {
            if (!ownsLeftMouse)
            {
                return;
            }

            ownsLeftMouse = false;
            ReleaseDeferredRebuild();
        }

        private static void ReleaseDeferredRebuild()
        {
            try
            {
                if (DeferredRebuild?.GetValue(null) is not true)
                {
                    return;
                }

                DeferredRebuild.SetValue(null, false);
                if (RebuildAll != null)
                {
                    _ = RebuildAll.Invoke(null, null);
                }
                else
                {
                    ActiveEditorTracker.sharedTracker.RebuildIfNecessary();
                }
            }
            catch (Exception ex) { Debug.LogException(ex); }
        }
    }
}
