using UnityEngine;
namespace KernelSiege.UI
{
    // Optional panel adapter for a future authored Canvas; the prototype itself uses a code-only HUD.
    public class ScreenRouter : MonoBehaviour
    {
        public GameObject MainMenu,TrialSelect,WaveEditor,CampaignSetup,GameplayHUD,Results,Comparison,PauseOverlay,ValidationMessages;
        public void Show(GameObject screen)
        {
            foreach(var panel in new[]{MainMenu,TrialSelect,WaveEditor,CampaignSetup,GameplayHUD,Results,Comparison})if(panel!=null)panel.SetActive(panel==screen);
        }
        public void TogglePause(bool visible){if(PauseOverlay!=null)PauseOverlay.SetActive(visible);}
        public void ToggleValidation(bool visible){if(ValidationMessages!=null)ValidationMessages.SetActive(visible);}
    }
}
