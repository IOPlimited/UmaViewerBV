using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Gallop.StoryRaceTypes;

namespace Gallop
{
    internal sealed partial class CommercialRace
    {
        // Event cameras put interpolation on the outgoing key, unlike course
        // tracks. Keep the last key beyond each cut for interpolation, then
        // explicitly release the shot's facial and effect state.
        private void BindTracks(EpisodeCourseEventTable table, int count)
        {
            table.framePerSec = 30;
            table.courseDistance = frames;
            var first = shots[0];
            table.GateParamArray = capture ? Array.Empty<CourseGateParam>() : new[] {
                new CourseGateParam { _startDistance = first.Start, IsVisibleStartGate = true,
                    IsVisibleStartGateFrontDoor = true, IsVisibleStartGateBackDoor = true, StartGateFrontActionType = 1 },
                new CourseGateParam { _startDistance = first.End }
            };
            table.CharacterMotionGroupArray = Enumerable.Range(0, count).Select(i => new CourseCharacterMotionGroup {
                MotionParamArray = capture ? new[] { new CourseCharacterMotionParam { IsEnableRaceWind = true } } : new[] {
                    new CourseCharacterMotionParam { _startDistance = first.Start, isRunMotion = true,
                        runMotionId = 8, runMotionSpeed = 1, IsEnableRaceWind = true },
                    new CourseCharacterMotionParam { _startDistance = shots[1].Start, IsEnableRaceWind = true }
                }
            }).ToArray();

            var nodes = new List<StoryRaceTypes.CourseCharacterNodeParam>();
            var eyes = new List<CourseCharacterFacialParamEye>();
            var brows = new List<CourseCharacterFacialParamEyebrow>();
            var mouths = new List<CourseCharacterFacialMouthParam>();
            var gaze = new List<CourseCharacterFacialParamEyeTrack>();
            var effects = new List<CoursePrefabGroup>();
            var dof = new List<CourseDOFParam>();
            var radial = new List<CourseRadialBlurParam>();
            foreach (var shot in shots)
            {
                var cam = shot.Camera;
                float Frame(CameraKeyContainer.Key key) => shot.Start + key.startTime * 30f;
                int Driven(CameraKeyContainer.Key key) => System.Math.Max(0, key.interpolationType - 1);
                foreach (var k in cam.CharacterFacialEyeList)
                    eyes.Add(new CourseCharacterFacialParamEye { _startDistance = Frame(k), IsEnableEye = k.IsEnable,
                        DurationFrame = Mathf.RoundToInt(k.DurationTime * 30), InterpolationType = Driven(k),
                        IsEyePupli = k.IsPupli, FacePartsStringSet = new FacePartsStringSet { _eyeL = k.EyeLArray, _eyeR = k.EyeRArray } });
                foreach (var k in cam.CharacterFacialEyebrowList)
                    brows.Add(new CourseCharacterFacialParamEyebrow { _startDistance = Frame(k), IsEnableEyeBlow = k.IsEnable,
                        DurationFrame = Mathf.RoundToInt(k.DurationTime * 30), InterpolationType = Driven(k), IsMayuVisible = true,
                        FacePartsStringSet = new FacePartsStringSet { _eyebrowL = k.EyeBlowLArray, _eyebrowR = k.EyeBlowRArray } });
                foreach (var k in cam.CharacterFacialMouthList)
                    mouths.Add(new CourseCharacterFacialMouthParam { _startDistance = Frame(k), IsEnableMouth = k.IsEnable,
                        DurationFrame = Mathf.RoundToInt(k.DurationTime * 30), InterpolationType = Driven(k),
                        FacePartsStringSet = new FacePartsStringSet { _mouth = k.MouthArray } });
                foreach (var k in cam.CharacterFacialEyeTrackList)
                {
                    var weights = k.ConditionalDataArray[0];
                    var sign = new Vector2(k.IsRunningDirectionFlip && shot.Flip ? -1 : 1, 1);
                    gaze.Add(new CourseCharacterFacialParamEyeTrack { _startDistance = Frame(k), Type = k.Type,
                        IsEnableEyeTarget = k.IsEnable, EyeRange = 1, EyeLeftWeight = weights.EyeLeftWeight * sign,
                        EyeRightWeight = weights.EyeRightWeight * sign });
                }
                int easing = 0;
                foreach (var k in cam.CharacterNodeList)
                {
                    var node = new StoryRaceTypes.CourseCharacterNodeParam { _startDistance = Frame(k),
                        addLocalRotation = new Quaternion[5], InterpolationType = easing };
                    int[] order = { 0, 1, 3, 2, 4 }; // CameraKey puts Spine before Chest.
                    for (int j = 0; j < order.Length; j++)
                    {
                        int i = order[j];
                        if (!k.Node[i]) continue;
                        var angle = k.ConditionalDataArray[0].Angle[i];
                        if (shot.Flip && k.IsRunningDirectionFlip) { angle.y *= -1; angle.z *= -1; }
                        node.addLocalRotationFlag |= 1 << j;
                        node.addLocalRotation[j] = Quaternion.Euler(angle);
                    }
                    nodes.Add(node);
                    easing = k.interpolationType;
                }
                for (int i = 0; i < cam.PrefabList.Count; ++i)
                {
                    var prefab = cam.PrefabObjectList[i];
                    if (!prefab || cam.PrefabList[i].Key.Count == 0) continue;
                    var keys = cam.PrefabList[i].Key.Where(k => Frame(k) < shot.End).Select(k => new CoursePrefabParam {
                        _startDistance = Frame(k), visible = k.IsVisible, attachChara = true, attachNo = player,
                        CharaAttachTarget = k.CharaAttachTarget, localScape = true, Position = k.Position,
                        Rotation = Quaternion.Euler(k.Angle), Scale = k.Scale - Vector3.one, Color = Color.white,
                        TextureTiling = Vector2.one, AnimationSpeed = 1
                    }).ToList();
                    keys.Add(new CoursePrefabParam { _startDistance = shot.End });
                    effects.Add(new CoursePrefabGroup { prefabObject = prefab, prefabParam = keys.ToArray() });
                }
                foreach (var k in cam.dofKeyList)
                    dof.Add(new CourseDOFParam { _startDistance = Frame(k), IsOverrideCommonParam = true, useDOF = k.useDOF,
                        DofQuality = k.DofQuality, DofFocalType = k.DofFocalType, DofFocalDistance = k.focalDistance,
                        DofFocalSize = k.focalSize, DofFocalPosition = k.focalPosition, DofFocalTargetType = player,
                        DofMaxBlurSpread = k.maxBlurSpread, DofSmoothness = k.smoothness, DofForegroundSize = k.ForegroundSize,
                        DofBlurType = k.DofBlurType });
                easing = 0;
                foreach (var k in cam.postRadialBlurKeyList)
                {
                    radial.Add(new CourseRadialBlurParam { _startDistance = Frame(k), InterpolationType = easing,
                        IsOverrideCommonParam = true, blurType = k.BlurType, downsample = k.Downsample, blurIteration = k.BlurIteration,
                        BlurPower = k.BlurPower, BlurStartArea = k.BlurStartArea, BlurEndArea = k.BlurEndArea,
                        CenterOffset = k.CenterOffset, EllipseDirScale = k.EllipseDirScale, RollEulerAngles = k.RollEulerAngles,
                        isEnabledDepth = k.IsEnableDepth, DepthPowerFront = k.DepthPowerFront, DepthPowerBack = k.DepthPowerBack,
                        isEnabledDepthCancelRect = k.IsEnableDepthCancelRect, DepthCancelRect = k.DepthCancelRect,
                        DepthCancelBlendLength = k.DepthCancelBlendLength, isExpandDepthCancelRect = k.IsExpandCancelRect });
                    easing = k.interpolationType;
                }
                float release = shot.Start + cam.playTime * 30f;
                eyes.Add(new CourseCharacterFacialParamEye { _startDistance = release, IsEyePupli = true });
                brows.Add(new CourseCharacterFacialParamEyebrow { _startDistance = release, IsMayuVisible = true, UsePartsScale = true });
                mouths.Add(new CourseCharacterFacialMouthParam { _startDistance = release });
                nodes.Add(new StoryRaceTypes.CourseCharacterNodeParam { _startDistance = release });
                gaze.Add(new CourseCharacterFacialParamEyeTrack { _startDistance = release });
            }
            T[] Player<T>(T group)
            {
                var result = new T[count];
                result[player] = group;
                return result;
            }
            table.CharacterFacialEyeArray = Player(new CourseCharacterFacialEyeGroup { FacialEyeParamArray = eyes.ToArray() });
            table.CharacterFacialEyebrowArray = Player(new CourseCharacterFacialEyebrowGroup { FacialEyebrowParamArray = brows.ToArray() });
            table.CharacterFacialMouthArray = Player(new CourseCharacterFacialMouthGroup { FacialMouthParamArray = mouths.ToArray() });
            table.CharacterFacialEyeTrackArray = Player(new CourseCharacterFacialEyeTrackGroup { EyeTrackParamArray = gaze.ToArray() });
            table.CharacterNodeGroupArray = Player(new CourseCharacterNodeGroup { NodeParamArray = nodes.ToArray() });
            table.prefabParam = effects.ToArray();
            table.CameraDofParamArray = dof.ToArray();
            table.CameraRadialBlurParamArray = radial.ToArray();
        }

