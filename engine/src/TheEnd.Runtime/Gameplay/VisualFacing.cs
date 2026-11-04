namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Which way a chibi is drawn: left or right, the clip mirrored for left. Presentation only: never saved and never read by
/// rules, which use movement and attack vectors. Near-vertical movement keeps the last side, so walking up or down does not flip.
/// </summary>
public static class VisualFacing
{
    /// <summary>Horizontal part of a unit direction needed to turn. Author can tune it after visual review.</summary>
    public const double TurnThreshold = .2;

    public static bool IsLeft(bool wasLeft, double directionX) =>
        directionX <= -TurnThreshold || (directionX < TurnThreshold && wasLeft);
}
