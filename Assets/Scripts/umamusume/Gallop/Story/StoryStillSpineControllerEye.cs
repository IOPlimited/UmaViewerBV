namespace Gallop.StoryStill
{
    public sealed class StoryStillSpineControllerEye : StoryStillSpineController
    {
        public float MinEyeBlinkDuration = .4f, MaxEyeBlinkDuration = .8f;
        private StoryTimelineStillCharaEyeClipData currentKey;
        private static readonly int[] IdleStartFrames = { 10, 10, 40, 50, 110, 130, 210, 210, 215, 215 };
        private System.Random blinkRandom;
        private float nextIdleSeek;

        internal void SampleIdle(float clock)
        {
            var entry = Skeleton ? Skeleton.AnimationState?.GetCurrent(0) : null;
            if (entry?.Animation?.Name != "eye_idle" || clock < nextIdleSeek) return;
            blinkRandom ??= new System.Random(CharaId);
            float fraction = blinkRandom.Next(0, 10000) / 10000f;
            nextIdleSeek = clock + UnityEngine.Mathf.Lerp(MinEyeBlinkDuration, MaxEyeBlinkDuration, fraction);
            entry.TrackTime = IdleStartFrames[blinkRandom.Next(0, IdleStartFrames.Length - 1)] /
                (float)StoryTimelinePlayback.FramesPerSecond;
        }

        internal void Apply(StoryTimelineStillCharaEyeClipData key)
        {
            if (key == currentKey) return;
            currentKey = key;
            if (!Skeleton || string.IsNullOrEmpty(key.AnimationName)) return;
            var state = Skeleton.AnimationState;
            var animation = Skeleton.Skeleton?.Data.FindAnimation(key.AnimationName);
            if (state == null || animation == null) return;
            var previous = state.GetCurrent(0)?.Animation;
            bool oneShot = key.EnableEyeBlinkOneshot && key.AnimationName == "eye_blink";
            if (animation != previous)
                state.SetAnimation(0, animation, true);
            if (oneShot && previous != null)
                state.AddAnimation(0, previous, true, 0.2f);
            state.TimeScale = AnimationTimeScale;
        }
    }
}
