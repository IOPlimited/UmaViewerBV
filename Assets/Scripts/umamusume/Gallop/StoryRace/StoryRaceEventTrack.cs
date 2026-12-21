using Newtonsoft.Json.Linq;

namespace Gallop
{
    // Each event may update one switch or both. Store the state after each key for direct seeks.
    internal sealed class StoryRaceEventTrack
    {
        internal sealed class State
        {
            internal float Frame;
            internal bool FootSmoke = true;
            internal bool? Halon;
        }

        private readonly StoryRaceTrack<State> track;
        private readonly State initial = new();

        internal StoryRaceEventTrack(StoryRaceTypes.CourseEpisodeEventParam[] keys)
        {
            var states = new State[keys?.Length ?? 0];
            State previous = initial;
            for (int i = 0; i < states.Length; ++i)
            {
                var key = keys[i];
                var state = new State { Frame = key._startDistance, FootSmoke = previous.FootSmoke, Halon = previous.Halon };
                if (key.eventType is 0 or 1 or 2)
                {
                    var data = JObject.Parse(key.eventParamString);
                    if (key.eventType != 1) state.FootSmoke = (bool)data[key.eventType == 0 ? "effectOn" : "FootSmokeOn"];
                    if (key.eventType != 0) state.Halon = (bool)data[key.eventType == 1 ? "halonOn" : "HalonOn"];
                }
                states[i] = previous = state;
            }
            track = new(states, state => state.Frame);
        }

        internal State Current(float frame) => track.Current(frame) ?? initial;
    }
}
