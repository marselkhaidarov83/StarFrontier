using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>SF07 reference vertical projection for all supported profiles. The original assets remain the source
/// of X, ordering and the fallback layout. No sprite, text or route styling.</summary>
internal static class GalaxySectorSystemYLayout2A
{
    // Provisional visual spacing for the accepted legacy prefab: lower and
    // upper rows are separated by 40% of the nominal sector height.
    // The title sits below the icon, so the two rows are slightly biased up.
    internal const float LowerRow = 0.35f;
    internal const float UpperRow = 0.75f;
    // Extra clearance for sector 1 captions next to the bottom HUD.
    internal const float FirstSectorLowerRow = 0.46f;
    internal const float FirstSectorUpperRow = 0.78f;

    internal static Dictionary<string, Vector2> Calculate(
        IReadOnlyList<SectorConfig> sectors, float bottom, float top)
    {
        if (sectors == null || sectors.Count != 10 || !(top > bottom)) return null;
        var result = new Dictionary<string, Vector2>(StringComparer.Ordinal);
        float h = (top-bottom)/10f;
        for (int i=0;i<10;i++)
        {
            var sector=sectors[i];
            if (sector == null || sector.Order != i+1 || sector.Systems == null ||
                sector.Systems.Length == 0 || sector.Systems.Any(s=>s==null)) return null;
            var members=sector.Systems;
            float min=members.Min(s=>s.MapPosition.y);
            float max=members.Max(s=>s.MapPosition.y);
            for (int j=0;j<members.Length;j++)
            {
                var system=members[j];
                if (string.IsNullOrEmpty(system.Id) || result.ContainsKey(system.Id)) return null;
                // Sector 10 has source rows 6.5/6.6; normalize that existing
                // variation instead of creating a new X ordering or straight line.
                float t=max-min>0.0001f?Mathf.InverseLerp(min,max,system.MapPosition.y):0.5f;
                float rowBottom = i == 0 ? FirstSectorLowerRow : LowerRow;
                float rowTop = i == 0 ? FirstSectorUpperRow : UpperRow;
                float y=bottom+(i+Mathf.Lerp(rowBottom,rowTop,t))*h;
                result.Add(system.Id,new Vector2(system.MapPosition.x,y));
            }
        }
        return result;
    }
}
