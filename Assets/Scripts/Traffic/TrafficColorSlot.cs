using System;
using UnityEngine;

/// <summary>Which colour list a recoloured material slot draws from (lists are on TrafficSystem). An outfit is one material
/// for a whole person (shirt, trousers, skin, hair, shoes and helmet are cells of its small colour texture).</summary>
public enum TrafficPalette { CarPaint, ScooterPaint, Outfit }

/// <summary>A material slot that gets a random colour each time the vehicle or person appears.</summary>
[Serializable]
public struct TrafficColorSlot
{
    public Renderer renderer;
    public int index;
    public TrafficPalette palette;
}
