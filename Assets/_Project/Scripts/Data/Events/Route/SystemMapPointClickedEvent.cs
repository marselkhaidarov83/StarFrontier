using UnityEngine;

public readonly struct SystemMapPointClickedEvent
{
    public Vector3 Position { get; }

    public SystemMapPointClickedEvent(Vector3 position)
    {
        Position = position;
    }
}
