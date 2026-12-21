using UnityEngine;

namespace Gallop
{
    // The gallery displays the idle jacket, LED sign and lights bundled with the prop.
    [UnityEngine.Scripting.Preserve]
    public sealed class HomeJukebox : MonoBehaviour
    {
        public MeshRenderer _bodyMesh, _jacketMesh, _scrollEmissiveMesh, _scrollLedMesh, _buttonLightMesh;
        public Animator _animator;
    }
}
