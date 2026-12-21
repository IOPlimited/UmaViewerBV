using System;
using System.Collections.Generic;
using System.Linq;

namespace Gallop
{
    public enum StoryHighSpeedType
    {
        None,
        SpeedX1,
        HighSpeedX4,
        Max
    }

    public enum StoryPlaybackState
    {
        Stopped,
        Playing,
        WaitingForText,
        WaitingForVoice,
        WaitingForInput,
        WaitingForChoice,
        Finished
    }

    public sealed class StoryTimelinePlayback
    {
        public const int FramesPerSecond = 30;
        public const double FrameDuration = 1.0 / FramesPerSecond;

        private readonly StoryTimelineData timeline;
        private readonly StoryTimelineTranslation translation;
        private readonly Dictionary<int, int> blockOrdinals = new Dictionary<int, int>();
        private readonly List<int> playedBlocks = new List<int>();
        private readonly List<int> activeChoices = new List<int>();
        private readonly int[] blockStarts;
        private readonly int[] blockLengths;
        private StoryTimelineTextClipData[] blockTexts;
        private int ordinal;
        private int textCursor;
        private int deferredChoice = -1;
        private double blockTime;
        private double waitingTime;
        private double timeSinceSample;
        private bool holdingFrame;
        private bool advanceRequested;
        private int pendingWarp = -1;
        private int fastForwardFrame = -1;
        private int? fastForwardChoice;
        private readonly Dictionary<(bool ByChoice, int Key), int> loopCounts = new();

        public StoryPlaybackState State { get; private set; } = StoryPlaybackState.Stopped;
        public StoryTimelineTypes.StoryTimelineBlockData Block => timeline.BlockList[ordinal];
        public StoryTimelineTextClipData TextClip { get; private set; }
        public int BlockFrame { get; private set; }
        public int FrameCount => blockStarts[ordinal] + BlockFrame;
        public int WaitingFrameCount { get; private set; }
        public double CurrentTime => blockStarts[ordinal] * FrameDuration + blockTime;
        public double WaitingCurrentTime => waitingTime;
        internal bool IsHoldingFrame => holdingFrame;
        public float PresentationFrame => (float)System.Math.Min(blockTime * FramesPerSecond, blockLengths[ordinal] - 1);
        internal float PresentationOffset => holdingFrame
            ? (float)(waitingTime * FramesPerSecond - WaitingFrameCount) : PresentationFrame - BlockFrame;
        public bool Paused { get; set; }
        public StoryHighSpeedType HighSpeedType { get; set; }
        public bool IsHighSpeedMode => HighSpeedType > StoryHighSpeedType.SpeedX1;
        public bool AutoPlay { get; set; }
        public bool GalleryContinuous { get; set; }
        internal IReadOnlyDictionary<int, int> PlannedChoices;
        internal IReadOnlyDictionary<(int Block, int Target), int> PlannedResults;
        internal int? PlannedChoice => PlannedChoices != null && PlannedChoices.TryGetValue(Block.BlockIndex, out int choice)
            && activeChoices.Contains(choice) ? choice : (int?)null;
        public int? EntrySelectIndex { get; set; }
        public bool TextComplete { get; set; } = true;
        public bool VoicePlaying { get; set; }
        internal static int TrainerDifference => Config.Instance?.TrainerGender == TrainerSex.Female ? 4 : 2;
        public int TextDifferenceFlag { get; set; } = TrainerDifference;
        public IReadOnlyList<int> PlayedBlocks => playedBlocks.AsReadOnly();
        public IReadOnlyList<int> ActiveChoices => activeChoices.AsReadOnly();
        public Func<StoryTimelineTextClipData, int, int, int> ResolveNextBlock { get; set; }
        public event Action<StoryTimelineTypes.StoryTimelineBlockData> BlockEntered;
        public event Action<StoryTimelineTextClipData> TextStarted;
        public event Action CompleteTextRequested;
        internal event Action<double> TimeAdvanced;
        internal event Action TextBlockAdvanced;
        public event Action<float> Sample;
        internal event Action Seeked;
        public event Action ChoicesAvailable;
        internal event Action<string> StreamingChoiceSelected;
        public event Action Finished;

