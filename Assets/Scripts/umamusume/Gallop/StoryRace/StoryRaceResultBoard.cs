using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Key = Gallop.StoryRaceTypes.CourseResultBoardParam;

namespace Gallop
{
    internal sealed class StoryRaceResultBoard
    {
        private readonly StoryRaceTrack<Key> keys;
        private readonly GameObject root;
        private readonly Dictionary<string, Image> images;
        private readonly Dictionary<string, Sprite> sprites;
        private Key current;

        internal StoryRaceResultBoard(StoryRaceResources resources, Transform parent, Transform anchor)
        {
            keys = new(resources.Performance.ResultBoardParamArray, k => k._startDistance);
            sprites = resources.ResultSprites.ToDictionary(s => s.name);
            // Bind the authored world canvas before ImageCommon.Awake attempts an atlas lookup.
            root = new GameObject("Story race result board");
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            root.transform.SetLocalPositionAndRotation(anchor ? anchor.localPosition : Vector3.up * 6f,
                anchor ? anchor.localRotation : Quaternion.identity);
            var board = Object.Instantiate(resources.ResultBoardPrefab, root.transform, false);
            images = board.GetComponentsInChildren<Image>(true).ToDictionary(image => image.name);
            var course = board.GetComponentInChildren<RawImage>(true);
            course.texture = resources.ResultCourseIcon;
            course.SetNativeSize();
            course.material = null;
            foreach (var image in images.Values) image.material = null;

            // SetupGroundCondition fixes the headings at course load. StoryRace
            // keys toggle only the two condition values underneath them.
            int layout = resources.CourseInfo.BoardConditionType;
            Set("Img_condition_1_title", true, layout is 3 or 4 ? "utx_ico_raceground_01" : "utx_ico_raceground_00");
            Set("Img_condition_2_title", layout is 2 or 4, layout == 4 ? "utx_ico_raceground_00" : "utx_ico_raceground_01");
        }

        internal void Sample(float frame)
        {
            var key = keys.Current(Mathf.Floor(frame));
            if (key == current) return;
            current = key;
            if (key?.IsVisibleBoard != true)
            {
                root.SetActive(false);
                return;
            }

            Set("Img_race_num", key.IsVisibleRaceNo && key.RaceNo != -1, Small(key.RaceNo), true);
            Set("Img_confirm_lamp", key.IsVisibleConfirmIcon, $"utx_ico_raceresult_confirm_{key.ConfirmIconType:D2}");
            for (int i = 0; i < 5; ++i)
            {
                bool show = i < (key.IsVisibleFinishOrderHorseIndexArray?.Length ?? 0) &&
                    key.IsVisibleFinishOrderHorseIndexArray[i] && i < (key.FinishOrderHorseIndexArray?.Length ?? 0);
                Set($"Img_rank{i + 1}", show, show ? $"utx_num_raceresult_board_l_{key.FinishOrderHorseIndexArray[i]}" : null, true);
            }
            for (int i = 0; i < 4; ++i)
            {
                bool show = i < (key.IsVisibleFinishDiffArray?.Length ?? 0) &&
                    key.IsVisibleFinishDiffArray[i] && i < (key.FinishDiffArray?.Length ?? 0);
                Set($"horse_lenghs{i + 1}", show, show ? Difference(key.FinishDiffArray[i]) : null, true);
            }
            Set("Img_time1", key.IsVisibleFinishTime, Small(key.FinishTimeMinute));
            Set("Img_time2", key.IsVisibleFinishTime, Small(key.FinishTimeSecond / 10));
            Set("Img_time3", key.IsVisibleFinishTime, Small(key.FinishTimeSecond % 10));
            Set("Img_time4", key.IsVisibleFinishTime, Small(key.FinishTimeMiliSec));
            Set("Img_condition_1_value", key.IsVisibleGroundCondition, $"utx_txt_raceresult_condition_{key.GroundConditionTurf}");
            Set("Img_condition_2_value", key.IsVisibleGroundCondition, $"utx_txt_raceresult_condition_{key.GroundConditionDirt}");
            root.SetActive(true);
        }

        private void Set(string name, bool visible, string sprite, bool nativeSize = false)
        {
            var image = images[name];
            if (visible)
            {
                image.sprite = sprites.GetValueOrDefault(sprite);
                if (nativeSize && image.sprite) image.SetNativeSize();
            }
            image.gameObject.SetActive(visible && image.sprite);
        }

        private static string Small(int value) => $"utx_num_raceresult_board_s_{value}";

        // AtlasSpritePath.Race.GetResultBoardFinishDiffPath uses digits for whole lengths.
        private static string Difference(int length) => length switch
        {
            >= 0 and <= 4 => $"utx_txt_raceresult_sa_{length + 1}",
            5 => Small(1),
            6 or 7 or 8 => $"utx_txt_raceresult_sa_{length}",
            9 => Small(2),
            10 => "utx_txt_raceresult_sa_9",
            11 => Small(3),
            12 => "utx_txt_raceresult_sa_10",
            >= 13 and <= 19 => Small(length - 9),
            _ => "utx_txt_raceresult_sa_11"
        };
    }
}
