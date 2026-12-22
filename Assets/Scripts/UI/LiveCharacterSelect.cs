using UnityEngine;
using UnityEngine.UI;

public class LiveCharacterSelect : MonoBehaviour
{
    // Allows other dialogs to use the same left character/costume picker.
    public bool StandaloneSelection;
    public CharaEntry CharaEntry;
    public string CostumeId;
    public string HeadCostumeId;
    public int MasterDressId;
    public Image CharaImage;
    public Image CostumeImage;
    public Text IndexText;

    private void Awake()
    {
        if (IndexText && Config.Instance?.Language == Language.Cn)
            IndexText.font = UiFont.Chinese;
    }

    public void SelectChara(UmaViewerUI ui) 
    {
        if (!ui) return;
        ui.CurrentSeletChara = this;
        if (!ui.SelectCharacterPannel.activeInHierarchy)
            ui.ToggleUIPanel(ui.SelectCharacterPannel);
    }

    public void SetValue(CharaEntry charaentry, string costumeId, Sprite costumeSprite, string headCostumeId, int masterDressId = 0)
    {
        CharaEntry = charaentry;
        CostumeId = costumeId;
        HeadCostumeId = headCostumeId;
        MasterDressId = masterDressId;
        CharaImage.enabled = true;
        CharaImage.sprite = charaentry.Icon;
        CostumeImage.sprite = costumeSprite;
    }
}