        public StoryTimelinePlayback(StoryTimelineData data, StoryTimelineTranslation localization = null)
        {
            if (!data || data.BlockList == null || data.BlockList.Count == 0)
                throw new ArgumentException("A StoryTimeline with at least one block is required.", nameof(data));
            timeline = data;
            translation = localization;
            blockStarts = new int[data.BlockList.Count];
            blockLengths = new int[data.BlockList.Count];
            int start = 0;
            for (int index = 0; index < data.BlockList.Count; index++)
            {
                var block = data.BlockList[index];
                if (block == null || block.BlockLength <= 0 || blockOrdinals.ContainsKey(block.BlockIndex))
                    throw new ArgumentException("StoryTimeline block identities and lengths are invalid.", nameof(data));
                blockOrdinals.Add(block.BlockIndex, index);
                blockStarts[index] = start;
                int length = block.BlockLength;
                foreach (var text in Texts(block))
                {
                    int requested = localization?.RequestedClipLength(text) ?? text.ClipLength;
                    if (requested > text.ClipLength)
                        length = System.Math.Max(length, checked(text.StartFrame + requested + 1));
                }
                blockLengths[index] = length;
                start = checked(start + length);
            }
        }

        // Only descend through blocks actually visited on this branch.
        internal IEnumerable<StoryTimelineTypes.StoryTimelineBlockData> PreviousBlocks()
        {
            int before = Block.BlockIndex;
            for (int i = playedBlocks.Count - 2; i >= 0; i--)
            {
                int index = playedBlocks[i];
                if (index >= before) continue;
                before = index;
                yield return timeline.BlockList[blockOrdinals[index]];
            }
        }

        public void Play()
        {
            if (State != StoryPlaybackState.Stopped)
                throw new InvalidOperationException("A running StoryTimeline must be stopped before restarting.");
            playedBlocks.Clear();
            loopCounts.Clear();
            deferredChoice = -1;
            Paused = false;
            EnterBlock(0);
            if (Block.BlockLength > 1 && blockTexts.All(text => text.CueId < 0 &&
                string.IsNullOrEmpty(translation?.Text(text) ?? text.Text) && !(text.ChoiceDataList?.Count > 0)))
            {
                fastForwardFrame = Block.BlockLength - 1;
            }
        }

        public void Stop()
        {
            pendingWarp = fastForwardFrame = -1;
            fastForwardChoice = null;
            State = StoryPlaybackState.Stopped;
            advanceRequested = false;
            TextClip = null;
            activeChoices.Clear();
        }

        public void Advance(double deltaTime)
        {
            if (double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime < 0)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            if (pendingWarp >= 0 && !Paused && State != StoryPlaybackState.Stopped && State != StoryPlaybackState.Finished)
            {
                int target = pendingWarp;
                pendingWarp = -1;
                if (target >= blockStarts[blockStarts.Length - 1] + blockLengths[blockLengths.Length - 1])
                {
                    GoNext(-1);
                    return;
                }
                int index = Array.BinarySearch(blockStarts, target);
                if (index < 0) index = ~index - 1;
                SetBlockPosition(index, target - blockStarts[index], index != ordinal);
                Seeked?.Invoke();
                return;
            }
            if (fastForwardFrame >= 0)
            {
                int target = fastForwardFrame;
                bool requested = advanceRequested;
                int? choice = fastForwardChoice;
                var previousText = TextClip;
                SetBlockPosition(ordinal, target, false);
                advanceRequested = requested && (TextClip == previousText || TextComplete);
                fastForwardChoice = choice;
                Seeked?.Invoke();
            }
            while (deltaTime > 0 && !Paused && State != StoryPlaybackState.Stopped && State != StoryPlaybackState.Finished)
            {
                int frame = holdingFrame ? WaitingFrameCount : BlockFrame;
                double time = holdingFrame ? waitingTime : blockTime;
                double boundary = (frame + 0.5) * FrameDuration;
                double step = System.Math.Min(deltaTime, System.Math.Max(0, boundary - time));
                double nextTime = time + step;
                if (holdingFrame)
                    waitingTime = nextTime;
                else
                    blockTime = nextTime;
                TimeAdvanced?.Invoke(step);
                timeSinceSample += step;
                deltaTime -= step;
                if (nextTime + 1e-12 < boundary)
                    return;
                float elapsed = (float)timeSinceSample;
                timeSinceSample = 0;
                Tick(elapsed);
            }
        }

