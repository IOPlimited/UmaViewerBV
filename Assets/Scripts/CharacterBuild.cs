using ClothCategory = Gallop.CySpringDataContainer.Category;

// A dress ID identifies a costume, not its animation owner. In particular,
// audience models have a dress ID but load their own cloth prefabs.
internal readonly struct CharacterBuild
{
    internal enum Driver { Viewer, Live, CutIn, Story, StoryRace, Audience, TrainingCutIn }
    internal readonly Driver Owner;
    internal readonly int DressId, ColorSetId, DressColorId;
    internal readonly ClothCategory Cloth;
    internal readonly (int Number, int Color, int Font, int Frame)? Bib;
    internal readonly UnityEngine.GameObject Attachment;
    internal bool IsLive => Owner == Driver.Live;

    private CharacterBuild(Driver owner, int dressId, ClothCategory cloth, int colorSetId = 0, int dressColorId = 0,
        (int Number, int Color, int Font, int Frame)? bib = null, UnityEngine.GameObject attachment = null)
    {
        Owner = owner;
        DressId = dressId;
        Cloth = cloth;
        ColorSetId = colorSetId;
        DressColorId = dressColorId;
        Bib = bib;
        Attachment = attachment;
    }

    internal static CharacterBuild Live(int dress) => new(Driver.Live, dress, ClothCategory.Live);
    internal static CharacterBuild CutIn(ClothCategory cloth) => new(Driver.CutIn, 0, cloth);
    internal static CharacterBuild TrainingCutIn(ClothCategory cloth, (int Number, int Color, int Font, int Frame)? bib,
        UnityEngine.GameObject attachment) => new(Driver.TrainingCutIn, 0, cloth, bib: bib, attachment: attachment);
    internal static CharacterBuild Story(int dress, int colorSet, int dressColor) => new(Driver.Story, dress, ClothCategory.Story, colorSet, dressColor);
    internal static CharacterBuild Race(int dress, ClothCategory cloth, int color) => new(Driver.StoryRace, dress, cloth, color);
    internal static CharacterBuild Audience(int dress) => new(Driver.Audience, dress, ClothCategory.Invalid);
}

public partial class UmaContainerCharacter
{
    private CharacterBuild.Driver playbackDriver;
    private (int Number, int Color, int Font, int Frame)? cutInBib;
    private UnityEngine.GameObject trainingAttachment;
    internal int DressColorId { get; private set; }
    internal bool IsManuallyDriven => playbackDriver != CharacterBuild.Driver.Viewer && playbackDriver != CharacterBuild.Driver.Live;
    internal bool UsesStoryCloth => playbackDriver is CharacterBuild.Driver.Story or CharacterBuild.Driver.StoryRace;
    private ClothCategory PlaybackClothCategory { get; set; } = ClothCategory.Live;

    internal void ConfigurePlayback(CharacterBuild build)
    {
        playbackDriver = build.Owner;
        cutInBib = build.Bib;
        trainingAttachment = build.Attachment;
        IsLive = build.IsLive;
        LiveMasterDressId = build.DressId;
        StoryDressColorSetId = build.ColorSetId;
        DressColorId = build.DressColorId;
        if (build.Owner is CharacterBuild.Driver.CutIn or CharacterBuild.Driver.TrainingCutIn)
            CutInClothCategory = build.Cloth;
        PlaybackClothCategory = build.Cloth;
    }
}
