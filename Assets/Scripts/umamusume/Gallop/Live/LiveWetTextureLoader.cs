using System;
using System.Globalization;
using UnityEngine;

namespace Gallop.Live
{
    /// <summary>
    /// Rain and snow use the wet texture set, not the dirt one: the body ships
    /// tex_bdyXXXX_YY_{base,ctrl,diff,shad_c}_wet while the race-course mud variant
    /// ships tex_bdyXXXX_YY_dirt. Loading the dirt set for rain produces the
    /// brown mud look instead of a water sheen, which is why they must be
    /// resolved separately.
    /// </summary>
    public static class LiveWetTextureLoader
    {
        static string F(string format, params object[] values) =>
            string.Format(CultureInfo.InvariantCulture, format, values);

        const string Body = "3d/Chara/Body/bdy{0:0000}_{1:00}/Textures/tex_bdy{0:0000}_{1:00}_{2}";
        const string Head = "3d/Chara/Head/chr{0:0000}_{1:00}/Textures/tex_chr{0:0000}_{1:00}_{2}";
        const string Tail = "3d/Chara/Tail/tail{0:0000}_{1:00}/Textures/tex_tail{0:0000}_{1:00}_{2}";

        internal static string BodyPath(LiveDirtTextureContext c, string channel) =>
            F(Body, c.CharacterId, c.BodySub, channel + "_wet");

        // Face wet maps ship as tex_chr{id}_{sub}_face_diff_wet / _face_shad_c_wet;
        // there is no face_base_wet, so the body-style channel naming cannot be
        // reused verbatim.
        internal static string FacePath(LiveDirtTextureContext c, string channel) =>
            F(Head, c.CharacterId, c.HeadSubId, "face_" + channel + "_wet");

        internal static string TailPath(LiveDirtTextureContext c, string channel) =>
            F(Tail, c.CharacterId, c.HeadSubId, channel + "_wet");

        /// <summary>
        /// Slot order mirrors the dirt array that LiveDirtMaterialBindings.Install
        /// expects: 0 body, 1 face, 2 skin/second body, 3 accessory, 4 attachment.
        /// </summary>
        public static Texture[] Load(LiveDirtTextureContext c, Func<string, Texture> load, Texture[] previous = null)
        {
            if (c == null || !c.HasDress) return previous;

            var result = new Texture[5];
            result[0] = load(BodyPath(c, "base"));
            result[1] = load(FacePath(c, "diff"));
            result[2] = load(BodyPath(c, "diff"));
            result[3] = load(BodyPath(c, "shad_c"));
            result[4] = load(BodyPath(c, "ctrl"));

            bool any = false;
            foreach (var texture in result)
                if (texture != null) { any = true; break; }
            return any ? result : previous;
        }
    }
}