        internal void ScheduleTrainingWarp(float targetTime)
        {
            if (targetTime > (float)CurrentTime)
                pendingWarp = (int)Math.Floor(targetTime * FramesPerSecond);
        }

        internal bool WithinUpcomingTraining()
        {
            int first = -1, last = -1;
            for (int index = 0; index < timeline.BlockList.Count; index++)
            {
                var block = timeline.BlockList[index];
                var track = block.TrainingCuttTrack;
                if (track?.Enable != true || track.ClipList == null) continue;
                var text = Texts(block).FirstOrDefault();
                if (text == null || !MatchesDifference(text.DifferenceFlag)) continue;
                foreach (var key in track.ClipList.OfType<StoryTimelineTrainingCuttClipData>())
                {
                    if (!key || !key.IsEnableClip) continue;
                    if (first < 0) first = blockStarts[index] + key.StartFrame;
                    last = blockStarts[index] + key.StartFrame + key.ClipLength;
                }
            }
            return first >= 0 && FrameCount + 1 >= first && FrameCount + 1 <= last;
        }

        public bool RequestAdvance()
        {
            if (Paused || State == StoryPlaybackState.Stopped || State == StoryPlaybackState.Finished ||
                State == StoryPlaybackState.WaitingForChoice || Block.IsForceAuto && !Block.IsEnableTapOnForceAuto)
                return false;
            if (!TextComplete)
            {
                CompleteTextRequested?.Invoke();
                return true;
            }
            advanceRequested = true;
            int target = TextClip?.ChoiceDataList?.Any(choice => MatchesDifference(choice.DifferenceFlag)) == true
                ? System.Math.Min(blockLengths[ordinal] - 1, TextClip.StartFrame + EffectiveClipLength(TextClip) - 1)
                : blockLengths[ordinal] - 1;
            var upcoming = blockTexts.Skip(textCursor).FirstOrDefault(text =>
                !string.IsNullOrEmpty(translation?.Text(text) ?? text.Text));
            if (upcoming != null) target = System.Math.Min(target, upcoming.StartFrame);
            if (!holdingFrame && target > BlockFrame) fastForwardFrame = target;
            return true;
        }

        internal bool TapBeforeFirstText()
        {
            if (TextClip || blockTexts.Length == 0 || BlockFrame >= blockTexts[0].StartFrame)
                return false;
            fastForwardFrame = blockTexts[0].StartFrame;
            return true;
        }

