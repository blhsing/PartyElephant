namespace PartyElephant.Core.Minigames;

/// <summary>Whether a kart's body touches a small round thing (a gift box): the kart's footprint, a rectangle of its shape's half length
/// and half width turned with its heading, comes within a radius of the thing's centre. Used for pickups, so a kart driving between two
/// boxes takes neither (a circle round the kart's centre took both).</summary>
public static class KartTouch
{
    /// <param name="psi">Kart heading (0 = -Z, + clockwise: forward is (sin psi, -cos psi)).</param>
    public static bool Footprint(KartShape shape, float kx, float kz, float psi, float px, float pz, float radius)
    {
        float fx = MathF.Sin(psi), fz = -MathF.Cos(psi);                    // forward; right is (-fz, fx)
        float dx = px - kx, dz = pz - kz;
        float along = dx * fx + dz * fz, side = dx * -fz + dz * fx;        // the point in the kart's frame
        float ca = along - Math.Clamp(along, -shape.HalfLength, shape.HalfLength);
        float cs = side - Math.Clamp(side, -shape.HalfWidth, shape.HalfWidth);
        return ca * ca + cs * cs <= radius * radius;
    }
}
