using System.Collections.Generic;

namespace PCG.Core
{
    /// <summary>
    /// Where a room type may be on the map. The rules live in this table
    /// (GeneratorConfig.RoomRules), not in code, and can be edited in the Inspector.
    /// </summary>
    [System.Serializable]
    public class RoomRule
    {
        public RoomType Type;
        public int MinDepth;                // at least this many rooms away from Start
        public int MaxCount = 1;            // most rooms of this type in Classic (in MissionGraph the graph sets the number)
        public List<RoomType> ForbiddenNeighbors = new List<RoomType>();
    }

    /// <summary>
    /// Applies the rule table. The generator uses it to choose room types and the validator
    /// to check the finished map, so no rule is written twice.
    /// </summary>
    public static class RoomRules
    {
        /// <summary>Can the room become this type, count limit included?</summary>
        public static bool Allows(Dungeon d, Room room, RoomType type, List<RoomRule> rules)
        {
            foreach (RoomRule rule in rules)
            {
                if (rule.Type != type) continue;
                if (Violation(d, room, rule) != null) return false;

                int count = 0;
                foreach (Room r in d.Rooms) if (r.Type == type && r != room) count++;
                if (count >= rule.MaxCount) return false;
            }
            return true;
        }

        /// <summary>Adds the rooms that break the table to the report of a finished map.</summary>
        public static void Validate(Dungeon d, List<RoomRule> rules, ValidationReport rep)
        {
            foreach (RoomRule rule in rules)
                foreach (Room r in d.Rooms)
                {
                    if (r.Type != rule.Type) continue;
                    string error = Violation(d, r, rule);
                    if (error != null) rep.Errors.Add(error);
                }
        }

        /// <summary>Describes a depth or neighbour violation; null if there is none.</summary>
        private static string Violation(Dungeon d, Room room, RoomRule rule)
        {
            if (room.Depth < rule.MinDepth)
                return rule.Type + " room is too close: depth " + room.Depth + " < " + rule.MinDepth;

            foreach (int nb in room.Neighbors)
                if (rule.ForbiddenNeighbors.Contains(d.Rooms[nb].Type))
                    return rule.Type + " room is next to " + d.Rooms[nb].Type + " room";
            return null;
        }
    }
}
