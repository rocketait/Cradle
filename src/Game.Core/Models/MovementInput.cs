namespace Game.Core.Models;

/// <summary>
/// Directional movement input sent by a client. Clamped to unit length on the server so
/// keyboard diagonals and analog touch joysticks work cleanly without allowing speed exploits.
/// Optional facing lets keyboard tank-controls rotate in place (A/D) without requiring strafe.
/// </summary>
public readonly record struct MovementInput(
    float MoveX,
    float MoveY,
    float FacingX = 0f,
    float FacingY = 0f,
    bool HasFacing = false)
{
    public static readonly MovementInput Zero = new(0f, 0f);

    public bool IsZero => MoveX == 0f && MoveY == 0f;

    public MovementInput Sanitize()
    {
        var moveX = MoveX;
        var moveY = MoveY;
        if (!float.IsFinite(moveX) || !float.IsFinite(moveY))
        {
            moveX = 0f;
            moveY = 0f;
        }

        var magnitudeSq = moveX * moveX + moveY * moveY;
        if (magnitudeSq < 0.0001f)
        {
            moveX = 0f;
            moveY = 0f;
        }
        else if (magnitudeSq > 1f)
        {
            var magnitude = MathF.Sqrt(magnitudeSq);
            moveX /= magnitude;
            moveY /= magnitude;
        }

        var facingX = FacingX;
        var facingY = FacingY;
        var hasFacing = HasFacing;
        if (hasFacing)
        {
            if (!float.IsFinite(facingX) || !float.IsFinite(facingY))
            {
                hasFacing = false;
                facingX = 0f;
                facingY = 0f;
            }
            else
            {
                var facingMagSq = facingX * facingX + facingY * facingY;
                if (facingMagSq < 0.0001f)
                {
                    hasFacing = false;
                    facingX = 0f;
                    facingY = 0f;
                }
                else
                {
                    var facingMag = MathF.Sqrt(facingMagSq);
                    facingX /= facingMag;
                    facingY /= facingMag;
                }
            }
        }

        return new MovementInput(moveX, moveY, facingX, facingY, hasFacing);
    }
}
