namespace PCG.Core
{
    /// <summary>
    /// Room shape. Goes beyond the plain rectangle: L, U, plus and a hall with columns.
    /// The templates do not depend on Unity. A ScriptableObject would only be added for
    /// entering data in the editor; generation uses this table.
    /// </summary>
    public enum RoomShape { Rect, L, U, Plus, Pillars }

    /// <summary>
    /// Tells which cells of a room are floor.
    ///
    /// Fixed rule: THE ROOM CENTRE IS ALWAYS FLOOR. Corridors are carved towards the centre,
    /// spawns are picked inside the room, and the validator runs BFS from the centre.
    /// If the centre were a hole, all of these would break without any error.
    /// </summary>
    public static class RoomShapes
    {
        /// <summary>Is the room's local cell (lx, ly) floor?</summary>
        public static bool IsFloor(RoomShape shape, int w, int h, int lx, int ly)
        {
            if (lx < 0 || ly < 0 || lx >= w || ly >= h) return false;

            // The centre is always floor, whatever the shape says
            if (lx == w / 2 && ly == h / 2) return true;

            switch (shape)
            {
                case RoomShape.L: return !InCorner(w, h, lx, ly, Cut(w, h));
                case RoomShape.U: return !InNotch(w, h, lx, ly);
                case RoomShape.Plus: return !InAnyCorner(w, h, lx, ly, Cut(w, h) / 2 + 1);
                case RoomShape.Pillars: return !IsPillar(w, h, lx, ly);
                default: return true;
            }
        }

        /// <summary>Size of the corner that is cut off; less than half the room's shorter side.</summary>
        static int Cut(int w, int h)
        {
            int min = w < h ? w : h;
            int c = min / 2;
            return c < 2 ? 2 : c;
        }

        /// <summary>L: the top right corner is cut off.</summary>
        static bool InCorner(int w, int h, int lx, int ly, int cut)
        {
            return lx >= w - cut && ly >= h - cut;
        }

        /// <summary>Plus: all four corners are cut off.</summary>
        static bool InAnyCorner(int w, int h, int lx, int ly, int cut)
        {
            bool left = lx < cut, right = lx >= w - cut;
            bool bottom = ly < cut, top = ly >= h - cut;
            return (left || right) && (bottom || top);
        }

        /// <summary>
        /// U: a notch from the top edge towards the middle. It starts one cell above
        /// the centre, so the centre stays intact.
        /// </summary>
        static bool InNotch(int w, int h, int lx, int ly)
        {
            int x0 = w / 3, x1 = w - w / 3;
            return lx >= x0 && lx < x1 && ly > h / 2;
        }

        /// <summary>Hall with columns: single-cell columns at regular intervals inside.</summary>
        static bool IsPillar(int w, int h, int lx, int ly)
        {
            if (lx < 2 || ly < 2 || lx >= w - 2 || ly >= h - 2) return false;   // the edges stay open
            return lx % 3 == 0 && ly % 3 == 0;
        }

        /// <summary>
        /// Picks a shape that suits the room type. Small rooms stay rectangular: cutting a corner
        /// off a room narrower than 7 leaves no usable space inside.
        /// </summary>
        public static RoomShape Pick(RoomType type, int w, int h, Rng rng)
        {
            if (w < 7 || h < 7) return RoomShape.Rect;

            switch (type)
            {
                // Boss and treasure should stand out: a hall or a plus
                case RoomType.Boss:
                    return rng.Chance(0.5f) ? RoomShape.Pillars : RoomShape.Plus;
                case RoomType.Treasure:
                    return rng.Chance(0.5f) ? RoomShape.Plus : RoomShape.Rect;

                // Keep the start simple so the player does not get lost in the first room
                case RoomType.Start:
                    return RoomShape.Rect;

                default:
                    int roll = rng.Range(0, 10);
                    if (roll < 5) return RoomShape.Rect;
                    if (roll < 7) return RoomShape.L;
                    if (roll < 9) return RoomShape.U;
                    return RoomShape.Pillars;
            }
        }
    }
}
