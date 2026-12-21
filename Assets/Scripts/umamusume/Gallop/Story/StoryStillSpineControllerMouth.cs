namespace Gallop.StoryStill
{
    public sealed class StoryStillSpineControllerMouth : StoryStillSpineController
    {
        private bool lipSyncEnabled = true;
        private static readonly int[] TalkStartFrames = { 0, 10, 34, 53, 67, 87, 108, 130, 151, 182, 215 };
        private System.Random random;
        private StoryTimelineStillCharaMouthClipData currentKey;
        private LipSyncDataFile lipFile;
        private Spine.AnimationState lipState;
        private bool mouthOpen, mouthCloseAllowed = true;

        internal void StartLipSync(LipSyncDataFile file)
        {
            StopLipSync();
            lipFile = file;
            if (file == null || !Skeleton) return;
            var state = Skeleton.AnimationState;
            if (lipState == state) return;
            if (lipState != null) lipState.Event -= OnLipEvent;
            lipState = state;
            if (lipState != null) lipState.Event += OnLipEvent;
        }

        internal void StopLipSync()
        {
            if (lipFile == null) return;
            lipFile = null;
            mouthOpen = false;
            mouthCloseAllowed = true;
            if (lipSyncEnabled) SetAnimation("mouth_close");
        }

        internal void SampleLipSync(float seconds)
        {
            if (lipFile == null || !lipSyncEnabled) return;
            int milliseconds = (int)(seconds * 1000f);
            if (milliseconds > lipFile.voiceTime)
            {
                StopLipSync();
                return;
            }
            int index = System.Array.FindLastIndex(lipFile.datas, row => row.Time <= milliseconds);
            bool open = milliseconds > 0 && index >= 0 && lipFile.datas[index].Decibel >= -30f;
            if (mouthOpen == open || (mouthOpen && !mouthCloseAllowed)) return;
            mouthOpen = open;
            SetAnimation(open ? "mouth_talk" : "mouth_close");
        }

        private void OnLipEvent(Spine.TrackEntry entry, Spine.Event value)
        {
            if (lipFile != null)
                mouthCloseAllowed = string.Equals(value.Data.Name, "Run", System.StringComparison.OrdinalIgnoreCase);
        }

        private void OnDestroy()
        {
            if (lipState != null) lipState.Event -= OnLipEvent;
        }

        internal void Apply(StoryTimelineStillCharaMouthClipData key)
        {
            if (key == currentKey || !Skeleton) return;
            currentKey = key;
            bool change = lipSyncEnabled != key.EnableLipSync || key.ForceSetAnimation || !lipSyncEnabled;
            lipSyncEnabled = key.EnableLipSync;
            if (change) SetAnimation(key.AnimationName);
        }

        private void SetAnimation(string name)
        {
            if (!Skeleton) return;
            var state = Skeleton.AnimationState;
            if (state == null || string.IsNullOrEmpty(name) || state.GetCurrent(0)?.Animation?.Name == name) return;
            var animation = Skeleton.Skeleton.Data.FindAnimation(name);
            if (animation == null) return;
            var entry = state.SetAnimation(0, animation, true);
            if (name == "mouth_talk")
            {
                if (random == null) random = new System.Random(CharaId);
                entry.TrackTime = TalkStartFrames[random.Next(0, TalkStartFrames.Length - 1)] / (float)StoryTimelinePlayback.FramesPerSecond;
            }
            state.TimeScale = AnimationTimeScale;
        }
    }
}
