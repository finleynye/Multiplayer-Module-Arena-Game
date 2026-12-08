using System.Collections.Generic;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public class DPT_SeamLedgerAsset : ScriptableObject
    {
        public List<TileSeam> seams = new();
    }
}