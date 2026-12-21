namespace Gallop.Live
{
    public partial class Director
    {
        readonly LiveModelPhaseRegistry liveModelPhases = new LiveModelPhaseRegistry();
        internal void ReserveFormationPropCySpring(int characterIndex, int dressIndex, float seconds) => _livePropsController?.ReserveWarmingUpCySpring(characterIndex, dressIndex, seconds);

        internal void RegisterLiveModelIK(UmaContainerCharacter character)
        {
            character.RegisterLivePhases(liveModelPhases,
                () => _contactEffectController?.PreLateUpdate(CharaContainerScript.IndexOf(character)));
        }
    }
}
