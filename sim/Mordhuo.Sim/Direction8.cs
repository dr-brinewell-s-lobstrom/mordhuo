namespace Mordhuo.Sim;

/// <summary>
///     The eight UO directions, in UO's own numbering (ModernUO Direction / ClassicUO Direction):
///     0 North (0,-1), 1 Right/NE (1,-1), 2 East (1,0), 3 Down/SE (1,1), 4 South (0,1),
///     5 Left/SW (-1,1), 6 West (-1,0), 7 Up/NW (-1,-1). Binary angle 8192 per step, from North.
/// </summary>
public static class Direction8
{
    private static readonly int[] _dx = [0, 1, 1, 1, 0, -1, -1, -1];
    private static readonly int[] _dy = [-1, -1, 0, 1, 1, 1, 0, -1];

    public static int Dx(int dir) => _dx[dir & 7];

    public static int Dy(int dir) => _dy[dir & 7];

    /// <summary>Direction of a one-tile step (each delta in -1..1, not both zero).</summary>
    public static int FromDelta(int dx, int dy)
    {
        for (var d = 0; d < 8; d++)
        {
            if (_dx[d] == dx && _dy[d] == dy)
            {
                return d;
            }
        }

        return -1;
    }

    public static int FromAngle(int angle) => ((angle + 4096) >> 13) & 7;

    public static int CenterAngle(int dir) => (dir & 7) << 13;
}