        public void SelectChoice(int choiceIndex)
        {
            if (Paused || State != StoryPlaybackState.WaitingForChoice || !activeChoices.Contains(choiceIndex))
                throw new InvalidOperationException("The selected StoryTimeline choice is not currently available.");
            if (TextClip.DefersChoice) deferredChoice = activeChoices.IndexOf(choiceIndex);
            var choice = TextClip.ChoiceDataList[choiceIndex];
            int target = choice.NextBlock;
            if (choice.LoopExitNextBlock >= 0)
            {
                var settings = TextClip.LoopCountSettingData;
                bool byChoice = settings?.CountType == 1;
                int key = byChoice ? Block.BlockIndex * 10 + choiceIndex : choice.LoopExitNextBlock;
                // JP keeps separate counters for shared exits and individual replies.
                loopCounts.TryGetValue((byChoice, key), out int count);
                int maximum = byChoice ? settings.MaxLoopCountArray?.FirstOrDefault(item => item.Key == key)?.MaxCount ?? 2 : 2;
                loopCounts[(byChoice, key)] = count + 1;
                if (count >= maximum)
                    target = choice.LoopExitNextBlock;
            }
            int next = ResolveTarget(target, choice.DifferenceType, choiceIndex);
            if (TextClip.ShowChoiceTextToComment && timeline.BlockList[0].LiveStreamingTrack?.EnableLiveStreaming == true)
                StreamingChoiceSelected?.Invoke(translation?.Choice(TextClip, choiceIndex) ?? choice.Text);
            if (holdingFrame || BlockFrame == blockLengths[ordinal] - 1)
            {
                Seeked?.Invoke();
                GoNext(next);
            }
            else
            {
                fastForwardChoice = next;
                fastForwardFrame = blockLengths[ordinal] - 1;
            }
        }

        public int EffectiveClipLength(StoryTimelineClipData clip)
        {
            if (clip is StoryTimelineTextClipData text)
                return System.Math.Max(text.ClipLength, translation?.RequestedClipLength(text) ?? text.ClipLength);
            return clip.ClipLength;
        }

        private void Tick(float elapsed)
        {
            int lastFrame = blockLengths[ordinal] - 1;
            int candidate = BlockFrame + (holdingFrame ? 0 : 1);
            if (holdingFrame)
                WaitingFrameCount++;
            if (fastForwardChoice.HasValue)
            {
                int next = fastForwardChoice.Value;
                fastForwardChoice = null;
                GoNext(next);
                return;
            }
            if (State == StoryPlaybackState.WaitingForChoice)
            {
                BlockFrame = System.Math.Min(candidate, lastFrame);
                if (BlockFrame == lastFrame)
                    HoldFrame();
                Sample?.Invoke(elapsed);
                return;
            }

            int textEnd = TextClip == null ? int.MaxValue : TextClip.StartFrame + EffectiveClipLength(TextClip);
            bool choiceDue = (advanceRequested || candidate >= System.Math.Min(textEnd, lastFrame + 1)) &&
                TextClip?.ChoiceDataList?.Any(choice => MatchesDifference(choice.DifferenceFlag)) == true;
            if (choiceDue)
            {
                bool endSpace = TextClip.EnableClipEndSpace && textEnd < lastFrame;
                BlockFrame = endSpace ? System.Math.Min(candidate, lastFrame) : System.Math.Min(lastFrame, System.Math.Max(0, textEnd - 1));
                if (!endSpace || BlockFrame == lastFrame)
                    HoldFrame();
                activeChoices.Clear();
                for (int index = 0; index < TextClip.ChoiceDataList.Count; index++)
                    if (MatchesDifference(TextClip.ChoiceDataList[index].DifferenceFlag))
                        activeChoices.Add(index);
                State = StoryPlaybackState.WaitingForChoice;
                advanceRequested = false;
                Sample?.Invoke(elapsed);
                ChoicesAvailable?.Invoke();
                return;
            }

            BlockFrame = System.Math.Min(candidate, lastFrame);
            PublishText();
            bool atAutoTextEnd = (AutoPlay || Block.IsForceAuto) && TextClip != null && textCursor == blockTexts.Length &&
                candidate >= TextClip.StartFrame + EffectiveClipLength(TextClip);
            if (!holdingFrame && !advanceRequested && candidate <= lastFrame && !atAutoTextEnd)
            {
                Sample?.Invoke(elapsed);
                return;
            }
            if (!TextComplete)
            {
                State = StoryPlaybackState.WaitingForText;
                advanceRequested = false;
            }
            else if (VoicePlaying && !advanceRequested)
                State = StoryPlaybackState.WaitingForVoice;
            else
            {
                bool silent = TextClip == null || TextClip.VoiceOnly || string.IsNullOrEmpty(translation?.Text(TextClip) ?? TextClip.Text);
                if (advanceRequested || AutoPlay || Block.IsForceAuto || silent)
                {
                    int next = TextClip == null ? (ordinal + 1 < timeline.BlockList.Count
                        ? timeline.BlockList[ordinal + 1].BlockIndex : -1) : ResolveTarget(TextClip.NextBlock, TextClip.DifferenceType, -1);
                    bool advancedText = TextClip != null;
                    if (advanceRequested) Seeked?.Invoke();
                    GoNext(next);
                    if (advancedText && State == StoryPlaybackState.Playing)
                        TextBlockAdvanced?.Invoke();
                    return;
                }
                State = StoryPlaybackState.WaitingForInput;
            }
            HoldFrame();
            Sample?.Invoke(elapsed);
        }

