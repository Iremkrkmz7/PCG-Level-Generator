using System.Collections.Generic;

namespace PCG.Core
{
    /// <summary>
    /// Bir oda tipinin haritada nerede durabileceği. Kurallar koda değil bu tabloya
    /// yazılır (GeneratorConfig.RoomRules), Inspector'dan değiştirilebilir.
    /// </summary>
    [System.Serializable]
    public class RoomRule
    {
        public RoomType Type;
        public int MinDepth;                // Start'a en az bu kadar oda uzak
        public int MaxCount = 1;            // Classic'te en fazla kaç oda (MissionGraph'ta sayıyı graf belirler)
        public List<RoomType> ForbiddenNeighbors = new List<RoomType>();
    }

    /// <summary>
    /// Kural tablosunu uygular. Üretici oda tipi seçerken, doğrulayıcı biten haritayı
    /// denetlerken aynı tabloya bakar; iki yerde ayrı kural yazılmaz.
    /// </summary>
    public static class RoomRules
    {
        /// <summary>Oda bu tipe dönüşebilir mi (sayı sınırı dahil)?</summary>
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

        /// <summary>Biten haritada tabloya uymayan odaları rapora ekler.</summary>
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

        /// <summary>Derinlik ve komşuluk ihlalinin açıklaması; ihlal yoksa null.</summary>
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
