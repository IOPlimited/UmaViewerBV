using UnityEngine;

namespace Gallop
{
    public sealed class HomePoster : MonoBehaviour
    {
        [SerializeField] private int _priorityIndex;

        internal void Bind(StoryTimelineResources resources)
        {
            if (!resources.Hall.Posters.TryGetValue(_priorityIndex + 1, out var poster))
            {
                gameObject.SetActive(false);
                return;
            }
            float width = poster.Width / 256f, height = poster.Height / 256f;
            transform.localPosition = new Vector3(poster.X * .01f, poster.Y * .01f, transform.localPosition.z);
            transform.localScale = new Vector3(width, height, 1f);
            // The image occupies the upper left of a square texture. The shadow is a child.
            var block = new MaterialPropertyBlock();
            block.SetTexture("_MainTex", resources.Load<Texture2D>(poster.Path));
            block.SetVector("_MainTex_ST", new Vector4(width, height, 0f, 1f - height));
            GetComponent<Renderer>().SetPropertyBlock(block);
        }
    }
}
