namespace Gallop
{
    public sealed class CySpringEnvCollisionComponent : CySpringCollisionComponent
    {
        public int TargetParts;
        public override bool IsWorldCollision() => true;
    }
}
