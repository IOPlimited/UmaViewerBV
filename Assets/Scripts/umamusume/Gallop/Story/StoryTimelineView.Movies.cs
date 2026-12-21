using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed partial class StoryTimelineView
    {
        private readonly Dictionary<StoryTimelineWipeClipData, MovieWipe> movieWipes =
            new Dictionary<StoryTimelineWipeClipData, MovieWipe>();
        private MovieWipe activeMovie;

        internal IEnumerator PrepareMovieWipes(Action<int, int, string> progress)
        {
            foreach (var block in session.Timeline.BlockList)
            {
                if (block.WipeTrack?.Enable != true || block.WipeTrack.ClipList == null) continue;
                foreach (var clip in block.WipeTrack.ClipList.OfType<StoryTimelineWipeClipData>())
                {
                    if (!clip || !clip.IsEnableClip || clip.Type < 5 || clip.Type > 7 || movieWipes.ContainsKey(clip)) continue;
                    var movie = new MovieWipe();
                    movieWipes.Add(clip, movie);
                    yield return movie.Prepare(clip, progress);
                    var layer = ClippedScreenLayer("Story Movie Wipe", root.transform, clip.Type == 7 ? 70 : -100);
                    movie.Attach(layer, clip, landscape);
                }
            }
        }

        private sealed class MovieWipe : IDisposable
        {
            private readonly StoryMoviePlayback intro = new StoryMoviePlayback();
            private readonly StoryMoviePlayback loop = new StoryMoviePlayback();
            private StoryMoviePlayback playing;
            private RawImage screen;
            private Material composite;
            private bool paused;

            public IEnumerator Prepare(StoryTimelineWipeClipData clip, Action<int, int, string> progress)
            {
                string stem, start, repeat;
                StoryMoviePlayback.Format kind;
                if (clip.Type == 7)
                {
                    kind = StoryMoviePlayback.Format.Wipe;
                    stem = $"movie/m/wipe/mov_story_wipe_{(clip.IsVertical ? "height" : "width")}_{clip.WipeId:D4}";
                    start = stem + "_in.usm";
                    repeat = stem + "_loop.usm";
                }
                else
                {
                    kind = clip.Type == 5 ? StoryMoviePlayback.Format.Prologue : StoryMoviePlayback.Format.EventLogo;
                    stem = clip.Type == 5 ? "movie/m/singlemode/mov_prologue_logo" : "movie/m/storyevent/mov_storyevent_logo";
                    string suffix = $"_{clip.WipeId:D2}_{clip.SubId:D2}.usm";
                    start = stem + suffix;
                    repeat = stem + "_loop" + suffix;
                }
                var entries = UmaViewerMain.Instance.AbList;
                yield return intro.Warm(entries[start], progress, kind);
                yield return loop.Warm(entries[repeat], progress, kind);
                yield return intro.PreparePlayer(false);
                yield return loop.PreparePlayer(true);
            }

            public void Attach(RectTransform parent, StoryTimelineWipeClipData clip, bool landscape)
            {
                var obj = new GameObject("Movie", typeof(RectTransform), typeof(RawImage));
                obj.layer = parent.gameObject.layer;
                screen = obj.GetComponent<RawImage>();
                screen.raycastTarget = false;
                screen.enabled = false;
                var rect = screen.rectTransform;
                rect.SetParent(parent, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                if (clip.Type != 6)
                {
                    composite = new Material(Resources.Load<Shader>("Story/StoryMovieMatte"));
                    composite.SetFloat("_Stacked", clip.Type == 7 && !clip.IsVertical ? 1 : 0);
                    if (clip.Type == 5) composite.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                    screen.material = composite;
                }
                // FullScreenMoviePlayerStory.AdjustScreenSize always resets the UVs.
                // Only SingleMode / SingleModePrologue use the high-aspect flag.
                screen.uvRect = new Rect(0, 0, 1, 1);
                if (clip.Type == 5)
                {
                    float width = parent.rect.width, height = parent.rect.height;
                    if (clip.IsAdjustForHighAspectRatio && width < height * .45f)
                    {
                        rect.anchorMin = new Vector2(.5f, 0f);
                        rect.anchorMax = new Vector2(.5f, 1f);
                        rect.sizeDelta = new Vector2(height / 2.2222223f, 0f);
                    }
                    else
                    {
                        rect.anchorMin = new Vector2(0f, .5f);
                        rect.anchorMax = new Vector2(1f, .5f);
                        rect.sizeDelta = new Vector2(0f, width * 2.2222223f);
                    }
                    rect.anchoredPosition = Vector2.zero;
                }
                else
                {
                    var fit = obj.AddComponent<AspectRatioFitter>();
                    fit.aspectRatio = landscape ? 16f / 9f : 9f / 16f;
                    fit.aspectMode = landscape ? AspectRatioFitter.AspectMode.EnvelopeParent :
                        AspectRatioFitter.AspectMode.FitInParent;
                }
            }

            public void Start()
            {
                paused = false;
                playing = intro;
                playing.PlayWipe();
            }

            public void Advance(bool pause)
            {
                playing.Advance();
                if (paused != pause) playing.PauseWipe(paused = pause);
                if (paused) return;
                if (playing.Finished)
                {
                    playing = loop;
                    playing.PlayWipe();
                }
                // Hold the last intro frame until the first decoded loop frame.
                if (!playing.HasFrame) return;
                screen.texture = playing.Texture;
                screen.enabled = true;
            }

            public void Hide()
            {
                playing?.PauseWipe(true);
                playing = null;
                if (screen) screen.enabled = false;
            }

            public void Dispose()
            {
                Hide();
                intro.Dispose();
                loop.Dispose();
                if (composite) UnityEngine.Object.Destroy(composite);
            }
        }
    }
}
