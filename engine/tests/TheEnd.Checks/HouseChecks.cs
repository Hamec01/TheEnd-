using TheEnd.Runtime.Library;

/// <summary>Who is before a house whose walls run aslant on the picture, and who is behind it.</summary>
static class HouseChecks
{
    /// <summary>The thatched cottage: its corner is two thirds to the right, the walls go up from it both ways, eaves hang over at the sides.</summary>
    private static double? Edge(int i) => i switch { < 2 or > 45 => .5, < 32 => .8 + .2 * (i - 2) / 30, _ => 1 - .16 * (i - 32) / 13 };
    public static void Run(Action<bool, string> check)
    {
        var foot = HouseFoot.Of([.. Enumerable.Range(0, 48).Select(Edge)], 15.5 / 14)!; var house = new HouseFront("a", 100, 100, 15.5, 14, false, foot); var one = HouseFront.Sorted([house]); double left = 100 - 6.9, corner = 100 + 2.6;
        double Depth(double x, double z) => HouseFront.Raise(one, x, z, z);
        check(Math.Abs(house.FootAt(corner) - 107) < .2 && house.FootAt(left) is > 104 and < 104.6 && Depth(left, 105) > 107 && Depth(left - .5, 105) > 107 && Depth(left, 103.5) < 107 && Depth(corner, 106.5) < 107, "house: who stands before its slanting wall is before the house, who is behind the corner is behind it");
        check(Depth(left, 105) < Depth(left + 1, 106) && Depth(left, 90) == 90 && Depth(80, 105) == 105 && Depth(100, 108) == 108, "house: those before it keep their order, those beside it and far behind are left alone");
        var mirror = house with { Flip = true }; check(mirror.Before(100 + 6.9, 105) && !mirror.Before(100 - 2.6, 106.5), "house: a mirrored one has its corner on the other side");
        check(foot.At(0) > .7, "house: an eave hanging over is not its ground line");
        var posts = HouseFoot.Of([.. Enumerable.Range(0, 48).Select(i => (double?)(i % 12 < 3 || i > 44 ? 1 : .8))], 1)!; check(Enumerable.Range(0, 21).All(i => posts.At(i / 20.0) > .99), "house: between the posts of a pier the ground goes on");
        // The second house stands before the first one's wall; whoever is before the second is before both.
        var two = HouseFront.Sorted([house, new HouseFront("b", 95, 101, 5, 8, false, foot)]); var b = two.Single(h => h.Id == "b");
        check(b.Depth > 107 && HouseFront.Raise(two, 93, 104.8, 104.8) > b.Depth && HouseFront.Raise(two, 100, 106.5, 106.5) > 107 && HouseFront.With(two, 105.001) > b.Depth && HouseFront.With(two, 50) == 50, "house: houses before one another are drawn in turn, with what hangs on them");
        check(HouseFoot.Of(new double?[48], 1) is null, "house: an empty picture has no ground line");
    }
}
