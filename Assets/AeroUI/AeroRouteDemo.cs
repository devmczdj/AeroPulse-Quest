using System;
using System.Globalization;
using UnityEngine;

// Invented, north-up schematic. One session state, never a GPS position.
public sealed class AeroRouteDemo
{
    public readonly struct Stop
    {
        public readonly string Name, DisplayName;
        public readonly Vector2 Position;
        public readonly int ElevationMeters, NextClimbMeters;
        public readonly float DistanceFromStartKm, NextLegKm;

        public Stop(string name, float x, float y) : this(name, name, x, y, 0, 0, 0, 0) { }

        public Stop(string name, string displayName, float x, float y, int elevation, float distance,
            int climb, float leg)
        {
            Name = name;
            DisplayName = displayName;
            Position = new Vector2(x, y);
            ElevationMeters = elevation;
            DistanceFromStartKm = distance;
            NextClimbMeters = climb;
            NextLegKm = leg;
        }
    }

    static readonly Stop[] stops =
    {
        new Stop("TRAILHEAD", "CP1 起点", -168, -70, 1420, 0, 245, 1.8f),
        new Stop("RIDGE", "CP2 山脊", -94, 32, 1665, 1.8f, 185, 1.4f),
        new Stop("LOOKOUT", "CP3 垭口", -8, -14, 1850, 3.2f, 0, .9f),
        new Stop("SPRING", "CP4 补给泉", 75, 66, 1740, 4.1f, 340, 1.5f),
        new Stop("FINISH", "CP5 顶峰", 174, 25, 2080, 5.6f, 0, 0)
    };

    public int Count => stops.Length;
    public int CurrentIndex { get; private set; }
    public int NextIndex => CurrentIndex + 1 < Count ? CurrentIndex + 1 : -1;
    public Stop Current => stops[CurrentIndex];
    public string NextName => NextIndex >= 0 ? stops[NextIndex].Name : "COMPLETE";
    public string NextLegSummary => NextIndex >= 0
        ? string.Format(CultureInfo.InvariantCulture, "{0} +{1}m · {2:0.0}km",
            stops[NextIndex].DisplayName, Current.NextClimbMeters, Current.NextLegKm)
        : "已到终点";
    public event Action Changed;
    public Stop StopAt(int index) => stops[index];

    public void Advance()
    {
        CurrentIndex = (CurrentIndex + 1) % Count;
        Changed?.Invoke();
    }
}