        private void HoldFrame()
        {
            if (holdingFrame)
                return;
            holdingFrame = true;
            blockTime = BlockFrame * FrameDuration;
        }

        private int ResolveTarget(int target, int differenceType, int choiceIndex)
        {
            if (ResolveNextBlock != null)
                return ResolveNextBlock(TextClip, choiceIndex, target);
            if (target == -1 || target >= timeline.BlockList.Count)
                return -1;
            if (target < 0)
                throw new InvalidOperationException("StoryTimeline transition index is invalid: " + target);
            int flags = choiceIndex >= 0 ? TextClip.ChoiceDataList[choiceIndex].DifferenceFlag : TextClip.DifferenceFlag;
            bool parameterBranch = (flags & 32) != 0;
            if (!parameterBranch && choiceIndex < 0 && TextClip.UsesDeferredChoice)
            {
                if (deferredChoice < 0) return -1;
                int row = 0;
                foreach (int index in DeferredOrdinals(target, timeline.BlockList.Count, TextDifferenceFlag,
                    i => Texts(timeline.BlockList[i]).FirstOrDefault()))
                    if (row++ == deferredChoice) return timeline.BlockList[index].BlockIndex;
                return -1;
            }
            int? result = EntrySelectIndex;
            if (parameterBranch && PlannedResults != null && PlannedResults.TryGetValue((Block.BlockIndex, target), out int selected))
                result = selected;
            if ((!parameterBranch || !result.HasValue) &&
                ((parameterBranch && !GalleryContinuous) || differenceType == 12 || differenceType == 13))
                throw new NotSupportedException("StoryTimeline conditional transitions require a playback context: " + differenceType);
            if (parameterBranch)
            {
                int candidate = 0;
                foreach (int index in ResultOrdinals(TextClip, target, timeline.BlockList.Count, TextDifferenceFlag,
                    i => Texts(timeline.BlockList[i]).FirstOrDefault()))
                    if (candidate++ == (result ?? 0)) return timeline.BlockList[index].BlockIndex;
                if (result.HasValue)
                    throw new InvalidOperationException("No StoryTimeline result matches the entry selection: " + result.Value);
            }
            for (int index = target; index < timeline.BlockList.Count; index++)
            {
                var text = Texts(timeline.BlockList[index]).FirstOrDefault();
                if (parameterBranch ? text != null && MatchesDifference(text.DifferenceFlag) && (text.DifferenceFlag & 32) != 0 :
                    text == null || MatchesDifference(text.DifferenceFlag))
                    return timeline.BlockList[index].BlockIndex;
            }
            return -1;
        }

        // DeferredBranchSelection points at the start of a later group. Only
        // visible DeferredBranch keys count towards the remembered button row.
        internal static IEnumerable<int> DeferredOrdinals(int start, int count, int flags,
            Func<int, StoryTimelineTextClipData> at)
        {
            if (start < 0) yield break;
            for (int i = start; i < count; i++)
            {
                var text = at(i);
                if (text && (text.DifferenceFlag & (1 << 13)) != 0 &&
                    (flags <= 0 || (flags & text.DifferenceFlag) == text.DifferenceFlag))
                    yield return i;
            }
        }

