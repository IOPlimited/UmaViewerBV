using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Gallop
{
    internal static class StoryTimelineTrackSettings
    {
        // Only the field layout is shared. Enable flags are authored per timeline.
        private static readonly Dictionary<System.Type, (FieldInfo Enable, FieldInfo Clips, FieldInfo[] Children)> layouts = new();

        internal static void ApplyHeadTracks(StoryTimelineData timeline)
        {
            var settings = new Dictionary<string, bool>();
            for (int index = 0; index < timeline.BlockList.Count; index++)
                Visit(timeline.BlockList[index], "", true, index == 0, settings);
        }

        private static void Visit(object node, string path, bool parentEnabled, bool head, Dictionary<string, bool> settings)
        {
            if (node == null)
                return;
            var type = node.GetType();
            if (type.DeclaringType != typeof(StoryTimelineTypes))
                return;
            if (!layouts.TryGetValue(type, out var layout))
            {
                var children = type.GetFields(BindingFlags.Public | BindingFlags.Instance)
                    .Where(field => field.Name != "ClipList" && !field.FieldType.IsValueType &&
                        (field.FieldType.DeclaringType == typeof(StoryTimelineTypes) || typeof(IList).IsAssignableFrom(field.FieldType)))
                    .ToArray();
                layouts[type] = layout = (type.GetField("Enable"), type.GetField("ClipList"), children);
            }
            var enable = layout.Enable;
            if (enable != null)
            {
                if (head)
                    settings[path] = (bool)enable.GetValue(node);
                bool enabled = parentEnabled && (settings.TryGetValue(path, out bool value) ? value : (bool)enable.GetValue(node));
                enable.SetValue(node, enabled);
                parentEnabled = enabled;
                if (!enabled)
                    (layout.Clips?.GetValue(node) as IList)?.Clear();
            }
            foreach (var field in layout.Children)
            {
                object child = field.GetValue(node);
                if (child is IList list)
                {
                    for (int index = 0; index < list.Count; index++)
                        Visit(list[index], path + "/" + field.Name + "/" + index, parentEnabled, head, settings);
                }
                else if (child != null)
                    Visit(child, path + "/" + field.Name,
                        field.FieldType == typeof(StoryTimelineTypes.StoryTimelineEnvVolumeTrackData) || parentEnabled, head, settings);
            }
        }
    }
}
