using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

//One entry on the level selector: a picture (a white square until there is art) with the level name under it.
//Everything here is plain UI, so restyle PF_LevelButton however you like as long as these three references stay assigned.
public class LevelButton : MonoBehaviour
{
    [SerializeField] private Button button;
    [SerializeField] private Image thumbnail;
    [SerializeField] private Text nameLabel;

    public Button Button => button;

    public void Setup(LevelData level, UnityAction onClick)
    {
        nameLabel.text = level.displayName;
        if (level.thumbnail != null) thumbnail.sprite = level.thumbnail; //no sprite = plain white square

        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(onClick);
    }
}
