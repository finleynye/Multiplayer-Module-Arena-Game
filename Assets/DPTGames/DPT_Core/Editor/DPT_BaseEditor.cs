using UnityEngine;
using UnityEditor;

namespace DPT.Core.Editor
{
    public class DPT_BaseEditor : UnityEditor.Editor
    {
        protected void DrawDPTHeader(string subtitle, string docUrl = "https://dptgames.github.io/")
        {
            DPT_CoreGUI.DrawDPTHeader(subtitle, docUrl);
        }
    }
}