        // Parameter replies may point to separate result lists within the same block.
        // Count a trainer-specific pair as a single slot, and skip the alternate
        // prompt immediately before the results (e.g. 501004717, blocks 15/16).
        internal static IEnumerable<int> ResultOrdinals(StoryTimelineTextClipData prompt, int target,
            int count, int flags, Func<int, StoryTimelineTextClipData> at)
        {
            if (target < 0) yield break;
            bool Visible(int mask) => flags <= 0 || mask <= 0 || (mask & flags) == mask;
            if (prompt.ChoiceDataList != null)
                foreach (var reply in prompt.ChoiceDataList)
                    if (Visible(reply.DifferenceFlag) && reply.NextBlock > target)
                        count = System.Math.Min(count, reply.NextBlock);
            for (int i = target; i < count; ++i)
            {
                var candidate = at(i);
                if (candidate == null || !Visible(candidate.DifferenceFlag)) continue;
                if ((candidate.DifferenceFlag & 32) != 0)
                {
                    if (i == target && candidate.NextBlock == i + 1) continue;
                    yield break;
                }
                if ((candidate.DifferenceFlag & 64) != 0) yield return i;
            }
        }

        private bool MatchesDifference(int flags) => TextDifferenceFlag <= 0 || flags <= 0 || (flags & TextDifferenceFlag) == flags;

        private void PublishText()
        {
            while (textCursor < blockTexts.Length && blockTexts[textCursor].StartFrame <= BlockFrame)
            {
                TextClip = blockTexts[textCursor++];
                // Preserve timing and transitions for system text without
                // starting dialogue, lipsync or the ordinary voice track.
                if (TextClip.IgnoreTypewrite)
                {
                    TextComplete = true;
                    continue;
                }
                TextComplete = TextClip.VoiceOnly || string.IsNullOrEmpty(translation?.Text(TextClip) ?? TextClip.Text);
                VoicePlaying = false;
                TextStarted?.Invoke(TextClip);
            }
        }

        private void GoNext(int blockIndex)
        {
            if (blockIndex == -1)
            {
                State = StoryPlaybackState.Finished;
                advanceRequested = false;
                Finished?.Invoke();
                return;
            }
            if (!blockOrdinals.TryGetValue(blockIndex, out int nextOrdinal))
                throw new InvalidOperationException("StoryTimeline references an unknown block: " + blockIndex);
            EnterBlock(nextOrdinal);
        }

        private void EnterBlock(int blockOrdinal) => SetBlockPosition(blockOrdinal, 0, true);

        private void SetBlockPosition(int blockOrdinal, int frame, bool enter)
        {
            ordinal = blockOrdinal;
            BlockFrame = frame;
            blockTime = frame * FrameDuration;
            waitingTime = timeSinceSample = 0;
            holdingFrame = false;
            WaitingFrameCount = 0;
            advanceRequested = false;
            fastForwardFrame = -1;
            fastForwardChoice = null;
            activeChoices.Clear();
            State = StoryPlaybackState.Playing;
            if (enter)
            {
                textCursor = 0;
                TextClip = null;
                TextComplete = true;
                VoicePlaying = false;
                blockTexts = Texts(Block).OrderBy(text => text.StartFrame).ToArray();
                playedBlocks.Add(Block.BlockIndex);
                BlockEntered?.Invoke(Block);
            }
            while (textCursor + 1 < blockTexts.Length && blockTexts[textCursor + 1].StartFrame <= frame && frame > 0)
                textCursor++;
            PublishText();
            Sample?.Invoke(0f);
        }

        internal static IEnumerable<StoryTimelineTextClipData> Texts(StoryTimelineTypes.StoryTimelineBlockData block) =>
            block.TextTrack != null && block.TextTrack.Enable && block.TextTrack.ClipList != null
                ? block.TextTrack.ClipList.OfType<StoryTimelineTextClipData>().Where(text => text && text.IsEnableClip)
                : Enumerable.Empty<StoryTimelineTextClipData>();
    }
}
