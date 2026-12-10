namespace Game.Core.Models;

/// <summary>
/// Directional movement input sent by a client. Clamped to unit length on the server so
/// keyboard diagonals and analog touch joysticks work cleanly without allowing speed exploits.
/// </summary>
public readonly record struct MovementInput(float MoveX, float MoveY)
{
    public static readonly MovementInput Zero = new(0f, 0f);

    public bool IsZero => MoveX == 0f && MoveY == 0f;

    public MovementInput Sanitize()
    {
        if (!float.IsFinite(MoveX) || !float.IsFinite(MoveY))
        {
            return Zero;
        }

        var magnitudeSq = MoveX * MoveX + MoveY * MoveY;
        if (magnitudeSq < 0.0001f)
        {
            return Zero;
        }

        if (magnitudeSq > 1f)
        {
            var magnitude = MathF.Sqrt(magnitudeSq);
            return new MovementInput(MoveX / magnitude, MoveY / magnitude);
        }

        return this;
    }
}
