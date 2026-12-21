using System.Collections.Generic;

namespace Gallop
{
    public static class StoryTimelineEarMotion
    {
        private static readonly Dictionary<string, string> Motions = new Dictionary<string, string>
        {
            { "KanasiA", "a" }, { "KanasiB", "a" }, { "KanasiC", "a" }, { "KanasiD", "a" },
            { "KusyoAL", "f" }, { "KusyoBL", "f" }, { "KusyoCL", "f" }, { "KusyoDL", "f" },
            { "DereA", "b" }, { "DereB", "b" },
            { "WaraiA", "b" }, { "WaraiB", "b" }, { "WaraiC", "b" }, { "WaraiD", "b" },
            { "DoyaA", "g" }, { "DoyaB", "g" },
            { "OdorokiA", "d" }, { "OdorokiB", "d" }, { "OdorokiC", "d" }, { "OdorokiD", "d" },
            { "JitomeA", "h" }, { "JitomeB", "h" },
            { "KomariA", "h" }, { "KomariB", "h" }, { "KomariC", "h" }, { "KomariD", "h" },
            { "IkariA", "e" }, { "IkariB", "e" }, { "IkariC", "e" }, { "IkariD", "e" }
        };

        public static string Path(string faceName) => Motions.TryGetValue(faceName, out string motion)
            ? "3d/motion/event/facial/type00/anm_eve_type00_ear" + motion + "_driven" : null;
    }
}