        // Event cameras inherit the race's climate/instance set. The Bloom
        // key can override the values, while the set still owns enablement.
        internal void BindLighting(EpisodeCourseEventTable table, CoursePostFilmSetGroup.PostFilmParamSet set)
        {
            var bloom = new List<CourseBloomParam>();
            var film = new List<CoursePostFilmParam>();
            var light = set?._bloomParam;
            var diffusion = set?.DiffusionParam;
            foreach (var shot in shots)
            {
                var cam = shot.Camera;
                float Frame(CameraKeyContainer.Key key) => shot.Start + key.startTime * 30f;
                foreach (var k in cam.bloomKeyList)
                    bloom.Add(new CourseBloomParam {
                        _startDistance = Frame(k), IsOverrideCommonParam = true, isEnable = light?._isEnable == true,
                        isDiffution = k.useBloom ? k.IsDiffusion : diffusion?.IsEnable == true,
                        BloomBlendMode = k.useBloom ? k.BloomBlendMode : light?.BloomBlendMode ?? 0,
                        BloomIntensity = k.useBloom ? k.intensity : light?._bloomIntensity ?? 0,
                        BloomThreshold = k.useBloom ? k.threshHold : light?._bloomThreshold ?? 0,
                        BloomBlurSize = k.useBloom ? k.blurSize : light?._bloomBlurSize ?? 0,
                        BloomDofWeight = k.useBloom ? k.dofWeight : light?._bloomDofWeight ?? 0,
                        DiffutionBlurSize = k.useBloom ? k.DiffusionBlurSize : diffusion?.DiffusionBlurSize ?? 0,
                        DiffutionBright = k.useBloom ? k.DiffusionBright : diffusion?.DiffusionBright ?? 0,
                        DiffutionSaturation = k.useBloom ? k.DiffusionSaturation : diffusion?.DiffusionSaturation ?? 0,
                        DiffutionContrast = k.useBloom ? k.DiffusionContrast : diffusion?.DiffusionContrast ?? 0,
                        DiffutionThreshold = k.useBloom ? k.DiffusionThreshold : diffusion?.DiffusionThreshold ?? 0
                    });
                foreach (var k in cam.postFilmKeyList)
                {
                    var layers = k.screenOverlayParam.Select((layer, index) => {
                        var preset = k.OverridePostFilmSet ? null : set?._filmParam[index];
                        return new ScreenOverlayParam {
                            postFilmMode = preset?._blendMode ?? layer.BlendMode, PostFilmColor = preset?._color ?? layer.Color,
                            PostFilmPower = layer.postFilmPower, PostFilmOffsetParam = layer.postFilmOffsetParam,
                            PostFilmOptionParam = layer.postFilmOptionParam, inverseVignette = layer.inverseVignette,
                            DepthPower = layer.DepthPower, DepthClip = layer.DepthClip, RollAngle = layer.FilmRoll, FilmScale = layer.FilmScale
                        };
                    }).ToArray();
                    film.Add(new CoursePostFilmParam { _startDistance = Frame(k), IsOverrideCommonParam = true, screenOverlayParam = layers });
                    film.Add(new CoursePostFilmParam { _startDistance = shot.End, screenOverlayParam = layers });
                }
            }
            table.CameraBloomParamArray = bloom.ToArray();
            table.CameraPostFilmParamArray = film.ToArray();
        }
    }
}
