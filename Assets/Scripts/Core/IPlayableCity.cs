using UnityEngine;

namespace Ben10.PhaseZero
{
    /// <summary>Common world contract shared by the Phase Zero blockout and Phase Two NYC tiles.</summary>
    public interface IPlayableCity
    {
        int BuildingCount { get; }
        int TriangleCount { get; }
        int ColliderCount { get; }
        int DistantCount { get; }
        Vector3 ClampGameplayPosition(Vector3 worldPosition, float requestedHalfSize, float maxHeight);
        Vector3 LocalToWorld(Vector3 local);
    }
}
