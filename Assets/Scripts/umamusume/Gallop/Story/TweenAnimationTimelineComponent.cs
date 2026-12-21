using System;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed class TweenAnimationTimelineComponent : MonoBehaviour
    {
        [Serializable] private sealed class Timeline { public Sheet[] SheetDataList; }
        [Serializable] private sealed class Sheet { public GameObject TargetObject; public Key[] KeyDataList; }
        [Serializable] private sealed class Key
        {
            public int AnimationType;
            public Ease Ease;
            public float Delay, Duration, FromFloat, ToFloat;
            public Vector3 FromVector3, ToVector3;
            public Color FromColor, ToColor;
            public Vector2 FromVector2, ToVector2;
            public string ShaderPropertyName;
        }
        [SerializeField] private Timeline TimelineData;
        [SerializeField] private bool IsAutoPlay, IsAutoPlayOnEnable;
        private readonly List<Action<float,float>> samplers = new List<Action<float,float>>();
        private bool started;
        private float age, end;

        // ShaderTAT uses texture tiling (26) and offset (27) on ImageCommon.
        // Sample authored absolute times, including the zero-duration scale keys.
        internal void SampleWipe(Material material, float seconds)
        {
            foreach (var sheet in TimelineData.SheetDataList)
            {
                Key scale = null, offset = null;
                foreach (var key in sheet.KeyDataList)
                {
                    if (key.Delay > seconds) continue;
                    if (key.AnimationType == 26 && (scale == null || key.Delay >= scale.Delay)) scale = key;
                    if (key.AnimationType == 27 && (offset == null || key.Delay >= offset.Delay)) offset = key;
                }
                if (scale != null) material.SetTextureScale(scale.ShaderPropertyName, Sample(scale));
                if (offset != null) material.SetTextureOffset(offset.ShaderPropertyName, Sample(offset));
            }

            Vector2 Sample(Key key)
            {
                float t = key.Duration <= 0f ? 1f : Mathf.Clamp01((seconds - key.Delay) / key.Duration);
                return Vector2.LerpUnclamped(key.FromVector2, key.ToVector2, DOVirtual.EasedValue(0f, 1f, t, key.Ease));
            }
        }

        internal void ShowSubscriber()
        {
            if (started && !IsAutoPlayOnEnable || !started && !IsAutoPlay && !IsAutoPlayOnEnable) return;
            Play();
        }

        internal void Play()
        {
            if (!started)
            {
                foreach (var sheet in TimelineData.SheetDataList)
                {
                    var node = sheet.TargetObject;
                    if (!node) continue;
                    var graphic = node.GetComponent<Graphic>();
                    foreach (var key in sheet.KeyDataList.OrderBy(item => item.Delay))
                    {
                        end = Mathf.Max(end, key.Delay + key.Duration);
                        samplers.Add((previous, now) =>
                        {
                            if (now < key.Delay || previous >= key.Delay + key.Duration) return;
                            float progress = key.Duration > 0f ? Mathf.Clamp01((now - key.Delay) / key.Duration) : 1f;
                            float weight = DOVirtual.EasedValue(0f, 1f, progress, key.Ease);
                            switch (key.AnimationType)
                            {
                                case 2: node.transform.localPosition = Vector3.LerpUnclamped(key.FromVector3, key.ToVector3, weight); break;
                                case 5: node.transform.localScale = Vector3.LerpUnclamped(key.FromVector3, key.ToVector3, weight); break;
                                case 6:
                                    if (graphic) graphic.color = Color.LerpUnclamped(key.FromColor, key.ToColor, weight);
                                    break;
                                case 7:
                                    if (graphic)
                                    {
                                        var color = graphic.color;
                                        color.a = Mathf.LerpUnclamped(key.FromFloat, key.ToFloat, weight);
                                        graphic.color = color;
                                    }
                                    break;
                                case 300: node.SetActive(true); break;
                                case 301: node.SetActive(false); break;
                            }
                        });
                    }
                }
                started = true;
            }
            age = 0f;
            foreach (var sample in samplers) sample(-1f, 0f);
        }

        internal void AdvanceSubscriber(float delta)
        {
            if (!started || age >= end) return;
            float previous = age;
            age += delta;
            foreach (var sample in samplers) sample(previous, age);
        }
    }
}
