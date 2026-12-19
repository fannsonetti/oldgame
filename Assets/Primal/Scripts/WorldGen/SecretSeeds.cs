using System;

namespace Primal.WorldGen
{
    /// <summary>
    /// Secret seed prefixes. A planet seed that starts with a registered word and a space ("tiny 12345") makes a planet of that
    /// registered area. The text after the word alone decides the geography, so "tiny 12345" and "12345" share a landscape.
    /// Words are matched case-insensitively. To add one, append an entry to <see cref="All"/>; nothing else needs to change.
    /// </summary>
    public static class SecretSeeds
    {
        public sealed class Secret
        {
            public readonly string Prefix;
            public readonly int SizeKm2;
            public Secret(string prefix, int sizeKm2) { Prefix = prefix; SizeKm2 = sizeKm2; }
        }

        public static readonly Secret[] All = { new Secret("tiny", 1), new Secret("huge", 512) };

        /// <summary>Finds a registered prefix at the start of the seed. <paramref name="rest"/> is what the generator reads: the seed without it.</summary>
        public static bool TryParse(string seed, out Secret secret, out string rest)
        {
            secret = null;
            rest = seed ?? "";
            var text = rest.Trim();
            int space = text.IndexOfAny(new[] { ' ', '\t' });
            if (space <= 0) return false;
            var remainder = text.Substring(space).Trim();
            if (remainder.Length == 0) return false;
            var word = text.Substring(0, space);
            foreach (var entry in All)
            {
                if (!string.Equals(entry.Prefix, word, StringComparison.OrdinalIgnoreCase)) continue;
                secret = entry;
                rest = remainder;
                return true;
            }
            return false;
        }

        /// <summary>True when a planet area is one that a secret seed makes, so it may pass the normal limits.</summary>
        public static bool IsSecretArea(int sizeKm2)
        {
            foreach (var entry in All) if (entry.SizeKm2 == sizeKm2) return true;
            return false;
        }
    }
}
